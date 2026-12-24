using System.Security.Authentication;
using FluentFTP;
using Microsoft.AspNetCore.Components.Forms;

namespace ErbWeb.Services;

/// <summary>
/// Stores uploaded files (asset photos, documents). The database keeps only the relative path
/// (for example "vouchers/12/3f2c....pdf").
///
/// Storage:Mode chooses where the files go:
///   "Local" (default) : the folder Storage:UploadPath, or App_Data/uploads next to the application.
///   "Ftp"             : an FTP / FTPS server, settings under Storage:Ftp (see README / appsettings.json).
///
/// In FTP mode a file that is not on the FTP server is still looked for in the local folder,
/// so files uploaded before the switch keep opening.
/// </summary>
public sealed class FileStore
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const string Accept = ".jpg,.jpeg,.png,.webp,.gif,.pdf";

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".pdf"] = "application/pdf"
    };

    private readonly string _root;
    private readonly FtpSettings? _ftp;
    private readonly ILogger<FileStore> _logger;

    public FileStore(IConfiguration configuration, IWebHostEnvironment environment, ILogger<FileStore> logger)
    {
        _logger = logger;
        var configured = configuration["Storage:UploadPath"];
        _root = Path.GetFullPath(string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "uploads")
            : configured);

        if (string.Equals(configuration["Storage:Mode"], "Ftp", StringComparison.OrdinalIgnoreCase))
        {
            var s = configuration.GetSection("Storage:Ftp").Get<FtpSettings>() ?? new FtpSettings();
            if (string.IsNullOrWhiteSpace(s.Host))
                throw new InvalidOperationException("Storage:Mode is Ftp but Storage:Ftp:Host is not set.");
            _ftp = s;
        }
    }

    public bool UsesFtp => _ftp is not null;

    public static bool IsImage(string? fileName) =>
        ContentTypes.TryGetValue(Path.GetExtension(fileName ?? ""), out var type) && type.StartsWith("image/");

    public string ContentType(string relativePath) =>
        ContentTypes.TryGetValue(Path.GetExtension(relativePath), out var type) ? type : "application/octet-stream";

    /// <summary>Checks the file and saves it under the folder. Returns the relative path to store in the database.</summary>
    public async Task<(Result Result, string? Path)> SaveAsync(string folder, IBrowserFile file, CancellationToken ct = default)
    {
        var (result, bytes) = await ReadAsync(file, ct);
        return result.Ok ? await WriteAsync(folder, Path.GetExtension(file.Name).ToLowerInvariant(), bytes!, ct) : (result, null);
    }

    /// <summary>Reads an uploaded file and checks its type, size and content. Nothing is saved.</summary>
    public async Task<(Result Result, byte[]? Bytes)> ReadAsync(IBrowserFile file, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(file.Name).ToLowerInvariant();
        if (!ContentTypes.ContainsKey(extension))
            return (Result.Fail("Only JPG, PNG, WEBP, GIF and PDF files are allowed."), null);
        if (file.Size > MaxBytes)
            return (Result.Fail($"\"{file.Name}\" is larger than {MaxBytes / (1024 * 1024)} MB."), null);

        byte[] bytes;
        try
        {
            using var input = file.OpenReadStream(MaxBytes, ct);
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer, ct);
            bytes = buffer.ToArray();
        }
        catch (IOException)
        {
            return (Result.Fail($"\"{file.Name}\" could not be read. Try again."), null);
        }

        if (bytes.Length == 0) return (Result.Fail($"\"{file.Name}\" is empty."), null);
        if (!MatchesExtension(extension, bytes))
            return (Result.Fail($"\"{file.Name}\" is not a real {extension.TrimStart('.').ToUpperInvariant()} file."), null);

        return (Result.Success(), bytes);
    }

    /// <summary>Saves bytes already checked by the caller (voice notes, alter_32) under the folder with a new name.</summary>
    public async Task<(Result Result, string? Path)> WriteAsync(string folder, string extension, byte[] bytes, CancellationToken ct = default)
    {
        var relative = $"{folder.Trim('/')}/{Guid.NewGuid():N}{extension}";
        if (!IsSafe(relative)) return (Result.Fail("Invalid storage path."), null);

        if (_ftp is not null)
        {
            try
            {
                await using var client = await ConnectAsync(ct);
                var status = await client.UploadBytes(bytes, RemotePath(relative), FtpRemoteExists.Overwrite, createRemoteDir: true, token: ct);
                if (status != FtpStatus.Success)
                    return (Result.Fail("The file could not be saved on the file server. Try again."), null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "FTP upload of {Path} failed.", relative);
                return (Result.Fail("The file server could not be reached, so the file was not saved. Try again later."), null);
            }
            return (Result.Success(), relative);
        }

        var full = Resolve(relative)!;
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, bytes, ct);
        return (Result.Success(), relative);
    }

    /// <summary>Opens a stored file for reading, or null when it is missing.</summary>
    public async Task<Stream?> OpenReadAsync(string relativePath, CancellationToken ct = default)
    {
        if (!IsSafe(relativePath)) return null;

        if (_ftp is not null)
        {
            try
            {
                await using var client = await ConnectAsync(ct);
                var remote = RemotePath(relativePath);
                if (await client.FileExists(remote, ct))
                {
                    var bytes = await client.DownloadBytes(remote, ct);
                    if (bytes is not null) return new MemoryStream(bytes, writable: false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "FTP download of {Path} failed.", relativePath);
            }
            // not on the FTP server: fall back to the local folder (files uploaded before FTP was turned on)
        }

        var full = Resolve(relativePath);
        return full is not null && File.Exists(full)
            ? new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read)
            : null;
    }

    /// <summary>Removes a stored file. Never throws: the database row is already gone and a leftover file is harmless.</summary>
    public async Task DeleteAsync(string relativePath)
    {
        if (!IsSafe(relativePath)) return;

        if (_ftp is not null)
        {
            try
            {
                await using var client = await ConnectAsync(CancellationToken.None);
                var remote = RemotePath(relativePath);
                if (await client.FileExists(remote)) await client.DeleteFile(remote);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "FTP delete of {Path} failed; the file is left on the server.", relativePath);
            }
        }

        try
        {
            var full = Resolve(relativePath);
            if (full is not null && File.Exists(full)) File.Delete(full);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------------ FTP

    public sealed class FtpSettings
    {
        public string Host { get; set; } = "";
        public int Port { get; set; } = 21;
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        /// <summary>Folder on the FTP server that holds the uploads, e.g. "/erb-uploads".</summary>
        public string RootFolder { get; set; } = "/erb-uploads";
        /// <summary>None (plain FTP), Explicit (FTPS, usual on port 21) or Implicit (FTPS, usually port 990).</summary>
        public string Encryption { get; set; } = "None";
        /// <summary>False accepts any server certificate (self-signed). Keep true on a server with a real certificate.</summary>
        public bool ValidateCertificate { get; set; } = true;
        /// <summary>Passive mode works through most firewalls; set false only if the server needs active mode.</summary>
        public bool Passive { get; set; } = true;
        public int TimeoutSeconds { get; set; } = 30;
    }

    private async Task<AsyncFtpClient> ConnectAsync(CancellationToken ct)
    {
        var s = _ftp!;
        var client = new AsyncFtpClient(s.Host, s.Username, s.Password, s.Port);
        client.Config.EncryptionMode = s.Encryption.Trim().ToLowerInvariant() switch
        {
            "explicit" => FtpEncryptionMode.Explicit,
            "implicit" => FtpEncryptionMode.Implicit,
            _ => FtpEncryptionMode.None
        };
        if (client.Config.EncryptionMode != FtpEncryptionMode.None)
        {
            client.Config.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
            if (!s.ValidateCertificate) client.Config.ValidateAnyCertificate = true;
        }
        client.Config.DataConnectionType = s.Passive ? FtpDataConnectionType.AutoPassive : FtpDataConnectionType.AutoActive;
        client.Config.ConnectTimeout = s.TimeoutSeconds * 1000;
        client.Config.ReadTimeout = s.TimeoutSeconds * 1000;
        client.Config.DataConnectionConnectTimeout = s.TimeoutSeconds * 1000;
        client.Config.DataConnectionReadTimeout = s.TimeoutSeconds * 1000;
        try
        {
            await client.Connect(ct);
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
        return client;
    }

    private string RemotePath(string relativePath) =>
        "/" + string.Join('/', new[] { _ftp!.RootFolder.Trim('/'), relativePath.Trim('/') }.Where(p => p.Length > 0));

    // ------------------------------------------------------------------ helpers

    /// <summary>Only plain relative paths made of normal folder and file names; no "..", no rooted paths.</summary>
    private static bool IsSafe(string relativePath) =>
        !string.IsNullOrWhiteSpace(relativePath)
        && !relativePath.StartsWith('/') && !relativePath.Contains('\\') && !relativePath.Contains(':')
        && relativePath.Split('/').All(part => part.Length > 0 && part != "." && part != "..");

    /// <summary>Maps a relative path to a full path inside the local upload folder; null if it would leave the folder.</summary>
    private string? Resolve(string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : null;
    }

    /// <summary>The first bytes of the file must match what its extension claims.</summary>
    private static bool MatchesExtension(string extension, byte[] b)
    {
        bool Starts(params byte[] sig) => b.Length >= sig.Length && b.AsSpan(0, sig.Length).SequenceEqual(sig);
        return extension switch
        {
            ".jpg" or ".jpeg" => Starts(0xFF, 0xD8, 0xFF),
            ".png" => Starts(0x89, 0x50, 0x4E, 0x47),
            ".gif" => Starts((byte)'G', (byte)'I', (byte)'F', (byte)'8'),
            ".pdf" => Starts((byte)'%', (byte)'P', (byte)'D', (byte)'F'),
            ".webp" => b.Length >= 12 && Starts((byte)'R', (byte)'I', (byte)'F', (byte)'F')
                       && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P',
            _ => false
        };
    }
}

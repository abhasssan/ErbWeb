using System.Buffers.Binary;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Voice notes on activity issues (alter_33). A note is at most two minutes long; the phone records it (wwwroot/js/voice-notes.js)
// and sends it to POST /issues/{id}/voice, outside the Blazor circuit, so a dropped connection can be retried from the browser.

public sealed record VoiceUpload(int IssueId, byte[] Bytes, string MimeType, decimal ClientSeconds, string? Text, string? ClientId, bool OnIssue);

public sealed class IssueVoiceService(IDbContextFactory<ErbDbContext> factory, IssueService issues, FileStore files)
{
    public const int MaxSeconds = 120;          // the recorder stops here
    public const int MaxServerSeconds = 125;    // what the server accepts (the recorder may run a little long)
    public const decimal MinSeconds = 2m;
    public const int MaxBytes = 1024 * 1024;
    public const int MaxTextLength = 300;
    public const int MaxVoicesPerIssue = 200;

    /// <summary>The audio types accepted, with the extension the file is stored under.</summary>
    public static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<string, string>
    {
        ["audio/webm"] = ".webm",   // Chrome, Edge, Firefox and Android
        ["audio/ogg"] = ".ogg",     // Firefox may choose it
        ["audio/mp4"] = ".m4a"      // iPhone and Safari
    };

    /// <summary>"audio/webm;codecs=opus" becomes "audio/webm"; a type that is not accepted becomes null.</summary>
    public static string? NormaliseType(string? type)
    {
        var t = (type ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (t == "video/webm") t = "audio/webm";   // some browsers label an audio-only recording as video
        if (t == "video/mp4" || t == "audio/x-m4a" || t == "audio/aac") t = "audio/mp4";
        return Types.ContainsKey(t) ? t : null;
    }

    public static string Length(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    /// <summary>Saves a voice note: as a new comment (with the text, or "Voice note (m:ss)"), or on the issue itself (from the raise page).</summary>
    public async Task<(Result Result, int AttachmentId)> AddAsync(VoiceUpload v, int userId)
    {
        var detail = await issues.GetAsync(v.IssueId, userId);
        if (detail is null) return (Result.Fail("This issue does not exist, or it is not one you may open."), 0);
        if (!detail.MayComment) return (Result.Fail("Only the project team and the people of this issue can add voice notes."), 0);
        // the raise page sends the note of the issue: only its raiser, and only one
        if (v.OnIssue && (detail.Issue.RaisedById != userId || detail.Voices(null).Any()))
            return (Result.Fail("A voice note on the issue itself can only be added once, by the person who raised it."), 0);

        var type = NormaliseType(v.MimeType);
        if (type is null) return (Result.Fail("This sound type is not accepted (use WebM, Ogg or MP4 audio)."), 0);
        if (v.Bytes.Length == 0) return (Result.Fail("The voice note is empty."), 0);
        if (v.Bytes.Length > MaxBytes) return (Result.Fail("The voice note is larger than 1 MB."), 0);
        if (!LooksLike(type, v.Bytes)) return (Result.Fail("The file is not a real voice recording."), 0);

        var measured = AudioDuration.TryRead(type, v.Bytes);
        if (measured is > MaxServerSeconds) return (Result.Fail("A voice note can be at most two minutes long."), 0);
        var client = Math.Min(v.ClientSeconds, MaxServerSeconds);
        var seconds = measured ?? (double)client;
        if (seconds < (double)MinSeconds) return (Result.Fail("The voice note is too short (less than 2 seconds)."), 0);
        var duration = (short)Math.Clamp((int)Math.Round(seconds), 2, MaxServerSeconds);

        var text = string.IsNullOrWhiteSpace(v.Text) ? null : v.Text.Trim();
        if (text?.Length > MaxTextLength) return (Result.Fail($"The text of a voice note can have at most {MaxTextLength} characters."), 0);
        var clientId = Guid.TryParse(v.ClientId, out var g) ? g.ToString("N") : null;
        var fileName = $"voice-{clientId ?? Guid.NewGuid().ToString("N")}{Types[type]}";

        await using var db = await factory.CreateDbContextAsync();
        // the browser sends again when it did not hear back: the same note is saved only once
        if (clientId is not null)
        {
            var same = await db.IssueAttachments.AsNoTracking()
                .Where(f => f.IssueId == v.IssueId && f.UploadedById == userId && f.FileName == fileName).Select(f => f.AttachmentId).FirstOrDefaultAsync();
            if (same != 0) return (Result.Success(), same);
        }
        if (await db.IssueAttachments.CountAsync(f => f.IssueId == v.IssueId && f.Kind == "Voice") >= MaxVoicesPerIssue)
            return (Result.Fail($"An issue can have at most {MaxVoicesPerIssue} voice notes."), 0);

        var (saved, path) = await files.WriteAsync($"issues/{v.IssueId}/voice", Types[type], v.Bytes);
        if (!saved.Ok) return (saved, 0);

        await using var tx = await db.Database.BeginTransactionAsync();
        int? commentId = null;
        if (!v.OnIssue)
        {
            var comment = new ActivityIssueComment
            {
                IssueId = v.IssueId, CreatedById = userId, CreatedAt = DateTime.Now,
                Body = text ?? $"Voice note ({Length(duration)})"
            };
            db.ActivityIssueComments.Add(comment);
            var c = await db.TrySaveAsync();
            if (!c.Ok) { await files.DeleteAsync(path!); return (c, 0); }
            commentId = comment.CommentId;
        }
        var row = new IssueAttachment
        {
            IssueId = v.IssueId, FileName = fileName, FilePath = path!, UploadedById = userId, UploadedAt = DateTime.Now,
            Kind = "Voice", MimeType = type, DurationSeconds = duration, SizeBytes = v.Bytes.Length, CommentId = commentId
        };
        db.IssueAttachments.Add(row);
        var result = await db.TrySaveAsync();
        if (!result.Ok) { await files.DeleteAsync(path!); return (result, 0); }
        await tx.CommitAsync();
        return (Result.Success(), row.AttachmentId);
    }

    /// <summary>The voice note and its bytes, for a user who may open its issue.</summary>
    public async Task<(IssueAttachment File, byte[] Bytes)?> ReadAsync(int attachmentId, int userId, CancellationToken ct)
    {
        var found = await issues.FileForAsync(attachmentId, userId);
        if (found is not { } f || !f.File.IsVoice) return null;
        await using var stream = await files.OpenReadAsync(f.File.FilePath, ct);
        if (stream is null) return null;
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);   // at most 1 MB: kept in memory so the player can ask for any part (Range)
        return (f.File, buffer.ToArray());
    }

    /// <summary>Someone other than the speaker listened past half of the note: written once per person.</summary>
    public async Task<Result> ListenedAsync(int attachmentId, int userId)
    {
        var found = await issues.FileForAsync(attachmentId, userId);
        if (found is not { } f || !f.File.IsVoice) return Result.Fail("This voice note does not exist, or it is not one you may open.");
        if (f.File.UploadedById == userId) return Result.Success();
        await using var db = await factory.CreateDbContextAsync();
        if (await db.IssueVoiceListens.AnyAsync(l => l.AttachmentId == attachmentId && l.UserId == userId)) return Result.Success();
        db.IssueVoiceListens.Add(new IssueVoiceListen { AttachmentId = attachmentId, UserId = userId, ListenedAt = DateTime.Now });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 }) { }   // two tabs at once
        return Result.Success();
    }

    /// <summary>Removes a voice note: only the speaker, while the project has not ended. The comment stays (it may have text).</summary>
    public Task<Result> DeleteAsync(int attachmentId, int userId) => issues.DeleteFileAsync(attachmentId, userId);

    /// <summary>The first bytes of the container match the type.</summary>
    internal static bool LooksLike(string type, byte[] b) => type switch
    {
        "audio/webm" => b.Length > 4 && b[0] == 0x1A && b[1] == 0x45 && b[2] == 0xDF && b[3] == 0xA3,
        "audio/ogg" => b.Length > 4 && b[0] == (byte)'O' && b[1] == (byte)'g' && b[2] == (byte)'g' && b[3] == (byte)'S',
        "audio/mp4" => b.Length > 12 && b[4] == (byte)'f' && b[5] == (byte)'t' && b[6] == (byte)'y' && b[7] == (byte)'p',
        _ => false
    };
}

/// <summary>Reads the length of a recording where the container says it. A browser's WebM recording usually does not: then null.</summary>
public static class AudioDuration
{
    public static double? TryRead(string type, byte[] b)
    {
        try
        {
            return type switch
            {
                "audio/mp4" => Mp4(b),
                "audio/ogg" => Ogg(b),
                "audio/webm" => WebM(b),
                _ => null
            };
        }
        catch (Exception) { return null; }
    }

    // MP4: the movie header box 'mvhd' holds the time scale and the duration
    private static double? Mp4(byte[] b)
    {
        for (var i = 4; i + 32 < b.Length; i++)
        {
            if (b[i] != 'm' || b[i + 1] != 'v' || b[i + 2] != 'h' || b[i + 3] != 'd') continue;
            var version = b[i + 4];
            if (version == 1)
            {
                var scale = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i + 24));
                var duration = BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(i + 28));
                return scale == 0 ? null : (double)duration / scale;
            }
            else
            {
                var scale = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i + 16));
                var duration = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i + 20));
                return scale == 0 || duration == 0 ? null : (double)duration / scale;
            }
        }
        return null;
    }

    // Ogg Opus: the granule position of the last page counts 48 kHz samples
    private static double? Ogg(byte[] b)
    {
        for (var i = b.Length - 27; i >= 0; i--)
        {
            if (b[i] != 'O' || b[i + 1] != 'g' || b[i + 2] != 'g' || b[i + 3] != 'S') continue;
            var granule = BinaryPrimitives.ReadInt64LittleEndian(b.AsSpan(i + 6));
            return granule <= 0 ? null : granule / 48000.0;
        }
        return null;
    }

    // WebM: the Duration element (0x4489) of the segment info, in TimecodeScale units (default 1 ms); a live recording leaves it out
    private static double? WebM(byte[] b)
    {
        var limit = Math.Min(b.Length - 11, 4096);
        for (var i = 0; i < limit; i++)
        {
            if (b[i] != 0x44 || b[i + 1] != 0x89) continue;
            var size = b[i + 2] & 0x7F;   // a one-byte size: 0x84 (float) or 0x88 (double)
            if ((b[i + 2] & 0x80) == 0) continue;
            double ms = size switch
            {
                4 => BinaryPrimitives.ReadSingleBigEndian(b.AsSpan(i + 3)),
                8 => BinaryPrimitives.ReadDoubleBigEndian(b.AsSpan(i + 3)),
                _ => double.NaN
            };
            return double.IsNaN(ms) || ms <= 0 || double.IsInfinity(ms) ? null : ms / 1000.0;
        }
        return null;
    }
}

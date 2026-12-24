using System.Buffers.Binary;
using System.Collections.Concurrent;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace ErbWeb.Services;

/// <summary>
/// Puts scans (PDF, JPG, PNG) behind each other in one PDF, so that a month can be printed in one go. A photo gets an A4 page of its own.
/// No text is written, so the server needs no fonts.
/// </summary>
public static class TimesheetPdf
{
    public const string Accept = ".pdf,.jpg,.jpeg,.png";
    private const double Margin = 18;   // points

    public static bool Allowed(string extension) => Accept.Split(',').Contains(extension.ToLowerInvariant());

    /// <summary>Null when the file can be printed together with others. Tried at the upload, so a protected file is found then and not at the end of the month.</summary>
    public static string? Problem(byte[] bytes, string extension)
    {
        using var test = new PdfDocument();
        return Append(test, bytes, extension);
    }

    /// <summary>Adds the file to the end of the document. Returns why not, and then the document is unchanged.</summary>
    public static string? Append(PdfDocument target, byte[] bytes, string extension)
    {
        var before = target.PageCount;
        try
        {
            if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                using var source = PdfReader.Open(new MemoryStream(bytes), PdfDocumentOpenMode.Import);
                if (source.PageCount == 0) return "it has no pages";
                for (var i = 0; i < source.PageCount; i++) target.AddPage(source.Pages[i]);
            }
            else AddPhoto(target, bytes);
            return null;
        }
        catch (Exception ex)   // the library throws many kinds for a protected or damaged file
        {
            while (target.PageCount > before) target.Pages.RemoveAt(target.PageCount - 1);
            return ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) ? "it is protected with a password" : "it is protected or damaged";
        }
    }

    private static void AddPhoto(PdfDocument target, byte[] bytes)
    {
        using var image = XImage.FromStream(new MemoryStream(bytes));
        var turn = Turn(bytes);
        var sideways = turn is 90 or 270;
        double w = sideways ? image.PixelHeight : image.PixelWidth, h = sideways ? image.PixelWidth : image.PixelHeight;

        var page = target.AddPage();
        const double shortSide = 595, longSide = 842;   // A4 in points
        page.Width = XUnit.FromPoint(w > h ? longSide : shortSide);
        page.Height = XUnit.FromPoint(w > h ? shortSide : longSide);
        var scale = Math.Min((page.Width.Point - 2 * Margin) / w, (page.Height.Point - 2 * Margin) / h);
        double drawnW = image.PixelWidth * scale, drawnH = image.PixelHeight * scale;

        using var g = XGraphics.FromPdfPage(page);
        g.TranslateTransform(page.Width.Point / 2, page.Height.Point / 2);
        if (turn != 0) g.RotateTransform(turn);
        g.DrawImage(image, -drawnW / 2, -drawnH / 2, drawnW, drawnH);
    }

    /// <summary>
    /// How far a photo must be turned clockwise. A phone often stores the picture lying on its side with a note (EXIF orientation) that a
    /// viewer follows, but a PDF does not.
    /// </summary>
    public static int Turn(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xFF || jpeg[1] != 0xD8) return 0;
        var at = 2;
        while (at + 4 <= jpeg.Length && jpeg[at] == 0xFF)
        {
            int marker = jpeg[at + 1], length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(at + 2)..]);
            if (marker == 0xDA || length < 2 || at + 2 + length > jpeg.Length) return 0;   // the picture itself starts, or the file is cut
            var part = jpeg.Slice(at + 4, length - 2);
            if (marker == 0xE1 && part.Length > 14 && part[..6].SequenceEqual("Exif\0\0"u8)) return Orientation(part[6..]);
            at += 2 + length;
        }
        return 0;
    }

    private static int Orientation(ReadOnlySpan<byte> tiff)
    {
        var little = tiff[0] == 'I';
        int U16(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        uint U32(ReadOnlySpan<byte> s) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);
        var start = U32(tiff[4..]);
        if (start + 2 > tiff.Length) return 0;
        var entries = U16(tiff[(int)start..]);
        for (var i = 0; i < entries; i++)
        {
            var at = (int)start + 2 + 12 * i;
            if (at + 12 > tiff.Length) return 0;
            if (U16(tiff[at..]) == 0x0112) return U16(tiff[(at + 8)..]) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        }
        return 0;
    }
}

/// <summary>The PDFs made for printing, kept in memory for a few minutes: one for each user, and only that user can open it.</summary>
public sealed class PrintJobs
{
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(15);
    private readonly ConcurrentDictionary<int, (Guid Id, byte[] Pdf, DateTime At)> _jobs = new();

    public Guid Put(int userId, byte[] pdf)
    {
        foreach (var old in _jobs.Where(j => DateTime.UtcNow - j.Value.At > Life)) _jobs.TryRemove(old);
        var id = Guid.NewGuid();
        _jobs[userId] = (id, pdf, DateTime.UtcNow);
        return id;
    }

    public byte[]? Get(Guid id, int userId) =>
        _jobs.TryGetValue(userId, out var job) && job.Id == id && DateTime.UtcNow - job.At <= Life ? job.Pdf : null;
}

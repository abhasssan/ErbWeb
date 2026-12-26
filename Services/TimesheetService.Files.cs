using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;
using PdfSharp.Pdf;

namespace ErbWeb.Services;

// The papers attached to a timesheet (alter_42): the signed timesheet, leave requests, sick leave papers and others.
//   - The employee's supervisor adds them; HR staff do when there is no active supervisor (the same rule as approving). The employee never does.
//   - The supervisor or HR staff delete them. The row stays, with who deleted it and when; the file itself is removed.
//   - A timesheet is Locked while it has a signed timesheet. Deleting the last one makes it Approved again; other papers do not matter.

public sealed record TimesheetFileType(string Code, string Label, string Arabic);

public sealed record TimesheetFileView(int FileId, string Type, string Name, long Size, string? UploadedBy, DateTime UploadedAt, string? DeletedBy, DateTime? DeletedAt);

/// <summary>An employee with the papers of a month, for printing. Without a timesheet or papers the list is empty.</summary>
public sealed record MonthFiles(int UserId, string Code, string Name, string Office, string Status, List<TimesheetFileView> Files);

public sealed record PrintResult(Guid Id, int Files, int Pages, List<string> Problems);

public sealed partial class TimesheetService
{
    public const string Signed = "SignedTimesheet";
    public const int MaxFiles = 30;
    private const long MaxPrintBytes = 80 * 1024 * 1024;

    public static readonly TimesheetFileType[] FileTypes =
    [
        new(Signed, "Signed timesheet", "كشف موقّع"),
        new("LeaveRequest", "Leave request", "طلب إجازة"),
        new("SickLeave", "Sick leave", "إجازة مرضية"),
        new("Other", "Other", "أخرى")
    ];

    public static string FileTypeLabel(string code) => FileTypes.FirstOrDefault(t => t.Code == code)?.Label ?? code;

    /// <summary>The person, their supervisor and HR staff. A signed timesheet can show the salary; who may see salaries may see it too.</summary>
    private static bool MaySeeFile(HrScope scope, HrEmployeeProfile p, int? office, string type) =>
        p.UserId == scope.UserId || p.SupervisorUserId == scope.UserId || scope.MayManage(office) || (type == Signed && scope.MaySeeSalary(p.UserId, office));

    //private static async Task<string?> DeleteBlockedAsync(ErbDbContext db, HrScope scope, Person x)
    //{
    //    if (x.User.UserId != scope.UserId && scope.MayManage(x.User.LocationId)) return null;
    //    return await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is null ? null : "Only the employee's supervisor or HR can delete these files.";
    //}

    private static async Task<List<(int TimesheetId, TimesheetFileView File)>> FileViewsAsync(ErbDbContext db, List<int> timesheetIds, bool deletedToo)
    {
        var rows = await (from f in db.TsTimesheetFiles.AsNoTracking()
                          where timesheetIds.Contains(f.TimesheetId) && (deletedToo || f.DeletedAt == null)
                          join u in db.Users.AsNoTracking() on f.UploadedById equals (int?)u.UserId into us
                          from u in us.DefaultIfEmpty()
                          join d in db.Users.AsNoTracking() on f.DeletedById equals (int?)d.UserId into ds
                          from d in ds.DefaultIfEmpty()
                          orderby f.FileId
                          select new { f, By = u == null ? null : u.FullName, Deleter = d == null ? null : d.FullName }).ToListAsync();
        return rows.Select(r => (r.f.TimesheetId, new TimesheetFileView(r.f.FileId, r.f.FileType, r.f.FileName, r.f.SizeBytes, r.By, r.f.UploadedAt, r.Deleter, r.f.DeletedAt))).ToList();
    }

    //public async Task<Result> UploadFileAsync(int timesheetId, string type, IBrowserFile file, int userId)
    //{
    //    if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
    //    if (FileTypes.All(t => t.Code != type)) return Result.Fail("Choose the type of the file first.");
    //    var extension = Path.GetExtension(file.Name).ToLowerInvariant();
    //    if (!TimesheetPdf.Allowed(extension)) return Result.Fail($"\"{file.Name}\": only PDF, JPG and PNG files can be attached to a timesheet, so that they can be printed together.");

    //    await using var db = await factory.CreateDbContextAsync();
    //    var (sheet, x, scope) = await OpenAsync(db, timesheetId, userId);
    //    if (sheet is null || x is null) return Result.Fail(Gone);
    //    if (x.User.UserId == userId) return Result.Fail("Your supervisor adds the files of your timesheet.");
    //    if (await HrRules.DecideBlockedAsync(db, scope, x.Profile, x.User.LocationId) is not null)
    //        return Result.Fail("Only the employee's supervisor can add files. HR does it when there is no supervisor.");
    //    if (type == Signed && sheet.Status is not ("Approved" or "Locked")) return Result.Fail("The signed timesheet is added after the timesheet is approved.");
    //    if (await db.TsTimesheetFiles.CountAsync(f => f.TimesheetId == timesheetId && f.DeletedAt == null) >= MaxFiles) return Result.Fail($"A timesheet can have at most {MaxFiles} files.");

    //    var (read, bytes) = await files.ReadAsync(file);
    //    if (!read.Ok) return read;
    //    if (TimesheetPdf.Problem(bytes!, extension) is { } problem) return Result.Fail($"\"{file.Name}\" cannot be used, because {problem}. Scan it again or save it without protection.");
    //    var (result, path) = await files.WriteAsync($"hr/{sheet.UserId}/timesheets", extension, bytes!);
    //    if (!result.Ok) return result;

    //    var name = Path.GetFileName(file.Name);
    //    db.TsTimesheetFiles.Add(new TsTimesheetFile
    //    {
    //        TimesheetId = timesheetId, FileType = type, FileName = name.Length <= 260 ? name : name[..(260 - extension.Length)] + extension, FilePath = path!, SizeBytes = bytes!.Length,
    //        UploadedById = userId, UploadedAt = DateTime.Now
    //    });
    //    // a signed timesheet locks the sheet. Saving it moves the row version, so a reopening or deletion at the same moment is refused.
    //    if (type == Signed) (sheet.Status, sheet.UpdatedAt) = ("Locked", DateTime.Now);
    //    var saved = await db.TrySaveAsync();
    //    if (!saved.Ok) await files.DeleteAsync(path!);
    //    return saved;
    //}

    //public async Task<Result> DeleteFileAsync(int fileId, int userId)
    //{
    //    if (await pages.EditBlockedAsync(userId, AppPages.HrTimesheets) is { } denied) return denied;
    //    await using var db = await factory.CreateDbContextAsync();
    //    var file = await db.TsTimesheetFiles.FirstOrDefaultAsync(f => f.FileId == fileId && f.DeletedAt == null);
    //    if (file is null) return Result.Fail("This file no longer exists.");
    //    var (sheet, x, scope) = await OpenAsync(db, file.TimesheetId, userId);
    //    if (sheet is null || x is null) return Result.Fail(Gone);
    //    if (await DeleteBlockedAsync(db, scope, x) is { } blocked) return Result.Fail(blocked);

    //    (file.DeletedById, file.DeletedAt) = (userId, DateTime.Now);
    //    if (file.FileType == Signed)
    //    {
    //        var others = await db.TsTimesheetFiles.AnyAsync(f => f.TimesheetId == file.TimesheetId && f.FileId != fileId && f.FileType == Signed && f.DeletedAt == null);
    //        if (!others && sheet.Status == "Locked") sheet.Status = "Approved";
    //        sheet.UpdatedAt = DateTime.Now;
    //    }
    //    var saved = await db.TrySaveAsync();
    //    if (saved.Ok) await files.DeleteAsync(file.FilePath);
    //    return saved;
    //}

    ///// <summary>The path and name of a file when the user may see it, or null.</summary>
    //public async Task<(string Path, string Name)?> FileAsync(int fileId, int userId)
    //{
    //    await using var db = await factory.CreateDbContextAsync();
    //    var file = await db.TsTimesheetFiles.AsNoTracking().FirstOrDefaultAsync(f => f.FileId == fileId && f.DeletedAt == null);
    //    if (file is null) return null;
    //    var (_, x, scope) = await OpenAsync(db, file.TimesheetId, userId);
    //    return x is not null && MaySeeFile(scope, x.Profile, x.User.LocationId, file.FileType) ? (file.FilePath, file.FileName) : null;
    //}

    // ============================================================ Printing a month

    /// <summary>The employees whose papers the user may see, with the papers of the month. Those who did not work in the month are left out.</summary>
    public async Task<List<MonthFiles>> GetMonthFilesAsync(int year, int month, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var people = await (from p in db.HrEmployeeProfiles.AsNoTracking()
                            join u in db.Users.AsNoTracking() on p.UserId equals u.UserId
                            orderby u.FullName
                            select new { p, u.FullName, u.LocationId, u.IsActive }).ToListAsync();
        var sheets = await db.TsTimesheets.AsNoTracking().Where(t => t.Year == year && t.Month == month).Select(t => new { t.TimesheetId, t.UserId, t.Status }).ToDictionaryAsync(t => t.UserId);
        var views = (await FileViewsAsync(db, sheets.Values.Select(s => s.TimesheetId).ToList(), false)).ToLookup(f => f.TimesheetId, f => f.File);
        var offices = await Offices.NamesAsync(db);
        var rows = new List<MonthFiles>();
        foreach (var x in people)
        {
            if (!MaySeeFile(scope, x.p, x.LocationId, Signed)) continue;
            var sheet = sheets.GetValueOrDefault(x.p.UserId);
            if (sheet is null && (!x.IsActive || !Employed(x.p, year, month))) continue;
            rows.Add(new MonthFiles(x.p.UserId, x.p.EmployeeCode, x.FullName, x.LocationId is int l ? offices.GetValueOrDefault(l, "") : "", sheet?.Status ?? "NotStarted",
                sheet is null ? new() : views[sheet.TimesheetId].Where(f => MaySeeFile(scope, x.p, x.LocationId, f.Type)).ToList()));
        }
        return rows;
    }

    /// <summary>Puts the files in one PDF, by employee and type. Files that cannot be read are named in Problems and left out.</summary>
    public async Task<(PrintResult? Print, string? Error)> BuildPrintAsync(List<int> fileIds, PrintJobs jobs, int userId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync();
        var scope = await HrRules.ScopeAsync(db, pages, userId);
        var rows = await (from f in db.TsTimesheetFiles.AsNoTracking()
                          join t in db.TsTimesheets.AsNoTracking() on f.TimesheetId equals t.TimesheetId
                          join p in db.HrEmployeeProfiles.AsNoTracking() on t.UserId equals p.UserId
                          join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                          where fileIds.Contains(f.FileId) && f.DeletedAt == null
                          select new { f, p, u.FullName, u.LocationId }).ToListAsync(ct);
        rows = rows.Where(r => MaySeeFile(scope, r.p, r.LocationId, r.f.FileType))
            .OrderBy(r => r.FullName).ThenBy(r => r.p.UserId).ThenBy(r => Array.FindIndex(FileTypes, t => t.Code == r.f.FileType)).ThenBy(r => r.f.FileId).ToList();
        if (rows.Count == 0) return (null, "Choose at least one file to print.");
        if (rows.Sum(r => r.f.SizeBytes) > MaxPrintBytes) return (null, $"These files are together more than {MaxPrintBytes / (1024 * 1024)} MB. Choose fewer employees and print in parts.");

        using var pdf = new PdfDocument();
        var problems = new List<string>();
        foreach (var r in rows)
        {
            await using var stream = await files.OpenReadAsync(r.f.FilePath, ct);
            string? problem = "it is not on the file server";
            if (stream is not null)
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);
                problem = TimesheetPdf.Append(pdf, buffer.ToArray(), Path.GetExtension(r.f.FilePath));
            }
            if (problem is not null) problems.Add($"{r.FullName}, {FileTypeLabel(r.f.FileType)} \"{r.f.FileName}\": {problem}.");
        }
        if (pdf.PageCount == 0) return (null, "None of the files could be read. " + string.Join(" ", problems.Take(3)));
        using var output = new MemoryStream();
        var pageCount = pdf.PageCount;
        pdf.Save(output, false);
        return (new PrintResult(jobs.Put(userId, output.ToArray()), rows.Count - problems.Count, pageCount, problems), null);
    }

    // ============================================================ Leave in the timesheet

    /// <summary>How the page names a kind of leave.</summary>
    public static string LeaveLabel(string type) => type switch { "Unpaid" => "Leave without pay", "Other" => "Other leave", _ => $"{type} leave" };

    /// <summary>
    /// The approved leave of a month by day, weekends left out, with the hours of a normal working day (standard hours of the month over its
    /// working days). It comes from the leave requests, so nobody enters leave twice.
    /// </summary>
    private static async Task<Dictionary<DateOnly, LeaveDay>> ApprovedLeaveAsync(ErbDbContext db, int employeeId, int year, int month, HrSetting settings)
    {
        var first = new DateOnly(year, month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var weekend = HrRules.Weekend(settings);
        var workingDays = HrRules.WorkingDays(first, last, weekend);
        var hours = workingDays == 0 ? 0m : Math.Round(settings.StandardMonthlyHours / workingDays, 2, MidpointRounding.AwayFromZero);
        var days = new Dictionary<DateOnly, LeaveDay>();
        foreach (var v in await db.HrVacations.AsNoTracking().Where(v => v.UserId == employeeId && v.Status == "Approved" && v.StartDate <= last && v.EndDate >= first).ToListAsync())
            for (var d = v.StartDate > first ? v.StartDate : first; d <= v.EndDate && d <= last; d = d.AddDays(1))
                if (!weekend.Contains(d.DayOfWeek)) days.TryAdd(d, new LeaveDay(v.LeaveType, hours));
        return days;
    }

    /// <summary>What changed in the leave requests after the timesheet was submitted.</summary>
    private static List<string> LeaveChanges(Dictionary<DateOnly, LeaveDay> submitted, Dictionary<DateOnly, LeaveDay> now)
    {
        static string Days(IEnumerable<DateOnly> days) => string.Join(", ", days.Order().Select(d => d.Day));
        var changes = now.Where(n => submitted.GetValueOrDefault(n.Key)?.Type != n.Value.Type).GroupBy(n => n.Value.Type)
            .Select(g => $"{LeaveLabel(g.Key)} on day {Days(g.Select(n => n.Key))} is approved, but it is not in this timesheet.").ToList();
        changes.AddRange(submitted.Where(s => !now.ContainsKey(s.Key)).GroupBy(s => s.Value.Type)
            .Select(g => $"{LeaveLabel(g.Key)} on day {Days(g.Select(s => s.Key))} is in this timesheet, but the leave is no longer approved."));
        return changes;
    }
}

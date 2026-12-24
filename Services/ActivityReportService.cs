using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity progress reports (alter_29). REPORTING ONLY: nothing here changes accounts, budget amounts or documents.
// A team member writes a weekly or monthly report on the lines they follow; their supervisor (Project team page) reviews it
// or returns it with a comment. Reviewed reports set the achieved quantity of each line (the sum of its reviewed report lines).

/// <summary>A report in a list.</summary>
public sealed record ReportRow(ActivityReport Report, string ProjectName, string WriterName, string? ReviewerName, int Lines);

/// <summary>A line of a report with what the writer needs to fill it in.</summary>
public sealed class ReportLineView
{
    public ActivityReportLine Line { get; init; } = null!;
    public string Code { get; init; } = "";
    public string Title { get; init; } = "";
    public decimal? Target { get; init; }
    public string? Unit { get; init; }
    /// <summary>The quantity planned in the weeks of the report period.</summary>
    public decimal? Planned { get; init; }
    /// <summary>How many weeks of the report period the line is planned in.</summary>
    public int PlannedWeeks { get; init; }
    /// <summary>Achieved so far: the reviewed reports.</summary>
    public decimal? AchievedBefore { get; init; }
    // edited on the page
    public decimal? Quantity { get; set; }
    public string? Narrative { get; set; }
}

public sealed class ReportDetail
{
    public ActivityReport Report { get; init; } = null!;
    public Project Project { get; init; } = null!;
    public string WriterName { get; init; } = "";
    public string? SupervisorName { get; init; }
    public string? ReviewerName { get; init; }
    public List<ReportLineView> Lines { get; init; } = new();
    /// <summary>The writer may change and submit it (draft or returned, project not ended).</summary>
    public bool MayEdit { get; init; }
    /// <summary>The signed-in user is the writer's supervisor and the report waits for review.</summary>
    public bool MayReview { get; init; }
}

public sealed class ActivityReportService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, ActivityTrackingService tracking, ProjectScope scope, SchemaStatus schema)
{
    public const int MaxNarrativeLength = 4000;
    public const int MaxLineNarrativeLength = 2000;
    public const int MaxCommentLength = 1000;

    /// <summary>The first and last day of the report period that holds the date: Sunday to Thursday, or the calendar month.</summary>
    public static (DateOnly Start, DateOnly End) PeriodOf(string kind, DateOnly date)
    {
        if (kind == "Month")
        {
            var first = new DateOnly(date.Year, date.Month, 1);
            return (first, first.AddMonths(1).AddDays(-1));
        }
        var sunday = ActivityStatuses.WeekOf(date);
        return (sunday, sunday.AddDays(4));
    }

    /// <summary>The projects whose team the user is an active member of today.</summary>
    public async Task<List<Project>> GetMyProjectsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var mine = ProjectScope.TeamProjectIds(db, userId);
        return await db.Projects.AsNoTracking().Where(p => mine.Contains(p.ProjectId)).OrderBy(p => p.ProjectCode).ToListAsync();
    }

    /// <summary>Only the reports of the projects the user may see (<see cref="ProjectScope"/>): after leaving a team they stay, but are not listed.</summary>
    private async Task<IQueryable<ActivityReport>> VisibleAsync(IQueryable<ActivityReport> reports, int userId)
    {
        var info = await scope.ForUserAsync(userId);
        if (info.All) return reports;
        var ids = info.ProjectIds.ToList();
        return reports.Where(r => ids.Contains(r.ProjectId));
    }

    public async Task<List<ReportRow>> GetMyReportsAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await RowsAsync(db, await VisibleAsync(db.ActivityReports.AsNoTracking().Where(r => r.WrittenById == userId), userId));
    }

    /// <summary>The submitted reports of the people the user supervises, and the ones the user reviewed or returned lately.</summary>
    public async Task<(List<ReportRow> Waiting, List<ReportRow> Done)> GetReviewQueueAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var waiting = db.ActivityReports.AsNoTracking().Where(r => r.Status == "Submitted"
            && db.ProjectTeamMembers.Any(m => m.ProjectId == r.ProjectId && m.UserId == r.WrittenById && m.SupervisorUserId == userId));
        var done = db.ActivityReports.AsNoTracking().Where(r => r.ReviewedById == userId && (r.Status == "Reviewed" || r.Status == "Returned"))
            .OrderByDescending(r => r.ReviewedAt).Take(30);
        return (await RowsAsync(db, await VisibleAsync(waiting, userId)), await RowsAsync(db, await VisibleAsync(done, userId)));
    }

    private static async Task<List<ReportRow>> RowsAsync(ErbDbContext db, IQueryable<ActivityReport> reports) =>
        await (from r in reports
               join p in db.Projects on r.ProjectId equals p.ProjectId
               join w in db.Users on r.WrittenById equals w.UserId
               join v in db.Users on r.ReviewedById equals v.UserId into rv
               from v in rv.DefaultIfEmpty()
               orderby r.PeriodStart descending, r.ReportId descending
               select new ReportRow(r, p.ProjectCode + " - " + p.ProjectName, w.FullName, v == null ? null : v.FullName,
                                    db.ActivityReportLines.Count(l => l.ReportId == r.ReportId))).ToListAsync();

    /// <summary>The supervisor of a team member on a project (null when none is set or the member left the team).</summary>
    private static async Task<int?> SupervisorOfAsync(ErbDbContext db, int projectId, int userId) =>
        await db.ProjectTeamMembers.Where(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive)
            .Select(m => m.SupervisorUserId).FirstOrDefaultAsync();

    /// <summary>A report with its lines, for its writer and the writer's supervisor; null for anyone else.</summary>
    public async Task<ReportDetail?> GetAsync(int reportId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var report = await db.ActivityReports.AsNoTracking().FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report is null || !await scope.CanSeeAsync(userId, report.ProjectId)) return null;
        var supervisor = await SupervisorOfAsync(db, report.ProjectId, report.WrittenById);
        var mine = report.WrittenById == userId;
        if (!mine && supervisor != userId && report.ReviewedById != userId) return null;

        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == report.ProjectId);
        var ended = ActivityTrackingService.HasEnded(project);
        var ids = new[] { report.WrittenById, supervisor ?? 0, report.ReviewedById ?? 0 };
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var units = await db.Units.AsNoTracking().ToDictionaryAsync(u => u.UnitId, u => u.UnitName);

        // the report's lines: budget lines and tracked lines (alter_35), by line key
        var reportLines = await db.ActivityReportLines.AsNoTracking().Where(l => l.ReportId == reportId).ToListAsync();
        var info = (await TrackLines.OfProjectAsync(db, report.ProjectId, activeOnly: false)).ToDictionary(l => l.Key);
        var lines = reportLines.Where(l => info.ContainsKey(l.LineKey)).Select(l => new { l, b = info[l.LineKey] }).ToList();
        var lineIds = lines.Select(x => x.b.Key).ToList();
        var weekFrom = ActivityStatuses.WeekOf(report.PeriodStart);
        var plannedWeeks = await db.ActivityWeeks.AsNoTracking().OfLines(lineIds)
            .Where(w => !w.IsBaseline && w.WeekStart >= weekFrom && w.WeekStart <= report.PeriodEnd).ToListAsync();
        var planned = plannedWeeks.GroupBy(w => w.LineKey)
            .ToDictionary(g => g.Key, g => (Weeks: g.Count(), Qty: g.Any(w => w.PlannedQuantity is not null) ? g.Sum(w => w.PlannedQuantity ?? 0) : (decimal?)null));
        var achieved = (await db.ActivityTrackings.AsNoTracking().OfLines(lineIds).ToListAsync()).ToDictionary(t => t.LineKey, t => t.AchievedQuantity);
        var targets = await TrackLines.TargetsAsync(db, schema, report.ProjectId);   // the effective targets (alter_34, alter_35)

        return new ReportDetail
        {
            Report = report,
            Project = project,
            WriterName = names.GetValueOrDefault(report.WrittenById, "?"),
            SupervisorName = supervisor is int s ? names.GetValueOrDefault(s) : null,
            ReviewerName = report.ReviewedById is int r ? names.GetValueOrDefault(r) : null,
            MayEdit = mine && !ended && report.Status is "Draft" or "Returned",
            MayReview = supervisor == userId && !mine && !ended && report.Status == "Submitted",
            Lines = lines.Select(x => new ReportLineView
            {
                Line = x.l,
                Code = x.b.Code,
                Title = x.b.Title,
                Target = targets.TryGetValue(x.b.Key, out var tt) ? tt : null,
                Unit = x.b.UnitId is int u ? units.GetValueOrDefault(u) : null,
                Planned = planned.TryGetValue(x.b.Key, out var p) ? p.Qty : null,
                PlannedWeeks = planned.TryGetValue(x.b.Key, out var pw) ? pw.Weeks : 0,
                AchievedBefore = achieved.GetValueOrDefault(x.b.Key),
                Quantity = x.l.AchievedQuantity,
                Narrative = x.l.Narrative
            }).OrderBy(v => v.Code, NaturalCodeComparer.Instance).ToList()
        };
    }

    private async Task<Result?> WriterBlockedAsync(ErbDbContext db, int projectId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.MyReports) is { } denied) return denied;
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return Result.Fail("This project no longer exists.");
        if (ActivityTrackingService.HasEnded(project)) return Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}. Its reports can be read but not changed.");
        if (!await db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive))
            return Result.Fail("Only active members of the project team write progress reports. Ask the project manager to add you on the Project team page.");
        return null;
    }

    /// <summary>Starts a report for the period that holds the date, with a line for every budget line the writer follows.</summary>
    public async Task<(Result Result, int ReportId)> CreateAsync(int projectId, string kind, DateOnly date, int userId)
    {
        if (kind is not ("Week" or "Month")) return (Result.Fail("Choose a weekly or a monthly report."), 0);
        await using var db = await factory.CreateDbContextAsync();
        if (await WriterBlockedAsync(db, projectId, userId) is { } blocked) return (blocked, 0);
        var (start, end) = PeriodOf(kind, date);
        if (start > DateOnly.FromDateTime(DateTime.Today)) return (Result.Fail("A report cannot be for a period that has not started yet."), 0);
        var existing = await db.ActivityReports.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ProjectId == projectId && r.WrittenById == userId && r.PeriodStart == start && r.PeriodEnd == end);
        if (existing is not null) return (Result.Success(), existing.ReportId);   // open the one already written

        // the lines the writer follows: directly, or through a group
        var follows = await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId && f.UserId == userId).ToListAsync();
        var projectLines = await TrackLines.OfProjectAsync(db, projectId);   // budget lines and active tracked lines (alter_35)
        var groups = follows.Where(f => f.LineKey == 0).Select(GroupPath.Of).ToList();
        var lineIds = projectLines.Where(l => follows.Any(f => f.LineKey == l.Key) || groups.Any(g => g.Contains(l.Probe())))
            .Select(l => l.Key).ToList();
        if (lineIds.Count == 0)
            return (Result.Fail("You follow no activity of this project yet. On the Activity tracker, the activities you report on are set with Follow."), 0);

        var report = new ActivityReport { ProjectId = projectId, PeriodKind = kind, PeriodStart = start, PeriodEnd = end, WrittenById = userId, Status = "Draft" };
        db.ActivityReports.Add(report);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        db.ActivityReportLines.AddRange(lineIds.Select(id => new ActivityReportLine
        {
            ReportId = report.ReportId, BudgetLineId = LineKeys.Budget(id), TrackedLineId = LineKeys.Tracked(id)
        }));
        saved = await db.TrySaveAsync();
        return (saved, saved.Ok ? report.ReportId : 0);
    }

    /// <summary>Saves the writer's changes; with submit, also sends the report to the writer's supervisor.</summary>
    public async Task<Result> SaveAsync(ReportDetail detail, string? narrative, bool submit, int userId)
    {
        var text = (narrative ?? "").Trim();
        if (text.Length > MaxNarrativeLength) return Result.Fail($"The narrative can have at most {MaxNarrativeLength} characters.");
        foreach (var l in detail.Lines)
        {
            if (l.Quantity is < 0m) return Result.Fail($"{l.Code}: the achieved quantity cannot be negative.");
            if (l.Quantity is > 999_999_999_999m) return Result.Fail($"{l.Code}: the achieved quantity is too large.");
            if ((l.Narrative ?? "").Trim().Length > MaxLineNarrativeLength) return Result.Fail($"{l.Code}: the comment can have at most {MaxLineNarrativeLength} characters.");
        }

        await using var db = await factory.CreateDbContextAsync();
        var report = await db.ActivityReports.FirstOrDefaultAsync(r => r.ReportId == detail.Report.ReportId);
        if (report is null) return Result.Fail("This report no longer exists. Reload the page.");
        if (report.WrittenById != userId) return Result.Fail("Only the writer of a report can change it.");
        if (await WriterBlockedAsync(db, report.ProjectId, userId) is { } blocked) return blocked;
        if (report.Status is not ("Draft" or "Returned")) return Result.Fail("This report was sent for review and can no longer be changed.");
        db.Entry(report).Property(r => r.RowVersion).OriginalValue = detail.Report.RowVersion;

        var lines = await db.ActivityReportLines.Where(l => l.ReportId == report.ReportId).ToDictionaryAsync(l => l.ReportLineId);
        foreach (var v in detail.Lines)
        {
            if (!lines.TryGetValue(v.Line.ReportLineId, out var line)) continue;
            line.AchievedQuantity = v.Quantity;
            line.Narrative = string.IsNullOrWhiteSpace(v.Narrative) ? null : v.Narrative.Trim();
        }
        report.Narrative = text.Length == 0 ? null : text;

        if (submit)
        {
            var supervisor = await SupervisorOfAsync(db, report.ProjectId, userId);
            if (supervisor is null || !await db.Users.AnyAsync(u => u.UserId == supervisor && u.IsActive))
                return Result.Fail("You have no active supervisor on this project's team. Ask the project manager to set it on the Project team page.");
            if (lines.Values.All(l => l.AchievedQuantity is null && string.IsNullOrWhiteSpace(l.Narrative)) && text.Length == 0)
                return Result.Fail("Write what was done (a quantity or a comment) before sending the report.");
            // the status of each line when the report is sent
            var data = await tracking.LoadAsync(report.ProjectId, userId);
            var status = data?.Lines.ToDictionary(l => l.LineKey, l => l.Status.ToString()) ?? new();
            foreach (var line in lines.Values) line.StatusAtTime = status.GetValueOrDefault(line.LineKey);
            report.Status = "Submitted";
            report.SubmittedAt = DateTime.Now;
        }
        return await db.TrySaveAsync();
    }

    /// <summary>Deletes a report that was never sent. Only its writer may.</summary>
    public async Task<Result> DeleteDraftAsync(int reportId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var report = await db.ActivityReports.FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report is null) return Result.Success();
        if (report.WrittenById != userId) return Result.Fail("Only the writer of a report can delete it.");
        if (report.Status != "Draft") return Result.Fail("Only a draft that was never sent can be deleted.");
        if (await WriterBlockedAsync(db, report.ProjectId, userId) is { } blocked) return blocked;
        db.ActivityReports.Remove(report);   // its lines go with it (ON DELETE CASCADE)
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// The supervisor reviews a submitted report (approve) or returns it to the writer with a comment.
    /// A reviewed report sets the achieved quantity of each of its lines (the sum of the reviewed report lines) and,
    /// when it is not set, the actual start (the first reviewed period with progress).
    /// </summary>
    public async Task<Result> ReviewAsync(int reportId, bool approve, string? comment, byte[] rowVersion, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ReportsReview) is { } denied) return denied;
        var text = (comment ?? "").Trim();
        if (text.Length > MaxCommentLength) return Result.Fail($"The comment can have at most {MaxCommentLength} characters.");
        if (!approve && text.Length == 0) return Result.Fail("Say what the writer should change before returning the report.");

        await using var db = await factory.CreateDbContextAsync();
        var report = await db.ActivityReports.FirstOrDefaultAsync(r => r.ReportId == reportId);
        if (report is null) return Result.Fail("This report no longer exists. Reload the page.");
        if (report.Status != "Submitted") return Result.Fail("This report is not waiting for review any more.");
        if (report.WrittenById == userId) return Result.Fail("You cannot review your own report.");
        if (await scope.BlockedAsync(userId, report.ProjectId) is { } noAccess) return noAccess;
        if (await SupervisorOfAsync(db, report.ProjectId, report.WrittenById) != userId)
            return Result.Fail("Only the writer's supervisor on the project team can review this report.");
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == report.ProjectId);
        if (ActivityTrackingService.HasEnded(project)) return Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}. Its reports can be read but not changed.");
        db.Entry(report).Property(r => r.RowVersion).OriginalValue = rowVersion;

        var now = DateTime.Now;
        report.Status = approve ? "Reviewed" : "Returned";
        report.ReviewedById = userId;
        report.ReviewedAt = now;
        report.ReviewComment = text.Length == 0 ? null : text;

        if (approve)
        {
            var mine = await db.ActivityReportLines.AsNoTracking().Where(l => l.ReportId == reportId).ToListAsync();
            var ids = mine.Select(l => l.LineKey).ToList();
            // the other reviewed reports of these lines
            var earlier = (await (from l in db.ActivityReportLines.AsNoTracking().OfLines(ids)
                                  join r in db.ActivityReports on l.ReportId equals r.ReportId
                                  where r.Status == "Reviewed" && r.ReportId != reportId
                                  select new { l.BudgetLineId, l.TrackedLineId, l.AchievedQuantity, r.PeriodStart }).ToListAsync())
                .Select(x => new { LineKey = LineKeys.Of(x.BudgetLineId, x.TrackedLineId), x.AchievedQuantity, x.PeriodStart }).ToList();
            var all = earlier.Concat(mine.Select(l => new { l.LineKey, l.AchievedQuantity, report.PeriodStart })).ToList();
            var rows = (await db.ActivityTrackings.OfLines(ids).ToListAsync()).ToDictionary(t => t.LineKey);
            foreach (var id in ids)
            {
                if (!rows.TryGetValue(id, out var row))
                    db.ActivityTrackings.Add(row = new ActivityTracking { BudgetLineId = LineKeys.Budget(id), TrackedLineId = LineKeys.Tracked(id) });
                var of = all.Where(x => x.LineKey == id).ToList();
                row.AchievedQuantity = of.Any(x => x.AchievedQuantity is not null) ? of.Sum(x => x.AchievedQuantity ?? 0) : null;
                if (row.ActualStart is null && of.Where(x => x.AchievedQuantity > 0).Select(x => (DateOnly?)x.PeriodStart).Min() is DateOnly start)
                    if (row.ActualEnd is null || start <= row.ActualEnd) row.ActualStart = start;
                row.UpdatedAt = now;
                row.UpdatedById = userId;
            }
        }
        return await db.TrySaveAsync();
    }
}

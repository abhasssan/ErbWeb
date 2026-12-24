using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 4 (alter_31): monthly snapshots of the tracker, for the donor's DIP (detailed implementation plan).
// REPORTING ONLY: nothing here changes accounts, budget amounts or documents.
// A snapshot copies every budget line and group row of a project for one month. A frozen month is never changed: freezing it
// again (with a reason) makes a new version and keeps the old one, readable, as an older version.

/// <summary>The indicator progress of a frozen row (alter_32), read with SQL.</summary>
public sealed class SnapshotProgress
{
    public int SnapshotLineId { get; set; }
    public string? IndicatorProgress { get; set; }
}

/// <summary>A snapshot in the list of a project.</summary>
public sealed record SnapshotRow(ActivitySnapshot Snapshot, string FrozenByName, int Rows);

/// <summary>The rows of a month, frozen (Snapshot set) or built from the live data (Snapshot null: a draft, not frozen).</summary>
public sealed class SnapshotView
{
    public ActivitySnapshot? Snapshot { get; init; }
    public Project Project { get; init; } = null!;
    public DateOnly Month { get; init; }
    public List<ActivitySnapshotLine> Lines { get; init; } = new();
    public string? FrozenByName { get; init; }
    /// <summary>When the data was taken: the freezing time, or now for a live view.</summary>
    public DateTime TakenAt { get; init; }
    public bool Draft => Snapshot is null;
}

public sealed class ActivitySnapshotService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, ActivityTrackingService tracking, SchemaStatus schema, ProjectScope scope)
{
    public const int MaxNoteLength = 1000;
    public const int MaxReasonLength = 500;

    // ------------------------------------------------------------ months and weeks

    public static DateOnly MonthOf(DateOnly d) => new(d.Year, d.Month, 1);

    /// <summary>
    /// The working weeks of a month (W1, W2 ...): every week (Sunday to Thursday, by its Sunday) with at least one working day
    /// in the month. The first one can start in the month before.
    /// </summary>
    public static List<DateOnly> MonthWeeks(DateOnly month)
    {
        var first = MonthOf(month);
        var last = first.AddMonths(1).AddDays(-1);
        var weeks = new List<DateOnly>();
        foreach (var w in ActivityStatuses.WeeksBetween(first, last))
            if (Enumerable.Range(0, 5).Select(i => w.AddDays(i)).Any(d => d >= first && d <= last)) weeks.Add(w);
        return weeks;
    }

    public static string WeekText(IEnumerable<DateOnly> weeks) => string.Join(",", weeks.Distinct().OrderBy(w => w).Select(w => w.ToString("yyyy-MM-dd")));

    public static HashSet<DateOnly> ParseWeeks(string? text) =>
        (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => DateOnly.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : (DateOnly?)null)
            .Where(d => d is not null).Select(d => d!.Value).ToHashSet();

    /// <summary>
    /// Why a line is "out of plan", or null: documents were made but no week is planned; or documents are dated on or after the
    /// line was put On hold or Cancelled (any of its documents when the status was not set by a user).
    /// </summary>
    public static string? OutOfPlanReason(TrackerLine l)
    {
        if (l.HasDocuments && l.Plan.Count == 0) return "Documents were made but no week is planned.";
        if (l.Status is ActivityStatus.OnHold or ActivityStatus.Cancelled)
        {
            var since = l.Override is not null && l.Tracking?.StatusSetAt is DateTime at ? DateOnly.FromDateTime(at) : (DateOnly?)null;
            var docs = l.Docs.Where(d => since is null || d.Date >= since).Select(d => d.Number).Distinct().ToList();
            if (docs.Count > 0)
                return $"Documents on a line that is {ActivityStatuses.Label(l.Status).ToLowerInvariant()}: {string.Join(", ", docs.Take(8))}{(docs.Count > 8 ? " ..." : "")}";
            if (since is null && l.HasDocuments)
                return $"Documents on a line that is {ActivityStatuses.Label(l.Status).ToLowerInvariant()}.";
        }
        return null;
    }

    // ------------------------------------------------------------ building the rows

    /// <summary>The open issues of a project with their titles: by line id, by group key, and the whole project.</summary>
    private static async Task<List<(int? LineId, string GroupKey, string Text)>> OpenIssuesAsync(ErbDbContext db, int projectId)
    {
        try
        {
            var rows = await db.ActivityIssues.AsNoTracking()
                .Where(i => i.ProjectId == projectId && IssueTexts.OpenStatuses.Contains(i.Status))
                .OrderBy(i => i.IssueNumber)
                .Select(i => new { i.BudgetLineId, i.TrackedLineId, i.BudgetGroup, i.BudgetGroup2, i.BudgetGroup3, i.IssueNumber, i.Severity, i.Title }).ToListAsync();
            return rows.Select(i => (LineKeys.Of(i.BudgetLineId, i.TrackedLineId) is var k and not 0 ? (int?)k : null,
                    i.BudgetLineId is null && i.TrackedLineId is null ? new GroupPath(i.BudgetGroup.Trim(), i.BudgetGroup2.Trim(), i.BudgetGroup3.Trim()).Key : "",
                    $"{i.IssueNumber} ({i.Severity}): {i.Title}")).ToList();
        }
        catch (SqlException ex) when (ex.Number is 208 or 207) { return new(); }   // alter_30 (or alter_35) not run
    }

    private static string? Clip(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..(max - 3)] + "...";

    /// <summary>The rows of a month from the tracker's data: the group rows and the budget lines, in the tracker's order.</summary>
    public static List<ActivitySnapshotLine> BuildRows(TrackerData data, DateOnly month, List<(int? LineId, string GroupKey, string Text)> issues)
    {
        var first = MonthOf(month);
        var last = first.AddMonths(1).AddDays(-1);
        var weeks = MonthWeeks(first).ToHashSet();
        var tree = ActivityTrackingService.BuildTree(data.Lines);
        ActivityTrackingService.AddGroupFollowers(tree, data);
        tree.MarkGroupIssues(data.Issues);

        var rows = new List<ActivitySnapshotLine>();
        string Names(IEnumerable<FollowerRef> people) => string.Join(", ", people.Select(p => p.Name).Distinct());

        // alter_32: the indicators linked to exactly this row (a line, or a group); the lines under a linked group do not repeat them
        string? Progress(Func<LinkTarget, bool> here)
        {
            var list = data.Indicators.Where(i => i.Links.Any(here)).Select(i => i.ProgressText).ToList();
            return list.Count == 0 ? null : Clip(string.Join("\n", list), 1000);
        }

        void AddLine(TrackerLine l, int depth)
        {
            DocPick(l, "PR", out var pr, out var prMore);
            DocPick(l, "PO", out var po, out var poMore);
            var lineIssues = issues.Where(i => i.LineId == l.LineKey).Select(i => i.Text).ToList();
            var narratives = l.Reports
                .Where(r => r.Status == "Reviewed" && r.PeriodStart <= last && r.PeriodEnd >= first && !string.IsNullOrWhiteSpace(r.Narrative))
                .OrderBy(r => r.PeriodStart)
                .Select(r => $"{r.PeriodStart:dd MMM} ({r.WriterName}): {r.Narrative!.Trim()}").ToList();
            rows.Add(new ActivitySnapshotLine
            {
                SortOrder = rows.Count + 1,
                RowLevel = 0,
                Depth = (byte)depth,
                BudgetLineId = l.OwnBudgetLineId,
                TrackedLineId = l.TrackedLineId,   // alter_35: a tracked line has no money and no procurement stage
                Code = Clip(l.Code, 50)!,
                Title = Clip(l.Description, 300)!,
                SubActivity = Clip(l.IsTracked ? NoBudgetText(l) : l.SubActivity, 300)!,
                Currency = l.IsTracked ? "" : l.Currency,
                Target = l.Target,
                Unit = Clip(l.Unit, 30),
                Achieved = l.Achieved,
                Approved = l.IsTracked ? null : l.Approved,
                Committed = l.IsTracked ? null : l.Committed,
                Spent = l.IsTracked ? null : l.Spent,
                Stage = l.IsTracked ? null : l.Stage.ToString(),
                PrNumber = pr?.Number, PrDate = pr?.Date, PrAmount = pr?.Amount, PrStatus = Clip(pr?.Status, 60), PrMore = prMore,
                PoNumber = po?.Number, PoDate = po?.Date, PoAmount = po?.Amount, PoStatus = Clip(po?.Status, 60), PoMore = poMore,
                Status = l.Status.ToString(),
                StatusReason = Clip(l.Override is not null ? l.Tracking?.StatusReason : "Proposed: " + l.ProposedWhy, 500),
                AtRisk = l.AtRisk,
                Followers = Clip(Names(l.Followers), 1000),
                Narratives = narratives.Count == 0 ? null : string.Join("\n", narratives),
                OpenIssues = l.OpenIssues,
                IssueTitles = lineIssues.Count == 0 ? null : Clip(string.Join("\n", lineIssues), 2000),
                PlannedWeeks = WeekText(l.Plan.Keys.Where(weeks.Contains)),
                DoneWeeks = WeekText(l.ActiveWeeks.Where(weeks.Contains)),
                OutOfPlan = Clip(OutOfPlanReason(l), 500),
                IndicatorProgress = Progress(k => k.LineKey == l.LineKey)
            });
        }

        void AddNode(TrackerNode n, int depth)
        {
            var lines = n.AllLines().ToList();
            var single = n.Totals.Count == 1 ? n.Totals.First() : (KeyValuePair<string, TrackerMoney>?)null;
            var groupIssues = issues.Where(i => i.LineId is null && i.GroupKey == n.Key).Select(i => i.Text).ToList();
            rows.Add(new ActivitySnapshotLine
            {
                SortOrder = rows.Count + 1,
                RowLevel = (byte)n.Level,
                Depth = (byte)depth,
                Title = Clip(n.Title, 300)!,
                SubActivity = Clip(GroupProgressText(n), 300)!,   // a group row has no sub-activity: its % done and its non-budget lines
                Currency = single?.Key ?? (n.Totals.Count > 1 ? "mixed" : ""),
                Approved = single?.Value.Approved,
                Committed = single?.Value.Committed,
                Spent = single?.Value.Spent,
                Status = n.Status.ToString(),
                AtRisk = n.CriticalIssue || lines.Any(l => l.AtRisk),
                Followers = Clip(Names(n.Followers), 1000),
                OpenIssues = n.GroupIssues,
                IssueTitles = groupIssues.Count == 0 ? null : Clip(string.Join("\n", groupIssues), 2000),
                PlannedWeeks = WeekText(lines.SelectMany(l => l.Plan.Keys).Where(weeks.Contains)),
                DoneWeeks = WeekText(lines.SelectMany(l => l.ActiveWeeks).Where(weeks.Contains)),
                IndicatorProgress = Progress(k => k.Group is { } g && g.Key == n.Key)
            });
        }

        void Walk(TrackerNode node, int depth)
        {
            foreach (var line in node.Lines) AddLine(line, depth);
            foreach (var child in node.Children)
            {
                AddNode(child, depth);
                Walk(child, depth + 1);
            }
        }
        Walk(tree, 0);
        // alter_35: the indicators of the whole project (on no line or group) close the list
        if (Progress(k => k.IsProject) is { } projectIndicators)
            rows.Add(new ActivitySnapshotLine
            {
                SortOrder = rows.Count + 1, RowLevel = 1, Depth = 0, Title = "Whole project (indicators)", Status = tree.Status.ToString(),
                IndicatorProgress = projectIndicators
            });
        return rows;
    }

    /// <summary>
    /// The % done of a group and its lines without a budget line (alter_35), e.g. "37.5% done (weighted by budget); 2 non-budget lines · 1
    /// completed". The % uses the budget lines only; a group with tracked lines only takes the plain average of them.
    /// </summary>
    public static string GroupProgressText(TrackerNode n)
    {
        var done = n.DonePercent is decimal d ? $"{d.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)}% done ({n.DoneHow})" : "";
        var apart = n.NonBudget > 0 && !n.DoneFromNonBudget ? n.NonBudgetText : "";
        return string.Join("; ", new[] { done, apart }.Where(s => s.Length > 0));
    }

    /// <summary>What the snapshot and the DIP say of a tracked line (alter_35): no budget, and the budget line it points at.</summary>
    public static string NoBudgetText(TrackerLine l) => l.LinkedCode is { } code ? $"No budget · linked to {code}" : "No budget";

    /// <summary>The latest document of a kind on the line (by date, then number), and how many others there are.</summary>
    private static void DocPick(TrackerLine l, string kind, out TrackerDoc? latest, out int more)
    {
        var docs = l.Docs.Where(d => d.Kind == kind).OrderByDescending(d => d.Date).ThenByDescending(d => d.Id).ToList();
        latest = docs.FirstOrDefault();
        more = Math.Max(0, docs.Count - 1);
    }

    // ------------------------------------------------------------ reading

    /// <summary>The frozen months of a project; empty when the user may not see the project (<see cref="ProjectScope"/>).</summary>
    public async Task<List<SnapshotRow>> ListAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return new();
        await using var db = await factory.CreateDbContextAsync();
        return await (from s in db.ActivitySnapshots.AsNoTracking()
                      join u in db.Users on s.FrozenById equals u.UserId
                      where s.ProjectId == projectId
                      orderby s.Month descending, s.Version descending
                      select new SnapshotRow(s, u.FullName, db.ActivitySnapshotLines.Count(l => l.SnapshotId == s.SnapshotId))).ToListAsync();
    }

    /// <summary>A frozen month; null when it does not exist or the user may not see its project.</summary>
    /// <summary>The project of a snapshot, or null when there is no such snapshot (the page tells "no access" from "gone").</summary>
    public async Task<int?> ProjectOfAsync(int snapshotId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.ActivitySnapshots.AsNoTracking().Where(s => s.SnapshotId == snapshotId).Select(s => (int?)s.ProjectId).FirstOrDefaultAsync();
    }

    public async Task<SnapshotView?> GetAsync(int snapshotId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var snapshot = await db.ActivitySnapshots.AsNoTracking().FirstOrDefaultAsync(s => s.SnapshotId == snapshotId);
        if (snapshot is null || !await scope.CanSeeAsync(userId, snapshot.ProjectId)) return null;
        var project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == snapshot.ProjectId);
        var name = await db.Users.AsNoTracking().Where(u => u.UserId == snapshot.FrozenById).Select(u => u.FullName).FirstOrDefaultAsync();
        var lines = await db.ActivitySnapshotLines.AsNoTracking().Where(l => l.SnapshotId == snapshotId).OrderBy(l => l.SortOrder).ToListAsync();
        if (schema.LinksReady)
        {
            // alter_32: the indicator progress kept with the frozen rows (not in the EF model, see ActivitySnapshotLine)
            try
            {
                var progress = await db.Database.SqlQuery<SnapshotProgress>(
                        $"SELECT SnapshotLineId, IndicatorProgress FROM dbo.ActivitySnapshotLines WHERE SnapshotId = {snapshotId} AND IndicatorProgress IS NOT NULL")
                    .ToDictionaryAsync(p => p.SnapshotLineId, p => p.IndicatorProgress);
                foreach (var l in lines) l.IndicatorProgress = progress.GetValueOrDefault(l.SnapshotLineId);
            }
            catch (SqlException ex) when (ex.Number is 207 or 208) { }
        }
        return new SnapshotView { Snapshot = snapshot, Project = project, Month = snapshot.Month, Lines = lines, FrozenByName = name, TakenAt = snapshot.FrozenAt };
    }

    /// <summary>
    /// The rows of a month built from the live data, not saved (the "Export live" draft). The documents are the ones the user may see,
    /// as on the tracker.
    /// </summary>
    public async Task<SnapshotView?> BuildLiveAsync(int projectId, DateOnly month, int userId)
    {
        var data = await tracking.LoadAsync(projectId, userId);
        if (data is null) return null;
        await using var db = await factory.CreateDbContextAsync();
        var issues = await OpenIssuesAsync(db, projectId);
        return new SnapshotView { Project = data.Project, Month = MonthOf(month), Lines = BuildRows(data, month, issues), TakenAt = DateTime.Now };
    }

    // ------------------------------------------------------------ freezing

    /// <summary>
    /// Freezes a month of a project: copies every line and group row as they are now. Edit on the Activity tracker; the project
    /// has not ended; the month has started. A month frozen before needs a reason: the old copy stays as an older version.
    /// The freeze is written to the audit log.
    /// </summary>
    public async Task<(Result Result, int SnapshotId)> FreezeAsync(int projectId, DateOnly month, string? note, string? reason, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is { } denied) return (denied, 0);
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return (noAccess, 0);
        month = MonthOf(month);
        var why = (reason ?? "").Trim();
        var text = (note ?? "").Trim();
        if (text.Length > MaxNoteLength) return (Result.Fail($"The note can have at most {MaxNoteLength} characters."), 0);
        if (why.Length > MaxReasonLength) return (Result.Fail($"The reason can have at most {MaxReasonLength} characters."), 0);
        if (month > MonthOf(DateOnly.FromDateTime(DateTime.Today))) return (Result.Fail("A month that has not started yet cannot be frozen."), 0);

        await using var db = await factory.CreateDbContextAsync();
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return (Result.Fail("This project no longer exists."), 0);
        if (ActivityTrackingService.HasEnded(project))
            return (Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}. Its tracking can be read but not changed."), 0);
        if (project.StartDate is DateOnly start && month < MonthOf(start))
            return (Result.Fail($"The project starts on {start:dd MMM yyyy}: choose a month from then on."), 0);

        var current = await db.ActivitySnapshots.Where(s => s.ProjectId == projectId && s.Month == month && s.IsCurrent).FirstOrDefaultAsync();
        if (current is not null && why.Length == 0)
            return (Result.Fail($"{month:MMMM yyyy} was frozen before (version {current.Version}). Give the reason for freezing it again; the old copy is kept."), 0);
        var version = await db.ActivitySnapshots.Where(s => s.ProjectId == projectId && s.Month == month).Select(s => (int?)s.Version).MaxAsync() ?? 0;

        var data = await tracking.LoadAsync(projectId, userId);
        if (data is null) return (Result.Fail("This project no longer exists."), 0);
        var rows = BuildRows(data, month, await OpenIssuesAsync(db, projectId));

        var now = DateTime.Now;
        await using var tx = await db.Database.BeginTransactionAsync();
        string? before = null;
        if (current is not null)
        {
            var oldName = await db.Users.Where(u => u.UserId == current.FrozenById).Select(u => u.FullName).FirstOrDefaultAsync();
            before = $"{month:yyyy-MM} version {current.Version}, frozen by {oldName} on {current.FrozenAt:yyyy-MM-dd HH:mm}";
            current.IsCurrent = false;
            var saved = await db.TrySaveAsync();   // the old version first: only one version of a month may be current
            if (!saved.Ok) return (saved, 0);
        }
        var snapshot = new ActivitySnapshot
        {
            ProjectId = projectId, Month = month, Version = version + 1, IsCurrent = true, FrozenById = userId, FrozenAt = now,
            Note = text.Length == 0 ? null : text, Reason = why.Length == 0 ? null : why
        };
        db.ActivitySnapshots.Add(snapshot);
        var result = await db.TrySaveAsync();
        if (!result.Ok)
            return (result.Error?.Contains("UX_ActivitySnapshots_Current", StringComparison.OrdinalIgnoreCase) == true
                ? Result.Fail("Someone else froze this month at the same time. Reload the page.") : result, 0);

        foreach (var row in rows) row.SnapshotId = snapshot.SnapshotId;
        db.ActivitySnapshotLines.AddRange(rows);
        if (schema.LinksReady && rows.Any(r => r.IndicatorProgress is not null))
        {
            // the rows need their ids first; the indicator progress is written with SQL (not in the EF model)
            result = await db.TrySaveAsync();
            if (!result.Ok) return (result, 0);
            foreach (var row in rows.Where(r => r.IndicatorProgress is not null))
                await db.Database.ExecuteSqlAsync(
                    $"UPDATE dbo.ActivitySnapshotLines SET IndicatorProgress = {row.IndicatorProgress} WHERE SnapshotLineId = {row.SnapshotLineId}");
        }
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "ActivitySnapshots", RecordId = snapshot.SnapshotId, Action = current is null ? "Freeze" : "Refreeze",
            OldValue = before,
            NewValue = $"{project.ProjectCode} {month:yyyy-MM} version {snapshot.Version}, {rows.Count} rows" + (why.Length > 0 ? " | Reason: " + why : ""),
            ChangedById = userId, ChangedAt = now
        });
        result = await db.TrySaveAsync();
        if (!result.Ok) return (result, 0);
        await tx.CommitAsync();
        return (Result.Success(), snapshot.SnapshotId);
    }
}

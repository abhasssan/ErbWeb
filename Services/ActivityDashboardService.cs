using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 4: the dashboard of a project for a quarter. REPORTING ONLY: it only reads.

/// <summary>Money of one currency, with the share of the budget the plan expects to be used by the end of the quarter (or today).</summary>
public sealed class DashMoney
{
    public decimal Approved;
    public decimal Used;
    /// <summary>The approved amount of the planned lines, times the share of their planned weeks that are over.</summary>
    public decimal PlannedToDate;
    public decimal Burn => Approved == 0 ? 0 : Used / Approved;
    public decimal Plan => Approved == 0 ? 0 : PlannedToDate / Approved;
}

/// <summary>A team member as the dashboard shows them.</summary>
public sealed class DashMember
{
    public int UserId { get; init; }
    public string Name { get; init; } = "";
    public string? SupervisorName { get; init; }
    public int Lines { get; set; }
    public Dictionary<ActivityStatus, int> Statuses { get; } = new();
    /// <summary>Followed lines that are Delayed or Delayed start.</summary>
    public int Overdue { get; set; }
    public int OpenIssues { get; set; }
    public DateOnly? LastReport { get; set; }
    public string? LastReportStatus { get; set; }
    public int Missing { get; set; }
}

/// <summary>An output (a group of level 1, or the lines without a group).</summary>
public sealed record DashOutput(string Title, TrackerNode Node, Dictionary<string, DashMoney> Money);

public sealed record DashOutOfPlan(TrackerLine Line, string Why);

public sealed class DashboardData
{
    public TrackerData Data { get; init; } = null!;
    public TrackerNode Tree { get; init; } = null!;
    public DateOnly QuarterStart { get; init; }
    public DateOnly QuarterEnd { get; init; }
    /// <summary>The last day counted: the end of the quarter, or today when the quarter is not over.</summary>
    public DateOnly AsOf { get; init; }
    public string ReportPeriod { get; init; } = "Week";
    public Dictionary<string, DashMoney> Money { get; init; } = new();
    public List<DashOutput> Outputs { get; init; } = new();
    public List<DashMember> Members { get; init; } = new();
    /// <summary>The whole team is shown (Edit on the tracker); otherwise the user and the people they supervise.</summary>
    public bool AllTeam { get; init; }
    public int ReportsWritten { get; init; }
    public int ReportsSubmitted { get; init; }
    public int ReportsReviewed { get; init; }
    public int ReportsMissing { get; init; }
    public List<DashOutOfPlan> OutOfPlan { get; init; } = new();
}

public sealed class ActivityDashboardService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, ActivityTrackingService tracking)
{
    /// <summary>The planned share of a line by a date: its planned weeks that are over, out of all its planned weeks.</summary>
    private static decimal PlannedShare(TrackerLine l, DateOnly asOf) =>
        l.Plan.Count == 0 ? 0 : (decimal)l.Plan.Keys.Count(w => ActivityStatuses.Passed(w, asOf.AddDays(1))) / l.Plan.Count;

    public static Dictionary<string, DashMoney> MoneyOf(IEnumerable<TrackerLine> lines, DateOnly asOf)
    {
        var money = new Dictionary<string, DashMoney>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in lines)
        {
            if (!money.TryGetValue(l.Currency, out var m)) money[l.Currency] = m = new DashMoney();
            m.Approved += l.Approved;
            m.Used += l.Committed + l.Spent;
            m.PlannedToDate += l.Approved * PlannedShare(l, asOf);
        }
        return money;
    }

    public async Task<DashboardData?> LoadAsync(int projectId, int year, int quarter, int userId)
    {
        var data = await tracking.LoadAsync(projectId, userId);
        if (data is null) return null;
        var qStart = new DateOnly(year, (quarter - 1) * 3 + 1, 1);
        var qEnd = qStart.AddMonths(3).AddDays(-1);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var asOf = qEnd < today ? qEnd : today;

        var tree = ActivityTrackingService.BuildTree(data.Lines);
        tree.MarkGroupIssues(data.Issues);
        var outputs = tree.Children.Select(n => new DashOutput(n.Title, n, MoneyOf(n.AllLines(), asOf))).ToList();
        if (tree.Lines.Count > 0)
        {
            var loose = ActivityTrackingService.BuildTree(tree.Lines);
            outputs.Insert(0, new DashOutput("(lines without a group)", loose, MoneyOf(tree.Lines, asOf)));
        }

        await using var db = await factory.CreateDbContextAsync();
        string period;
        try { period = (await db.ActivityProjectSettings.AsNoTracking().FirstOrDefaultAsync(s => s.ProjectId == projectId))?.ReportPeriod ?? "Week"; }
        catch (SqlException ex) when (ex.Number == 208) { period = "Week"; }

        // who is shown: everyone with Edit on the tracker (project managers, finance); otherwise the user and the people below them
        var allTeam = await pages.EditBlockedAsync(userId, AppPages.ActivityTracker) is null;
        var index = await ProjectPlanIndex.LoadAsync(db, projectId);
        var shown = new HashSet<int>();
        if (allTeam) shown.UnionWith(index.Members.Keys);
        else if (index.Members.ContainsKey(userId))
        {
            shown.Add(userId);
            var queue = new Queue<int>([userId]);
            while (queue.Count > 0)
            {
                var boss = queue.Dequeue();
                foreach (var m in index.Members.Where(m => m.Value == boss && shown.Add(m.Key))) queue.Enqueue(m.Key);
            }
        }
        else
            // not on the team: whoever they supervise on it
            foreach (var m in index.Members.Where(m => m.Value == userId)) shown.Add(m.Key);

        var ids = shown.Concat(index.Members.Where(m => shown.Contains(m.Key) && m.Value is not null).Select(m => m.Value!.Value)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);

        // the reports of the quarter
        var reports = await db.ActivityReports.AsNoTracking()
            .Where(r => r.ProjectId == projectId && r.PeriodStart <= qEnd && r.PeriodEnd >= qStart)
            .Select(r => new { r.WrittenById, r.PeriodStart, r.PeriodEnd, r.Status }).ToListAsync();
        var lastReports = (await db.ActivityReports.AsNoTracking().Where(r => r.ProjectId == projectId)
                .Select(r => new { r.WrittenById, r.PeriodStart, r.ReportId, r.Status }).ToListAsync())
            .GroupBy(r => r.WrittenById).Select(g => g.OrderByDescending(r => r.PeriodStart).ThenByDescending(r => r.ReportId).First()).ToList();

        // the periods of the quarter that are over: each expected writer should have sent a report for each
        var periods = new List<(DateOnly Start, DateOnly End)>();
        // a week runs Sunday to Thursday: the next one starts seven days after the last; a month, a month after
        for (var (s, e) = ActivityReportService.PeriodOf(period, qStart); s <= qEnd && e < today;
             (s, e) = ActivityReportService.PeriodOf(period, period == "Month" ? s.AddMonths(1) : s.AddDays(7)))
            periods.Add((s, e));
        var missing = new Dictionary<int, int>();
        foreach (var (s, e) in periods)
            foreach (var writer in index.Writers(s, e).Where(shown.Contains))
                if (!reports.Any(r => r.WrittenById == writer && r.PeriodStart <= s && r.PeriodEnd >= e && ActivityReminderService.IsSent(r.Status)))
                    missing[writer] = missing.GetValueOrDefault(writer) + 1;

        // open issues owned by each person
        var owners = new Dictionary<int, int>();
        try
        {
            owners = (await db.ActivityIssues.AsNoTracking().Where(i => i.ProjectId == projectId && i.OwnerUserId != null)
                    .Select(i => new { i.OwnerUserId, i.Status }).ToListAsync())
                .Where(i => IssueTexts.IsOpen(i.Status)).GroupBy(i => i.OwnerUserId!.Value).ToDictionary(g => g.Key, g => g.Count());
        }
        catch (SqlException ex) when (ex.Number == 208) { }

        var members = shown.Select(id =>
        {
            var lines = data.Lines.Where(l => l.Followers.Any(f => f.UserId == id)).ToList();
            var last = lastReports.FirstOrDefault(r => r.WrittenById == id);
            var sup = index.Members.GetValueOrDefault(id);
            var m = new DashMember
            {
                UserId = id,
                Name = names.GetValueOrDefault(id, "?"),
                SupervisorName = sup is int s ? names.GetValueOrDefault(s) : null,
                Lines = lines.Count,
                Overdue = lines.Count(l => l.Status is ActivityStatus.Delayed or ActivityStatus.DelayedStart),
                OpenIssues = owners.GetValueOrDefault(id),
                LastReport = last?.PeriodStart,
                LastReportStatus = last?.Status,
                Missing = missing.GetValueOrDefault(id)
            };
            foreach (var l in lines) m.Statuses[l.Status] = m.Statuses.GetValueOrDefault(l.Status) + 1;
            return m;
        }).OrderBy(m => m.Name).ToList();

        var shownReports = reports.Where(r => shown.Contains(r.WrittenById)).ToList();
        return new DashboardData
        {
            Data = data,
            Tree = tree,
            QuarterStart = qStart,
            QuarterEnd = qEnd,
            AsOf = asOf,
            ReportPeriod = period,
            Money = MoneyOf(data.Lines, asOf),
            Outputs = outputs,
            Members = members,
            AllTeam = allTeam,
            ReportsWritten = shownReports.Count(r => r.Status is "Draft" or "Returned"),
            ReportsSubmitted = shownReports.Count(r => r.Status == "Submitted"),
            ReportsReviewed = shownReports.Count(r => r.Status == "Reviewed"),
            ReportsMissing = missing.Values.Sum(),
            OutOfPlan = data.Lines.Select(l => (Line: l, Why: ActivitySnapshotService.OutOfPlanReason(l)))
                .Where(x => x.Why is not null).Select(x => new DashOutOfPlan(x.Line, x.Why!)).ToList()
        };
    }
}

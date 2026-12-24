using System.Collections.Concurrent;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Activity tracking, step 4 (alter_31): weekly reminders about progress reports, and the reporting settings of each project.
// There is no e-mail and no background service in the app: the reminders are made when the person opens a page (the menu checks,
// at most every 15 minutes per person) and go to the Inbox notices (WorkflowNotices, DocType 'RM'). Each kind reaches a person
// at most once a week: the notice's DocumentId holds the week and the kind, and the index UX_WorkflowNotices_Reminder refuses a second one.

/// <summary>A project with its reporting settings, for the settings page.</summary>
public sealed record ProjectReportSetting(Project Project, string ReportPeriod, bool RemindersOn, bool Saved);

/// <summary>
/// Who follows which lines of a project and which weeks each line is planned in: tells who is expected to write a report for a period
/// (an active team member who follows a line planned in it).
/// </summary>
public sealed class ProjectPlanIndex
{
    public int ProjectId { get; private init; }
    /// <summary>Active team members and their supervisor on the project.</summary>
    public Dictionary<int, int?> Members { get; private init; } = new();
    /// <summary>The lines each person follows (directly or through a group).</summary>
    public Dictionary<int, HashSet<int>> Follows { get; private init; } = new();
    /// <summary>The planned weeks (not the baseline) of each line.</summary>
    public Dictionary<int, List<DateOnly>> Weeks { get; private init; } = new();

    public bool Planned(int lineId, DateOnly from, DateOnly to)
    {
        var first = ActivityStatuses.WeekOf(from);
        return Weeks.TryGetValue(lineId, out var weeks) && weeks.Any(w => w >= first && w <= to);
    }

    /// <summary>The active team members expected to report on the period: they follow a line planned in it.</summary>
    public HashSet<int> Writers(DateOnly from, DateOnly to) =>
        Members.Keys.Where(u => Follows.TryGetValue(u, out var lines) && lines.Any(l => Planned(l, from, to))).ToHashSet();

    public static async Task<ProjectPlanIndex> LoadAsync(ErbDbContext db, int projectId)
    {
        var members = await db.ProjectTeamMembers.AsNoTracking().Where(m => m.ProjectId == projectId && m.IsActive)
            .Join(db.Users.Where(u => u.IsActive), m => m.UserId, u => u.UserId, (m, u) => new { m.UserId, m.SupervisorUserId }).ToListAsync();
        // budget lines and tracked lines (alter_35), by line key
        var groupsOf = (await TrackLines.OfProjectAsync(db, projectId)).Select(l => (l.Key, Line: l.Probe())).ToList();
        var follows = new Dictionary<int, HashSet<int>>();
        foreach (var f in await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId).ToListAsync())
        {
            if (!follows.TryGetValue(f.UserId, out var set)) follows[f.UserId] = set = new();
            if (f.LineKey is var id and not 0) set.Add(id);
            else
            {
                var path = GroupPath.Of(f);
                foreach (var (lineId, line) in groupsOf.Where(x => path.Contains(x.Line))) set.Add(lineId);
            }
        }
        var weeks = (await db.ActivityWeeks.AsNoTracking().InProject(db, projectId).Where(w => !w.IsBaseline)
            .Select(w => new { w.BudgetLineId, w.TrackedLineId, w.WeekStart }).ToListAsync())
            .Select(w => new { LineKey = LineKeys.Of(w.BudgetLineId, w.TrackedLineId), w.WeekStart }).ToList();
        return new ProjectPlanIndex
        {
            ProjectId = projectId,
            Members = members.GroupBy(m => m.UserId).ToDictionary(g => g.Key, g => g.First().SupervisorUserId),
            Follows = follows,
            Weeks = weeks.GroupBy(w => w.LineKey).ToDictionary(g => g.Key, g => g.Select(x => x.WeekStart).ToList())
        };
    }
}

public sealed class ActivityReminderService(IDbContextFactory<ErbDbContext> factory)
{
    public const string NoticeType = "RM";

    /// <summary>The kinds of reminder (the last digit of the notice's DocumentId).</summary>
    public enum Kind { ReportDue = 1, ReportOverdue = 2, ReviewWaiting = 3, TeamMissed = 4 }

    /// <summary>The DocumentId of a reminder: the week's Sunday as yyyyMMdd, then the kind (e.g. 202612201).</summary>
    public static int NoticeKey(DateOnly week, Kind kind) => int.Parse(week.ToString("yyyyMMdd")) * 10 + (int)kind;

    /// <summary>The page a reminder opens.</summary>
    public static string Url(int documentId) => (documentId % 10) is 3 or 4 ? "/reports-review" : "/my-reports";

    private static readonly ConcurrentDictionary<int, DateTime> LastCheck = new();
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(15);

    public static bool IsSent(string status) => status is "Submitted" or "Reviewed";

    // ------------------------------------------------------------ settings

    /// <summary>The settings of every project with a row (alter_31); empty when the table is missing.</summary>
    private static async Task<Dictionary<int, ActivityProjectSetting>?> SettingsAsync(ErbDbContext db)
    {
        try { return await db.ActivityProjectSettings.AsNoTracking().ToDictionaryAsync(s => s.ProjectId); }
        catch (SqlException ex) when (ex.Number is 208 or 207) { return null; }   // a script (up to alter_35) not run yet
    }

    /// <summary>Week or Month: how the project's progress reports are written (Week when nothing is set).</summary>
    public async Task<string> GetReportPeriodAsync(int projectId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return (await SettingsAsync(db))?.GetValueOrDefault(projectId)?.ReportPeriod ?? "Week";
    }

    public static string PeriodOf(Dictionary<int, ActivityProjectSetting>? settings, int projectId) =>
        settings?.GetValueOrDefault(projectId)?.ReportPeriod ?? "Week";

    public async Task<List<ProjectReportSetting>> GetSettingsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var settings = await SettingsAsync(db) ?? new();
        var company = (await CompanyBudgets.GetAsync(db))?.ProjectId;   // the company budget has no activities to report on
        var projects = await db.Projects.AsNoTracking().Where(p => p.ProjectId != company).OrderBy(p => p.ProjectCode).ToListAsync();
        return projects.Select(p => settings.TryGetValue(p.ProjectId, out var s)
            ? new ProjectReportSetting(p, s.ReportPeriod, s.RemindersOn, true)
            : new ProjectReportSetting(p, "Week", true, false)).ToList();
    }

    /// <summary>Saves the reporting settings of a project. Administrators only.</summary>
    public async Task<Result> SaveSettingAsync(int projectId, string period, bool remindersOn, int userId)
    {
        if (period is not ("Week" or "Month")) return Result.Fail("Choose weekly or monthly reports.");
        await using var db = await factory.CreateDbContextAsync();
        var role = await db.Users.AsNoTracking().Where(u => u.UserId == userId && u.IsActive).Select(u => u.Role.RoleName).FirstOrDefaultAsync();
        if (role != AppPages.AdminRole) return Result.Fail("Only an administrator can change the reporting settings.");
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId)) return Result.Fail("This project no longer exists.");
        var row = await db.ActivityProjectSettings.FirstOrDefaultAsync(s => s.ProjectId == projectId);
        if (row is null) db.ActivityProjectSettings.Add(row = new ActivityProjectSetting { ProjectId = projectId });
        row.ReportPeriod = period;
        row.RemindersOn = remindersOn;
        row.UpdatedById = userId;
        row.UpdatedAt = DateTime.Now;
        return await db.TrySaveAsync();
    }

    // ------------------------------------------------------------ reminders

    /// <summary>
    /// Makes the reminders the person is due (at most once every 15 minutes per person unless forced). It never throws:
    /// the page that calls it must open whatever happens here.
    /// </summary>
    public async Task EnsureAsync(int userId, bool force = false)
    {
        var now = DateTime.Now;
        if (!force && LastCheck.TryGetValue(userId, out var last) && now - last < Every) return;
        LastCheck[userId] = now;
        try { await CreateAsync(userId, DateOnly.FromDateTime(now)); }
        catch (Exception) { /* a reminder must never stop a page */ }
    }

    /// <summary>The reminders of one person for the day. Public for tests with another date.</summary>
    public async Task<List<string>> CreateAsync(int userId, DateOnly today)
    {
        var made = new List<string>();
        await using var db = await factory.CreateDbContextAsync();
        var settings = await SettingsAsync(db);
        if (settings is null) return made;   // alter_31 not run
        var thisWeek = ActivityStatuses.WeekOf(today);
        bool On(int projectId) => settings.GetValueOrDefault(projectId)?.RemindersOn ?? true;

        // the projects the person is on, or supervises someone on, that have not ended and have reminders on
        var rows = await (from m in db.ProjectTeamMembers.AsNoTracking()
                          join p in db.Projects on m.ProjectId equals p.ProjectId
                          where m.IsActive && (m.UserId == userId || m.SupervisorUserId == userId)
                          select new { p, m.UserId, m.SupervisorUserId }).ToListAsync();
        var projects = rows.Select(r => r.p).DistinctBy(p => p.ProjectId)
            .Where(p => !ActivityTrackingService.HasEnded(p) && On(p.ProjectId)).ToList();
        // only the projects the person may see (ProjectScope, alter_34): no reminders of a team they left
        var visible = new List<Project>();
        foreach (var p in projects)
            if ((await ProjectScope.WhoSeesAsync(db, p.ProjectId, [userId])).Contains(userId)) visible.Add(p);
        projects = visible;
        if (projects.Count == 0) return made;
        var projectIds = projects.Select(p => p.ProjectId).ToList();
        var since = today.AddMonths(-2);
        var sent = await db.ActivityReports.AsNoTracking()
            .Where(r => projectIds.Contains(r.ProjectId) && r.PeriodStart >= since && (r.Status == "Submitted" || r.Status == "Reviewed"))
            .Select(r => new { r.ProjectId, r.WrittenById, r.PeriodStart, r.PeriodEnd }).ToListAsync();
        bool Sent(int projectId, int writer, DateOnly start, DateOnly end) =>
            sent.Any(r => r.ProjectId == projectId && r.WrittenById == writer && r.PeriodStart <= start && r.PeriodEnd >= end);

        var due = new List<string>();
        var overdue = new List<string>();
        var missed = new List<string>();
        foreach (var project in projects)
        {
            var kind = PeriodOf(settings, project.ProjectId);
            var index = await ProjectPlanIndex.LoadAsync(db, project.ProjectId);
            var (cs, ce) = ActivityReportService.PeriodOf(kind, today);
            var (ls, le) = ActivityReportService.PeriodOf(kind, cs.AddDays(-1));
            var code = project.ProjectCode.Trim();

            if (index.Members.ContainsKey(userId))
            {
                // this period's report: every day of a reporting week; for monthly reports, in the month's last week
                var dueNow = kind == "Week" || ActivityStatuses.WeekOf(ce) == thisWeek;
                if (dueNow && index.Writers(cs, ce).Contains(userId) && !Sent(project.ProjectId, userId, cs, ce)) due.Add(code);
                // last period's report not sent: from Thursday (weekly); from the first Thursday of the month, for two weeks (monthly)
                var lateNow = kind == "Week" ? today.DayOfWeek >= DayOfWeek.Thursday : today >= FirstThursday(cs) && today < cs.AddDays(14);
                if (lateNow && index.Writers(ls, le).Contains(userId) && !Sent(project.ProjectId, userId, ls, le)) overdue.Add(code);
            }

            // the supervisor: the people of their team who did not send last period's report (from the first day of the week;
            // for monthly reports in the first two weeks of the month)
            var team = index.Members.Where(m => m.Value == userId && m.Key != userId).Select(m => m.Key).ToList();
            if (team.Count > 0 && (kind == "Week" || today < cs.AddDays(14)))
            {
                var writers = index.Writers(ls, le);
                var names = await db.Users.AsNoTracking().Where(u => team.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
                foreach (var member in team.Where(writers.Contains).Where(m => !Sent(project.ProjectId, m, ls, le)))
                    missed.Add($"{names.GetValueOrDefault(member, "?")} ({code})");
            }
        }

        if (due.Count > 0)
            made.Add(await NoticeAsync(db, userId, NoticeKey(thisWeek, Kind.ReportDue),
                $"Progress report due: you follow activities planned in this period ({string.Join(", ", due)}). Write and send it from My progress reports."));
        if (overdue.Count > 0)
            made.Add(await NoticeAsync(db, userId, NoticeKey(thisWeek, Kind.ReportOverdue),
                $"Progress report overdue: last period's report was not sent ({string.Join(", ", overdue)})."));

        // reports waiting for this person's review
        var waiting = await db.ActivityReports.AsNoTracking().Where(r => r.Status == "Submitted" && projectIds.Contains(r.ProjectId)
                && db.ProjectTeamMembers.Any(m => m.ProjectId == r.ProjectId && m.UserId == r.WrittenById && m.SupervisorUserId == userId && m.IsActive))
            .CountAsync();
        if (waiting > 0)
            made.Add(await NoticeAsync(db, userId, NoticeKey(thisWeek, Kind.ReviewWaiting),
                $"{waiting} progress report{(waiting == 1 ? " is" : "s are")} waiting for your review."));
        if (missed.Count > 0)
            made.Add(await NoticeAsync(db, userId, NoticeKey(thisWeek, Kind.TeamMissed),
                $"{missed.Count} team member{(missed.Count == 1 ? "" : "s")} missed last period's report: {string.Join(", ", missed)}."));
        return made.Where(m => m.Length > 0).ToList();
    }

    private static DateOnly FirstThursday(DateOnly monthStart)
    {
        var d = monthStart;
        while (d.DayOfWeek != DayOfWeek.Thursday) d = d.AddDays(1);
        return d;
    }

    /// <summary>Adds the notice unless the person already has this kind of reminder this week. Returns the message, or "" when not added.</summary>
    private static async Task<string> NoticeAsync(ErbDbContext db, int userId, int key, string message)
    {
        if (message.Length > 500) message = message[..497] + "...";
        var exists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS Value FROM dbo.WorkflowNotices WHERE UserId = {0} AND DocType = 'RM' AND DocumentId = {1}", userId, key).SingleAsync();
        if (exists > 0) return "";
        try
        {
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO dbo.WorkflowNotices (UserId, InstanceId, DocType, DocumentId, Message, CreatedAt)
                VALUES ({0}, NULL, 'RM', {1}, {2}, SYSDATETIME());
                """, userId, key, message);
            return message;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627) { return ""; }   // made at the same moment in another tab
    }
}

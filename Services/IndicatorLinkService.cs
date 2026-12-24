using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Indicators on the lines and groups of the Activity tracker (alter_35), with their progress entries ("+ Update").
// Before alter_35 indicators hung on LogFrame items (alter_15) linked to the tracker (alter_32); the LogFrame editor is gone and
// alter_35 moved each LogFrame item that had indicators to a tracked line, with its indicators and their actual values.
// REPORTING ONLY: nothing here changes accounts, budget amounts or documents.

/// <summary>Where an indicator belongs: a line (its key: a budget line, or minus a tracked line), a budget group, or the whole project.</summary>
public sealed record LinkTarget(int? LineKey, GroupPath? Group, string Label)
{
    public bool IsProject => LineKey is null && Group is null;

    public bool Covers(TrackerLine l) => LineKey is int k ? k == l.LineKey : Group is { } g && g.Contains(l);

    /// <summary>The indicator is on the group, on a group above or below it, or on a line inside it.</summary>
    public bool Touches(TrackerNode n) =>
        Group is { } g ? g.Covers(n.Path) || n.Path.Covers(g) : LineKey is int k && n.AllLines().Any(l => l.LineKey == k);
}

/// <summary>An indicator with its progress.</summary>
public sealed class LinkedIndicator
{
    public int IndicatorId { get; init; }
    /// <summary>The code of its line, the name of its group, or "Project".</summary>
    public string PlaceCode { get; init; } = "";
    /// <summary>The title of its line (empty for a group or the project).</summary>
    public string PlaceTitle { get; init; } = "";
    public string Name { get; init; } = "";
    public string Unit { get; init; } = "";
    public decimal Baseline { get; init; }
    public decimal Target { get; init; }
    /// <summary>Weekly, Monthly, Quarterly, Yearly or Once; null when not said.</summary>
    public string? Frequency { get; init; }
    /// <summary>All entries added together.</summary>
    public decimal Actual { get; init; }
    /// <summary>The latest reporting period with an entry, e.g. 2026-Q4.</summary>
    public string? LatestPeriod { get; init; }
    /// <summary>Where it belongs (one entry; a list so that the pages can test it like the links of alter_32).</summary>
    public List<LinkTarget> Links { get; } = new();
    public LinkTarget Place => Links[0];
    public decimal Percent => Target > 0 ? Math.Round(Actual / Target * 100, 1) : 0;

    /// <summary>One line for the snapshot and the DIP: "number of nets: 300 of 1,000 Count (30%, latest 2026-Q4)".</summary>
    public string ProgressText =>
        $"{Name}: {Actual:#,##0.##} of {Target:#,##0.##} {Unit} ({Percent:0.#}%{(LatestPeriod is { } p ? ", latest " + p : ", no entry yet")})";
}

/// <summary>The indicators a user may record progress on: all of them, or the ones on the lines they follow.</summary>
public sealed record IndicatorRights(bool All, HashSet<int> Ids)
{
    public static readonly IndicatorRights None = new(false, new());
    public bool May(int indicatorId) => All || Ids.Contains(indicatorId);
}

/// <summary>A new indicator as the Indicators tab sends it.</summary>
public sealed record IndicatorInput(string Name, string Unit, decimal Baseline, decimal Target, string? Frequency);

public sealed class IndicatorLinkService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, SchemaStatus schema, ProjectScope scope)
{
    public const int MaxNotesLength = 2000;
    public const int MaxNameLength = 250;
    public const int MaxUnitLength = 50;
    public static readonly IReadOnlyList<string> Frequencies = ["Weekly", "Monthly", "Quarterly", "Yearly", "Once"];

    /// <summary>A period: YYYY, YYYY-Q1..Q4, YYYY-MM or YYYY-Wnn.</summary>
    private static readonly System.Text.RegularExpressions.Regex PeriodPattern =
        new(@"^[0-9]{4}(-Q[1-4]|-(0[1-9]|1[0-2])|-W(0[1-9]|[1-4][0-9]|5[0-3]))?$");

    /// <summary>alter_35 was run: indicators belong to lines and groups.</summary>
    public bool Ready => schema.TrackedLinesReady;

    /// <summary>The example period of a frequency, for the "+ Update" field.</summary>
    public static string PeriodHint(string? frequency) => frequency switch
    {
        "Weekly" => "YYYY-Wnn, e.g. 2026-W51",
        "Monthly" => "YYYY-MM, e.g. 2026-12",
        "Yearly" or "Once" => "YYYY, e.g. 2026",
        _ => "YYYY-Q1 to YYYY-Q4"
    };

    /// <summary>The current period of a frequency (the default of the "+ Update" field).</summary>
    public static string CurrentPeriod(string? frequency, DateTime today) => frequency switch
    {
        "Weekly" => $"{System.Globalization.ISOWeek.GetYear(today)}-W{System.Globalization.ISOWeek.GetWeekOfYear(today):00}",
        "Monthly" => $"{today:yyyy-MM}",
        "Yearly" or "Once" => $"{today:yyyy}",
        _ => $"{today.Year}-Q{(today.Month - 1) / 3 + 1}"
    };

    /// <summary>The indicators of a project, on its lines and groups and on the whole project, with their progress. Empty before alter_35.</summary>
    public static async Task<List<LinkedIndicator>> LoadIndicatorsAsync(ErbDbContext db, SchemaStatus schema, int projectId)
    {
        if (!schema.TrackedLinesReady) return new();
        try
        {
            var indicators = await db.Indicators.AsNoTracking().Where(i => i.ProjectId == projectId).OrderBy(i => i.IndicatorId).ToListAsync();
            if (indicators.Count == 0) return new();
            var lines = (await TrackLines.OfProjectAsync(db, projectId, activeOnly: false)).ToDictionary(l => l.Key);
            var ids = indicators.Select(i => i.IndicatorId).ToList();
            var entries = await db.ProgressEntries.AsNoTracking().Where(e => ids.Contains(e.IndicatorId))
                .Select(e => new { e.IndicatorId, e.ReportingPeriod, e.ActualValue }).ToListAsync();

            var result = new List<LinkedIndicator>();
            foreach (var i in indicators)
            {
                LinkTarget place;
                string code, title = "";
                if (i.LineKey != 0)
                {
                    var line = lines.GetValueOrDefault(i.LineKey);
                    if (line is { IsActive: false }) continue;   // a switched-off tracked line: its indicators leave the tracker with it
                    code = line?.Code ?? "?";
                    title = line?.Title ?? "";
                    place = new LinkTarget(i.LineKey, null, "Line " + code);
                }
                else if ((i.BudgetGroup + i.BudgetGroup2 + i.BudgetGroup3).Length > 0)
                {
                    var g = new GroupPath(i.BudgetGroup.Trim(), i.BudgetGroup2.Trim(), i.BudgetGroup3.Trim());
                    code = string.Join(" > ", new[] { g.G1, g.G2, g.G3 }.Where(x => x.Length > 0));
                    place = new LinkTarget(null, g, "Group " + code);
                }
                else
                {
                    code = "Project";
                    place = new LinkTarget(null, null, "Whole project");
                }
                var mine = entries.Where(e => e.IndicatorId == i.IndicatorId).ToList();
                var item = new LinkedIndicator
                {
                    IndicatorId = i.IndicatorId, PlaceCode = code, PlaceTitle = title, Name = i.Name, Unit = i.Unit, Baseline = i.Baseline,
                    Target = i.Target, Frequency = i.Frequency, Actual = mine.Sum(e => e.ActualValue),
                    LatestPeriod = mine.Select(e => e.ReportingPeriod).OrderByDescending(p => p, StringComparer.Ordinal).FirstOrDefault()
                };
                item.Links.Add(place);
                result.Add(item);
            }
            return result;
        }
        catch (SqlException ex) when (ex.Number is 208 or 207) { return new(); }   // alter_35 not run after all
    }

    // ------------------------------------------------------------ adding indicators (the Indicators tab of the tracker)

    /// <summary>Who may add indicators: the roles with Edit on "Indicator tracking" (Roles page), in the main office.</summary>
    public async Task<bool> MayAddAsync(int projectId, int userId)
    {
        if (!Ready || !await scope.CanSeeAsync(userId, projectId)) return false;
        await using var db = await factory.CreateDbContextAsync();
        return await IttRules.CanSetupAsync(db, pages, userId);
    }

    /// <summary>
    /// Adds an indicator on a line (its key), a budget group, or the whole project (neither). Who may set up indicators
    /// (<see cref="IttRules.CanSetupAsync"/>). Goes to the audit log.
    /// </summary>
    public async Task<Result> AddIndicatorAsync(int projectId, int? lineKey, GroupPath? group, IndicatorInput input, int userId)
    {
        if (!Ready) return Result.Fail("The database needs ngo_procurement_alter_35_tracked_lines.sql before indicators can be added here.");
        if (await scope.BlockedAsync(userId, projectId) is { } noAccess) return noAccess;
        var name = (input.Name ?? "").Trim();
        var unit = (input.Unit ?? "").Trim();
        if (name.Length == 0) return Result.Fail("Name the indicator.");
        if (name.Length > MaxNameLength) return Result.Fail($"The name can have at most {MaxNameLength} characters.");
        if (unit.Length == 0) unit = "Count";
        if (unit.Length > MaxUnitLength) return Result.Fail($"The unit can have at most {MaxUnitLength} characters.");
        if (input.Baseline < 0 || input.Target < 0) return Result.Fail("The baseline and the target cannot be negative.");
        if (input.Target <= 0) return Result.Fail("Give the target (greater than zero).");
        if (input.Baseline > 9_999_999_999_999_999m || input.Target > 9_999_999_999_999_999m) return Result.Fail("The baseline or the target is too large.");
        if (input.Frequency is { } f && !Frequencies.Contains(f)) return Result.Fail("Choose how often the indicator is measured.");

        await using var db = await factory.CreateDbContextAsync();
        if (!await IttRules.CanSetupAsync(db, pages, userId)) return Result.Fail(IttRules.Refused);
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return Result.Fail("This project no longer exists.");
        if (ActivityTrackingService.HasEnded(project)) return Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}. Its tracking can be read but not changed.");

        var indicator = new Indicator
        {
            ProjectId = projectId, Name = name, Unit = unit, Baseline = Math.Round(input.Baseline, 2), Target = Math.Round(input.Target, 2),
            Frequency = input.Frequency, CreatedById = userId, CreatedAt = DateTime.Now
        };
        string where;
        if (lineKey is int key and not 0)
        {
            var line = await TrackLines.OneAsync(db, projectId, key);
            if (line is null) return Result.Fail(TrackLines.NotInProject);
            indicator.BudgetLineId = line.BudgetLineId;
            indicator.TrackedLineId = line.TrackedLineId;
            where = "line " + line.Code;
        }
        else if (group is { } g && g.G1.Length + g.G2.Length + g.G3.Length > 0)
        {
            var path = new GroupPath(Clip(g.G1), Clip(g.G2), Clip(g.G3));
            if (!(await TrackLines.OfProjectAsync(db, projectId)).Any(l => path.Contains(l.Probe())))
                return Result.Fail("This group has no line in the project any more. Reload the page.");
            indicator.BudgetGroup = path.G1;
            indicator.BudgetGroup2 = path.G2;
            indicator.BudgetGroup3 = path.G3;
            where = "group " + string.Join(" > ", new[] { path.G1, path.G2, path.G3 }.Where(x => x.Length > 0));
        }
        else where = "the whole project";
        db.Indicators.Add(indicator);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "Indicators", RecordId = indicator.IndicatorId, Action = "Indicator added",
            NewValue = $"{name} ({unit}): baseline {indicator.Baseline:0.##}, target {indicator.Target:0.##}{(input.Frequency is { } fr ? ", " + fr.ToLowerInvariant() : "")}, on {where}",
            ChangedById = userId, ChangedAt = DateTime.Now
        });
        return await db.TrySaveAsync();
    }

    private static string Clip(string? s) => (s ?? "").Trim() is var t && t.Length > 150 ? t[..150] : (s ?? "").Trim();

    // ------------------------------------------------------------ progress entries ("+ Update")

    /// <summary>
    /// The indicators of a project a user may record progress on: every one with Edit on Indicator tracking (Roles page);
    /// otherwise, for an active member of the project team, the indicators on the lines they follow (directly or through a group),
    /// and on the groups those lines are in.
    /// </summary>
    public async Task<IndicatorRights> RightsAsync(int projectId, int userId)
    {
        if (!await scope.CanSeeAsync(userId, projectId)) return IndicatorRights.None;   // not on the project team (ProjectScope)
        await using var db = await factory.CreateDbContextAsync();
        if (await IttRules.CanRecordAsync(db, pages, userId)) return new(true, new());
        if (!Ready) return IndicatorRights.None;
        try
        {
            if (!await db.ProjectTeamMembers.AnyAsync(m => m.ProjectId == projectId && m.UserId == userId && m.IsActive)) return IndicatorRights.None;
            var follows = await db.ActivityFollowers.AsNoTracking().Where(f => f.ProjectId == projectId && f.UserId == userId).ToListAsync();
            if (follows.Count == 0) return IndicatorRights.None;
            var lines = (await TrackLines.OfProjectAsync(db, projectId)).Select(l => l.Probe()).ToList();
            var followed = lines.Where(l => follows.Any(f => f.LineKey == l.LineKey || (f.LineKey == 0 && GroupPath.Of(f).Contains(l)))).ToList();
            var indicators = await LoadIndicatorsAsync(db, schema, projectId);
            return new(false, indicators.Where(i => !i.Place.IsProject && followed.Any(i.Place.Covers)).Select(i => i.IndicatorId).ToHashSet());
        }
        catch (SqlException ex) when (ex.Number is 208 or 207) { return IndicatorRights.None; }
    }

    /// <summary>Adds the progress of one period to an indicator of the project.</summary>
    public async Task<Result> AddEntryAsync(int projectId, int indicatorId, string? period, decimal value, string? notes, int userId)
    {
        var p = (period ?? "").Trim().ToUpperInvariant();
        if (!PeriodPattern.IsMatch(p)) return Result.Fail("Enter the period as YYYY, YYYY-Q1 to YYYY-Q4, YYYY-MM or YYYY-Wnn.");
        if (value < 0) return Result.Fail("The value cannot be negative.");
        if (value > 9_999_999_999_999_999m) return Result.Fail("The value is too large.");
        var text = (notes ?? "").Trim();
        if (text.Length > MaxNotesLength) return Result.Fail($"The notes can have at most {MaxNotesLength} characters.");
        if (!(await RightsAsync(projectId, userId)).May(indicatorId)) return Result.Fail(IttRules.Refused);
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Indicators.AnyAsync(i => i.IndicatorId == indicatorId && (i.ProjectId == projectId || i.Node!.ProjectId == projectId)))
            return Result.Fail("The indicator no longer exists. Reload the page.");
        db.ProgressEntries.Add(new ProgressEntry
        {
            IndicatorId = indicatorId, ReportingPeriod = p, ActualValue = Math.Round(value, 2),
            Notes = text.Length == 0 ? null : text, RecordedAt = DateTime.UtcNow
        });
        return await db.TrySaveAsync();
    }

    /// <summary>Deletes a progress entry of an indicator of the project.</summary>
    public async Task<Result> DeleteEntryAsync(int projectId, int indicatorId, int entryId, int userId)
    {
        if (!(await RightsAsync(projectId, userId)).May(indicatorId)) return Result.Fail(IttRules.Refused);
        await using var db = await factory.CreateDbContextAsync();
        var deleted = await db.ProgressEntries
            .Where(e => e.EntryId == entryId && e.IndicatorId == indicatorId && (e.Indicator!.ProjectId == projectId || e.Indicator.Node!.ProjectId == projectId))
            .ExecuteDeleteAsync();
        return deleted == 0 ? Result.Fail("The entry was not deleted: it may be gone already. Reload the page.") : Result.Success();
    }
}

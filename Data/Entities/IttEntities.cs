using System.ComponentModel.DataAnnotations.Schema;

namespace ErbWeb.Data.Entities;

// Indicator Tracking Tool (hand-written; mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_15_itt.sql.
// The project of a LogFrame is the existing Project entity.

/// <summary>A LogFrame item. Level: 1 = Goal, 2 = Outcome, 3 = Output, 4 = Activity.</summary>
public class LogFrameNode
{
    public int NodeId { get; set; }
    public int ProjectId { get; set; }
    public int? ParentId { get; set; }
    public LogFrameNode? Parent { get; set; }
    public List<LogFrameNode> Children { get; set; } = [];
    public int Level { get; set; }
    public string Code { get; set; } = "";      // e.g. "1.1.2"
    public string Title { get; set; } = "";
    public List<Indicator> Indicators { get; set; } = [];
    /// <summary>alter_35: the tracked line this item became (the LogFrame editor is gone; the item is kept as it was).</summary>
    public int? MigratedToTrackedLineId { get; set; }
    public DateTime? MigratedAt { get; set; }
}

public class Indicator
{
    public int IndicatorId { get; set; }
    /// <summary>The old LogFrame item (kept after the migration of alter_35; empty for an indicator added on a line or group).</summary>
    public int? NodeId { get; set; }
    public LogFrameNode? Node { get; set; }
    public string Name { get; set; } = "";
    public string Unit { get; set; } = "Count";   // e.g. Boreholes, People, Kits, %
    public decimal Baseline { get; set; }
    public decimal Target { get; set; }
    public List<ProgressEntry> Entries { get; set; } = [];

    // alter_35: the line (budget or tracked) or budget group the indicator belongs to; ProjectId set = placed this way
    public int? ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? TrackedLineId { get; set; }
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    /// <summary>Weekly, Monthly, Quarterly, Yearly or Once (how often it is measured); null = not said.</summary>
    public string? Frequency { get; set; }
    public int? CreatedById { get; set; }
    public DateTime? CreatedAt { get; set; }
    /// <summary>The line key (<see cref="LineKeys"/>) of the line it belongs to; 0 for a group or the old LogFrame.</summary>
    [NotMapped]
    public int LineKey => LineKeys.Of(BudgetLineId, TrackedLineId);

    [NotMapped]
    public decimal TotalActual => Entries.Sum(e => e.ActualValue);

    [NotMapped]
    public decimal PercentAchieved => Target > 0 ? Math.Round(TotalActual / Target * 100, 1) : 0;
}

/// <summary>
/// alter_32: a LogFrame item linked to a budget line (BudgetLineId set, the groups empty) or to a budget group given by its path
/// (the group levels down to the one linked, "" below it). The lines under a linked group take its link.
/// </summary>
public class LogFrameActivityLink
{
    public int LinkId { get; set; }
    public int ProjectId { get; set; }
    public int LogFrameNodeId { get; set; }
    public int? BudgetLineId { get; set; }
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ProgressEntry
{
    public int EntryId { get; set; }
    public int IndicatorId { get; set; }
    public Indicator? Indicator { get; set; }
    public string ReportingPeriod { get; set; } = "";   // e.g. "2026-Q4"
    public decimal ActualValue { get; set; }
    public string? Notes { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
}

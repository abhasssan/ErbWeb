namespace ErbWeb.Data.Entities;

// Budget line details (hand-written; mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_17_budget_line_details.sql.
// A re-scaffold adds these columns to BudgetLine.cs itself: then remove this file and the "Budget line details" block.

public partial class BudgetLine
{
    /// <summary>Second level of grouping under <see cref="BudgetGroup"/> (level 1), for reports. Optional (alter_18).</summary>
    public string? BudgetGroup2 { get; set; }

    /// <summary>Third level of grouping, for reports. Optional (alter_18).</summary>
    public string? BudgetGroup3 { get; set; }

    /// <summary>The office or area the line is for. Optional.</summary>
    public int? LocationId { get; set; }

    /// <summary>The donor's fund code. Optional.</summary>
    public string? FundCode { get; set; }

    /// <summary>The activity the sub-activity belongs to. Optional.</summary>
    public string? Activity { get; set; }

    /// <summary>Unit of measure, from the Units list. Optional.</summary>
    public int? UnitId { get; set; }

    /// <summary>Number of units. Approved amount = unit quantity x duration x unit cost, when they are given.</summary>
    public decimal? UnitQuantity { get; set; }

    /// <summary>How many times (months, trips, ...) the units are needed. Blank counts as 1.</summary>
    public decimal? Duration { get; set; }

    public decimal? UnitCost { get; set; }

    /// <summary>Free text.</summary>
    public string? Note { get; set; }
}

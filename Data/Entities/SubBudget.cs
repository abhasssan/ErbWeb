using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class SubBudget
{
    public int SubBudgetId { get; set; }

    public int ProjectId { get; set; }

    public string SubBudgetName { get; set; } = null!;

    public int BudgetYear { get; set; }

    public int BudgetQuarter { get; set; }

    public string? Notes { get; set; }

    /// <summary>The office whose staff use this sub-budget (alter_22); null = every office.</summary>
    public int? LocationId { get; set; }

    public string Status { get; set; } = null!;

    public int CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;
}

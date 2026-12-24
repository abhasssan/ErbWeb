namespace ErbWeb.Data.Entities;

// Hand-written column (mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_19_over_budget_flag.sql.
// A re-scaffold adds it to PurchaseDocument.cs itself: then remove this file.

public partial class PurchaseDocument
{
    /// <summary>
    /// Set when a request was submitted for more money or units than its budget lines have left: what is over.
    /// Null when the request was within budget. The approvers see it on the request and in the list.
    /// </summary>
    public string? OverBudgetNote { get; set; }
}

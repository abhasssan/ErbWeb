namespace ErbWeb.Data.Entities;

// Hand-written column (mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_23_method_amount_limits.sql.
// A re-scaffold adds it to PurchaseDocument.cs itself: then remove this file.

public partial class PurchaseDocument
{
    /// <summary>
    /// Set when a purchase order was submitted with a total outside the amount limits of its procurement method:
    /// the warning the preparer saw. Null when the order is within the limits. Nothing is blocked.
    /// </summary>
    public string? MethodLimitNote { get; set; }
}

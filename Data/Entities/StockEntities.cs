namespace ErbWeb.Data.Entities;

// Stock management (hand-written; mapped in ErbDbContext.Custom.cs). Tables: see ngo_procurement_alter_10_stock.sql.

public partial class StockItem
{
    public int StockItemId { get; set; }
    public string ItemCode { get; set; } = null!;
    public string ItemName { get; set; } = null!;
    /// <summary>Drug or NonMedical. Drugs are received with a batch number and expiry date.</summary>
    public string Category { get; set; } = null!;
    public string Unit { get; set; } = null!;
    public int? UnitId { get; set; }
    public decimal ReorderLevel { get; set; }
    public bool IsActive { get; set; }
    public string? Notes { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public partial class StockIssue
{
    public int IssueId { get; set; }
    public string IssueNumber { get; set; } = null!;
    public int LocationId { get; set; }
    public int? ProjectId { get; set; }
    public int RequestedById { get; set; }
    public DateOnly RequestDate { get; set; }
    public string Purpose { get; set; } = null!;
    public string Priority { get; set; } = null!;
    public string Status { get; set; } = null!;
    public int? CurrentHolderId { get; set; }
    public int? IssuedById { get; set; }
    public DateTime? IssuedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public partial class StockIssueLine
{
    public int IssueLineId { get; set; }
    public int IssueId { get; set; }
    public int LineNumber { get; set; }
    public int StockItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal? IssuedQuantity { get; set; }
    public string? Notes { get; set; }
}

public partial class StockMovement
{
    public int MovementId { get; set; }
    public int StockItemId { get; set; }
    public int LocationId { get; set; }
    public string? BatchNumber { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    /// <summary>Receipt, Issue or Adjustment.</summary>
    public string MovementType { get; set; } = null!;
    /// <summary>Positive into the store, negative out of it.</summary>
    public decimal Quantity { get; set; }
    public DateOnly MovementDate { get; set; }
    public int? IssueId { get; set; }
    public string? Reference { get; set; }
    public string? Notes { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
}

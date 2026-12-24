using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class PurchaseDocumentItem
{
    public int ItemId { get; set; }

    public int DocumentId { get; set; }

    public int LineNumber { get; set; }

    public int BudgetLineId { get; set; }

    public int? SubBudgetLineId { get; set; }

    public string ItemDescription { get; set; } = null!;

    public string? Unit { get; set; }

    public int? UnitId { get; set; }

    public decimal Quantity { get; set; }

    /// <summary>How many times, for example 2 vehicles x 6. Total units = Quantity x Frequency.</summary>
    public decimal Frequency { get; set; } = 1m;

    public decimal EstimatedUnitPrice { get; set; }

    public decimal? EstimatedTotal { get; set; }

    public int? SourceItemId { get; set; }

    public decimal? AgreedUnitPrice { get; set; }

    public decimal? ReceivedQuantity { get; set; }

    public decimal? ActualQuantity { get; set; }

    public decimal? ActualFrequency { get; set; }

    public decimal? ActualUnitPrice { get; set; }

    public decimal? ActualTotal { get; set; }

    public int? ActualSupplierId { get; set; }

    public DateOnly? PurchaseDate { get; set; }

    public string? ReceiptNumber { get; set; }

    /// <summary>The item is a fixed asset of this category (alter_25). Empty = not an asset.</summary>
    public int? AssetCategoryId { get; set; }

    /// <summary>Organisation (capitalised) or Donor (stays an expense); set only with AssetCategoryId (alter_25).</summary>
    public string? AssetOwnership { get; set; }

    public virtual Supplier? ActualSupplier { get; set; }

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual BudgetLine BudgetLine { get; set; } = null!;

    public virtual PurchaseDocument Document { get; set; } = null!;

    public virtual ICollection<GoodsReceiptLine> GoodsReceiptLines { get; set; } = new List<GoodsReceiptLine>();

    public virtual ICollection<PurchaseDocumentItem> InverseSourceItem { get; set; } = new List<PurchaseDocumentItem>();

    public virtual ICollection<PaymentVoucherLine> PaymentVoucherLinePurchaseDocumentItemNavigations { get; set; } = new List<PaymentVoucherLine>();

    public virtual ICollection<PaymentVoucherLine> PaymentVoucherLinePurchaseDocumentItems { get; set; } = new List<PaymentVoucherLine>();

    public virtual PurchaseDocumentItem? SourceItem { get; set; }
}

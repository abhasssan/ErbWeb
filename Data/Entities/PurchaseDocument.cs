using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class PurchaseDocument
{
    public int DocumentId { get; set; }

    public string DocType { get; set; } = null!;

    public string DocNumber { get; set; } = null!;

    public int? SourceDocumentId { get; set; }

    public int CreatedById { get; set; }

    public int? LocationId { get; set; }

    public DateOnly DocDate { get; set; }

    public DateOnly? RequiredByDate { get; set; }

    public string? Justification { get; set; }

    public string Priority { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int? CurrentHolderId { get; set; }

    public string Currency { get; set; } = null!;

    public decimal TotalEstimatedAmount { get; set; }

    public decimal? TotalActualAmount { get; set; }

    public string? FulfilmentType { get; set; }

    public int? SupplierId { get; set; }

    public string? PaymentTerms { get; set; }

    public string? DeliveryTerms { get; set; }

    public DateOnly? DeliveryDate { get; set; }

    public decimal? TaxAmount { get; set; }

    public decimal? TotalAmount { get; set; }

    /// <summary>Computed: "PO", "DP", or NULL for a PR that goes on to a purchase order.</summary>
    public string? PayableType { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual User CreatedBy { get; set; } = null!;

    public virtual User? CurrentHolder { get; set; }

    public virtual ICollection<GoodsReceipt> GoodsReceipts { get; set; } = new List<GoodsReceipt>();

    public virtual ICollection<PurchaseDocument> InverseSourceDocument { get; set; } = new List<PurchaseDocument>();

    public virtual Location? Location { get; set; }

    public virtual ICollection<PaymentVoucher> PaymentVouchers { get; set; } = new List<PaymentVoucher>();

    public virtual ICollection<ProcurementDetail> ProcurementDetails { get; set; } = new List<ProcurementDetail>();

    public virtual ICollection<PurchaseDocumentItem> PurchaseDocumentItems { get; set; } = new List<PurchaseDocumentItem>();

    public virtual PurchaseDocument? SourceDocument { get; set; }

    public virtual Supplier? Supplier { get; set; }
}

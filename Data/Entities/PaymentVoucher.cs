using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class PaymentVoucher
{
    public int PVId { get; set; }

    public string PVNumber { get; set; } = null!;

    public int? DocumentId { get; set; }

    public int? AdvanceId { get; set; }

    public string SourceType { get; set; } = null!;

    public int? SupplierId { get; set; }

    /// <summary>Direct vouchers (SourceType DV, alter_21): "Supplier" (SupplierId), "Employee" (PayeeUserId) or "Other" (PayeeName).</summary>
    public string? PayeeType { get; set; }

    public int? PayeeUserId { get; set; }

    public string? PayeeName { get; set; }

    /// <summary>ID or phone of an "Other" payee.</summary>
    public string? PayeeReference { get; set; }

    /// <summary>The office of a direct voucher. Order and advance vouchers take the office of their order or advance.</summary>
    public int? LocationId { get; set; }

    public string? InvoiceNumber { get; set; }

    public DateOnly? InvoiceDate { get; set; }

    public string? PaymentMethod { get; set; }

    public string? BankAccount { get; set; }

    /// <summary>For a cash payment: the branch whose cash box paid. Blank = main office.</summary>
    public int? CashLocationId { get; set; }

    public string? PaymentReference { get; set; }

    public DateOnly PVDate { get; set; }

    public DateOnly? PaymentDate { get; set; }

    public string Currency { get; set; } = null!;

    public decimal GrossAmount { get; set; }

    public decimal TaxWithheld { get; set; }

    public decimal? NetAmount { get; set; }

    public string? Description { get; set; }

    public string Status { get; set; } = null!;

    public int PreparedById { get; set; }

    public int? CurrentHolderId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual Advance? Advance { get; set; }

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual User? CurrentHolder { get; set; }

    public virtual ICollection<FixedAsset> FixedAssets { get; set; } = new List<FixedAsset>();

    public virtual JournalEntry? JournalEntry { get; set; }

    public virtual ICollection<PaymentVoucherLine> PaymentVoucherLines { get; set; } = new List<PaymentVoucherLine>();

    public virtual User PreparedBy { get; set; } = null!;

    public virtual PurchaseDocument PurchaseDocument { get; set; } = null!;

    public virtual Supplier? Supplier { get; set; }
}

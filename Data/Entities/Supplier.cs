using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class Supplier
{
    public int SupplierId { get; set; }

    public string SupplierName { get; set; } = null!;

    public string? SupplierGroup { get; set; }

    public string? ContactPerson { get; set; }

    public string? ContactPosition { get; set; }

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? Address { get; set; }

    public bool IsApproved { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<FixedAsset> FixedAssets { get; set; } = new List<FixedAsset>();

    public virtual ICollection<GoodsReceipt> GoodsReceipts { get; set; } = new List<GoodsReceipt>();

    public virtual ICollection<JournalEntryLine> JournalEntryLines { get; set; } = new List<JournalEntryLine>();

    public virtual ICollection<PaymentVoucher> PaymentVouchers { get; set; } = new List<PaymentVoucher>();

    public virtual ICollection<ProcurementBid> ProcurementBids { get; set; } = new List<ProcurementBid>();

    public virtual ICollection<PurchaseDocumentItem> PurchaseDocumentItems { get; set; } = new List<PurchaseDocumentItem>();

    public virtual ICollection<PurchaseDocument> PurchaseDocuments { get; set; } = new List<PurchaseDocument>();
}

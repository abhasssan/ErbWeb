using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class Attachment
{
    public int AttachmentId { get; set; }

    public int? DocumentId { get; set; }

    public int? PVId { get; set; }

    public int? AdvanceId { get; set; }

    public int? GRId { get; set; }

    public int? JEId { get; set; }

    public int? AssetId { get; set; }

    public int? SettlementId { get; set; }

    public int? ItemId { get; set; }

    public string? AttachmentType { get; set; }

    public string FileName { get; set; } = null!;

    public string FilePath { get; set; } = null!;

    public int UploadedById { get; set; }

    public DateTime UploadedAt { get; set; }

    public virtual Advance? Advance { get; set; }

    public virtual FixedAsset? Asset { get; set; }

    public virtual PurchaseDocument? Document { get; set; }

    public virtual GoodsReceipt? GR { get; set; }

    public virtual PurchaseDocumentItem? Item { get; set; }

    public virtual JournalEntry? JE { get; set; }

    public virtual PaymentVoucher? PV { get; set; }

    public virtual AdvanceSettlement? Settlement { get; set; }

    public virtual User UploadedBy { get; set; } = null!;
}

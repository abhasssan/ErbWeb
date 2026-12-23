using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class GoodsReceipt
{
    public int GRId { get; set; }

    public string GRNumber { get; set; } = null!;

    public int DocumentId { get; set; }

    public string SourceType { get; set; } = null!;

    public int? SupplierId { get; set; }

    public int? LocationId { get; set; }

    public DateOnly ReceiptDate { get; set; }

    public string? DeliveryNoteNumber { get; set; }

    public string? Notes { get; set; }

    public int ReceivedById { get; set; }

    public byte[]? ReceiverSignature { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? ConfirmedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual ICollection<GoodsReceiptLine> GoodsReceiptLines { get; set; } = new List<GoodsReceiptLine>();

    public virtual Location? Location { get; set; }

    public virtual PurchaseDocument PurchaseDocument { get; set; } = null!;

    public virtual User ReceivedBy { get; set; } = null!;

    public virtual Supplier? Supplier { get; set; }
}

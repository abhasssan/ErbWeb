using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class GoodsReceiptLine
{
    public int GRLineId { get; set; }

    public int GRId { get; set; }

    public int DocumentId { get; set; }

    public int ItemId { get; set; }

    public decimal AcceptedQuantity { get; set; }

    public decimal RejectedQuantity { get; set; }

    public string? Remarks { get; set; }

    public virtual GoodsReceipt GoodsReceipt { get; set; } = null!;

    public virtual PurchaseDocumentItem PurchaseDocumentItem { get; set; } = null!;
}

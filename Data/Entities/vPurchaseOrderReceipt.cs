using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vPurchaseOrderReceipt
{
    public int DocumentId { get; set; }

    public string DocNumber { get; set; } = null!;

    public string? PayableType { get; set; }

    public string DocStatus { get; set; } = null!;

    public int ItemId { get; set; }

    public int LineNumber { get; set; }

    public string ItemDescription { get; set; } = null!;

    public string? Unit { get; set; }

    public decimal OrderedQuantity { get; set; }

    public decimal ReceivedQuantity { get; set; }

    public decimal RejectedQuantity { get; set; }

    public decimal? OutstandingQuantity { get; set; }

    public decimal? ItemValue { get; set; }

    public decimal PaidAmount { get; set; }
}

using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class ProcurementBid
{
    public int BidId { get; set; }

    public int ProcurementId { get; set; }

    public int SupplierId { get; set; }

    public decimal BidAmount { get; set; }

    public string Currency { get; set; } = null!;

    public decimal? Score { get; set; }

    public bool IsSelected { get; set; }

    public string? Remarks { get; set; }

    public string? QuotationFilePath { get; set; }

    public DateTime? ReceivedAt { get; set; }

    public virtual ProcurementDetail Procurement { get; set; } = null!;

    public virtual Supplier Supplier { get; set; } = null!;
}

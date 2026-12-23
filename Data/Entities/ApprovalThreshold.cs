using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class ApprovalThreshold
{
    public int ThresholdId { get; set; }

    public string DocType { get; set; } = null!;

    public decimal MinAmount { get; set; }

    public decimal? MaxAmount { get; set; }

    public string Currency { get; set; } = null!;

    public string RequiredRole { get; set; } = null!;

    public byte? MinQuotations { get; set; }

    public decimal? SmallPurchaseLimit { get; set; }
}

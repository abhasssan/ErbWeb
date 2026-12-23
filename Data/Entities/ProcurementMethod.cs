using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class ProcurementMethod
{
    public int MethodId { get; set; }

    public string MethodName { get; set; } = null!;

    public byte MinQuotations { get; set; }

    public decimal? MinAmount { get; set; }

    public decimal? MaxAmount { get; set; }

    public string? Currency { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<ProcurementDetail> ProcurementDetails { get; set; } = new List<ProcurementDetail>();
}

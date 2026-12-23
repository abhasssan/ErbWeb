using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vBudgetReconciliation
{
    public int BudgetLineId { get; set; }

    public string ProjectCode { get; set; } = null!;

    public string BudgetCode { get; set; } = null!;

    public string? AccountCode { get; set; }

    public string Currency { get; set; } = null!;

    public decimal SpentAmount { get; set; }

    public decimal PostedInLedger { get; set; }

    public decimal? NotYetPosted { get; set; }
}

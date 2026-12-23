using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vTrialBalance
{
    public int AccountId { get; set; }

    public string AccountCode { get; set; } = null!;

    public string AccountName { get; set; } = null!;

    public string AccountType { get; set; } = null!;

    public decimal? TotalDebit { get; set; }

    public decimal? TotalCredit { get; set; }

    public decimal? Balance { get; set; }
}

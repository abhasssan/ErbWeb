using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class PaymentAccount
{
    public int PaymentAccountId { get; set; }

    public string PaymentMethod { get; set; } = null!;

    public string Currency { get; set; } = null!;

    public int AccountId { get; set; }

    /// <summary>The branch whose cash box this is (Cash only). Blank = the main office's cash, or a shared account.</summary>
    public int? LocationId { get; set; }

    public virtual ChartOfAccount Account { get; set; } = null!;
}

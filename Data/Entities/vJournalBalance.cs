using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vJournalBalance
{
    public int JEId { get; set; }

    public string JENumber { get; set; } = null!;

    public DateOnly EntryDate { get; set; }

    public string JEType { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int? LineCount { get; set; }

    public decimal TotalDebit { get; set; }

    public decimal TotalCredit { get; set; }

    public decimal? Difference { get; set; }
}

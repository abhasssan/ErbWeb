using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class JournalEntryLine
{
    public int JELineId { get; set; }

    public int JEId { get; set; }

    public int LineNumber { get; set; }

    public int AccountId { get; set; }

    public int? ProjectId { get; set; }

    public int? BudgetLineId { get; set; }

    public int? EmployeeId { get; set; }

    public int? SupplierId { get; set; }

    /// <summary>The office the line belongs to. Blank = main office.</summary>
    public int? LocationId { get; set; }

    /// <summary>The asset the line is about, e.g. the cost of an asset bought on a voucher (alter_25).</summary>
    public int? AssetId { get; set; }

    public string? Description { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public decimal DebitAmount { get; set; }

    public decimal CreditAmount { get; set; }

    public decimal DebitBase { get; set; }

    public decimal CreditBase { get; set; }

    public virtual ChartOfAccount Account { get; set; } = null!;

    public virtual BudgetLine? BudgetLine { get; set; }

    public virtual User? Employee { get; set; }

    public virtual JournalEntry JE { get; set; } = null!;

    public virtual Project? Project { get; set; }

    public virtual Supplier? Supplier { get; set; }
}

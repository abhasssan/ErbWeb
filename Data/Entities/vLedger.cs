using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vLedger
{
    public int JEId { get; set; }

    public string JENumber { get; set; } = null!;

    public DateOnly EntryDate { get; set; }

    public string JEType { get; set; } = null!;

    public string JEStatus { get; set; } = null!;

    public string? JEDescription { get; set; }

    public int? PVId { get; set; }

    public int JELineId { get; set; }

    public int LineNumber { get; set; }

    public int AccountId { get; set; }

    public string AccountCode { get; set; } = null!;

    public string AccountName { get; set; } = null!;

    public string AccountType { get; set; } = null!;

    public string? FunctionalClass { get; set; }

    public int? ProjectId { get; set; }

    public string? ProjectCode { get; set; }

    public int? BudgetLineId { get; set; }

    public int? EmployeeId { get; set; }

    public int? SupplierId { get; set; }

    public string? Description { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public decimal DebitAmount { get; set; }

    public decimal CreditAmount { get; set; }

    public decimal DebitBase { get; set; }

    public decimal CreditBase { get; set; }
}

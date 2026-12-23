using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vPaidAdvance
{
    public int AdvanceId { get; set; }

    public string AdvanceNumber { get; set; } = null!;

    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public string? ProjectCode { get; set; }

    public string? LocationName { get; set; }

    public string Purpose { get; set; } = null!;

    public decimal Amount { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public decimal? AmountBase { get; set; }

    public DateOnly AdvanceDate { get; set; }

    public string AdvanceStatus { get; set; } = null!;

    public int PVId { get; set; }

    public string PVNumber { get; set; } = null!;

    public string VoucherStatus { get; set; } = null!;

    public DateOnly? PaidOn { get; set; }

    public string? PaymentMethod { get; set; }

    public string? PaymentReference { get; set; }

    public int? DaysSincePaid { get; set; }

    public string? SettlementNumber { get; set; }

    public string? SettlementStatus { get; set; }

    public decimal? ExpensesTotal { get; set; }

    public decimal? RefundAmount { get; set; }
}

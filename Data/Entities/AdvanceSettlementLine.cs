using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class AdvanceSettlementLine
{
    public int SettlementLineId { get; set; }

    public int SettlementId { get; set; }

    public int LineNumber { get; set; }

    public DateOnly ExpenseDate { get; set; }

    public string Description { get; set; } = null!;

    public string? ReceiptNumber { get; set; }

    public int BudgetLineId { get; set; }

    public int? SubBudgetLineId { get; set; }

    // empty on lines saved before units and frequency
    public int? UnitId { get; set; }

    public string? Unit { get; set; }

    public decimal? Quantity { get; set; }

    public decimal? Frequency { get; set; }

    public decimal? UnitCost { get; set; }

    public decimal Amount { get; set; }

    public decimal ExchangeRate { get; set; }

    public decimal? AmountBase { get; set; }

    public virtual BudgetLine BudgetLine { get; set; } = null!;

    public virtual AdvanceSettlement Settlement { get; set; } = null!;
}

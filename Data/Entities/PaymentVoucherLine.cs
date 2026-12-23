using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class PaymentVoucherLine
{
    public int PVLineId { get; set; }

    public int PVId { get; set; }

    /// <summary>The order paid; empty on a direct voucher (alter_21).</summary>
    public int? DocumentId { get; set; }

    public int? ItemId { get; set; }

    public int BudgetLineId { get; set; }

    public int? SubBudgetLineId { get; set; }

    public string? Description { get; set; }

    public decimal? PaidQuantity { get; set; }

    public decimal Amount { get; set; }

    public decimal ExchangeRate { get; set; }

    public decimal? AmountBase { get; set; }

    public virtual BudgetLine BudgetLine { get; set; } = null!;

    public virtual PaymentVoucher PaymentVoucher { get; set; } = null!;

    public virtual PurchaseDocumentItem? PurchaseDocumentItem { get; set; }

    public virtual PurchaseDocumentItem? PurchaseDocumentItemNavigation { get; set; }
}

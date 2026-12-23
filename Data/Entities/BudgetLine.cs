using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class BudgetLine
{
    public int BudgetLineId { get; set; }

    public int ProjectId { get; set; }

    public string BudgetCode { get; set; } = null!;

    public string? BudgetGroup { get; set; }

    public string? SubActivity { get; set; }

    public string? Description { get; set; }

    public decimal ApprovedAmount { get; set; }

    public decimal CommittedAmount { get; set; }

    public decimal SpentAmount { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public int? AccountId { get; set; }

    public string BudgetAccountType { get; set; } = null!;

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<AdvanceSettlementLine> AdvanceSettlementLines { get; set; } = new List<AdvanceSettlementLine>();

    public virtual ChartOfAccount? ChartOfAccount { get; set; }

    public virtual ICollection<FixedAsset> FixedAssets { get; set; } = new List<FixedAsset>();

    public virtual ICollection<JournalEntryLine> JournalEntryLines { get; set; } = new List<JournalEntryLine>();

    public virtual ICollection<PaymentVoucherLine> PaymentVoucherLines { get; set; } = new List<PaymentVoucherLine>();

    public virtual Project Project { get; set; } = null!;

    public virtual ICollection<PurchaseDocumentItem> PurchaseDocumentItems { get; set; } = new List<PurchaseDocumentItem>();
}

using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class ChartOfAccount
{
    public int AccountId { get; set; }

    public string AccountCode { get; set; } = null!;

    public string AccountName { get; set; } = null!;

    public string? AccountNameAr { get; set; }

    public string AccountType { get; set; } = null!;

    public int? ParentAccountId { get; set; }

    public bool IsPostable { get; set; }

    public string? FunctionalClass { get; set; }

    public string? NormalBalance { get; set; }

    public bool IsActive { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<AccountingSetting> AccountingSettingAdvancesAccounts { get; set; } = new List<AccountingSetting>();

    public virtual ICollection<AccountingSetting> AccountingSettingFxGainAccounts { get; set; } = new List<AccountingSetting>();

    public virtual ICollection<AccountingSetting> AccountingSettingFxLossAccounts { get; set; } = new List<AccountingSetting>();

    public virtual ICollection<AccountingSetting> AccountingSettingWithholdingTaxAccounts { get; set; } = new List<AccountingSetting>();

    public virtual ICollection<BudgetLine> BudgetLines { get; set; } = new List<BudgetLine>();

    public virtual ICollection<ChartOfAccount> InverseParentAccount { get; set; } = new List<ChartOfAccount>();

    public virtual ICollection<JournalEntryLine> JournalEntryLines { get; set; } = new List<JournalEntryLine>();

    public virtual ChartOfAccount? ParentAccount { get; set; }

    public virtual ICollection<PaymentAccount> PaymentAccounts { get; set; } = new List<PaymentAccount>();
}

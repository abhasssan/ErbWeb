using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class AccountingSetting
{
    public byte SettingId { get; set; }

    public string BaseCurrency { get; set; } = null!;

    public int? AdvancesAccountId { get; set; }

    public int? WithholdingTaxAccountId { get; set; }

    public int? FxGainAccountId { get; set; }

    public int? FxLossAccountId { get; set; }

    public bool RequireSeparatePoster { get; set; }

    public virtual ChartOfAccount? AdvancesAccount { get; set; }

    public virtual ChartOfAccount? FxGainAccount { get; set; }

    public virtual ChartOfAccount? FxLossAccount { get; set; }

    public virtual ChartOfAccount? WithholdingTaxAccount { get; set; }
}

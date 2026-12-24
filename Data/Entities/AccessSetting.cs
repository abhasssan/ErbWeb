namespace ErbWeb.Data.Entities;

/// <summary>One row: whether the location rule is on.</summary>
public partial class AccessSetting
{
    public byte SettingId { get; set; }

    public bool LocationRuleOn { get; set; }
}

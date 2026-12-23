using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class AssetCategory
{
    public int CategoryId { get; set; }

    public string CategoryName { get; set; } = null!;

    public string? CategoryNameAr { get; set; }

    public int? DefaultUsefulLifeMonths { get; set; }

    public bool IsActive { get; set; }

    /// <summary>Debited when an organisation-owned asset of this category is paid (alter_25).</summary>
    public int? AssetAccountId { get; set; }

    /// <summary>Accumulated depreciation (contra asset) of this category (alter_25).</summary>
    public int? AccumDepAccountId { get; set; }

    /// <summary>Depreciation expense of this category (alter_25).</summary>
    public int? DepExpenseAccountId { get; set; }

    public virtual ICollection<FixedAsset> FixedAssets { get; set; } = new List<FixedAsset>();
}

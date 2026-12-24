using System.ComponentModel.DataAnnotations.Schema;

namespace ErbWeb.Data.Entities;

/// <summary>How a supplier is shown in lists: its name, then its group when it has one ("Nawras Co. — Stationery").</summary>
public partial class Supplier
{
    [NotMapped]
    public string DisplayName => string.IsNullOrWhiteSpace(SupplierGroup) ? SupplierName : $"{SupplierName} — {SupplierGroup.Trim()}";
}

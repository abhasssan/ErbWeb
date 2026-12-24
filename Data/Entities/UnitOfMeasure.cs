namespace ErbWeb.Data.Entities;

// The Units table (hand-written; mapped in ErbDbContext.Custom.cs). See ngo_procurement_alter_11_units_frequency.sql.

/// <summary>A unit that budget, purchase, settlement and stock records choose from.</summary>
public partial class UnitOfMeasure
{
    public int UnitId { get; set; }
    public string UnitName { get; set; } = null!;
    public bool IsActive { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

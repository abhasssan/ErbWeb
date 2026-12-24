using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class FixedAsset
{
    public int AssetId { get; set; }

    public string AssetTag { get; set; } = null!;

    public string AssetName { get; set; } = null!;

    public int CategoryId { get; set; }

    public string? SerialNumber { get; set; }

    public string? Brand { get; set; }

    public DateOnly PurchaseDate { get; set; }

    public decimal Cost { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public decimal? CostBase { get; set; }

    public decimal SalvageValue { get; set; }

    public int? UsefulLifeMonths { get; set; }

    public int? SupplierId { get; set; }

    public int? ProjectId { get; set; }

    public int? BudgetLineId { get; set; }

    public int? PVId { get; set; }

    /// <summary>The voucher line that paid for it; set when the asset was made from a paid voucher (alter_25).</summary>
    public int? PVLineId { get; set; }

    public int? LocationId { get; set; }

    public int? CustodianId { get; set; }

    public string OwnershipType { get; set; } = null!;

    public string Condition { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateOnly? DisposalDate { get; set; }

    public string? DisposalMethod { get; set; }

    public decimal? DisposalProceeds { get; set; }

    public string? DisposalNotes { get; set; }

    public string? Notes { get; set; }

    public int CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual BudgetLine? BudgetLine { get; set; }

    public virtual AssetCategory Category { get; set; } = null!;

    public virtual User CreatedBy { get; set; } = null!;

    public virtual User? Custodian { get; set; }

    public virtual Location? Location { get; set; }

    public virtual PaymentVoucher? PV { get; set; }

    public virtual Project? Project { get; set; }

    public virtual Supplier? Supplier { get; set; }
}

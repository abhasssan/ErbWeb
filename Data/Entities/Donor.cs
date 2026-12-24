namespace ErbWeb.Data.Entities;

// The Donors table and the donor columns of projects, requests/orders and vouchers (hand-written; mapped in
// ErbDbContext.Custom.cs). See ngo_procurement_alter_24_donors.sql. A re-scaffold adds them itself: then remove this file.

/// <summary>A donor (funder): its name, and the logo printed on the right of the document header.</summary>
public partial class Donor
{
    public int DonorId { get; set; }
    public string DonorName { get; set; } = null!;
    public byte[]? LogoImage { get; set; }
    public string? LogoContentType { get; set; }
    public bool IsActive { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public partial class Project
{
    /// <summary>The project's donor. <see cref="DonorName"/> is kept equal to its name.</summary>
    public int? DonorId { get; set; }
}

public partial class PurchaseDocument
{
    /// <summary>The donor of the request or order; when left empty it is taken from the budget lines' project on save.</summary>
    public int? DonorId { get; set; }
}

public partial class PaymentVoucher
{
    /// <summary>The donor of the voucher; when left empty it is taken from the order, the advance or the budget lines on save.</summary>
    public int? DonorId { get; set; }
}

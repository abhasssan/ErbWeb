using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vFixedAsset
{
    public int AssetId { get; set; }

    public string AssetTag { get; set; } = null!;

    public string AssetName { get; set; } = null!;

    public int CategoryId { get; set; }

    public string CategoryName { get; set; } = null!;

    public string? SerialNumber { get; set; }

    public string? Brand { get; set; }

    public DateOnly PurchaseDate { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public decimal Cost { get; set; }

    public decimal? CostBase { get; set; }

    public decimal SalvageValue { get; set; }

    public int? UsefulLifeMonths { get; set; }

    public int? MonthsInService { get; set; }

    public decimal? AccumDepreciation { get; set; }

    public decimal? NetBookValue { get; set; }

    public decimal? NetBookValueBase { get; set; }

    public int? ProjectId { get; set; }

    public string? ProjectCode { get; set; }

    public int? LocationId { get; set; }

    public string? LocationName { get; set; }

    public int? CustodianId { get; set; }

    public string? CustodianName { get; set; }

    public string? SupplierName { get; set; }

    public string OwnershipType { get; set; } = null!;

    public string Condition { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateOnly? DisposalDate { get; set; }

    public int? PhotoCount { get; set; }
}

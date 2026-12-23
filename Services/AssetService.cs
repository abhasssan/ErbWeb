using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>Filters for the asset list and the asset report. Status "InUse" means Active or InRepair.</summary>
public sealed record AssetFilter(string? Status = null, int? CategoryId = null, int? ProjectId = null,
                                 int? LocationId = null, string? Search = null);

/// <summary>One row of the vFixedAssets view: the asset with its names and estimated depreciation.</summary>
public sealed class AssetReportRow
{
    public int AssetId { get; set; }
    public string AssetTag { get; set; } = "";
    public string AssetName { get; set; } = "";
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string? SerialNumber { get; set; }
    public string? Brand { get; set; }
    public DateOnly PurchaseDate { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal Cost { get; set; }
    public decimal CostBase { get; set; }
    public decimal SalvageValue { get; set; }
    public int? UsefulLifeMonths { get; set; }
    public int MonthsInService { get; set; }
    public decimal AccumDepreciation { get; set; }
    public decimal NetBookValue { get; set; }
    public decimal NetBookValueBase { get; set; }
    public int? ProjectId { get; set; }
    public string? ProjectCode { get; set; }
    public int? LocationId { get; set; }
    public string? LocationName { get; set; }
    public int? CustodianId { get; set; }
    public string? CustodianName { get; set; }
    public string? SupplierName { get; set; }
    public string OwnershipType { get; set; } = "";
    public string Condition { get; set; } = "";
    public string Status { get; set; } = "";
    public DateOnly? DisposalDate { get; set; }
    public int PhotoCount { get; set; }
}

/// <summary>A journal line about an asset (alter_25).</summary>
public sealed record AssetEntryRow(int JEId, string JENumber, DateOnly EntryDate, string JEType, string Status,
                                   string Account, string Currency, decimal Debit, decimal Credit);

/// <summary>The voucher that paid for an asset and its journal lines.</summary>
public sealed record AssetLinks(int? PVId, string? PVNumber, List<AssetEntryRow> Entries);

/// <summary>Fixed asset register: assets, their photos and documents, and the asset report.</summary>
public sealed partial class AssetService(IDbContextFactory<ErbDbContext> factory, FileStore files, PageAccess pages)
{
    public static readonly string[] Statuses = ["Active", "InRepair", "Disposed", "Lost"];
    public static readonly string[] Conditions = ["New", "Good", "Fair", "Poor"];
    public static readonly string[] Ownerships = ["Organisation", "Donor"];
    public static readonly string[] DisposalMethods = ["Sold", "Donated", "Transferred", "Scrapped", "Lost", "Stolen"];
    public const int MaxFilesPerAsset = 20;

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    // ------------------------------------------------------------ Lists

    public async Task<List<AssetCategory>> GetCategoriesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AssetCategories.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.CategoryName).ToListAsync();
    }

    public async Task<string> GetBaseCurrencyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var value = await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync();
        return string.IsNullOrWhiteSpace(value) ? "USD" : value.Trim().ToUpperInvariant();
    }

    /// <summary>Assets as the report shows them (reads the vFixedAssets view).</summary>
    public async Task<List<AssetReportRow>> GetAssetsAsync(AssetFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<AssetReportRow> query = db.Database.SqlQueryRaw<AssetReportRow>("SELECT * FROM dbo.vFixedAssets");

        if (filter.Status == "InUse") query = query.Where(a => a.Status == "Active" || a.Status == "InRepair");
        else if (!string.IsNullOrEmpty(filter.Status)) query = query.Where(a => a.Status == filter.Status);
        if (filter.CategoryId is int categoryId) query = query.Where(a => a.CategoryId == categoryId);
        if (filter.ProjectId is int projectId) query = query.Where(a => a.ProjectId == projectId);
        if (filter.LocationId is int locationId) query = query.Where(a => a.LocationId == locationId);
        var scope = await LocationRules.ScopeAsync(db, userId);
        if (!scope.Unlimited)
        {
            var only = scope.Only;
            query = query.Where(a => a.LocationId == only);
        }

        var rows = await query.OrderBy(a => a.AssetTag).ToListAsync();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = filter.Search.Trim();
            bool Has(string? value) => value?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false;
            rows = rows.Where(a => Has(a.AssetTag) || Has(a.AssetName) || Has(a.SerialNumber) || Has(a.Brand)
                                   || Has(a.CustodianName) || Has(a.LocationName) || Has(a.ProjectCode)).ToList();
        }
        return rows;
    }

    /// <summary>Where an asset came from and the journal entries that mention it (alter_25), for the asset form.</summary>
    public async Task<AssetLinks> GetLinksAsync(int assetId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var voucher = await (from a in db.FixedAssets.AsNoTracking()
                             join v in db.PaymentVouchers.AsNoTracking() on a.PVId equals v.PVId
                             where a.AssetId == assetId
                             select new { v.PVId, v.PVNumber }).FirstOrDefaultAsync();
        var entries = await (from l in db.JournalEntryLines.AsNoTracking()
                             join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                             join acc in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals acc.AccountId
                             where l.AssetId == assetId
                             orderby j.EntryDate, j.JEId, l.LineNumber
                             select new AssetEntryRow(j.JEId, j.JENumber, j.EntryDate, j.JEType, j.Status,
                                                      acc.AccountCode + " " + acc.AccountName, l.Currency.Trim(),
                                                      l.DebitAmount, l.CreditAmount)).ToListAsync();
        return new AssetLinks(voucher?.PVId, voucher?.PVNumber, entries);
    }

    public async Task<FixedAsset?> GetAssetAsync(int assetId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await LocationRules.CanViewAsync(db, "FA", assetId, userId)) return null;
        return await db.FixedAssets.AsNoTracking().FirstOrDefaultAsync(a => a.AssetId == assetId);
    }

    // ------------------------------------------------------------ Save and delete

    /// <summary>Creates or updates an asset. The asset tag is generated for a new asset.</summary>
    public async Task<(Result Result, int AssetId)> SaveAssetAsync(FixedAsset input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AssetRegister) is { } denied) return (denied, 0);
        var name = (input.AssetName ?? "").Trim();
        if (name.Length == 0) return (Result.Fail("The asset name is required."), 0);
        if (input.CategoryId <= 0) return (Result.Fail("Choose a category."), 0);
        if (input.PurchaseDate == default) return (Result.Fail("Enter the purchase date."), 0);

        var currency = (input.Currency ?? "").Trim().ToUpperInvariant();
        if (!CurrencyPattern().IsMatch(currency)) return (Result.Fail("The currency must be a 3-letter code such as USD."), 0);
        var rate = Math.Round(input.ExchangeRate, 6);
        if (rate <= 0) return (Result.Fail("The exchange rate must be greater than zero."), 0);
        if (input.Cost < 0) return (Result.Fail("The cost cannot be negative."), 0);
        if (input.SalvageValue < 0 || input.SalvageValue > input.Cost)
            return (Result.Fail("The salvage value must be between zero and the cost."), 0);
        if (input.UsefulLifeMonths is <= 0) return (Result.Fail("The useful life must be more than zero months."), 0);

        if (!Statuses.Contains(input.Status)) return (Result.Fail("Choose a valid status."), 0);
        if (!Conditions.Contains(input.Condition)) return (Result.Fail("Choose a valid condition."), 0);
        if (!Ownerships.Contains(input.OwnershipType)) return (Result.Fail("Choose a valid ownership."), 0);

        var gone = input.Status is "Disposed" or "Lost";
        if (gone && input.DisposalDate is null) return (Result.Fail("Enter the disposal date for a disposed or lost asset."), 0);
        if (input.DisposalDate is not null && input.DisposalDate < input.PurchaseDate)
            return (Result.Fail("The disposal date cannot be before the purchase date."), 0);
        if (input.BudgetLineId is not null && input.ProjectId is null)
            return (Result.Fail("Choose the project of the budget line."), 0);

        // A new asset gets its tag from the highest existing number; if two people save at the same
        // moment the unique index rejects one tag and we try again with the next number.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync();

            if (input.BudgetLineId is int budgetLineId
                && !await db.BudgetLines.AnyAsync(b => b.BudgetLineId == budgetLineId && b.ProjectId == input.ProjectId))
                return (Result.Fail("The budget line does not belong to the chosen project."), 0);

            var scope = await LocationRules.ScopeAsync(db, userId);
            if (!scope.Unlimited && scope.LocationId is null) return (Result.Fail(LocationRules.NoLocation), 0);

            FixedAsset entity;
            if (input.AssetId == 0)
            {
                entity = new FixedAsset { CreatedById = userId, AssetTag = await NextTagAsync(db) };
                db.FixedAssets.Add(entity);
            }
            else
            {
                var existing = await db.FixedAssets.FindAsync(input.AssetId);
                if (existing is null) return (Result.Fail("This asset no longer exists."), 0);
                if (!scope.Allows(existing.LocationId)) return (Result.Fail(LocationRules.Refused), 0);
                entity = existing;
                db.Entry(entity).Property(a => a.RowVersion).OriginalValue = input.RowVersion;
                entity.UpdatedAt = DateTime.Now;
            }

            entity.AssetName = name;
            entity.CategoryId = input.CategoryId;
            entity.SerialNumber = Clean(input.SerialNumber);
            entity.Brand = Clean(input.Brand);
            entity.PurchaseDate = input.PurchaseDate;
            entity.Cost = input.Cost;
            entity.Currency = currency;
            entity.ExchangeRate = rate;
            entity.SalvageValue = input.SalvageValue;
            entity.UsefulLifeMonths = input.UsefulLifeMonths;
            entity.SupplierId = input.SupplierId;
            entity.ProjectId = input.ProjectId;
            entity.BudgetLineId = input.BudgetLineId;
            entity.LocationId = scope.Unlimited ? input.LocationId : scope.LocationId;
            entity.CustodianId = input.CustodianId;
            entity.OwnershipType = input.OwnershipType;
            entity.Condition = input.Condition;
            entity.Status = input.Status;
            entity.DisposalDate = gone ? input.DisposalDate : null;
            entity.DisposalMethod = gone ? Clean(input.DisposalMethod) : null;
            entity.DisposalProceeds = gone ? input.DisposalProceeds : null;
            entity.DisposalNotes = gone ? Clean(input.DisposalNotes) : null;
            entity.Notes = Clean(input.Notes);

            var result = await db.TrySaveAsync();
            if (result.Ok) return (result, entity.AssetId);

            // Only a duplicate tag on a new asset is worth another attempt.
            var duplicate = result.Error!.StartsWith("A record with the same", StringComparison.Ordinal);
            if (input.AssetId != 0 || !duplicate) return (result, 0);
        }
        return (Result.Fail("Could not allocate an asset tag. Try again."), 0);
    }

    public async Task<Result> DeleteAssetAsync(int assetId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AssetRegister) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.FixedAssets.FindAsync(assetId);
        if (entity is null) return Result.Success();
        if (!await LocationRules.CanUseAsync(db, "FA", assetId, userId)) return Result.Fail(LocationRules.Refused);
        var entry = await (from l in db.JournalEntryLines.AsNoTracking()
                           join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                           where l.AssetId == assetId
                           select j.JENumber).FirstOrDefaultAsync();
        if (entry is not null)
            return Result.Fail($"This asset is in journal entry {entry}, so it cannot be deleted. Mark it disposed or lost instead.");

        var attachments = await db.Attachments.Where(a => a.AssetId == assetId).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        db.FixedAssets.Remove(entity);
        var result = await db.TrySaveAsync();
        if (result.Ok) foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    private static async Task<string> NextTagAsync(ErbDbContext db)
    {
        var prefix = $"FA-{DateTime.Now.Year}-";
        var tags = await db.FixedAssets.AsNoTracking()
            .Where(a => a.AssetTag.StartsWith(prefix))
            .Select(a => a.AssetTag)
            .ToListAsync();
        var max = tags
            .Select(t => int.TryParse(t.AsSpan(prefix.Length), out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------ Photos and documents

    public async Task<List<Attachment>> GetAttachmentsAsync(int assetId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await LocationRules.CanViewAsync(db, "FA", assetId, userId)) return new();
        return await db.Attachments.AsNoTracking()
            .Where(a => a.AssetId == assetId)
            .OrderBy(a => a.AttachmentId)
            .ToListAsync();
    }

    public async Task<Result> AddAttachmentAsync(int assetId, IBrowserFile file, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.FixedAssets.AnyAsync(a => a.AssetId == assetId)) return Result.Fail("This asset no longer exists.");
        if (!await LocationRules.CanUseAsync(db, "FA", assetId, userId)) return Result.Fail(LocationRules.Refused);
        if (await db.Attachments.CountAsync(a => a.AssetId == assetId) >= MaxFilesPerAsset)
            return Result.Fail($"An asset can have at most {MaxFilesPerAsset} files.");

        var (saved, path) = await files.SaveAsync($"assets/{assetId}", file);
        if (!saved.Ok) return saved;

        var fileName = Path.GetFileName(file.Name);
        db.Attachments.Add(new Attachment
        {
            AssetId = assetId,
            AttachmentType = FileStore.IsImage(fileName) ? "AssetPhoto" : "AssetDocument",
            FileName = fileName.Length > 260 ? fileName[^260..] : fileName,
            FilePath = path!,
            UploadedById = userId
        });
        var result = await db.TrySaveAsync();
        if (!result.Ok) await files.DeleteAsync(path!);
        return result;
    }

    public async Task<Result> DeleteAttachmentAsync(int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.Attachments.FirstOrDefaultAsync(a => a.AttachmentId == attachmentId && a.AssetId != null);
        if (row is null) return Result.Success();
        if (!await LocationRules.CanUseAsync(db, "FA", row.AssetId!.Value, userId)) return Result.Fail(LocationRules.Refused);
        var path = row.FilePath;
        db.Attachments.Remove(row);
        var result = await db.TrySaveAsync();
        if (result.Ok) await files.DeleteAsync(path);
        return result;
    }

    // ------------------------------------------------------------ CSV for the report

    public async Task<byte[]> BuildCsvAsync(AssetFilter filter, int userId)
    {
        var rows = await GetAssetsAsync(filter, userId);
        var baseCurrency = await GetBaseCurrencyAsync();
        var inv = CultureInfo.InvariantCulture;

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", new[]
        {
            "Asset tag", "Name", "Category", "Serial number", "Brand/model", "Purchase date", "Supplier",
            "Project", "Location", "Custodian", "Ownership", "Condition", "Status", "Disposal date",
            "Currency", "Cost", "Exchange rate", $"Cost ({baseCurrency})", "Useful life (months)",
            "Months in service", "Accumulated depreciation (estimate)", "Net book value (estimate)",
            $"Net book value ({baseCurrency})", "Photos"
        }));

        foreach (var a in rows)
        {
            sb.AppendLine(string.Join(",", new[]
            {
                Csv(a.AssetTag), Csv(a.AssetName), Csv(a.CategoryName), Csv(a.SerialNumber), Csv(a.Brand),
                Csv(a.PurchaseDate.ToString("yyyy-MM-dd", inv)), Csv(a.SupplierName), Csv(a.ProjectCode),
                Csv(a.LocationName), Csv(a.CustodianName), Csv(a.OwnershipType), Csv(a.Condition), Csv(a.Status),
                Csv(a.DisposalDate?.ToString("yyyy-MM-dd", inv)), Csv(a.Currency),
                a.Cost.ToString("0.00", inv), a.ExchangeRate.ToString("0.######", inv), a.CostBase.ToString("0.00", inv),
                a.UsefulLifeMonths?.ToString(inv) ?? "", a.MonthsInService.ToString(inv),
                a.AccumDepreciation.ToString("0.00", inv), a.NetBookValue.ToString("0.00", inv),
                a.NetBookValueBase.ToString("0.00", inv), a.PhotoCount.ToString(inv)
            }));
        }

        // The byte order mark makes Excel read Arabic text correctly.
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>Quotes a text cell; a leading = + - @ is neutralised so Excel does not run it as a formula.</summary>
    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

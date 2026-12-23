using System.Collections.Concurrent;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>A donor as the Donors page shows it.</summary>
public sealed class DonorRow
{
    public Donor Donor { get; set; } = null!;
    /// <summary>Projects, requests/orders and vouchers that use the donor; a donor in use cannot be deleted.</summary>
    public int Uses { get; set; }
}

/// <summary>A donor in a drop-down: id and name only (no logo).</summary>
public sealed record DonorOption(int Id, string Name, bool IsActive);

/// <summary>
/// Donors (alter_24): name and logo, kept by the main office. Projects have a donor; a purchase request, purchase order or
/// payment voucher has a donor too, which is taken from its budget lines' project when the preparer leaves it empty.
/// The donor's logo prints on the right of the document header.
/// </summary>
public sealed class DonorService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    public const int MaxLogoBytes = 500_000;
    public const int MaxNameLength = 200;

    /// <summary>Logos as data URIs, by donor; cleared when a donor is saved. Null = the donor has no logo.</summary>
    private static readonly ConcurrentDictionary<int, string?> LogoCache = new();

    public async Task<List<DonorRow>> GetRowsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var donors = await db.Donors.AsNoTracking().OrderBy(d => d.DonorName).ToListAsync();
        var projects = await db.Projects.AsNoTracking().Where(p => p.DonorId != null).GroupBy(p => p.DonorId!.Value)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var docs = await db.PurchaseDocuments.AsNoTracking().Where(p => p.DonorId != null).GroupBy(p => p.DonorId!.Value)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var vouchers = await db.PaymentVouchers.AsNoTracking().Where(p => p.DonorId != null).GroupBy(p => p.DonorId!.Value)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return donors.Select(d => new DonorRow
        {
            Donor = d,
            Uses = projects.GetValueOrDefault(d.DonorId) + docs.GetValueOrDefault(d.DonorId) + vouchers.GetValueOrDefault(d.DonorId)
        }).ToList();
    }

    /// <summary>Donors to choose from: the active ones, plus <paramref name="includeId"/> (the one already on the record).</summary>
    public async Task<List<DonorOption>> GetOptionsAsync(int? includeId = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Donors.AsNoTracking().Where(d => d.IsActive || d.DonorId == includeId).OrderBy(d => d.DonorName)
            .Select(d => new DonorOption(d.DonorId, d.DonorName, d.IsActive)).ToListAsync();
    }

    /// <summary>The donor's logo as a data URI for an img tag; null when there is no donor or no logo.</summary>
    public async Task<string?> GetLogoAsync(int? donorId)
    {
        if (donorId is not int id) return null;
        if (LogoCache.TryGetValue(id, out var cached)) return cached;
        await using var db = await factory.CreateDbContextAsync();
        var logo = await db.Donors.AsNoTracking().Where(d => d.DonorId == id)
            .Select(d => new { d.LogoImage, d.LogoContentType }).FirstOrDefaultAsync();
        var uri = logo?.LogoImage is { Length: > 0 } bytes
            ? $"data:{logo.LogoContentType ?? "image/png"};base64,{Convert.ToBase64String(bytes)}"
            : null;
        LogoCache[id] = uri;
        return uri;
    }

    public async Task<string?> GetNameAsync(int? donorId)
    {
        if (donorId is not int id) return null;
        await using var db = await factory.CreateDbContextAsync();
        return await db.Donors.AsNoTracking().Where(d => d.DonorId == id).Select(d => d.DonorName).FirstOrDefaultAsync();
    }

    /// <summary>The kind of image from its first bytes: image/png, image/jpeg, or null for anything else.</summary>
    public static string? ImageType(byte[] bytes) =>
        bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47 ? "image/png"
        : bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF ? "image/jpeg"
        : null;

    /// <summary>
    /// Saves a donor (main office only). <paramref name="logoChanged"/>: the logo was replaced or removed on the page.
    /// A renamed donor's name is copied to its projects' donor text.
    /// </summary>
    public async Task<Result> SaveAsync(Donor input, bool logoChanged, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Donors) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        var name = (input.DonorName ?? "").Trim();
        if (name.Length == 0) return Result.Fail("Enter the donor's name.");
        if (name.Length > MaxNameLength) return Result.Fail($"The donor's name can have at most {MaxNameLength} characters.");
        if (await db.Donors.AnyAsync(d => d.DonorName == name && d.DonorId != input.DonorId))
            return Result.Fail($"A donor named \"{name}\" already exists.");
        string? type = null;
        if (logoChanged && input.LogoImage is { Length: > 0 } logo)
        {
            if (logo.Length > MaxLogoBytes) return Result.Fail("The logo must be under 500 KB.");
            type = ImageType(logo);
            if (type is null) return Result.Fail("The logo must be a PNG or JPG picture.");
        }

        Donor entity;
        if (input.DonorId == 0)
        {
            entity = new Donor();
            db.Donors.Add(entity);
        }
        else
        {
            var found = await db.Donors.FirstOrDefaultAsync(d => d.DonorId == input.DonorId);
            if (found is null) return Result.Fail("This donor no longer exists.");
            entity = found;
            db.Entry(entity).Property(d => d.RowVersion).OriginalValue = input.RowVersion;
        }
        var renamed = entity.DonorId != 0 && entity.DonorName != name;
        entity.DonorName = name;
        entity.IsActive = input.IsActive;
        if (logoChanged)
        {
            entity.LogoImage = input.LogoImage is { Length: > 0 } ? input.LogoImage : null;
            entity.LogoContentType = entity.LogoImage is null ? null : type;
        }
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        if (renamed)
            await db.Projects.Where(p => p.DonorId == entity.DonorId).ExecuteUpdateAsync(s => s.SetProperty(p => p.DonorName, name));
        LogoCache.TryRemove(entity.DonorId, out _);
        return result;
    }

    public async Task<Result> DeleteAsync(int donorId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.Donors) is { } denied) return denied;
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return blocked;
        if (await db.Projects.AnyAsync(p => p.DonorId == donorId) || await db.PurchaseDocuments.AnyAsync(p => p.DonorId == donorId)
            || await db.PaymentVouchers.AnyAsync(p => p.DonorId == donorId))
            return Result.Fail("This donor is used by projects or documents, so it cannot be deleted. Make it inactive instead.");
        await db.Donors.Where(d => d.DonorId == donorId).ExecuteDeleteAsync();
        LogoCache.TryRemove(donorId, out _);
        return Result.Success();
    }

    // ------------------------------------------------------------ the donor of a document

    /// <summary>
    /// The donor of these budget lines: the donor of their projects when they all have the same one; otherwise null.
    /// </summary>
    public static async Task<int?> OfBudgetLinesAsync(ErbDbContext db, IEnumerable<int> budgetLineIds)
    {
        var ids = budgetLineIds.Distinct().ToList();
        if (ids.Count == 0) return null;
        var donors = await (from b in db.BudgetLines.AsNoTracking()
                            join p in db.Projects.AsNoTracking() on b.ProjectId equals p.ProjectId
                            where ids.Contains(b.BudgetLineId)
                            select p.DonorId).Distinct().ToListAsync();
        return donors.Count == 1 ? donors[0] : null;
    }

    /// <summary>Checks a donor chosen on a document: null when it is fine (or none was chosen), otherwise the problem.</summary>
    public static async Task<string?> CheckChosenAsync(ErbDbContext db, int? donorId, int? currentDonorId)
    {
        if (donorId is not int id) return null;
        var donor = await db.Donors.AsNoTracking().Where(d => d.DonorId == id).Select(d => new { d.IsActive }).FirstOrDefaultAsync();
        if (donor is null) return "The donor no longer exists.";
        if (!donor.IsActive && id != currentDonorId) return "This donor is no longer active. Choose another one.";
        return null;
    }
}

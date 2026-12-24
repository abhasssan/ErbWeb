using System.Globalization;
using System.Text.RegularExpressions;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>One line of a manual journal entry as edited on the page. Base amounts are worked out on save.</summary>
public sealed class JeLineEdit
{
    public int AccountId { get; set; }
    public int? ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public string? Description { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; } = 1m;
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    /// <summary>The office of the line; null = main office. Set by the service for a branch cash account.</summary>
    public int? LocationId { get; set; }
}

/// <summary>A manual journal entry (Manual, Adjusting, Depreciation, StockAdjustment or Opening) as edited on the page.</summary>
public sealed class JeEdit
{
    public int JEId { get; set; }
    public DateOnly EntryDate { get; set; }
    public string JEType { get; set; } = "Manual";
    public string? Description { get; set; }
    public DateOnly? AutoReverseDate { get; set; }
    public byte[]? RowVersion { get; set; }
    public List<JeLineEdit> Lines { get; set; } = new();
}

public sealed record JeFilter(string? Status = null, string? Type = null, DateOnly? From = null, DateOnly? To = null, string? Search = null);

public sealed record JeListRow(int JEId, string JENumber, DateOnly EntryDate, string JEType, string? Description,
                               string Status, decimal TotalDebit, string CreatedBy, string? PostedBy);

/// <summary>A journal entry with the names the detail page shows.</summary>
public sealed class JeDetail
{
    public JournalEntry Entry { get; set; } = null!;
    public List<JournalEntryLine> Lines { get; set; } = new();
    public string CreatedBy { get; set; } = "";
    public string? PostedBy { get; set; }
    public string? VoucherNumber { get; set; }
    public int? SettlementId { get; set; }
    public string? SettlementNumber { get; set; }
    public int? ReversalOfId { get; set; }
    public string? ReversalOfNumber { get; set; }
    public int? ReversedById { get; set; }
    public string? ReversedByNumber { get; set; }
}

/// <summary>A paid voucher and the state of its journal entry.</summary>
public sealed record VoucherQueueRow(int PVId, string PVNumber, string SourceType, string Payee, DateOnly PaidOn,
                                     string? PaymentMethod, string Currency, decimal Amount,
                                     int? JEId, string? JENumber, string? JEStatus);

/// <summary>
/// Chart of accounts, accounting settings and journal entries (cash basis).
/// A paid payment voucher becomes a journal entry draft; a different person then posts it.
/// Posted entries are never edited: they are reversed by a new entry.
/// </summary>
public sealed partial class AccountingService(IDbContextFactory<ErbDbContext> factory, PageAccess pages)
{
    public static readonly string[] AccountTypes = ["Asset", "Liability", "NetAssets", "Income", "Expense"];
    public static readonly string[] FunctionalClasses = ["Programme", "ManagementGeneral", "Fundraising"];
    public static readonly string[] ManualTypes = ["Manual", "Adjusting", "Depreciation", "StockAdjustment", "Opening"];
    public static readonly string[] PaymentMethods = ["BankTransfer", "Cheque", "Cash", "MobileMoney"];

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    // ============================================================ Chart of accounts

    /// <summary>Shared setup is changed by the main office only (see LocationRules).</summary>
    private async Task<Result?> SetupBlockedAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await LocationRules.SetupBlockedAsync(db, userId);
    }

    public async Task<List<ChartOfAccount>> GetAccountsAsync(bool includeInactive = true)
    {
        await using var db = await factory.CreateDbContextAsync();
        var query = db.ChartOfAccounts.AsNoTracking();
        if (!includeInactive) query = query.Where(a => a.IsActive);
        return await query.OrderBy(a => a.AccountCode).ToListAsync();
    }

    public async Task<Result> SaveAccountAsync(ChartOfAccount input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ChartOfAccounts) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        var code = (input.AccountCode ?? "").Trim().ToUpperInvariant();
        var name = (input.AccountName ?? "").Trim();
        if (code.Length == 0 || name.Length == 0) return Result.Fail("The account code and name are required.");
        if (code.Length > 20) return Result.Fail("The account code can have at most 20 characters.");
        if (!AccountTypes.Contains(input.AccountType)) return Result.Fail("Choose an account type.");

        string? functionalClass = null;
        if (input.AccountType == "Expense")
        {
            if (!FunctionalClasses.Contains(input.FunctionalClass ?? ""))
                return Result.Fail("An expense account needs a functional class (Programme, Management and general, or Fundraising).");
            functionalClass = input.FunctionalClass;
        }

        await using var db = await factory.CreateDbContextAsync();

        if (input.ParentAccountId is int parentId)
        {
            if (parentId == input.AccountId) return Result.Fail("An account cannot be its own parent.");
            var parent = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == parentId);
            if (parent is null) return Result.Fail("The parent account no longer exists.");
            if (parent.IsPostable) return Result.Fail("The parent must be a header account (one that takes no entries).");
            if (parent.AccountType != input.AccountType) return Result.Fail("The parent account must be of the same type.");

            // walk up from the parent: the account being edited must not appear above it
            var cursor = parent.ParentAccountId;
            var guard = 0;
            while (cursor is int up && guard++ < 50)
            {
                if (up == input.AccountId) return Result.Fail("That parent would put the account under itself.");
                cursor = await db.ChartOfAccounts.AsNoTracking().Where(a => a.AccountId == up).Select(a => a.ParentAccountId).FirstOrDefaultAsync();
            }
        }

        ChartOfAccount entity;
        if (input.AccountId == 0)
        {
            entity = new ChartOfAccount();
            db.ChartOfAccounts.Add(entity);
        }
        else
        {
            var existing = await db.ChartOfAccounts.FindAsync(input.AccountId);
            if (existing is null) return Result.Fail("This account no longer exists.");
            entity = existing;
            db.Entry(entity).Property(a => a.RowVersion).OriginalValue = input.RowVersion!;

            var used = await IsAccountUsedAsync(db, entity.AccountId);
            if (used is not null && entity.AccountType != input.AccountType)
                return Result.Fail($"The type cannot change because the account is used ({used}).");
            if (used is not null && entity.IsPostable && !input.IsPostable)
                return Result.Fail($"The account cannot become a header because it is used ({used}).");
            if (input.IsPostable && await db.ChartOfAccounts.AnyAsync(a => a.ParentAccountId == entity.AccountId))
                return Result.Fail("This account has accounts under it, so it must stay a header account.");
            if (entity.AccountType != input.AccountType
                && await db.ChartOfAccounts.AnyAsync(a => a.ParentAccountId == entity.AccountId))
                return Result.Fail("Move or delete the accounts under this one before changing its type.");
            if (!input.IsActive && entity.IsActive)
            {
                var inSettings = await IsInSettingsAsync(db, entity.AccountId);
                if (inSettings) return Result.Fail("The account is used in the accounting settings, so it cannot be deactivated.");
            }
        }

        entity.AccountCode = code;
        entity.AccountName = name;
        entity.AccountNameAr = string.IsNullOrWhiteSpace(input.AccountNameAr) ? null : input.AccountNameAr.Trim();
        entity.AccountType = input.AccountType;
        entity.ParentAccountId = input.ParentAccountId;
        entity.IsPostable = input.IsPostable;
        entity.FunctionalClass = functionalClass;
        entity.IsActive = input.IsActive;
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteAccountAsync(int accountId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.ChartOfAccounts) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.ChartOfAccounts.FindAsync(accountId);
        if (entity is null) return Result.Success();

        if (await db.ChartOfAccounts.AnyAsync(a => a.ParentAccountId == accountId))
            return Result.Fail("This account has accounts under it. Move or delete them first.");
        var used = await IsAccountUsedAsync(db, accountId);
        if (used is not null) return Result.Fail($"The account is used ({used}). Deactivate it instead of deleting it.");

        db.ChartOfAccounts.Remove(entity);
        return await db.TrySaveAsync();
    }

    /// <summary>Describes where an account is used, or null when it is not used anywhere.</summary>
    private static async Task<string?> IsAccountUsedAsync(ErbDbContext db, int accountId)
    {
        if (await db.JournalEntryLines.AnyAsync(l => l.AccountId == accountId)) return "it has journal entries";
        if (await db.BudgetLines.AnyAsync(b => b.AccountId == accountId)) return "a budget line is booked to it";
        if (await db.PaymentAccounts.AnyAsync(p => p.AccountId == accountId)) return "a payment method uses it";
        if (await IsInSettingsAsync(db, accountId)) return "the accounting settings use it";
        if (await db.AssetCategories.AnyAsync(c => c.AssetAccountId == accountId || c.AccumDepAccountId == accountId
                                                   || c.DepExpenseAccountId == accountId))
            return "an asset category uses it";
        return null;
    }

    // ============================================================ Accounts of the asset categories (alter_25)

    /// <summary>All asset categories with their accounts, for Accounting settings.</summary>
    public async Task<List<AssetCategory>> GetAssetCategoriesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AssetCategories.AsNoTracking().OrderBy(c => c.CategoryName).ToListAsync();
    }

    /// <summary>Saves the three accounts of an asset category: asset, accumulated depreciation and depreciation expense.</summary>
    public async Task<Result> SaveAssetCategoryAccountsAsync(int categoryId, int? assetAccountId, int? accumAccountId, int? expenseAccountId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AccountingSettings) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var category = await db.AssetCategories.FirstOrDefaultAsync(c => c.CategoryId == categoryId);
        if (category is null) return Result.Fail("This asset category no longer exists.");

        async Task<string?> CheckAsync(int? accountId, string type, string label)
        {
            if (accountId is not int id) return null;
            var account = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == id);
            return account is null || account.AccountType != type || !account.IsPostable || !account.IsActive
                ? $"{label} must be an active {type.ToLowerInvariant()} account that takes entries."
                : null;
        }
        var error = await CheckAsync(assetAccountId, "Asset", "The asset account")
                    ?? await CheckAsync(accumAccountId, "Asset", "The accumulated depreciation account")
                    ?? await CheckAsync(expenseAccountId, "Expense", "The depreciation expense account");
        if (error is not null) return Result.Fail(error);
        if (assetAccountId is not null && assetAccountId == accumAccountId)
            return Result.Fail("The asset account and the accumulated depreciation account must be different.");

        category.AssetAccountId = assetAccountId;
        category.AccumDepAccountId = accumAccountId;
        category.DepExpenseAccountId = expenseAccountId;
        return await db.TrySaveAsync();
    }

    private static Task<bool> IsInSettingsAsync(ErbDbContext db, int accountId) =>
        db.AccountingSettings.AnyAsync(s => s.AdvancesAccountId == accountId || s.WithholdingTaxAccountId == accountId
                                            || s.FxGainAccountId == accountId || s.FxLossAccountId == accountId);

    // ============================================================ Accounting settings

    public async Task<AccountingSetting?> GetSettingsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AccountingSettings.AsNoTracking().FirstOrDefaultAsync();
    }

    public async Task<Result> SaveSettingsAsync(AccountingSetting input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AccountingSettings) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        var currency = (input.BaseCurrency ?? "").Trim().ToUpperInvariant();
        if (!CurrencyPattern().IsMatch(currency)) return Result.Fail("The base currency must be a 3-letter code such as USD.");

        await using var db = await factory.CreateDbContextAsync();
        var entity = await db.AccountingSettings.FirstOrDefaultAsync();
        if (entity is null) return Result.Fail("The accounting settings row is missing. Run the database script again.");

        if (!string.Equals(entity.BaseCurrency?.Trim(), currency, StringComparison.OrdinalIgnoreCase)
            && await db.JournalEntries.AnyAsync())
            return Result.Fail("The base currency cannot change once journal entries exist.");

        async Task<string?> CheckAsync(int? accountId, string type, string label)
        {
            if (accountId is not int id) return null;
            var account = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == id);
            return account is null || account.AccountType != type || !account.IsPostable || !account.IsActive
                ? $"{label} must be an active {type.ToLowerInvariant()} account that takes entries."
                : null;
        }

        var error = await CheckAsync(input.AdvancesAccountId, "Asset", "The advances account")
                    ?? await CheckAsync(input.WithholdingTaxAccountId, "Liability", "The withholding tax account")
                    ?? await CheckAsync(input.FxGainAccountId, "Income", "The exchange gain account")
                    ?? await CheckAsync(input.FxLossAccountId, "Expense", "The exchange loss account");
        if (error is not null) return Result.Fail(error);

        entity.BaseCurrency = currency;
        entity.AdvancesAccountId = input.AdvancesAccountId;
        entity.WithholdingTaxAccountId = input.WithholdingTaxAccountId;
        entity.FxGainAccountId = input.FxGainAccountId;
        entity.FxLossAccountId = input.FxLossAccountId;
        entity.RequireSeparatePoster = input.RequireSeparatePoster;
        return await db.TrySaveAsync();
    }

    public async Task<List<PaymentAccount>> GetPaymentAccountsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.PaymentAccounts.AsNoTracking().OrderBy(p => p.PaymentMethod).ThenBy(p => p.Currency).ToListAsync();
    }

    /// <summary>
    /// <paramref name="officeId"/> makes the row a branch cash box (Cash only); null is the main office's cash, or the
    /// shared account of the other methods.
    /// </summary>
    public async Task<Result> AddPaymentAccountAsync(string method, string currency, int accountId, int? officeId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AccountingSettings) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        currency = (currency ?? "").Trim().ToUpperInvariant();
        if (!PaymentMethods.Contains(method)) return Result.Fail("Choose a payment method.");
        if (!CurrencyPattern().IsMatch(currency)) return Result.Fail("The currency must be a 3-letter code such as USD.");

        await using var db = await factory.CreateDbContextAsync();
        var account = await db.ChartOfAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountId == accountId);
        if (account is null || account.AccountType != "Asset" || !account.IsPostable || !account.IsActive)
            return Result.Fail("Choose an active asset account (cash or bank) that takes entries.");
        if (officeId is int branch)
        {
            if (method != CashBoxes.Method) return Result.Fail("Only a Cash account can belong to a branch. Bank, cheque and mobile money accounts are shared.");
            if (!await db.Locations.AnyAsync(l => l.LocationId == branch && !l.IsMainOffice))
                return Result.Fail("Choose a branch. The main office's cash is the Cash row with no branch.");
            // the cash report of a box is the balance of its account, so nothing else may use that account
            if (await db.PaymentAccounts.AnyAsync(p => p.AccountId == accountId && p.LocationId != branch))
                return Result.Fail("This account is already used by the main office, a shared payment method or another branch. Each branch needs its own cash account.");
            if (await IsInSettingsAsync(db, accountId)) return Result.Fail("The accounting settings use this account. A branch needs its own cash account.");
            if (!await IsUnderCashAndBankAsync(db, account))
                return Result.Fail($"Put the branch cash account under {FinanceReportService.CashAndBankParentCode} Cash and Bank in the chart of accounts first.");
            // earlier lines in the same currency count as the box's history; other currencies would be left out of its report
            var covered = await db.PaymentAccounts.Where(p => p.AccountId == accountId && p.LocationId == branch).Select(p => p.Currency).ToListAsync();
            covered.Add(currency);
            var used = await db.JournalEntryLines.Where(l => l.AccountId == accountId).Select(l => l.Currency).Distinct().ToListAsync();
            if (used.Any(u => !covered.Any(c => c.Trim() == u.Trim())))
                return Result.Fail("This account already has journal lines in another currency. Use a new cash account for the branch.");
        }
        else if (await db.PaymentAccounts.AnyAsync(p => p.AccountId == accountId && p.LocationId != null))
            return Result.Fail("This account is a branch cash box. Choose another account.");

        var same = db.PaymentAccounts.Where(p => p.PaymentMethod == method && p.Currency == currency);
        same = officeId is int office ? same.Where(p => p.LocationId == office) : same.Where(p => p.LocationId == null);
        if (await same.AnyAsync())
            return Result.Fail("This payment method, currency and office already have an account.");

        db.PaymentAccounts.Add(new PaymentAccount { PaymentMethod = method, Currency = currency, AccountId = accountId, LocationId = officeId });
        return await db.TrySaveAsync();
    }

    /// <summary>True when the account is under Cash and Bank, or the chart has no such parent account.</summary>
    private static async Task<bool> IsUnderCashAndBankAsync(ErbDbContext db, ChartOfAccount account)
    {
        var parents = await db.ChartOfAccounts.AsNoTracking()
            .Select(a => new { a.AccountId, a.AccountCode, a.ParentAccountId }).ToListAsync();
        var cash = parents.FirstOrDefault(a => a.AccountCode.Trim() == FinanceReportService.CashAndBankParentCode);
        if (cash is null) return true;
        var byId = parents.ToDictionary(a => a.AccountId);
        var cursor = account.ParentAccountId;
        for (var guard = 0; cursor is int up && guard < 50; guard++)
        {
            if (up == cash.AccountId) return true;
            cursor = byId.GetValueOrDefault(up)?.ParentAccountId;
        }
        return false;
    }

    public async Task<Result> DeletePaymentAccountAsync(int paymentAccountId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.AccountingSettings) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var row = await db.PaymentAccounts.FindAsync(paymentAccountId);
        if (row is null) return Result.Success();
        if (row.LocationId is int branch)
        {
            // a cash box can be removed only when it is empty, so no branch cash drops out of the reports
            var lines = db.JournalEntryLines.Where(l => l.AccountId == row.AccountId && l.Currency == row.Currency);
            if (await lines.AnyAsync(l => l.JE.Status == "Draft"))
                return Result.Fail("A draft journal entry uses this cash box. Post or delete it first.");
            var balance = await lines.SumAsync(l => (decimal?)(l.DebitAmount - l.CreditAmount)) ?? 0m;
            if (balance != 0m)
                return Result.Fail($"This cash box still has {balance:N2} {row.Currency.Trim()}. Move it to another account with a journal entry first.");
            if ((await OfficeReportService.PendingCashAsync(db, branch, row.Currency.Trim())).Count > 0)
                return Result.Fail("Cash payments or refunds of this cash box are not posted to the journal yet. Post them first.");
        }
        db.PaymentAccounts.Remove(row);
        return await db.TrySaveAsync();
    }

    // ============================================================ Journal entries: reading

    public async Task<List<JeListRow>> GetEntriesAsync(JeFilter filter)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<JournalEntry> query = db.JournalEntries.AsNoTracking();
        if (!string.IsNullOrEmpty(filter.Status)) query = query.Where(j => j.Status == filter.Status);
        if (!string.IsNullOrEmpty(filter.Type)) query = query.Where(j => j.JEType == filter.Type);
        if (filter.From is DateOnly from) query = query.Where(j => j.EntryDate >= from);
        if (filter.To is DateOnly to) query = query.Where(j => j.EntryDate <= to);

        var rows = await query
            .OrderByDescending(j => j.EntryDate).ThenByDescending(j => j.JEId)
            .Select(j => new
            {
                j.JEId, j.JENumber, j.EntryDate, j.JEType, j.Description, j.Status, j.CreatedById, j.PostedById,
                Total = db.JournalEntryLines.Where(l => l.JEId == j.JEId).Sum(l => (decimal?)l.DebitBase) ?? 0m
            })
            .ToListAsync();

        var names = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        string Name(int? id) => id is int i && names.TryGetValue(i, out var n) ? n : "";

        var result = rows.Select(r => new JeListRow(r.JEId, r.JENumber, r.EntryDate, r.JEType, r.Description, r.Status,
                                                    r.Total, Name(r.CreatedById), r.PostedById is null ? null : Name(r.PostedById))).ToList();

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var text = filter.Search.Trim();
            result = result.Where(r => r.JENumber.Contains(text, StringComparison.OrdinalIgnoreCase)
                                       || (r.Description?.Contains(text, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();
        }
        return result;
    }

    public async Task<JeDetail?> GetEntryAsync(int jeId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var entry = await db.JournalEntries.AsNoTracking().FirstOrDefaultAsync(j => j.JEId == jeId);
        if (entry is null) return null;

        var detail = new JeDetail
        {
            Entry = entry,
            Lines = await db.JournalEntryLines.AsNoTracking().Where(l => l.JEId == jeId).OrderBy(l => l.LineNumber).ToListAsync()
        };

        async Task<string> UserName(int id) =>
            await db.Users.AsNoTracking().Where(u => u.UserId == id).Select(u => u.FullName).FirstOrDefaultAsync() ?? "";
        detail.CreatedBy = await UserName(entry.CreatedById);
        if (entry.PostedById is int postedBy) detail.PostedBy = await UserName(postedBy);

        if (entry.PVId is int pvId)
            detail.VoucherNumber = await db.PaymentVouchers.AsNoTracking().Where(p => p.PVId == pvId).Select(p => p.PVNumber).FirstOrDefaultAsync();
        if (entry.SettlementId is int settlementId)
        {
            detail.SettlementId = settlementId;
            detail.SettlementNumber = await db.AdvanceSettlements.AsNoTracking().Where(x => x.SettlementId == settlementId).Select(x => x.SettlementNumber).FirstOrDefaultAsync();
        }
        if (entry.ReversalOfJEId is int originalId)
        {
            detail.ReversalOfId = originalId;
            detail.ReversalOfNumber = await db.JournalEntries.AsNoTracking().Where(j => j.JEId == originalId).Select(j => j.JENumber).FirstOrDefaultAsync();
        }
        var reversal = await db.JournalEntries.AsNoTracking().Where(j => j.ReversalOfJEId == jeId)
            .Select(j => new { j.JEId, j.JENumber }).FirstOrDefaultAsync();
        if (reversal is not null) { detail.ReversedById = reversal.JEId; detail.ReversedByNumber = reversal.JENumber; }
        return detail;
    }

    // ============================================================ Journal entries: manual drafts

    public async Task<(Result Result, int JEId)> SaveDraftAsync(JeEdit input, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.JournalEntries) is { } denied) return (denied, 0);
        if (await SetupBlockedAsync(userId) is { } blocked) return (blocked, 0);
        if (!ManualTypes.Contains(input.JEType)) return (Result.Fail("Choose an entry type."), 0);
        if (input.EntryDate == default) return (Result.Fail("Enter the entry date."), 0);
        if (input.AutoReverseDate is DateOnly auto && auto <= input.EntryDate)
            return (Result.Fail("The automatic reversal date must be after the entry date."), 0);
        if (input.Lines.Count == 0) return (Result.Fail("Add at least one line."), 0);

        await using (var check = await factory.CreateDbContextAsync())
        {
            var error = await ValidateLinesAsync(check, input.Lines);
            if (error is not null) return (Result.Fail(error), 0);
        }

        JournalEntry Make(string number) => new()
        {
            JENumber = number,
            EntryDate = input.EntryDate,
            JEType = input.JEType,
            Description = Clean(input.Description),
            AutoReverseDate = input.AutoReverseDate,
            Status = "Draft",
            CreatedById = userId
        };
        List<JournalEntryLine> MakeLines() => input.Lines.Select((l, i) => ToLine(l, i + 1)).ToList();

        if (input.JEId == 0) return await InsertEntryAsync(Make, MakeLines);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var entry = await db.JournalEntries.FirstOrDefaultAsync(j => j.JEId == input.JEId);
        if (entry is null) return (Result.Fail("This journal entry no longer exists."), 0);
        if (entry.Status != "Draft") return (Result.Fail("Only a draft can be edited. Reverse a posted entry instead."), 0);
        if (entry.JEType is "Payment" or "Settlement" or "Reversal")
            return (Result.Fail("The amounts of an entry made from a voucher or a settlement, or a reversal, cannot be edited. Delete the draft and create it again."), 0);
        if (await IsSalaryEntryAsync(db, entry.JEId))
            return (Result.Fail("This entry was made from charged salaries and cannot be edited. Delete the draft and create it again on Project salary costs."), 0);

        db.Entry(entry).Property(j => j.RowVersion).OriginalValue = input.RowVersion!;
        entry.EntryDate = input.EntryDate;
        entry.JEType = input.JEType;
        entry.Description = Clean(input.Description);
        entry.AutoReverseDate = input.AutoReverseDate;
        entry.UpdatedAt = DateTime.Now;
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        // two steps so the old numbers are free before the new lines are inserted
        db.JournalEntryLines.RemoveRange(await db.JournalEntryLines.Where(l => l.JEId == entry.JEId).ToListAsync());
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        var lines = MakeLines();
        foreach (var l in lines) l.JEId = entry.JEId;
        db.JournalEntryLines.AddRange(lines);
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);

        await tx.CommitAsync();
        return (Result.Success(), entry.JEId);
    }

    public async Task<Result> DeleteDraftAsync(int jeId, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.JournalEntries) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entry = await db.JournalEntries.FirstOrDefaultAsync(j => j.JEId == jeId);
        if (entry is null) return Result.Success();
        if (entry.Status != "Draft") return Result.Fail("Only a draft can be deleted. Reverse a posted entry instead.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (await IsSalaryEntryAsync(db, jeId))   // the charges can get a new entry afterwards
            await db.HrSalaryCharges.Where(c => c.JEId == jeId).ExecuteUpdateAsync(s => s.SetProperty(c => c.JEId, (int?)null));
        db.JournalEntries.Remove(entry);   // its lines are removed by the database
        var deleted = await db.TrySaveAsync();
        if (deleted.Ok) await tx.CommitAsync();
        return deleted;
    }

    private static JournalEntryLine ToLine(JeLineEdit l, int number)
    {
        var currency = l.Currency.Trim().ToUpperInvariant();
        var rate = Math.Round(l.ExchangeRate, 6);
        return new JournalEntryLine
        {
            LineNumber = number,
            AccountId = l.AccountId,
            ProjectId = l.ProjectId,
            BudgetLineId = l.BudgetLineId,
            Description = Clean(l.Description),
            Currency = currency,
            ExchangeRate = rate,
            DebitAmount = l.Debit,
            CreditAmount = l.Credit,
            DebitBase = l.Debit > 0 ? Round2(l.Debit * rate) : 0m,
            CreditBase = l.Credit > 0 ? Round2(l.Credit * rate) : 0m,
            LocationId = l.LocationId
        };
    }

    private static async Task<string?> ValidateLinesAsync(ErbDbContext db, List<JeLineEdit> lines)
    {
        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var accounts = await db.ChartOfAccounts.AsNoTracking().Where(a => accountIds.Contains(a.AccountId)).ToDictionaryAsync(a => a.AccountId);
        var boxes = await db.PaymentAccounts.AsNoTracking().Where(p => p.LocationId != null).ToListAsync();
        var mainIds = await Offices.MainIdsAsync(db);
        var offices = await Offices.NamesAsync(db);

        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var n = $"Line {i + 1}: ";
            if (!accounts.TryGetValue(l.AccountId, out var account)) return n + "choose an account.";
            if (!account.IsPostable || !account.IsActive) return n + $"account {account.AccountCode} does not take entries or is inactive.";
            if (l.Debit < 0 || l.Credit < 0) return n + "amounts cannot be negative.";
            if ((l.Debit > 0) == (l.Credit > 0)) return n + "enter either a debit or a credit amount, not both and not neither.";
            if (!CurrencyPattern().IsMatch((l.Currency ?? "").Trim().ToUpperInvariant())) return n + "the currency must be a 3-letter code.";
            if (Math.Round(l.ExchangeRate, 6) <= 0) return n + "the exchange rate must be greater than zero.";
            if (l.BudgetLineId is not null && l.ProjectId is null) return n + "choose the project of the budget line.";
            var amountBase = l.Debit > 0 ? Round2(l.Debit * Math.Round(l.ExchangeRate, 6)) : Round2(l.Credit * Math.Round(l.ExchangeRate, 6));
            if (amountBase <= 0) return n + "the amount in the base currency rounds to zero.";
            if (l.BudgetLineId is int budgetLineId
                && !await db.BudgetLines.AnyAsync(b => b.BudgetLineId == budgetLineId && b.ProjectId == l.ProjectId))
                return n + "the budget line does not belong to the chosen project.";

            // a line on a branch cash box always belongs to that branch; other lines have the office that was chosen
            var mine = boxes.Where(b => b.AccountId == l.AccountId).ToList();
            if (mine.Count > 0)
            {
                if (!mine.Any(b => b.Currency.Trim() == l.Currency.Trim().ToUpperInvariant()))
                    return n + $"account {account.AccountCode} is a branch cash box in {string.Join(", ", mine.Select(b => b.Currency.Trim()))} only.";
                l.LocationId = mine[0].LocationId;
            }
            else
            {
                l.LocationId = Offices.Stored(l.LocationId, mainIds);
                if (l.LocationId is int officeId && !offices.ContainsKey(officeId)) return n + "that office no longer exists.";
            }
        }
        return null;
    }

    // ============================================================ Journal entries: posting and reversing

    public async Task<Result> PostAsync(int jeId, int userId, byte[]? rowVersion = null)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.JournalEntries) is { } denied) return denied;
        if (await SetupBlockedAsync(userId) is { } blocked) return blocked;
        await using var db = await factory.CreateDbContextAsync();
        var entry = await db.JournalEntries.FirstOrDefaultAsync(j => j.JEId == jeId);
        if (entry is null) return Result.Fail("This journal entry no longer exists.");
        if (rowVersion is not null) db.Entry(entry).Property(j => j.RowVersion).OriginalValue = rowVersion;
        if (entry.Status != "Draft") return Result.Fail("Only a draft can be posted.");

        var settings = await db.AccountingSettings.AsNoTracking().FirstOrDefaultAsync();
        if (settings is { RequireSeparatePoster: true } && entry.CreatedById == userId)
            return Result.Fail("A different person must post this entry: you prepared it.");

        var lines = await db.JournalEntryLines.AsNoTracking().Where(l => l.JEId == jeId).ToListAsync();
        if (lines.Count < 2) return Result.Fail("An entry needs at least two lines.");
        var difference = lines.Sum(l => l.DebitBase) - lines.Sum(l => l.CreditBase);
        if (difference != 0) return Result.Fail($"The entry is not balanced: debit minus credit is {difference:N2}.");

        var accountIds = lines.Select(l => l.AccountId).Distinct().ToList();
        var bad = await db.ChartOfAccounts.AsNoTracking()
            .Where(a => accountIds.Contains(a.AccountId) && (!a.IsActive || !a.IsPostable))
            .Select(a => a.AccountCode).ToListAsync();
        if (bad.Count > 0) return Result.Fail($"These accounts no longer take entries: {string.Join(", ", bad)}.");

        if (ManualTypes.Contains(entry.JEType))
        {
            // a draft saved before an account became a branch cash box must be saved again, to give its lines the branch
            var boxes = await db.PaymentAccounts.AsNoTracking().Where(p => p.LocationId != null && accountIds.Contains(p.AccountId)).ToListAsync();
            if (lines.Any(l => boxes.Any(b => b.AccountId == l.AccountId)
                               && !boxes.Any(b => b.AccountId == l.AccountId && b.LocationId == l.LocationId && b.Currency.Trim() == l.Currency.Trim())))
                return Result.Fail("A line uses a branch cash box with another office or currency. Open the draft, check it and save it again.");
        }

        var now = DateTime.Now;
        entry.Status = "Posted";
        entry.PostedById = userId;
        entry.PostedAt = now;
        entry.UpdatedAt = now;

        if (entry.JEType == "Reversal")
        {
            var original = await db.JournalEntries.FirstOrDefaultAsync(j => j.JEId == entry.ReversalOfJEId);
            if (original is null || original.Status != "Posted")
                return Result.Fail("The entry being reversed is no longer posted.");
            original.Status = "Reversed";
            original.UpdatedAt = now;
        }
        return await db.TrySaveAsync();
    }

    /// <summary>Creates a draft that is the exact opposite of a posted entry. It still has to be posted.</summary>
    public async Task<(Result Result, int JEId)> ReverseAsync(int jeId, int userId, DateOnly date, string? reason)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.JournalEntries) is { } denied) return (denied, 0);
        if (await SetupBlockedAsync(userId) is { } blocked) return (blocked, 0);
        List<JournalEntryLine> originalLines;
        JournalEntry original;
        await using (var db = await factory.CreateDbContextAsync())
        {
            var found = await db.JournalEntries.AsNoTracking().FirstOrDefaultAsync(j => j.JEId == jeId);
            if (found is null) return (Result.Fail("This journal entry no longer exists."), 0);
            original = found;
            if (original.Status != "Posted") return (Result.Fail("Only a posted entry can be reversed."), 0);
            if (original.JEType == "Reversal") return (Result.Fail("A reversal entry cannot be reversed. Make a new entry instead."), 0);
            if (await db.JournalEntries.AnyAsync(j => j.ReversalOfJEId == jeId))
                return (Result.Fail("This entry already has a reversal entry."), 0);
            if (date < original.EntryDate) return (Result.Fail("The reversal date cannot be before the entry date."), 0);
            originalLines = await db.JournalEntryLines.AsNoTracking().Where(l => l.JEId == jeId).OrderBy(l => l.LineNumber).ToListAsync();
        }

        var text = $"Reversal of {original.JENumber}" + (string.IsNullOrWhiteSpace(reason) ? "" : $": {reason.Trim()}");
        JournalEntry Make(string number) => new()
        {
            JENumber = number,
            EntryDate = date,
            JEType = "Reversal",
            Description = text.Length > 1000 ? text[..1000] : text,
            ReversalOfJEId = jeId,
            Status = "Draft",
            CreatedById = userId
        };
        List<JournalEntryLine> MakeLines() => originalLines.Select((l, i) => new JournalEntryLine
        {
            LineNumber = i + 1,
            AccountId = l.AccountId,
            ProjectId = l.ProjectId,
            BudgetLineId = l.BudgetLineId,
            EmployeeId = l.EmployeeId,
            SupplierId = l.SupplierId,
            LocationId = l.LocationId,
            AssetId = l.AssetId,
            Description = l.Description,
            Currency = l.Currency,
            ExchangeRate = l.ExchangeRate,
            DebitAmount = l.CreditAmount,      // debit and credit swap places
            CreditAmount = l.DebitAmount,
            DebitBase = l.CreditBase,
            CreditBase = l.DebitBase
        }).ToList();

        return await InsertEntryAsync(Make, MakeLines);
    }

    // ============================================================ Journal entry from a paid voucher

    /// <summary>
    /// The "Create journal entry" action for a paid payment voucher. It fills the draft automatically:
    ///   PO or direct purchase:  Dr the expense account of each budget line (project + budget line),
    ///                           Cr withholding tax payable (if any), Cr the cash or bank account of the payment method.
    ///   Advance:                Dr Employee Advances, Cr the cash or bank account.
    /// Base-currency amounts come from the exchange rate each voucher line copied from its budget line.
    /// </summary>
    public async Task<(Result Result, int JEId)> CreateFromVoucherAsync(int pvId, int userId)
    {
        if (await SetupBlockedAsync(userId) is { } blocked) return (blocked, 0);
        return await BuildFromVoucherAsync(pvId, userId);
    }

    /// <summary>
    /// The draft made automatically when a payment is recorded: the person who paid becomes its preparer, so with
    /// "a different person posts" on, someone else must post it. A branch's payer may make it too: it is only a draft
    /// built from the paid voucher, and its amounts cannot be edited; the main office reviews and posts it.
    /// </summary>
    public Task<(Result Result, int JEId)> CreateDraftForPaymentAsync(int pvId, int payerId) => BuildFromVoucherAsync(pvId, payerId);

    private async Task<(Result Result, int JEId)> BuildFromVoucherAsync(int pvId, int userId)
    {
        JournalEntry entryTemplate;
        List<JournalEntryLine> prepared;

        await using (var db = await factory.CreateDbContextAsync())
        {
            var pv = await db.PaymentVouchers.AsNoTracking().FirstOrDefaultAsync(p => p.PVId == pvId);
            if (pv is null) return (Result.Fail("This payment voucher no longer exists."), 0);
            if (pv.Status is not ("Paid" or "Closed")) return (Result.Fail("Only a paid voucher can be posted to the journal."), 0);
            if (await db.JournalEntries.AnyAsync(j => j.PVId == pvId && j.Status != "Reversed"))
                return (Result.Fail("This voucher already has a journal entry."), 0);

            var settings = await db.AccountingSettings.AsNoTracking().FirstOrDefaultAsync();
            if (settings is null) return (Result.Fail("The accounting settings are missing."), 0);
            if (string.IsNullOrWhiteSpace(pv.PaymentMethod))
                return (Result.Fail("The voucher has no payment method, so the cash or bank account is unknown."), 0);

            var currency = pv.Currency.Trim();
            var method = pv.PaymentMethod.Trim();
            var cashAccount = await CashBoxes.AccountAsync(db, method, currency, pv.CashLocationId);
            if (cashAccount is null)
                return (Result.Fail(await CashBoxes.MissingAsync(db, method, currency, pv.CashLocationId)), 0);

            var lines = new List<JournalEntryLine>();
            string payee;
            int? employeeId = null;

            if (pv.SourceType == "AD")
            {
                if (pv.AdvanceId is not int advanceId) return (Result.Fail("The voucher has no advance."), 0);
                var advance = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == advanceId);
                if (advance is null) return (Result.Fail("The advance no longer exists."), 0);
                if (settings.AdvancesAccountId is not int advancesAccount)
                    return (Result.Fail("Choose the employee advances account under Accounting settings."), 0);

                employeeId = advance.RequesterId;
                payee = await db.Users.AsNoTracking().Where(u => u.UserId == advance.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync() ?? "";
                var amountBase = Round2(advance.Amount * advance.ExchangeRate);
                var rate = Math.Round(advance.ExchangeRate, 6);

                lines.Add(new JournalEntryLine
                {
                    AccountId = advancesAccount, ProjectId = advance.ProjectId, EmployeeId = advance.RequesterId,
                    Description = Trim500($"Advance {advance.AdvanceNumber} to {payee}"),
                    Currency = currency, ExchangeRate = rate,
                    DebitAmount = advance.Amount, DebitBase = amountBase
                });
                lines.Add(new JournalEntryLine
                {
                    AccountId = cashAccount.AccountId, EmployeeId = advance.RequesterId,
                    Description = Trim500($"Paid by {method}"),
                    Currency = currency, ExchangeRate = rate,
                    CreditAmount = advance.Amount, CreditBase = amountBase
                });
            }
            else
            {
                var voucherLines = await db.PaymentVoucherLines.AsNoTracking().Where(l => l.PVId == pvId).OrderBy(l => l.PVLineId).ToListAsync();
                if (voucherLines.Count == 0) return (Result.Fail("The voucher has no lines."), 0);
                var total = voucherLines.Sum(l => l.Amount);
                if (total != pv.GrossAmount)
                    return (Result.Fail($"The voucher lines add up to {total:N2} but the voucher amount is {pv.GrossAmount:N2}."), 0);
                var net = pv.GrossAmount - pv.TaxWithheld;
                if (net <= 0) return (Result.Fail("The amount paid is zero."), 0);

                // a direct voucher can pay an employee (kept on the lines, like an advance) or another payee by name
                employeeId = pv.PayeeUserId;
                payee = pv.SupplierId is int supplierId
                    ? await db.Suppliers.AsNoTracking().Where(s => s.SupplierId == supplierId).Select(s => s.SupplierName).FirstOrDefaultAsync() ?? ""
                    : pv.PayeeUserId is int payeeUser
                        ? await db.Users.AsNoTracking().Where(u => u.UserId == payeeUser).Select(u => u.FullName).FirstOrDefaultAsync() ?? ""
                        : pv.PayeeName ?? "";

                var ids = voucherLines.Select(l => l.BudgetLineId).Distinct().ToList();
                var budgetLines = await db.BudgetLines.AsNoTracking().Where(b => ids.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);

                // items marked as organisation-owned fixed assets go to their category's asset account (alter_25);
                // donor-owned assets and everything else stay an expense of the budget line
                var itemIds = voucherLines.Where(l => l.ItemId != null).Select(l => l.ItemId!.Value).Distinct().ToList();
                var assetItems = await db.PurchaseDocumentItems.AsNoTracking()
                    .Where(i => itemIds.Contains(i.ItemId) && i.AssetCategoryId != null && i.AssetOwnership == VoucherAssets.Organisation)
                    .ToDictionaryAsync(i => i.ItemId, i => i.AssetCategoryId!.Value);
                var capitalised = voucherLines.Where(l => l.ItemId is int itemId && assetItems.ContainsKey(itemId)).ToList();
                if (capitalised.Count > 0)
                {
                    var categories = await db.AssetCategories.AsNoTracking().ToDictionaryAsync(c => c.CategoryId);
                    var capitalisedIds = capitalised.Select(l => l.PVLineId).ToList();
                    var assets = (await db.FixedAssets.AsNoTracking()
                            .Where(a => a.PVLineId != null && capitalisedIds.Contains(a.PVLineId.Value)).OrderBy(a => a.AssetId).ToListAsync())
                        .ToLookup(a => a.PVLineId!.Value);

                    foreach (var line in capitalised)
                    {
                        var budgetLine = budgetLines[line.BudgetLineId];
                        if (budgetLine.Currency.Trim() != currency)
                            return (Result.Fail($"Budget line {budgetLine.BudgetCode} is in {budgetLine.Currency.Trim()} but the voucher is in {currency}."), 0);
                        var category = categories[assetItems[line.ItemId!.Value]];
                        if (category.AssetAccountId is not int assetAccount)
                            return (Result.Fail($"Asset category \"{category.CategoryName}\" has no asset account. Set it under Accounting settings."), 0);

                        var lineBase = line.AmountBase ?? Round2(line.Amount * line.ExchangeRate);
                        var rate = Math.Round(line.ExchangeRate, 6);
                        var lineAssets = assets[line.PVLineId].ToList();
                        // one journal line per asset when the assets still add up to the voucher line; otherwise one line for all
                        if (lineAssets.Count == 0 || lineAssets.Sum(a => a.Cost) != line.Amount || lineAssets.Any(a => a.Cost <= 0))
                        {
                            lines.Add(new JournalEntryLine
                            {
                                AccountId = assetAccount, ProjectId = budgetLine.ProjectId, BudgetLineId = budgetLine.BudgetLineId,
                                SupplierId = pv.SupplierId, EmployeeId = employeeId,
                                AssetId = lineAssets.Count == 1 ? lineAssets[0].AssetId : null,
                                Description = Trim500(string.IsNullOrWhiteSpace(line.Description) ? $"Fixed asset, voucher {pv.PVNumber}" : line.Description),
                                Currency = currency, ExchangeRate = rate, DebitAmount = line.Amount, DebitBase = lineBase
                            });
                            continue;
                        }
                        var baseLeft = lineBase;
                        for (var k = 0; k < lineAssets.Count; k++)
                        {
                            var asset = lineAssets[k];
                            var assetBase = k < lineAssets.Count - 1 ? Round2(lineBase * asset.Cost / line.Amount) : baseLeft;
                            baseLeft -= assetBase;
                            lines.Add(new JournalEntryLine
                            {
                                AccountId = assetAccount, ProjectId = budgetLine.ProjectId, BudgetLineId = budgetLine.BudgetLineId,
                                SupplierId = pv.SupplierId, EmployeeId = employeeId, AssetId = asset.AssetId,
                                Description = Trim500($"{asset.AssetTag} {asset.AssetName}"),
                                Currency = currency, ExchangeRate = rate, DebitAmount = asset.Cost, DebitBase = assetBase
                            });
                        }
                    }
                }

                foreach (var group in voucherLines.Except(capitalised).GroupBy(l => (l.BudgetLineId, l.ExchangeRate)))
                {
                    var budgetLine = budgetLines[group.Key.BudgetLineId];
                    if (budgetLine.AccountId is not int expenseAccount)
                        return (Result.Fail($"Budget line {budgetLine.BudgetCode} has no expense account. Set it on the Budget lines page."), 0);
                    if (budgetLine.Currency.Trim() != currency)
                        return (Result.Fail($"Budget line {budgetLine.BudgetCode} is in {budgetLine.Currency.Trim()} but the voucher is in {currency}."), 0);

                    var amount = group.Sum(l => l.Amount);
                    var descriptions = group.Select(l => l.Description).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct().ToList();
                    lines.Add(new JournalEntryLine
                    {
                        AccountId = expenseAccount,
                        ProjectId = budgetLine.ProjectId,
                        BudgetLineId = budgetLine.BudgetLineId,
                        SupplierId = pv.SupplierId,
                        EmployeeId = employeeId,
                        Description = Trim500(descriptions.Count > 0 ? string.Join("; ", descriptions) : $"Payment {pv.PVNumber}"),
                        Currency = currency,
                        ExchangeRate = Math.Round(group.Key.ExchangeRate, 6),
                        DebitAmount = amount,
                        DebitBase = group.Sum(l => l.AmountBase ?? 0)
                    });
                }

                var totalBase = lines.Sum(l => l.DebitBase);
                decimal taxBase = 0m;
                if (pv.TaxWithheld > 0)
                {
                    if (settings.WithholdingTaxAccountId is not int taxAccount)
                        return (Result.Fail("Choose the withholding tax account under Accounting settings."), 0);
                    taxBase = Round2(pv.TaxWithheld * totalBase / total);
                    if (taxBase <= 0) return (Result.Fail("The tax amount in the base currency rounds to zero."), 0);
                    lines.Add(new JournalEntryLine
                    {
                        AccountId = taxAccount, SupplierId = pv.SupplierId,
                        Description = Trim500($"Tax withheld, voucher {pv.PVNumber}"),
                        Currency = currency, ExchangeRate = Math.Round(taxBase / pv.TaxWithheld, 6),
                        CreditAmount = pv.TaxWithheld, CreditBase = taxBase
                    });
                }

                var cashBase = totalBase - taxBase;
                lines.Add(new JournalEntryLine
                {
                    AccountId = cashAccount.AccountId, SupplierId = pv.SupplierId, EmployeeId = employeeId,
                    Description = Trim500($"Paid by {method}" + (string.IsNullOrWhiteSpace(payee) || pv.SupplierId is not null ? "" : $" to {payee}")
                                          + (string.IsNullOrWhiteSpace(pv.PaymentReference) ? "" : $" {pv.PaymentReference}")),
                    Currency = currency, ExchangeRate = Math.Round(cashBase / net, 6),
                    CreditAmount = net, CreditBase = cashBase
                });
            }

            if (lines.Any(l => l.DebitBase + l.CreditBase <= 0))
                return (Result.Fail("An amount in the base currency rounds to zero. Check the exchange rates."), 0);

            // every line has the office of the order or the advance; a cash line has the office whose cash paid
            var documentLocation = pv.SourceType == "AD"
                ? await db.Advances.AsNoTracking().Where(a => a.AdvanceId == pv.AdvanceId).Select(a => a.LocationId).FirstOrDefaultAsync()
                : pv.SourceType == PaymentVoucherService.DirectType
                    ? pv.LocationId
                    : await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == pv.DocumentId).Select(d => d.LocationId).FirstOrDefaultAsync();
            var office = Offices.Stored(documentLocation, await Offices.MainIdsAsync(db));
            foreach (var line in lines) line.LocationId = office;
            if (method == CashBoxes.Method) lines[^1].LocationId = pv.CashLocationId;   // the money paid out is the last line

            for (var i = 0; i < lines.Count; i++) lines[i].LineNumber = i + 1;

            var description = $"Payment voucher {pv.PVNumber}" + (string.IsNullOrWhiteSpace(payee) ? "" : $" - {payee}");
            entryTemplate = new JournalEntry
            {
                EntryDate = pv.PaymentDate ?? pv.PVDate,
                JEType = "Payment",
                Description = description.Length > 1000 ? description[..1000] : description,
                PVId = pvId,
                Status = "Draft",
                CreatedById = userId
            };
            prepared = lines;
        }

        JournalEntry Make(string number) => new()
        {
            JENumber = number,
            EntryDate = entryTemplate.EntryDate,
            JEType = entryTemplate.JEType,
            Description = entryTemplate.Description,
            PVId = entryTemplate.PVId,
            Status = "Draft",
            CreatedById = userId
        };
        List<JournalEntryLine> MakeLines() => prepared.Select(l => new JournalEntryLine
        {
            LineNumber = l.LineNumber, AccountId = l.AccountId, ProjectId = l.ProjectId, BudgetLineId = l.BudgetLineId,
            EmployeeId = l.EmployeeId, SupplierId = l.SupplierId, LocationId = l.LocationId, AssetId = l.AssetId, Description = l.Description,
            Currency = l.Currency, ExchangeRate = l.ExchangeRate,
            DebitAmount = l.DebitAmount, CreditAmount = l.CreditAmount, DebitBase = l.DebitBase, CreditBase = l.CreditBase
        }).ToList();

        return await InsertEntryAsync(Make, MakeLines);
    }

    // ============================================================ Journal entry from a closed advance settlement

    /// <summary>
    /// The "Create journal entry" action for a closed advance settlement (cash basis):
    ///   Dr the expense account of each budget line (project + budget line), at the rate the settlement line copied,
    ///   Dr the cash or bank account of the refund method (unspent money that came back), at the advance's rate,
    ///   Cr Employee Advances for the whole advance, at the advance's rate (what was booked when it was paid).
    /// When the budget lines' rates differ from the advance's rate the entry will not balance in the base currency;
    /// the difference goes to the exchange gain or loss account.
    /// </summary>
    public async Task<(Result Result, int JEId)> CreateFromSettlementAsync(int settlementId, int userId)
    {
        if (await SetupBlockedAsync(userId) is { } blocked) return (blocked, 0);
        JournalEntry entryTemplate;
        List<JournalEntryLine> prepared;

        await using (var db = await factory.CreateDbContextAsync())
        {
            var se = await db.AdvanceSettlements.AsNoTracking().FirstOrDefaultAsync(x => x.SettlementId == settlementId);
            if (se is null) return (Result.Fail("This settlement no longer exists."), 0);
            if (se.Status != "Closed") return (Result.Fail("Only a closed settlement can be posted to the journal."), 0);
            if (await db.JournalEntries.AnyAsync(j => j.SettlementId == settlementId && j.Status != "Reversed"))
                return (Result.Fail("This settlement already has a journal entry."), 0);

            var settings = await db.AccountingSettings.AsNoTracking().FirstOrDefaultAsync();
            if (settings is null) return (Result.Fail("The accounting settings are missing."), 0);
            if (settings.AdvancesAccountId is not int advancesAccount)
                return (Result.Fail("Choose the employee advances account under Accounting settings."), 0);

            var advance = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == se.AdvanceId);
            if (advance is null) return (Result.Fail("The advance no longer exists."), 0);
            var employee = await db.Users.AsNoTracking().Where(u => u.UserId == advance.RequesterId).Select(u => u.FullName).FirstOrDefaultAsync() ?? "";

            var currency = se.Currency.Trim();
            var settlementLines = await db.AdvanceSettlementLines.AsNoTracking().Where(l => l.SettlementId == settlementId).OrderBy(l => l.LineNumber).ToListAsync();
            var ids = settlementLines.Select(l => l.BudgetLineId).Distinct().ToList();
            var budgetLines = await db.BudgetLines.AsNoTracking().Where(b => ids.Contains(b.BudgetLineId)).ToDictionaryAsync(b => b.BudgetLineId);

            var lines = new List<JournalEntryLine>();
            foreach (var group in settlementLines.GroupBy(l => (l.BudgetLineId, l.ExchangeRate)))
            {
                var budgetLine = budgetLines[group.Key.BudgetLineId];
                if (budgetLine.AccountId is not int expenseAccount)
                    return (Result.Fail($"Budget line {budgetLine.BudgetCode} has no expense account. Set it on the Budget lines page."), 0);
                if (budgetLine.Currency.Trim() != currency)
                    return (Result.Fail($"Budget line {budgetLine.BudgetCode} is in {budgetLine.Currency.Trim()} but the settlement is in {currency}."), 0);
                var descriptions = group.Select(l => l.Description).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct().ToList();
                lines.Add(new JournalEntryLine
                {
                    AccountId = expenseAccount, ProjectId = budgetLine.ProjectId, BudgetLineId = budgetLine.BudgetLineId, EmployeeId = advance.RequesterId,
                    Description = Trim500(descriptions.Count > 0 ? string.Join("; ", descriptions) : $"Settlement {se.SettlementNumber}"),
                    Currency = currency, ExchangeRate = Math.Round(group.Key.ExchangeRate, 6),
                    DebitAmount = group.Sum(l => l.Amount), DebitBase = group.Sum(l => l.AmountBase ?? 0)
                });
            }

            var advanceRate = Math.Round(advance.ExchangeRate, 6);
            var advanceBase = Round2(advance.Amount * advance.ExchangeRate);
            var expenseBase = lines.Sum(l => l.DebitBase);

            var refund = se.RefundAmount ?? 0;
            decimal refundBase = 0m;
            JournalEntryLine? refundLine = null;
            if (refund > 0)
            {
                var method = se.RefundMethod?.Trim();
                if (string.IsNullOrWhiteSpace(method)) return (Result.Fail("The settlement has no refund method, so the cash or bank account is unknown."), 0);
                var cashAccount = await CashBoxes.AccountAsync(db, method, currency, se.RefundCashLocationId);
                if (cashAccount is null)
                    return (Result.Fail(await CashBoxes.MissingAsync(db, method, currency, se.RefundCashLocationId)), 0);
                refundBase = Round2(refund * advance.ExchangeRate);
                lines.Add(refundLine = new JournalEntryLine
                {
                    AccountId = cashAccount.AccountId, EmployeeId = advance.RequesterId,
                    Description = Trim500($"Unspent advance returned by {method}" + (string.IsNullOrWhiteSpace(se.RefundReference) ? "" : $" {se.RefundReference}")),
                    Currency = currency, ExchangeRate = advanceRate, DebitAmount = refund, DebitBase = refundBase
                });
            }

            lines.Add(new JournalEntryLine
            {
                AccountId = advancesAccount, ProjectId = advance.ProjectId, EmployeeId = advance.RequesterId,
                Description = Trim500($"Advance {advance.AdvanceNumber} settled by {employee}"),
                Currency = currency, ExchangeRate = advanceRate, CreditAmount = advance.Amount, CreditBase = advanceBase
            });

            // the advance was booked at its own rate, the expenses at the budget lines' rates: the rest is an exchange difference
            var difference = advanceBase - expenseBase - refundBase;
            if (difference != 0m)
            {
                var baseCurrency = (settings.BaseCurrency ?? "").Trim();
                var account = difference > 0 ? settings.FxLossAccountId : settings.FxGainAccountId;
                if (account is not int fxAccount)
                    return (Result.Fail($"The budget lines' exchange rates differ from the advance's rate by {Math.Abs(difference):N2} {baseCurrency}. Choose the exchange gain and loss accounts under Accounting settings."), 0);
                lines.Add(new JournalEntryLine
                {
                    AccountId = fxAccount, EmployeeId = advance.RequesterId,
                    Description = Trim500($"Exchange difference, settlement {se.SettlementNumber}"),
                    Currency = baseCurrency, ExchangeRate = 1m,
                    DebitAmount = difference > 0 ? difference : 0m, DebitBase = difference > 0 ? difference : 0m,
                    CreditAmount = difference < 0 ? -difference : 0m, CreditBase = difference < 0 ? -difference : 0m
                });
            }

            if (lines.Any(l => l.DebitBase + l.CreditBase <= 0))
                return (Result.Fail("An amount in the base currency rounds to zero. Check the exchange rates."), 0);

            // every line has the office of the advance; money returned in cash has the office whose cash received it
            var office = Offices.Stored(advance.LocationId, await Offices.MainIdsAsync(db));
            foreach (var line in lines) line.LocationId = office;
            if (refundLine is not null && se.RefundMethod?.Trim() == CashBoxes.Method) refundLine.LocationId = se.RefundCashLocationId;

            for (var i = 0; i < lines.Count; i++) lines[i].LineNumber = i + 1;

            var description = $"Settlement {se.SettlementNumber} of advance {advance.AdvanceNumber} - {employee}";
            entryTemplate = new JournalEntry
            {
                EntryDate = DateOnly.FromDateTime(se.ClosedAt ?? DateTime.Today),
                JEType = "Settlement",
                Description = description.Length > 1000 ? description[..1000] : description,
                SettlementId = settlementId,
                Status = "Draft",
                CreatedById = userId
            };
            prepared = lines;
        }

        JournalEntry Make(string number) => new()
        {
            JENumber = number, EntryDate = entryTemplate.EntryDate, JEType = entryTemplate.JEType, Description = entryTemplate.Description,
            SettlementId = entryTemplate.SettlementId, Status = "Draft", CreatedById = userId
        };
        List<JournalEntryLine> MakeLines() => prepared.Select(l => new JournalEntryLine
        {
            LineNumber = l.LineNumber, AccountId = l.AccountId, ProjectId = l.ProjectId, BudgetLineId = l.BudgetLineId,
            EmployeeId = l.EmployeeId, SupplierId = l.SupplierId, LocationId = l.LocationId, Description = l.Description,
            Currency = l.Currency, ExchangeRate = l.ExchangeRate,
            DebitAmount = l.DebitAmount, CreditAmount = l.CreditAmount, DebitBase = l.DebitBase, CreditBase = l.CreditBase
        }).ToList();

        return await InsertEntryAsync(Make, MakeLines);
    }

    /// <summary>Paid vouchers with the state of their journal entry; the page offers "Create journal entry" on the rows without one.</summary>
    public async Task<List<VoucherQueueRow>> GetVoucherQueueAsync(bool onlyWithoutEntry)
    {
        await using var db = await factory.CreateDbContextAsync();
        var vouchers = await db.PaymentVouchers.AsNoTracking()
            .Where(p => p.Status == "Paid" || p.Status == "Closed")
            .OrderByDescending(p => p.PaymentDate ?? p.PVDate).ThenByDescending(p => p.PVId)
            .Take(500)
            .ToListAsync();
        var ids = vouchers.Select(v => v.PVId).ToList();

        var entries = (await db.JournalEntries.AsNoTracking()
                .Where(j => j.PVId != null && ids.Contains(j.PVId.Value) && j.Status != "Reversed")
                .Select(j => new { PVId = j.PVId!.Value, j.JEId, j.JENumber, j.Status })
                .ToListAsync())
            .GroupBy(e => e.PVId).ToDictionary(g => g.Key, g => g.First());

        var suppliers = await db.Suppliers.AsNoTracking().ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        var advanceIds = vouchers.Where(v => v.AdvanceId != null).Select(v => v.AdvanceId!.Value).ToList();
        var advanceOwners = await db.Advances.AsNoTracking().Where(a => advanceIds.Contains(a.AdvanceId))
            .Join(db.Users, a => a.RequesterId, u => u.UserId, (a, u) => new { a.AdvanceId, u.FullName })
            .ToDictionaryAsync(x => x.AdvanceId, x => x.FullName);

        var rows = vouchers.Select(v =>
        {
            entries.TryGetValue(v.PVId, out var e);
            var payee = v.AdvanceId is int a && advanceOwners.TryGetValue(a, out var emp) ? emp
                      : v.SupplierId is int s && suppliers.TryGetValue(s, out var sup) ? sup : "";
            return new VoucherQueueRow(v.PVId, v.PVNumber, v.SourceType.Trim(), payee, v.PaymentDate ?? v.PVDate,
                                       v.PaymentMethod, v.Currency.Trim(), v.GrossAmount, e?.JEId, e?.JENumber, e?.Status);
        });
        return (onlyWithoutEntry ? rows.Where(r => r.JEId is null) : rows).ToList();
    }

    // ============================================================ Shared helpers

    /// <summary>
    /// Inserts an entry and its lines in one transaction. The number comes from the highest existing
    /// number; if two people save at once the unique index rejects one and we try the next number.
    /// </summary>
    private async Task<(Result Result, int JEId)> InsertEntryAsync(Func<string, JournalEntry> make, Func<List<JournalEntryLine>> makeLines)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await using var db = await factory.CreateDbContextAsync();
            await using var tx = await db.Database.BeginTransactionAsync();

            var number = await NextNumberAsync(db);
            var entry = make(number);
            db.JournalEntries.Add(entry);
            var saved = await db.TrySaveAsync();
            if (!saved.Ok)
            {
                await tx.RollbackAsync();
                await using var probe = await factory.CreateDbContextAsync();
                if (await probe.JournalEntries.AnyAsync(j => j.JENumber == number)) continue;   // number taken: try again
                return (saved, 0);
            }

            var lines = makeLines();
            foreach (var l in lines) l.JEId = entry.JEId;
            db.JournalEntryLines.AddRange(lines);
            saved = await db.TrySaveAsync();
            if (!saved.Ok)
            {
                await tx.RollbackAsync();
                return (saved, 0);
            }

            await tx.CommitAsync();
            return (Result.Success(), entry.JEId);
        }
        return (Result.Fail("Could not allocate a journal entry number. Try again."), 0);
    }

    private static async Task<string> NextNumberAsync(ErbDbContext db)
    {
        var prefix = $"JE-{DateTime.Now.Year}-";
        var numbers = await db.JournalEntries.AsNoTracking()
            .Where(j => j.JENumber.StartsWith(prefix))
            .Select(j => j.JENumber)
            .ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), out var v) ? v : 0).DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    private static string? Trim500(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : (value.Length > 500 ? value[..500] : value.Trim());

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

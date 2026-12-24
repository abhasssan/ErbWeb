using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public sealed partial class AccountingService
{
    /// <summary>
    /// The "Create journal entry" action for charged salaries (cash basis): one draft for charges of one payment date and one salary currency.
    ///   Dr the expense account of each budget line, in the line's currency at the rate copied when charged. One line per budget line and
    ///      office, without names, so the journal does not show what one person earns.
    ///   Cr the cash or bank account of the payment method, in the salary currency.
    ///   Cr the account of the Payroll settings for what a payroll held back (tax, zakat, insurance, other deductions): it is paid later.
    /// The type is Manual: the database only knows vouchers and settlements as sources. Its amounts cannot be edited (see SaveDraftAsync).
    /// </summary>
    public async Task<(Result Result, int JEId)> CreateFromSalariesAsync(IReadOnlyCollection<int> chargeIds, string method, int? cashOfficeId, int userId)
    {
        static (Result, int) Fail(string message) => (Result.Fail(message), 0);
        if (await pages.EditBlockedAsync(userId, AppPages.HrProjectCosts) is { } denied) return (denied, 0);
        if (await pages.EditBlockedAsync(userId, AppPages.JournalEntries) is { } noJournal) return (noJournal, 0);
        if (await SetupBlockedAsync(userId) is { } blocked) return (blocked, 0);
        if (!PaymentMethods.Contains(method)) return Fail("Choose how the salaries were paid.");

        var ids = chargeIds.Distinct().ToList();
        List<JournalEntryLine> prepared = new();
        DateOnly date;
        string description;
        await using (var db = await factory.CreateDbContextAsync())
        {
            var charges = await (from c in db.HrSalaryCharges.AsNoTracking()
                                 join t in db.TsTimesheets.AsNoTracking() on c.TimesheetId equals t.TimesheetId
                                 join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                                 join b in db.BudgetLines.AsNoTracking() on c.BudgetLineId equals b.BudgetLineId
                                 where ids.Contains(c.ChargeId)
                                 select new { c, t.Year, t.Month, t.UserId, u.LocationId, b.BudgetCode, b.AccountId }).ToListAsync();
            if (charges.Count == 0 || charges.Count != ids.Count) return Fail("Choose the charged salaries.");
            if (charges.Any(x => x.c.ReversedAt is not null)) return Fail("A reversed charge has no journal entry.");
            if (charges.Select(x => (x.c.PaymentDate, x.c.SalaryCurrency.Trim())).Distinct().Count() > 1)
                return Fail("One journal entry takes salaries of one payment date and one currency. Choose them separately.");
            var entryIds = charges.Where(x => x.c.JEId != null).Select(x => x.c.JEId!.Value).ToList();
            if (await db.JournalEntries.AnyAsync(j => entryIds.Contains(j.JEId) && j.Status != "Reversed")) return Fail("Some of these salaries already have a journal entry.");
            if (charges.FirstOrDefault(x => x.AccountId is null) is { } noAccount) return Fail($"Budget line {noAccount.BudgetCode} has no expense account. Choose it on the Master budget page.");

            var currency = charges[0].c.SalaryCurrency.Trim();
            var (cashLocationId, cashError) = await CashBoxes.ResolveAsync(db, userId, method, currency, cashOfficeId);
            if (cashError is not null) return Fail(cashError);
            var cash = (await CashBoxes.AccountAsync(db, method, currency, cashLocationId))!;
            var mainIds = await Offices.MainIdsAsync(db);
            var heldBack = 0m;
            int? payable = null;
            if (await PayrollLinks.ReadyAsync(db))
            {
                heldBack = await db.PayrollCharges.Where(p => ids.Contains(p.ChargeId)).SumAsync(p => p.HeldBack);
                payable = await db.PayrollSettings.Select(s => s.PayableAccountId).FirstOrDefaultAsync();
                if (heldBack > 0 && payable is null) return Fail("Choose the account for tax and insurance to pay on the Payroll settings page first.");
            }
            date = charges[0].c.PaymentDate;
            var months = string.Join(", ", charges.Select(x => new DateOnly(x.Year, x.Month, 1)).Distinct().Order()
                .Select(m => m.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)));
            description = $"Salaries {months} ({charges.Select(x => x.UserId).Distinct().Count()} employees)";

            foreach (var g in charges.GroupBy(x => (x.c.ProjectId, x.c.BudgetLineId, Account: x.AccountId!.Value, Office: Offices.Stored(x.LocationId, mainIds),
                                                    Currency: x.c.LineCurrency.Trim(), x.c.LineExchangeRate)).OrderBy(g => g.Key.ProjectId).ThenBy(g => g.Key.BudgetLineId))
            {
                var amount = g.Sum(x => x.c.LineAmount);
                prepared.Add(new JournalEntryLine
                {
                    AccountId = g.Key.Account, ProjectId = g.Key.ProjectId, BudgetLineId = g.Key.BudgetLineId, LocationId = g.Key.Office,
                    Description = Trim500($"Salaries {months}, {g.First().BudgetCode}"), Currency = g.Key.Currency, ExchangeRate = g.Key.LineExchangeRate,
                    DebitAmount = amount, DebitBase = Round2(amount * g.Key.LineExchangeRate)
                });
            }
            var paid = charges.Sum(x => x.c.Amount);
            var paidBase = prepared.Sum(l => l.DebitBase);
            var rate = Math.Round(paidBase / paid, 6);
            var net = paid - heldBack;
            var netBase = heldBack == 0 ? paidBase : Round2(paidBase * net / paid);
            if (net > 0)
                prepared.Add(new JournalEntryLine
                {
                    AccountId = cash.AccountId, LocationId = cashLocationId, Description = Trim500($"Salaries {months} paid by {method}"),
                    Currency = currency, ExchangeRate = rate, CreditAmount = net, CreditBase = netBase
                });
            if (heldBack > 0)
                prepared.Add(new JournalEntryLine
                {
                    AccountId = payable!.Value, Description = Trim500($"Tax, zakat, insurance and other deductions {months}, to be paid"),
                    Currency = currency, ExchangeRate = rate, CreditAmount = heldBack, CreditBase = paidBase - netBase
                });
            if (prepared.Any(l => l.DebitBase + l.CreditBase <= 0 || l.ExchangeRate <= 0)) return Fail("An amount in the base currency rounds to zero. Check the exchange rates.");
            for (var i = 0; i < prepared.Count; i++) prepared[i].LineNumber = i + 1;
        }

        JournalEntry Make(string number) => new() { JENumber = number, EntryDate = date, JEType = "Manual", Description = description, Status = "Draft", CreatedById = userId };
        List<JournalEntryLine> MakeLines() => prepared.Select(l => new JournalEntryLine
        {
            LineNumber = l.LineNumber, AccountId = l.AccountId, ProjectId = l.ProjectId, BudgetLineId = l.BudgetLineId, LocationId = l.LocationId, Description = l.Description,
            Currency = l.Currency, ExchangeRate = l.ExchangeRate, DebitAmount = l.DebitAmount, CreditAmount = l.CreditAmount, DebitBase = l.DebitBase, CreditBase = l.CreditBase
        }).ToList();
        var (result, jeId) = await InsertEntryAsync(Make, MakeLines);
        if (!result.Ok) return (result, 0);

        // link the charges; when one was reversed or linked by someone else in the meantime, the new draft goes away again
        await using var link = await factory.CreateDbContextAsync();
        await using var tx = await link.Database.BeginTransactionAsync();
        var linked = await link.HrSalaryCharges
            .Where(c => ids.Contains(c.ChargeId) && c.ReversedAt == null && (c.JEId == null || link.JournalEntries.Any(j => j.JEId == c.JEId && j.Status == "Reversed")))
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.JEId, jeId));
        if (linked == ids.Count)
        {
            await tx.CommitAsync();
            return (Result.Success(), jeId);
        }
        await tx.RollbackAsync();
        await link.JournalEntries.Where(j => j.JEId == jeId).ExecuteDeleteAsync();
        return Fail("These salaries were changed by someone else in the meantime. Reload the page.");
    }

    /// <summary>For the journal page: the entry was made from salary charges, so it is shown read only.</summary>
    public async Task<bool> IsSalaryEntryAsync(int jeId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await IsSalaryEntryAsync(db, jeId);
    }

    /// <summary>The draft was made from salary charges: its amounts belong to them.</summary>
    private static async Task<bool> IsSalaryEntryAsync(ErbDbContext db, int jeId)
    {
        try { return await db.HrSalaryCharges.AnyAsync(c => c.JEId == jeId); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 208) { return false; }   // alter_37 not run yet
    }
}

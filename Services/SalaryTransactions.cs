using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>
/// Charged salaries for the budget reports (alter_37). Names are never shown there: one row holds the salaries of a budget line,
/// office and payment date together. Without the HR tables nothing is added.
/// </summary>
public static class SalaryTransactions
{
    private sealed record Charged(HrSalaryCharge Charge, int Year, int Month, int? Office);

    private static async Task<List<Charged>> LoadAsync(ErbDbContext db, List<int>? lineIds)
    {
        try
        {
            var rows = await (from c in db.HrSalaryCharges.AsNoTracking()
                              join t in db.TsTimesheets.AsNoTracking() on c.TimesheetId equals t.TimesheetId
                              join u in db.Users.AsNoTracking() on t.UserId equals u.UserId
                              where c.ReversedAt == null
                              select new { c, t.Year, t.Month, u.LocationId }).ToListAsync();
            return rows.Where(r => lineIds is null || lineIds.Contains(r.c.BudgetLineId)).Select(r => new Charged(r.c, r.Year, r.Month, r.LocationId)).ToList();
        }
        catch (SqlException ex) when (ex.Number == 208) { return new(); }
    }

    /// <summary>The salaries of an office's employees paid in a period.</summary>
    public static async Task<List<HrSalaryCharge>> OfOfficeAsync(ErbDbContext db, int office, DateOnly from, DateOnly to) =>
        (await LoadAsync(db, null)).Where(c => c.Office == office && c.Charge.PaymentDate >= from && c.Charge.PaymentDate <= to).Select(c => c.Charge).ToList();

    /// <summary>Adds the salaries to the rows of the Budget transactions report (which has at least one row for every budget line).</summary>
    public static async Task AddAsync(ErbDbContext db, List<BudgetTxRow> rows, List<int> mainIds)
    {
        var lines = rows.GroupBy(r => r.BudgetLineId).ToDictionary(g => g.Key, g => g.First());
        var charges = await LoadAsync(db, lines.Keys.ToList());
        if (charges.Count == 0) return;
        var offices = await Offices.NamesAsync(db);
        var entryIds = charges.Where(c => c.Charge.JEId != null).Select(c => c.Charge.JEId!.Value).Distinct().ToList();
        var entries = await db.JournalEntries.AsNoTracking().Where(j => entryIds.Contains(j.JEId)).ToDictionaryAsync(j => j.JEId);
        var accounts = (await (from l in db.JournalEntryLines.AsNoTracking()
                               join a in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals a.AccountId
                               where entryIds.Contains(l.JEId)
                               select new { l.JEId, l.BudgetLineId, Debit = l.DebitBase > 0, Name = a.AccountCode + " " + a.AccountName }).ToListAsync()).ToLookup(l => l.JEId);
        var subIds = charges.Where(c => c.Charge.SubBudgetLineId != null).Select(c => c.Charge.SubBudgetLineId!.Value).Distinct().ToList();
        var subs = await (from s in db.SubBudgetLines.AsNoTracking()
                          join h in db.SubBudgets.AsNoTracking() on s.SubBudgetId equals h.SubBudgetId
                          where subIds.Contains(s.SubBudgetLineId)
                          select new { s.SubBudgetLineId, h.BudgetYear, h.BudgetQuarter }).ToDictionaryAsync(s => s.SubBudgetLineId);

        foreach (var g in charges.GroupBy(c => (c.Charge.BudgetLineId, c.Charge.SubBudgetLineId, c.Charge.PaymentDate, c.Year, c.Month, Office: Offices.Stored(c.Office, mainIds),
                                                c.Charge.JEId, c.Charge.LineExchangeRate)))
        {
            var line = lines[g.Key.BudgetLineId];
            var entry = g.Key.JEId is int id ? entries.GetValueOrDefault(id) : null;
            var sub = g.Key.SubBudgetLineId is int s ? subs.GetValueOrDefault(s) : null;
            string? Accounts(bool debit) => entry is null ? null
                : string.Join("; ", accounts[entry.JEId].Where(a => a.Debit == debit && (!debit || a.BudgetLineId == g.Key.BudgetLineId)).Select(a => a.Name).Distinct());
            rows.Add(new BudgetTxRow
            {
                BudgetLineId = line.BudgetLineId, ProjectId = line.ProjectId, ProjectCode = line.ProjectCode, ProjectName = line.ProjectName, BudgetCode = line.BudgetCode,
                BudgetGroup = line.BudgetGroup, SubActivity = line.SubActivity, BudgetDescription = line.BudgetDescription, BudgetCurrency = line.BudgetCurrency,
                BudgetExchangeRate = line.BudgetExchangeRate, ApprovedAmount = line.ApprovedAmount, CommittedAmount = line.CommittedAmount, SpentAmount = line.SpentAmount,
                RemainingAmount = line.RemainingAmount,
                TxnSource = "SAL", TxnDescription = "Salaries " + new DateOnly(g.Key.Year, g.Key.Month, 1).ToString("MMMM yyyy", CultureInfo.InvariantCulture),
                DocDate = g.Key.PaymentDate, PayDate = g.Key.PaymentDate, Currency = line.BudgetCurrency, ExchangeRate = g.Key.LineExchangeRate,
                Amount = g.Sum(c => c.Charge.LineAmount), AmountBase = g.Sum(c => Money.Line(c.Charge.LineAmount, g.Key.LineExchangeRate)),
                LocationName = g.Key.Office is int o ? offices.GetValueOrDefault(o, "") : Offices.MainName, OfficeId = g.Key.Office, DocStatus = "Charged",
                BudgetYear = sub?.BudgetYear, BudgetQuarter = sub?.BudgetQuarter,
                JEId = entry?.JEId, JENumber = entry?.JENumber, JEDate = entry?.EntryDate, JEStatus = entry?.Status, DebitAccounts = Accounts(true), CreditAccounts = Accounts(false)
            });
        }
    }
}

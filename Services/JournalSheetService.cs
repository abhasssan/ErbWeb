using System.Globalization;
using System.Text;
using ErbWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

public sealed record JeSheetFilter(string? Status = null, string? Type = null, DateOnly? From = null, DateOnly? To = null,
                                   int? ProjectId = null, int Office = Offices.AllOffices, string? Search = null, bool BudgetOnly = false);

public sealed record SheetOption(int Id, string Name);

/// <summary>One journal entry line with the information linked to it (project, budget line, location, payee, source).</summary>
public sealed class JeSheetRow
{
    public int JEId { get; set; }
    public string JENumber { get; set; } = "";
    public DateOnly EntryDate { get; set; }
    public string JEType { get; set; } = "";
    public string JEStatus { get; set; } = "";
    public int LineNumber { get; set; }
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public string? Description { get; set; }

    public int? ProjectId { get; set; }
    public string? ProjectCode { get; set; }
    public string? ProjectName { get; set; }

    public int? BudgetLineId { get; set; }
    public string? BudgetCode { get; set; }
    public string? BudgetDescription { get; set; }
    public decimal BudgetApproved { get; set; }
    public decimal BudgetCommitted { get; set; }
    public decimal BudgetSpent { get; set; }
    public decimal BudgetAvailable => BudgetApproved - BudgetCommitted - BudgetSpent;

    /// <summary>The office saved on the line. A line with no office is the main office's.</summary>
    public int? LocationId { get; set; }
    public string? LocationName { get; set; }

    /// <summary>The employee or the supplier the line is for.</summary>
    public string? Payee { get; set; }
    /// <summary>The voucher or settlement the entry was made from (for a reversal: the one of the entry it reverses).</summary>
    public string? SourceNumber { get; set; }

    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal DebitBase { get; set; }
    public decimal CreditBase { get; set; }

    /// <summary>Debit minus credit in the line currency: what the line adds to the budget line (negative on a reversal).</summary>
    public decimal Net => Debit - Credit;
    public decimal NetBase => DebitBase - CreditBase;
}

public sealed record JeSheetResult(List<JeSheetRow> Rows, bool Truncated);

internal sealed record BudgetInfo(int BudgetLineId, string BudgetCode, string? Description, decimal ApprovedAmount, decimal CommittedAmount, decimal SpentAmount);

/// <summary>
/// A flat datasheet of journal entry lines for finance: every line with its account, project, budget line, office and payee.
/// The budget view keeps only the lines that touch a budget line, so the cash and bank lines are hidden.
/// A finance officer limited to a location sees that office's lines of posted entries only (see Offices.ViewAsync).
/// </summary>
public sealed class JournalSheetService(IDbContextFactory<ErbDbContext> factory)
{
    public const int MaxRows = 20000;

    public async Task<List<SheetOption>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        return rows.Select(p => new SheetOption(p.ProjectId, $"{p.ProjectCode} - {p.ProjectName}")).ToList();
    }

    public async Task<JeSheetResult> GetAsync(JeSheetFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var view = await Offices.ViewAsync(db, userId, filter.Office);
        if (!view.Allowed) return new JeSheetResult(new(), false);
        var mainIds = await Offices.MainIdsAsync(db);

        // the office is filtered before the row limit
        var query = from l in db.JournalEntryLines.AsNoTracking().ForOffice(view.Office, mainIds)
                    join je in db.JournalEntries.AsNoTracking() on l.JEId equals je.JEId
                    join a in db.ChartOfAccounts.AsNoTracking() on l.AccountId equals a.AccountId
                    select new { Line = l, Entry = je, a.AccountCode, a.AccountName };

        if (view.Fixed) query = query.Where(x => x.Entry.Status == "Posted" || x.Entry.Status == "Reversed");
        if (!string.IsNullOrEmpty(filter.Status)) query = query.Where(x => x.Entry.Status == filter.Status);
        if (!string.IsNullOrEmpty(filter.Type)) query = query.Where(x => x.Entry.JEType == filter.Type);
        if (filter.From is DateOnly from) query = query.Where(x => x.Entry.EntryDate >= from);
        if (filter.To is DateOnly to) query = query.Where(x => x.Entry.EntryDate <= to);
        if (filter.ProjectId is int projectId) query = query.Where(x => x.Line.ProjectId == projectId);
        if (filter.BudgetOnly) query = query.Where(x => x.Line.BudgetLineId != null);

        var raw = await query
            .OrderByDescending(x => x.Entry.EntryDate).ThenByDescending(x => x.Entry.JEId).ThenBy(x => x.Line.LineNumber)
            .Take(MaxRows + 1)
            .ToListAsync();
        var truncated = raw.Count > MaxRows;
        if (truncated) raw.RemoveAt(raw.Count - 1);

        // ---- what the lines and entries point to
        var projects = await db.Projects.AsNoTracking().Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        var projectById = projects.ToDictionary(p => p.ProjectId);
        var officeNames = await Offices.NamesAsync(db);

        var budgetIds = raw.Where(x => x.Line.BudgetLineId != null).Select(x => x.Line.BudgetLineId!.Value).Distinct().ToList();
        var budgets = new Dictionary<int, BudgetInfo>();
        if (budgetIds.Count > 0)
        {
            var budgetRows = await db.BudgetLines.AsNoTracking().Where(b => budgetIds.Contains(b.BudgetLineId))
                .Select(b => new BudgetInfo(b.BudgetLineId, b.BudgetCode, b.Description, b.ApprovedAmount, b.CommittedAmount, b.SpentAmount))
                .ToListAsync();
            budgets = budgetRows.ToDictionary(b => b.BudgetLineId);
        }

        var employeeIds = raw.Where(x => x.Line.EmployeeId != null).Select(x => x.Line.EmployeeId!.Value).Distinct().ToList();
        var employees = employeeIds.Count == 0 ? new Dictionary<int, string>()
            : await db.Users.AsNoTracking().Where(u => employeeIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var supplierIds = raw.Where(x => x.Line.SupplierId != null).Select(x => x.Line.SupplierId!.Value).Distinct().ToList();
        var suppliers = supplierIds.Count == 0 ? new Dictionary<int, string>()
            : await db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.SupplierId)).ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);

        // a reversal entry has no voucher of its own: use the one of the entry it reverses
        var reversalOfIds = raw.Where(x => x.Entry.ReversalOfJEId != null).Select(x => x.Entry.ReversalOfJEId!.Value).Distinct().ToList();
        var originals = reversalOfIds.Count == 0 ? new Dictionary<int, (int? PVId, int? SettlementId)>()
            : (await db.JournalEntries.AsNoTracking().Where(j => reversalOfIds.Contains(j.JEId))
                  .Select(j => new { j.JEId, j.PVId, j.SettlementId }).ToListAsync())
              .ToDictionary(j => j.JEId, j => (j.PVId, j.SettlementId));

        (int? PVId, int? SettlementId) SourceOf(int jeId, int? pvId, int? settlementId, int? reversalOf)
        {
            if (pvId is not null || settlementId is not null) return (pvId, settlementId);
            return reversalOf is int r && originals.TryGetValue(r, out var o) ? o : (null, null);
        }

        var sourceOfEntry = raw.Select(x => x.Entry).DistinctBy(e => e.JEId)
            .ToDictionary(e => e.JEId, e => SourceOf(e.JEId, e.PVId, e.SettlementId, e.ReversalOfJEId));

        var pvIds = sourceOfEntry.Values.Where(v => v.PVId != null).Select(v => v.PVId!.Value).Distinct().ToList();
        var seIds = sourceOfEntry.Values.Where(v => v.SettlementId != null).Select(v => v.SettlementId!.Value).Distinct().ToList();

        var vouchers = pvIds.Count == 0 ? new Dictionary<int, string>()
            : await db.PaymentVouchers.AsNoTracking().Where(p => pvIds.Contains(p.PVId)).ToDictionaryAsync(p => p.PVId, p => p.PVNumber);
        var settlements = seIds.Count == 0 ? new Dictionary<int, string>()
            : await db.AdvanceSettlements.AsNoTracking().Where(s => seIds.Contains(s.SettlementId))
                  .ToDictionaryAsync(s => s.SettlementId, s => s.SettlementNumber);

        // source number of each entry
        var sourceNumbers = sourceOfEntry.ToDictionary(x => x.Key,
            x => x.Value.PVId is int pv ? vouchers.GetValueOrDefault(pv)
                : x.Value.SettlementId is int se ? settlements.GetValueOrDefault(se) : null);

        // ---- build the rows
        var rows = new List<JeSheetRow>(raw.Count);
        foreach (var x in raw)
        {
            var l = x.Line; var e = x.Entry;
            var row = new JeSheetRow
            {
                JEId = e.JEId, JENumber = e.JENumber, EntryDate = e.EntryDate, JEType = e.JEType, JEStatus = e.Status,
                LineNumber = l.LineNumber, AccountCode = x.AccountCode, AccountName = x.AccountName, Description = l.Description,
                ProjectId = l.ProjectId, BudgetLineId = l.BudgetLineId,
                LocationId = l.LocationId, LocationName = Offices.NameOf(l.LocationId, officeNames, mainIds),
                SourceNumber = sourceNumbers.GetValueOrDefault(e.JEId),
                Currency = l.Currency.Trim(), ExchangeRate = l.ExchangeRate,
                Debit = l.DebitAmount, Credit = l.CreditAmount, DebitBase = l.DebitBase, CreditBase = l.CreditBase
            };
            if (l.ProjectId is int pid && projectById.TryGetValue(pid, out var p)) { row.ProjectCode = p.ProjectCode; row.ProjectName = p.ProjectName; }
            if (l.BudgetLineId is int bid && budgets.TryGetValue(bid, out var b))
            {
                row.BudgetCode = b.BudgetCode; row.BudgetDescription = b.Description;
                row.BudgetApproved = b.ApprovedAmount; row.BudgetCommitted = b.CommittedAmount; row.BudgetSpent = b.SpentAmount;
            }
            if (l.EmployeeId is int emp && employees.TryGetValue(emp, out var en)) row.Payee = en;
            else if (l.SupplierId is int sup && suppliers.TryGetValue(sup, out var sn)) row.Payee = sn;
            rows.Add(row);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search)) rows = rows.Where(r => Matches(r, filter.Search)).ToList();
        return new JeSheetResult(rows, truncated);
    }

    /// <summary>True when the text is found in any of the visible text columns of the row.</summary>
    public static bool Matches(JeSheetRow r, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return true;
        var t = text.Trim();
        bool Has(string? s) => s?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false;
        return Has(r.JENumber) || Has(r.Description) || Has(r.AccountCode) || Has(r.AccountName) || Has(r.ProjectCode) || Has(r.ProjectName)
            || Has(r.BudgetCode) || Has(r.BudgetDescription) || Has(r.LocationName) || Has(r.Payee) || Has(r.SourceNumber);
    }

    // ------------------------------------------------------------ CSV (opens in Excel)

    public async Task<byte[]> BuildCsvAsync(JeSheetFilter filter, string baseCurrency, int userId)
    {
        var result = await GetAsync(filter, userId);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();

        if (filter.BudgetOnly)
        {
            sb.AppendLine(string.Join(",", new[]
            {
                "Entry", "Date", "Type", "Status", "Project", "Budget line", "Budget line description", "Office", "Account", "Description", "Payee", "Source",
                "Currency", "Amount (debit - credit)", "Exchange rate", $"Amount ({baseCurrency})",
                "Budget approved", "Budget committed", "Budget spent", "Budget available"
            }));
            foreach (var r in result.Rows)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    Csv(r.JENumber), Csv(r.EntryDate.ToString("yyyy-MM-dd", inv)), Csv(r.JEType), Csv(r.JEStatus), Csv(r.ProjectCode), Csv(r.BudgetCode),
                    Csv(r.BudgetDescription), Csv(r.LocationName), Csv(r.AccountCode + " " + r.AccountName), Csv(r.Description), Csv(r.Payee), Csv(r.SourceNumber),
                    Csv(r.Currency), r.Net.ToString("0.00", inv), r.ExchangeRate.ToString("0.######", inv), r.NetBase.ToString("0.00", inv),
                    r.BudgetApproved.ToString("0.00", inv), r.BudgetCommitted.ToString("0.00", inv), r.BudgetSpent.ToString("0.00", inv), r.BudgetAvailable.ToString("0.00", inv)
                }));
            }
        }
        else
        {
            sb.AppendLine(string.Join(",", new[]
            {
                "Entry", "Date", "Type", "Status", "Line", "Account code", "Account", "Description", "Project", "Budget line", "Office", "Payee", "Source",
                "Currency", "Debit", "Credit", "Exchange rate", $"Debit ({baseCurrency})", $"Credit ({baseCurrency})"
            }));
            foreach (var r in result.Rows)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    Csv(r.JENumber), Csv(r.EntryDate.ToString("yyyy-MM-dd", inv)), Csv(r.JEType), Csv(r.JEStatus), r.LineNumber.ToString(inv),
                    Csv(r.AccountCode), Csv(r.AccountName), Csv(r.Description), Csv(r.ProjectCode), Csv(r.BudgetCode), Csv(r.LocationName), Csv(r.Payee), Csv(r.SourceNumber),
                    Csv(r.Currency), r.Debit.ToString("0.00", inv), r.Credit.ToString("0.00", inv), r.ExchangeRate.ToString("0.######", inv),
                    r.DebitBase.ToString("0.00", inv), r.CreditBase.ToString("0.00", inv)
                }));
            }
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
}

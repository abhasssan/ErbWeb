using System.Globalization;
using System.Text;
using ErbWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- shapes

/// <summary>An account of the chart with what the reports need to group and sign it.</summary>
public sealed class FinAccount
{
    public int AccountId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";          // Asset, Liability, NetAssets, Income, Expense
    public int? ParentId { get; set; }
    public bool IsPostable { get; set; }
    public string? FunctionalClass { get; set; }
    /// <summary>True for accounts whose balance is debit minus credit (assets, expenses).</summary>
    public bool DebitNormal { get; set; }
    public string Label => $"{Code} {Name}";
}

/// <summary>One posted journal line with its entry, in the base currency and its own currency.</summary>
public sealed class FinLine
{
    public int JEId { get; set; }
    public string JENumber { get; set; } = "";
    public DateOnly Date { get; set; }
    public string JEType { get; set; } = "";
    public string? EntryDescription { get; set; }
    public int LineNumber { get; set; }
    public int AccountId { get; set; }
    public int? ProjectId { get; set; }
    public string? Description { get; set; }
    public string Currency { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal DebitBase { get; set; }
    public decimal CreditBase { get; set; }
    public string? Payee { get; set; }
    public string? Source { get; set; }
}

/// <summary>The period. The end date is also the "as of" date of the balance sheet and the closing balances.</summary>
public sealed record FinFilter(DateOnly From, DateOnly To);

public sealed class TrialBalanceRow
{
    public FinAccount Account { get; set; } = null!;
    public decimal Opening { get; set; }      // signed: debit positive
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    public decimal Closing => Opening + Debit - Credit;
    public decimal ClosingDebit => Closing > 0 ? Closing : 0;
    public decimal ClosingCredit => Closing < 0 ? -Closing : 0;
}

/// <summary>An account amount in a statement, shown with its natural sign (an expense or an asset is positive when debit).</summary>
public sealed record StatementRow(FinAccount Account, decimal Amount);

/// <summary>A group of statement rows under a parent account.</summary>
public sealed record StatementGroup(string Title, List<StatementRow> Rows)
{
    public decimal Total => Rows.Sum(r => r.Amount);
}

public sealed class IncomeStatement
{
    public List<StatementGroup> Income { get; set; } = new();
    public List<StatementGroup> Expenses { get; set; } = new();
    public decimal TotalIncome => Income.Sum(g => g.Total);
    public decimal TotalExpenses => Expenses.Sum(g => g.Total);
    public decimal Surplus => TotalIncome - TotalExpenses;
}

public sealed class BalanceSheet
{
    public List<StatementGroup> Assets { get; set; } = new();
    public List<StatementGroup> Liabilities { get; set; } = new();
    public List<StatementGroup> NetAssets { get; set; } = new();
    /// <summary>Income minus expenses of every posted entry up to the date: the books have no closing entries.</summary>
    public decimal AccumulatedSurplus { get; set; }
    public decimal TotalAssets => Assets.Sum(g => g.Total);
    public decimal TotalLiabilities => Liabilities.Sum(g => g.Total);
    public decimal TotalNetAssets => NetAssets.Sum(g => g.Total) + AccumulatedSurplus;
    public decimal Difference => TotalAssets - TotalLiabilities - TotalNetAssets;
}

/// <summary>An account's movements with a running balance (general ledger and cash book).</summary>
public sealed class LedgerAccount
{
    public FinAccount Account { get; set; } = null!;
    public decimal Opening { get; set; }
    public List<(FinLine Line, decimal Balance)> Lines { get; set; } = new();
    public decimal Debits => Lines.Sum(l => l.Line.DebitBase);
    public decimal Credits => Lines.Sum(l => l.Line.CreditBase);
    public decimal Closing => Opening + (Account.DebitNormal ? Debits - Credits : Credits - Debits);
    /// <summary>Movement in each transaction currency: money in, money out.</summary>
    public List<(string Currency, decimal In, decimal Out)> ByCurrency => Lines
        .GroupBy(l => l.Line.Currency).OrderBy(g => g.Key)
        .Select(g => (g.Key, g.Sum(l => l.Line.Debit), g.Sum(l => l.Line.Credit))).ToList();
}

public sealed class FinanceData
{
    public string BaseCurrency { get; set; } = "USD";
    public List<FinAccount> Accounts { get; set; } = new();
    /// <summary>Every posted line up to the end date (before the start date counts toward opening balances).</summary>
    public List<FinLine> Lines { get; set; } = new();
    public FinFilter Filter { get; set; } = new(default, default);
}

/// <summary>
/// Standard finance reports from the posted journal: trial balance, income and expenditure, balance sheet,
/// general ledger and the cash and bank book. All amounts are in the base currency (each line's base amount);
/// the cash book also shows the transaction currency. A reversed entry stays in, because its posted reversal
/// cancels it. Drafts are left out.
/// </summary>
public sealed class FinanceReportService(IDbContextFactory<ErbDbContext> factory)
{
    public const string CashAndBankParentCode = "1100";

    public async Task<FinanceData> LoadAsync(FinFilter filter)
    {
        await using var db = await factory.CreateDbContextAsync();
        var data = new FinanceData
        {
            Filter = filter,
            BaseCurrency = (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD"
        };
        data.Accounts = (await db.ChartOfAccounts.AsNoTracking().OrderBy(a => a.AccountCode).ToListAsync())
            .Select(a => new FinAccount
            {
                AccountId = a.AccountId, Code = a.AccountCode.Trim(), Name = a.AccountName, Type = a.AccountType.Trim(),
                ParentId = a.ParentAccountId, IsPostable = a.IsPostable, FunctionalClass = a.FunctionalClass,
                DebitNormal = a.NormalBalance is null ? a.AccountType is "Asset" or "Expense" : a.NormalBalance.Trim() == "D"
            }).ToList();

        var query = from l in db.JournalEntryLines.AsNoTracking()
                    join j in db.JournalEntries.AsNoTracking() on l.JEId equals j.JEId
                    where (j.Status == "Posted" || j.Status == "Reversed") && j.EntryDate <= filter.To
                    select new { l, j };
        var rows = await query.OrderBy(x => x.j.EntryDate).ThenBy(x => x.j.JEId).ThenBy(x => x.l.LineNumber).ToListAsync();

        // payee and source document of each line
        var supplierIds = rows.Where(r => r.l.SupplierId != null).Select(r => r.l.SupplierId!.Value).Distinct().ToList();
        var suppliers = await db.Suppliers.AsNoTracking().Where(s => supplierIds.Contains(s.SupplierId)).ToDictionaryAsync(s => s.SupplierId, s => s.SupplierName);
        var employeeIds = rows.Where(r => r.l.EmployeeId != null).Select(r => r.l.EmployeeId!.Value).Distinct().ToList();
        var employees = await db.Users.AsNoTracking().Where(u => employeeIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var pvIds = rows.Where(r => r.j.PVId != null).Select(r => r.j.PVId!.Value).Distinct().ToList();
        var vouchers = await db.PaymentVouchers.AsNoTracking().Where(v => pvIds.Contains(v.PVId)).ToDictionaryAsync(v => v.PVId, v => v.PVNumber);
        var seIds = rows.Where(r => r.j.SettlementId != null).Select(r => r.j.SettlementId!.Value).Distinct().ToList();
        var settlements = await db.AdvanceSettlements.AsNoTracking().Where(s => seIds.Contains(s.SettlementId)).ToDictionaryAsync(s => s.SettlementId, s => s.SettlementNumber);

        data.Lines = rows.Select(r => new FinLine
        {
            JEId = r.j.JEId, JENumber = r.j.JENumber, Date = r.j.EntryDate, JEType = r.j.JEType, EntryDescription = r.j.Description,
            LineNumber = r.l.LineNumber, AccountId = r.l.AccountId, ProjectId = r.l.ProjectId, Description = r.l.Description,
            Currency = r.l.Currency.Trim(), Debit = r.l.DebitAmount, Credit = r.l.CreditAmount, DebitBase = r.l.DebitBase, CreditBase = r.l.CreditBase,
            Payee = r.l.SupplierId is int s ? suppliers.GetValueOrDefault(s) : r.l.EmployeeId is int e ? employees.GetValueOrDefault(e) : null,
            Source = r.j.PVId is int pv ? vouchers.GetValueOrDefault(pv) : r.j.SettlementId is int se ? settlements.GetValueOrDefault(se) : null
        }).ToList();
        return data;
    }

    public async Task<List<(int Id, string Label)>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        return rows.Select(p => (p.ProjectId, $"{p.ProjectCode} - {p.ProjectName}")).ToList();
    }

    // ============================================================ the reports (pure functions of the loaded data)

    private static decimal Signed(FinAccount a, decimal debit, decimal credit) => a.DebitNormal ? debit - credit : credit - debit;

    public static List<TrialBalanceRow> TrialBalance(FinanceData d, bool includeEmpty)
    {
        var from = d.Filter.From;
        var byAccount = d.Lines.GroupBy(l => l.AccountId).ToDictionary(g => g.Key, g => g.ToList());
        var rows = new List<TrialBalanceRow>();
        foreach (var a in d.Accounts.Where(a => a.IsPostable))
        {
            var lines = byAccount.GetValueOrDefault(a.AccountId) ?? new();
            var row = new TrialBalanceRow
            {
                Account = a,
                Opening = lines.Where(l => l.Date < from).Sum(l => l.DebitBase - l.CreditBase),
                Debit = lines.Where(l => l.Date >= from).Sum(l => l.DebitBase),
                Credit = lines.Where(l => l.Date >= from).Sum(l => l.CreditBase)
            };
            if (includeEmpty || lines.Count > 0) rows.Add(row);
        }
        return rows;
    }

    /// <summary>Statement rows for the postable accounts of some types, grouped under their parent account.</summary>
    private static List<StatementGroup> Groups(FinanceData d, string[] types, Func<FinLine, bool> inScope, bool includeEmpty)
    {
        var parents = d.Accounts.ToDictionary(a => a.AccountId);
        var sums = d.Lines.Where(inScope).GroupBy(l => l.AccountId)
            .ToDictionary(g => g.Key, g => (Debit: g.Sum(l => l.DebitBase), Credit: g.Sum(l => l.CreditBase)));
        return d.Accounts.Where(a => a.IsPostable && types.Contains(a.Type))
            .Select(a =>
            {
                var s = sums.GetValueOrDefault(a.AccountId);
                // statements show each section with its own natural sign (income and liabilities positive when credit)
                var naturalDebit = a.Type is "Asset" or "Expense";
                return (Account: a, Amount: naturalDebit ? s.Debit - s.Credit : s.Credit - s.Debit, Used: sums.ContainsKey(a.AccountId));
            })
            .Where(x => includeEmpty || x.Used)
            .GroupBy(x => x.Account.ParentId is int p && parents.TryGetValue(p, out var parent) ? parent.Label : "Other")
            .Select(g => new StatementGroup(g.Key, g.Select(x => new StatementRow(x.Account, x.Amount)).ToList()))
            .ToList();
    }

    /// <summary>Income and expenses of the period; with a project, only the lines booked to that project.</summary>
    public static IncomeStatement IncomeAndExpenditure(FinanceData d, bool includeEmpty, int? projectId = null)
    {
        bool InPeriod(FinLine l) => l.Date >= d.Filter.From && (projectId is null || l.ProjectId == projectId);
        return new IncomeStatement
        {
            Income = Groups(d, ["Income"], InPeriod, includeEmpty),
            Expenses = Groups(d, ["Expense"], InPeriod, includeEmpty)
        };
    }

    public static BalanceSheet BalanceSheetAsOf(FinanceData d, bool includeEmpty)
    {
        static bool All(FinLine _) => true;
        var types = d.Accounts.ToDictionary(a => a.AccountId, a => a.Type);
        var income = d.Lines.Where(l => types.GetValueOrDefault(l.AccountId) == "Income").Sum(l => l.CreditBase - l.DebitBase);
        var expense = d.Lines.Where(l => types.GetValueOrDefault(l.AccountId) == "Expense").Sum(l => l.DebitBase - l.CreditBase);
        return new BalanceSheet
        {
            Assets = Groups(d, ["Asset"], All, includeEmpty),
            Liabilities = Groups(d, ["Liability"], All, includeEmpty),
            NetAssets = Groups(d, ["NetAssets"], All, includeEmpty),
            AccumulatedSurplus = income - expense
        };
    }

    public static LedgerAccount Ledger(FinanceData d, FinAccount account)
    {
        var lines = d.Lines.Where(l => l.AccountId == account.AccountId).ToList();
        var ledger = new LedgerAccount
        {
            Account = account,
            Opening = lines.Where(l => l.Date < d.Filter.From).Sum(l => Signed(account, l.DebitBase, l.CreditBase))
        };
        var balance = ledger.Opening;
        foreach (var l in lines.Where(l => l.Date >= d.Filter.From))
        {
            balance += Signed(account, l.DebitBase, l.CreditBase);
            ledger.Lines.Add((l, balance));
        }
        return ledger;
    }

    /// <summary>The cash and bank accounts: the postable accounts under 1100 Cash and Bank.</summary>
    public static List<FinAccount> CashAccounts(FinanceData d)
    {
        var parent = d.Accounts.FirstOrDefault(a => a.Code == CashAndBankParentCode);
        if (parent is null) return new();
        var ids = new HashSet<int> { parent.AccountId };
        bool grew;
        do   // every level below Cash and Bank
        {
            grew = false;
            foreach (var a in d.Accounts.Where(a => a.ParentId is int p && ids.Contains(p) && !ids.Contains(a.AccountId)))
            { ids.Add(a.AccountId); grew = true; }
        } while (grew);
        return d.Accounts.Where(a => a.IsPostable && ids.Contains(a.AccountId) && a.AccountId != parent.AccountId).ToList();
    }

    // ============================================================ CSV (opens in Excel)

    public static byte[] Csv(string report, FinanceData d, int? accountId, bool includeEmpty, int? projectId = null)
    {
        var inv = CultureInfo.InvariantCulture;
        string N(decimal v) => v.ToString("0.00", inv);
        var sb = new StringBuilder();
        void Row(params string[] cells) => sb.AppendLine(string.Join(",", cells));
        var b = d.BaseCurrency;
        Row(Cell($"{Title(report)} - {d.Filter.From:yyyy-MM-dd} to {d.Filter.To:yyyy-MM-dd} - amounts in {b}"));

        switch (report)
        {
            case "tb":
                Row("Account code", "Account", "Type", "Opening balance (debit +)", "Debit", "Credit", "Closing debit", "Closing credit");
                foreach (var r in TrialBalance(d, includeEmpty))
                    Row(Cell(r.Account.Code), Cell(r.Account.Name), Cell(r.Account.Type), N(r.Opening), N(r.Debit), N(r.Credit), N(r.ClosingDebit), N(r.ClosingCredit));
                break;
            case "ie":
            {
                var s = IncomeAndExpenditure(d, includeEmpty, projectId);
                Row("Section", "Group", "Account code", "Account", "Amount");
                foreach (var g in s.Income) foreach (var r in g.Rows) Row("Income", Cell(g.Title), Cell(r.Account.Code), Cell(r.Account.Name), N(r.Amount));
                foreach (var g in s.Expenses) foreach (var r in g.Rows) Row("Expenses", Cell(g.Title), Cell(r.Account.Code), Cell(r.Account.Name), N(r.Amount));
                Row("Total income", "", "", "", N(s.TotalIncome));
                Row("Total expenses", "", "", "", N(s.TotalExpenses));
                Row("Surplus (deficit)", "", "", "", N(s.Surplus));
                break;
            }
            case "bs":
            {
                var s = BalanceSheetAsOf(d, includeEmpty);
                Row("Section", "Group", "Account code", "Account", "Amount");
                foreach (var (name, groups) in new[] { ("Assets", s.Assets), ("Liabilities", s.Liabilities), ("Net assets", s.NetAssets) })
                    foreach (var g in groups) foreach (var r in g.Rows) Row(name, Cell(g.Title), Cell(r.Account.Code), Cell(r.Account.Name), N(r.Amount));
                Row("Net assets", "", "", "Accumulated surplus (deficit)", N(s.AccumulatedSurplus));
                Row("Total assets", "", "", "", N(s.TotalAssets));
                Row("Total liabilities", "", "", "", N(s.TotalLiabilities));
                Row("Total net assets", "", "", "", N(s.TotalNetAssets));
                break;
            }
            default:   // "gl" or "cash": one account, or every account of the report
            {
                var accounts = report == "cash" ? CashAccounts(d) : d.Accounts.Where(a => a.IsPostable && d.Lines.Any(l => l.AccountId == a.AccountId)).ToList();
                if (accounts.Count == 0 && accountId is null) break;
                if (accountId is int id) accounts = d.Accounts.Where(a => a.AccountId == id).ToList();
                Row("Account", "Date", "Entry", "Type", "Source", "Payee", "Description", "Currency", "Amount in", "Amount out",
                    $"Debit ({b})", $"Credit ({b})", $"Balance ({b})");
                foreach (var a in accounts)
                {
                    var ledger = Ledger(d, a);
                    Row(Cell(a.Label), Cell(d.Filter.From.ToString("yyyy-MM-dd", inv)), "", "", "", "", "Opening balance", "", "", "", "", "", N(ledger.Opening));
                    foreach (var (l, bal) in ledger.Lines)
                        Row(Cell(a.Label), Cell(l.Date.ToString("yyyy-MM-dd", inv)), Cell(l.JENumber), Cell(l.JEType), Cell(l.Source), Cell(l.Payee),
                            Cell(l.Description ?? l.EntryDescription), Cell(l.Currency), N(l.Debit), N(l.Credit), N(l.DebitBase), N(l.CreditBase), N(bal));
                    Row(Cell(a.Label), Cell(d.Filter.To.ToString("yyyy-MM-dd", inv)), "", "", "", "", "Closing balance", "", "", "", N(ledger.Debits), N(ledger.Credits), N(ledger.Closing));
                }
                break;
            }
        }
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static string Title(string report) => report switch
    {
        "tb" => "Trial balance",
        "ie" => "Income and expenditure",
        "bs" => "Balance sheet",
        "gl" => "General ledger",
        "cash" => "Cash and bank book",
        _ => "Finance report"
    };

    private static string Cell(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}

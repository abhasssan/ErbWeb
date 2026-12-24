using System.Globalization;
using System.Text;
using ErbWeb.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>One row of vBudgetTransactionReport (alter_16). A budget line without transactions has one row with an empty TxnSource.</summary>
public sealed class BudgetTxRow
{
    public int BudgetLineId { get; set; }
    public int ProjectId { get; set; }
    public string ProjectCode { get; set; } = "";
    public string ProjectName { get; set; } = "";
    public string BudgetCode { get; set; } = "";
    public string? BudgetGroup { get; set; }
    public string? SubActivity { get; set; }
    public string? BudgetDescription { get; set; }
    public string BudgetCurrency { get; set; } = "";
    public decimal BudgetExchangeRate { get; set; }
    public decimal ApprovedAmount { get; set; }
    public decimal CommittedAmount { get; set; }
    public decimal SpentAmount { get; set; }
    public decimal RemainingAmount { get; set; }

    /// <summary>PV = payment voucher line, ADV = settled advance expense, CMT = open commitment (PR or PO not yet on a voucher), SAL = charged salaries (alter_37).</summary>
    public string? TxnSource { get; set; }
    public int? LineId { get; set; }
    public string? PRNumber { get; set; }
    public string? PONumber { get; set; }
    public string? PVNumber { get; set; }
    public string? SettlementNumber { get; set; }
    public string? AdvanceNumber { get; set; }
    /// <summary>PO, DP (direct purchase), AD (advance), or PR (approved request not ordered yet, commitments only).</summary>
    public string? VoucherType { get; set; }
    public string? PaymentMethod { get; set; }
    public string? Payee { get; set; }
    /// <summary>Supplier or Employee.</summary>
    public string? PayToType { get; set; }
    public string? TxnDescription { get; set; }
    public DateOnly? DocDate { get; set; }
    public DateOnly? PVDate { get; set; }
    public DateOnly? PayDate { get; set; }
    public string? Currency { get; set; }
    public decimal? ExchangeRate { get; set; }
    public decimal? Amount { get; set; }
    public decimal? AmountBase { get; set; }
    public string? LocationName { get; set; }
    public int? BudgetYear { get; set; }
    public int? BudgetQuarter { get; set; }
    public string? DocStatus { get; set; }
    /// <summary>The supplier's invoice; for an advance expense, the receipt number and expense date.</summary>
    public string? InvoiceNumber { get; set; }
    public DateOnly? InvoiceDate { get; set; }
    public string? BankAccount { get; set; }
    public string? PaymentReference { get; set; }
    /// <summary>Gross, tax withheld and net of the whole voucher; they repeat on each of its lines.</summary>
    public decimal? VoucherGross { get; set; }
    public decimal? VoucherTax { get; set; }
    public decimal? VoucherNet { get; set; }
    public int? JEId { get; set; }
    public string? JENumber { get; set; }
    public DateOnly? JEDate { get; set; }
    public string? JEStatus { get; set; }
    public string? DebitAccounts { get; set; }
    public string? CreditAccounts { get; set; }
    public int? PVId { get; set; }
    public int? SettlementId { get; set; }
    public int? AdvanceId { get; set; }
    public int? PRId { get; set; }
    public int? POId { get; set; }
    public int? OfficeId { get; set; }

    public bool IsCommitment => TxnSource == "CMT";

    /// <summary>The payment date; the voucher date until it is paid; the document date for an open commitment.</summary>
    public DateOnly? Date => PayDate ?? PVDate ?? DocDate;

    /// <summary>Counted in Spent: a paid voucher, or a closed settlement. The others are still on their way.</summary>
    public bool InSpent => TxnSource switch
    {
        "ADV" => DocStatus == "Closed",
        "PV" => DocStatus is "Paid" or "Closed",
        "SAL" => true,
        _ => false
    };

    /// <summary>A voucher or settlement not yet counted in spent (open commitments are not included).</summary>
    public bool Pending => !IsCommitment && !InSpent;

    public string TypeName => TxnSource == "SAL" ? "Salary" : TxnSource == "ADV" ? "Advance" : VoucherType?.Trim() switch
    {
        "DP" => "Direct purchase",
        "DV" => "Direct payment",
        "PR" => "Purchase request",
        _ => "Purchase order"
    };

    /// <summary>
    /// Where the cost comes from: PO, PR (direct purchase), PR, Direct payment (a voucher with no request), or Advance;
    /// "(open commitment)" when not yet on a voucher.
    /// </summary>
    public string SourceType => (TxnSource == "SAL" ? "Salary" : TxnSource == "ADV" ? "Advance" : VoucherType?.Trim() switch
    {
        "DP" => "PR (direct purchase)",
        "DV" => "Direct payment",
        "PR" => "PR",
        _ => "PO"
    }) + (IsCommitment ? " (open commitment)" : "");

    /// <summary>The number of the source document: the advance, the PO, the PR, or the voucher itself for a direct payment.</summary>
    public string? SourceNumber => TxnSource == "ADV" ? AdvanceNumber
        : VoucherType?.Trim() switch { "PO" => PONumber, "DV" => PVNumber, _ => PRNumber };

    /// <summary>The amount at the budget line's rate of today; differs from AmountBase when the rate changed after the voucher.</summary>
    public decimal? AmountAtBudgetRate(decimal budgetRate) => Amount is decimal a ? Math.Round(a * budgetRate, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>True when the row has a document that can carry attached files.</summary>
    public bool HasDocuments => PRId is not null || POId is not null || PVId is not null || AdvanceId is not null || SettlementId is not null;

    /// <summary>The documents whose attached files belong to this transaction.</summary>
    public RelatedDocs Docs => new(PRId, POId, PVId, AdvanceId, SettlementId);
}

public sealed record BudgetTxFilter(int? ProjectId = null, int Office = Offices.AllOffices, string? Type = null, string? State = null,
                                    int? Year = null, int? Quarter = null, DateOnly? From = null, DateOnly? To = null,
                                    string? Search = null, bool HideEmpty = false)
{
    /// <summary>A filter on the transactions is set, so budget lines without a match are left out.</summary>
    public bool NarrowsTransactions => Office != Offices.AllOffices || !string.IsNullOrEmpty(Type) || !string.IsNullOrEmpty(State)
                                       || Year is not null || Quarter is not null || From is not null || To is not null;
}

/// <summary>One budget line (its figures count once) with its transactions.</summary>
public sealed record BudgetTxGroup(BudgetTxRow Line, List<BudgetTxRow> Rows)
{
    public decimal InSpent => Rows.Where(r => r.InSpent).Sum(r => r.Amount ?? 0m);
    public decimal Pending => Rows.Where(r => r.Pending).Sum(r => r.Amount ?? 0m);
    public decimal Open => Rows.Where(r => r.IsCommitment).Sum(r => r.Amount ?? 0m);
    public decimal InSpentBase => Rows.Where(r => r.InSpent).Sum(r => r.AmountBase ?? 0m);
    public decimal PendingBase => Rows.Where(r => r.Pending).Sum(r => r.AmountBase ?? 0m);
    public decimal OpenBase => Rows.Where(r => r.IsCommitment).Sum(r => r.AmountBase ?? 0m);

    public decimal ToBase(decimal amount) => Math.Round(amount * Line.BudgetExchangeRate, 2, MidpointRounding.AwayFromZero);
}

public sealed record BudgetTxResult(OfficeView View, string BaseCurrency, List<BudgetTxGroup> Groups, string? Error = null);

/// <summary>
/// Budget lines with their payments and settled advance expenses (view vBudgetTransactionReport). Finance officers and
/// administrators only. A finance officer limited to a location sees that office's transactions; the budget figures are for all offices.
/// </summary>
public sealed class BudgetTransactionService(IDbContextFactory<ErbDbContext> factory, AttachmentService attachments)
{
    private const string Sql = """
        SELECT BudgetLineId, ProjectId, ProjectCode, ProjectName, BudgetCode, BudgetGroup, SubActivity, BudgetDescription, BudgetCurrency,
               BudgetExchangeRate, ApprovedAmount, CommittedAmount, SpentAmount, RemainingAmount, TxnSource, LineId, PRNumber, PONumber, PVNumber,
               SettlementNumber, AdvanceNumber, VoucherType, PaymentMethod, Payee, PayToType, TxnDescription, DocDate, PVDate, PayDate, Currency,
               ExchangeRate, Amount, AmountBase, LocationName, BudgetYear, BudgetQuarter, DocStatus, InvoiceNumber, InvoiceDate, BankAccount,
               PaymentReference, VoucherGross, VoucherTax, VoucherNet, JEId, JENumber, JEDate, JEStatus, DebitAccounts, CreditAccounts,
               PVId, SettlementId, AdvanceId, PRId, POId, OfficeId
        FROM dbo.vBudgetTransactionReport
        """;

    public async Task<List<SheetOption>> GetProjectsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).Select(p => new { p.ProjectId, p.ProjectCode, p.ProjectName }).ToListAsync();
        return rows.Select(p => new SheetOption(p.ProjectId, $"{p.ProjectCode} - {p.ProjectName}")).ToList();
    }

    public async Task<List<int>> GetYearsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.SubBudgets.AsNoTracking().Select(s => s.BudgetYear).Distinct().OrderByDescending(y => y).ToListAsync();
    }

    public async Task<List<OfficeOption>> GetBranchesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await Offices.BranchesAsync(db);
    }

    public async Task<BudgetTxResult> GetAsync(BudgetTxFilter filter, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var view = await Offices.ViewAsync(db, userId, filter.Office);
        var baseCurrency = (await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync())?.Trim() ?? "USD";
        if (!view.Allowed) return new BudgetTxResult(view, baseCurrency, new());

        List<BudgetTxRow> all;
        try
        {
            IQueryable<BudgetTxRow> query = db.Database.SqlQueryRaw<BudgetTxRow>(Sql);
            if (filter.ProjectId is int pid) query = query.Where(r => r.ProjectId == pid);
            all = await query.ToListAsync();
        }
        catch (SqlException ex) when (ex.Number is 208 or 207)   // the view, or one of its columns, is missing
        {
            return new BudgetTxResult(view, baseCurrency, new(),
                "The report is not installed on this database, or is an older version. Run ngo_procurement_alter_20_budget_transactions_accounts.sql first.");
        }

        var mainIds = await Offices.MainIdsAsync(db);
        await SalaryTransactions.AddAsync(db, all, mainIds);
        bool InOffice(BudgetTxRow r) => view.Office switch
        {
            Offices.AllOffices => true,
            Offices.MainOffice => Offices.Stored(r.OfficeId, mainIds) is null,
            _ => r.OfficeId == view.Office
        };
        bool Keep(BudgetTxRow r) =>
            r.TxnSource is not null && InOffice(r)
            && (string.IsNullOrEmpty(filter.Type) || (r.TxnSource switch { "ADV" => "AD", "SAL" => "SA", _ => r.VoucherType?.Trim() }) == filter.Type)
            && (filter.State switch
            {
                "paid" => r.InSpent,
                "pending" => r.Pending,
                "commitment" => r.IsCommitment,
                "actual" => !r.IsCommitment,
                _ => true
            })
            && (filter.Year is null || r.BudgetYear == filter.Year)
            && (filter.Quarter is null || r.BudgetQuarter == filter.Quarter)
            && (filter.From is null || r.Date >= filter.From)
            && (filter.To is null || r.Date <= filter.To);

        var groups = all.GroupBy(r => r.BudgetLineId)
            .Select(g => new BudgetTxGroup(g.First(),
                g.Where(Keep).OrderBy(r => r.Date).ThenBy(r => r.TxnSource).ThenBy(r => r.LineId).ToList()))
            .Where(g => g.Rows.Count > 0 || !(filter.HideEmpty || filter.NarrowsTransactions))
            .OrderBy(g => g.Line.ProjectCode, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Line.BudgetCode, NaturalCodeComparer.Instance)
            .ToList();
        return new BudgetTxResult(view, baseCurrency, Search(groups, filter.Search));
    }

    /// <summary>A match on the budget line keeps all its transactions; otherwise only the transactions that match.</summary>
    public static List<BudgetTxGroup> Search(List<BudgetTxGroup> groups, string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return groups;
        var t = text.Trim();
        bool Has(string? s) => s?.Contains(t, StringComparison.OrdinalIgnoreCase) ?? false;
        var result = new List<BudgetTxGroup>();
        foreach (var g in groups)
        {
            var l = g.Line;
            if (Has(l.BudgetCode) || Has(l.BudgetGroup) || Has(l.SubActivity) || Has(l.BudgetDescription) || Has(l.ProjectCode) || Has(l.ProjectName))
            {
                result.Add(g);
                continue;
            }
            var rows = g.Rows.Where(r => Has(r.PRNumber) || Has(r.PONumber) || Has(r.PVNumber) || Has(r.SettlementNumber) || Has(r.AdvanceNumber)
                                         || Has(r.Payee) || Has(r.PaymentMethod) || Has(r.LocationName) || Has(r.DocStatus) || Has(r.TxnDescription)
                                         || Has(r.InvoiceNumber) || Has(r.PaymentReference) || Has(r.JENumber) || Has(r.DebitAccounts)
                                         || Has(r.CreditAccounts)).ToList();
            if (rows.Count > 0) result.Add(new BudgetTxGroup(l, rows));
        }
        return result;
    }

    // ------------------------------------------------------------ CSV (opens in Excel)

    /// <summary>Null when the user may not read the report. <paramref name="baseUrl"/> (for example https://erp.example.org) makes the file links complete.</summary>
    public async Task<byte[]?> BuildCsvAsync(BudgetTxFilter filter, int userId, string baseUrl)
    {
        var result = await GetAsync(filter, userId);
        if (!result.View.Allowed) return null;
        var files = await attachments.RelatedManyAsync(result.Groups.SelectMany(g => g.Rows).Where(r => r.HasDocuments).Select(r => r.Docs).Distinct().ToList(), userId);
        baseUrl = baseUrl.TrimEnd('/');
        var inv = CultureInfo.InvariantCulture;
        string Num(decimal? v) => v?.ToString("0.00", inv) ?? "";
        string Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", inv) ?? "";

        var sb = new StringBuilder();
        if (result.Error is not null) sb.AppendLine(Csv(result.Error));
        if (result.View.Fixed)
            sb.AppendLine(Csv($"Transactions of {result.View.Name} only. The budget figures are for all offices together."));
        string[] txHeaders =
        [
            "Source type", "Source document", "PR", "PO", "PV", "Settlement", "Description", "Pay to type", "Pay to", "Invoice / receipt no.",
            "Invoice / expense date", "Method", "Bank account", "Payment reference", "Document date", "PV date", "Payment date", "Status",
            "Counted in spent", "Office", "Budget year", "Quarter", "Currency", "Amount", "Exchange rate", $"Amount ({result.BaseCurrency})",
            $"Amount at budget rate today ({result.BaseCurrency})", $"Exchange difference ({result.BaseCurrency})",
            "Voucher gross (whole voucher)", "Voucher tax withheld (whole voucher)", "Voucher net (whole voucher)",
            "JE number", "JE date", "JE status", "Debit account", "Credit account",
            "Files", "File names", "File links"
        ];
        sb.AppendLine(string.Join(",", new[] { "Project", "Project name", "Budget line", "Budget group", "Sub-activity", "Description", "Budget currency",
            "Approved", "Committed", "Spent", "Remaining", "First row of budget line (1 = yes)" }.Concat(txHeaders).Select(Csv)));
        foreach (var g in result.Groups)
        {
            var l = g.Line;
            var rows = g.Rows.Count > 0 ? g.Rows.Cast<BudgetTxRow?>() : [null];
            var first = true;
            foreach (var r in rows)
            {
                var cells = new List<string>
                {
                    Csv(l.ProjectCode), Csv(l.ProjectName), Csv(l.BudgetCode), Csv(l.BudgetGroup), Csv(l.SubActivity), Csv(l.BudgetDescription),
                    Csv(l.BudgetCurrency.Trim()), Num(l.ApprovedAmount), Num(l.CommittedAmount), Num(l.SpentAmount), Num(l.RemainingAmount), first ? "1" : "0"
                };
                if (r is null) cells.AddRange(Enumerable.Repeat("", txHeaders.Length));
                else
                {
                    var atBudget = r.AmountAtBudgetRate(l.BudgetExchangeRate);
                    cells.AddRange([
                        Csv(r.SourceType), Csv(r.SourceNumber), Csv(r.PRNumber), Csv(r.PONumber), Csv(r.PVNumber), Csv(r.SettlementNumber),
                        Csv(r.TxnDescription), Csv(r.PayToType), Csv(r.Payee), Csv(r.InvoiceNumber), Day(r.InvoiceDate), Csv(r.PaymentMethod),
                        Csv(r.BankAccount), Csv(r.PaymentReference), Day(r.DocDate), Day(r.PVDate), Day(r.PayDate), Csv(r.DocStatus),
                        r.IsCommitment ? "Open commitment" : r.InSpent ? "Yes" : "No", Csv(r.LocationName),
                        r.BudgetYear?.ToString(inv) ?? "", r.BudgetQuarter?.ToString(inv) ?? "", Csv(r.Currency?.Trim()), Num(r.Amount),
                        r.ExchangeRate?.ToString("0.######", inv) ?? "", Num(r.AmountBase), Num(atBudget), Num(atBudget - r.AmountBase),
                        Num(r.VoucherGross), Num(r.VoucherTax), Num(r.VoucherNet),
                        Csv(r.JENumber), Day(r.JEDate), Csv(r.JEStatus), Csv(r.DebitAccounts), Csv(r.CreditAccounts)
                    ]);
                    var related = r.HasDocuments ? files.GetValueOrDefault(r.Docs) : null;
                    cells.AddRange([
                        (related?.Count ?? 0).ToString(inv),
                        Csv(related is null ? null : string.Join("; ", related.Select(f => $"{f.DocNumber}: {f.FileName}"))),
                        Csv(related is null ? null : string.Join(" ", related.Select(f => $"{baseUrl}/files/{f.AttachmentId}")))
                    ]);
                }
                sb.AppendLine(string.Join(",", cells));
                first = false;
            }
        }
        // the byte order mark makes Excel read Arabic text correctly
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: true).GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    /// <summary>Quotes a text cell; a leading = + - @ is neutralised so Excel does not run it as a formula.</summary>
    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@\t\r".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}

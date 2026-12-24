using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

/// <summary>One row as read from the Excel file, before any checking.</summary>
public sealed class BudgetSheetRow
{
    /// <summary>The row number in Excel, so the user can find it.</summary>
    public int RowNumber { get; init; }
    public string BudgetCode { get; set; } = "";
    public string BudgetGroup { get; set; } = "";
    public string BudgetGroup2 { get; set; } = "";
    public string BudgetGroup3 { get; set; } = "";
    public string SubActivity { get; set; } = "";
    /// <summary>The file had no sub-activity on this row, so <see cref="SubActivity"/> was taken from the activity.</summary>
    public bool SubActivityFromActivity { get; set; }
    public string Description { get; set; } = "";
    public decimal? Amount { get; set; }
    /// <summary>What the amount cell shows. With no <see cref="Amount"/>, it could not be read as a number.</summary>
    public string AmountText { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal? Rate { get; set; }
    public string RateText { get; set; } = "";
    public string AccountCode { get; set; } = "";
    public string Activity { get; set; } = "";
    public string Location { get; set; } = "";
    public string FundCode { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal? Quantity { get; set; }
    public string QuantityText { get; set; } = "";
    public decimal? Duration { get; set; }
    public string DurationText { get; set; } = "";
    public decimal? UnitCost { get; set; }
    public string UnitCostText { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>Cells that could not be read at all.</summary>
    public List<string> ReadErrors { get; } = new();
    /// <summary>Things to look at that do not stop the upload, such as a line placed in a group by its position.</summary>
    public List<string> Notes { get; } = new();
}

/// <summary>The rows of an uploaded file.</summary>
public sealed class BudgetSheet
{
    public string SheetName { get; init; } = "";
    public List<BudgetSheetRow> Rows { get; } = new();
    /// <summary>Things that do not stop the upload but that the user should look at.</summary>
    public List<string> Warnings { get; } = new();
}

/// <summary>A row after checking: what would be saved, or why it cannot be.</summary>
public sealed class BudgetImportLine
{
    public required BudgetSheetRow Source { get; init; }
    /// <summary>The budget code that would be saved: the file's code, or a new unique one (see <see cref="CodeMadeUnique"/>).</summary>
    public string Code { get; set; } = "";
    public bool CodeMadeUnique { get; set; }
    /// <summary>The approved amount that would be saved; worked out from the units when the file leaves it blank.</summary>
    public decimal? Amount { get; set; }
    public bool AmountWorkedOut { get; set; }
    public int? LocationId { get; set; }
    public int? UnitId { get; set; }
    public string Currency { get; set; } = "";
    /// <summary>The rate that would be saved, or null when the row's rate is missing or wrong.</summary>
    public decimal? Rate { get; set; }
    public int? AccountId { get; set; }
    public string? AccountName { get; set; }
    public List<string> Errors { get; } = new();
    public bool IsValid => Errors.Count == 0;
}

public sealed record BudgetImportPreview(Project Project, List<BudgetImportLine> Lines)
{
    public int ErrorRows => Lines.Count(l => !l.IsValid);
    public bool CanImport => Lines.Count > 0 && ErrorRows == 0;
}

// ---------------------------------------------------------------- rules

/// <summary>
/// The checks on uploaded budget lines. They follow the New budget line form
/// (<see cref="MasterDataService.SaveBudgetSheetAsync"/>) and the column sizes of the database.
/// </summary>
public static partial class BudgetImportRules
{
    private const decimal MaxAmount = 9_999_999_999_999_999.99m;   // DECIMAL(18,2)
    private const decimal MaxRate = 999_999_999_999.999999m;       // DECIMAL(18,6)
    private const decimal MaxQuantity = 999_999_999_999_999.999m;  // DECIMAL(18,3)
    private const decimal MaxDuration = 9_999_999.99m;             // DECIMAL(9,2)

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();

    // 1250   1,250.50   -3.5 . A decimal comma such as 12,50 is refused instead of being read as 1250.
    [GeneratedRegex(@"^-?([0-9]{1,3}(,[0-9]{3})+|[0-9]+)(\.[0-9]+)?$")]
    private static partial Regex NumberPattern();

    /// <summary>Reads a number that Excel holds as text; null when it is not clearly a number.</summary>
    public static decimal? ParseNumber(string text) =>
        NumberPattern().IsMatch(text.Trim()) && decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value : null;

    public static List<BudgetImportLine> Check(IReadOnlyList<BudgetSheetRow> rows, Project project, string baseCurrency,
                                               IEnumerable<string> existingCodes, IReadOnlyList<ChartOfAccount> accounts,
                                               IReadOnlyList<Location> locations, IReadOnlyList<UnitOfMeasure> units, bool makeUnique)
    {
        // the database does not tell upper and lower case apart in codes, so neither do these checks
        var existing = existingCodes.Select(c => c.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = rows.Select(r => new BudgetImportLine { Source = r, Code = r.BudgetCode.Trim() }).ToList();
        if (makeUnique) MakeCodesUnique(lines, existing);

        var inFile = lines.Where(l => l.Code != "")
            .GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(l => l.Source.RowNumber).ToList(), StringComparer.OrdinalIgnoreCase);
        var projectCurrency = project.Currency.Trim().ToUpperInvariant();

        foreach (var line in lines)
        {
            var row = line.Source;
            var errors = line.Errors;
            errors.AddRange(row.ReadErrors);

            var code = line.Code;
            if (code == "") errors.Add(makeUnique ? "The budget code is missing, and there is no short activity code to make one from." : "The budget code is missing.");
            else
            {
                if (code.Length > 50) errors.Add("The budget code is longer than 50 characters.");
                if (existing.Contains(code)) errors.Add("This code already exists in the project. The upload only adds new lines (or tick \"Make repeated budget codes unique\").");
                var others = inFile[code].Where(n => n != row.RowNumber).ToList();
                if (others.Count > 0)
                    errors.Add($"The same code is also on Excel row {string.Join(", ", others.Take(5))}{(others.Count > 5 ? " and others" : "")}.");
            }
            if (row.BudgetGroup.Trim().Length > 150) errors.Add("The budget group is longer than 150 characters.");
            if (row.BudgetGroup2.Trim().Length > 150) errors.Add("Group level 2 is longer than 150 characters.");
            if (row.BudgetGroup3.Trim().Length > 150) errors.Add("Group level 3 is longer than 150 characters.");
            if (row.Activity.Trim().Length > 300) errors.Add("The activity is longer than 300 characters.");
            if (row.SubActivity.Trim().Length > 300) errors.Add("The sub-activity is longer than 300 characters.");
            if (row.Description.Trim().Length > 300) errors.Add("The description is longer than 300 characters.");
            if (row.FundCode.Trim().Length > 50) errors.Add("The fund code is longer than 50 characters.");
            if (row.Note.Trim().Length > 1000) errors.Add("The note is longer than 1,000 characters.");

            var locationName = row.Location.Trim();
            if (locationName != "")
            {
                var location = locations.FirstOrDefault(l => string.Equals(l.LocationName.Trim(), locationName, StringComparison.OrdinalIgnoreCase));
                if (location is null) errors.Add($"\"{locationName}\" is not a location in the system (see the Locations sheet of the template).");
                else line.LocationId = location.LocationId;
            }
            var unitName = row.Unit.Trim();
            if (unitName != "")
            {
                var unit = units.FirstOrDefault(u => u.IsActive && string.Equals(u.UnitName.Trim(), unitName, StringComparison.OrdinalIgnoreCase));
                if (unit is null) errors.Add($"\"{unitName}\" is not an active unit (see the Units sheet of the template).");
                else line.UnitId = unit.UnitId;
            }

            // units: quantity x duration x unit cost
            var unitsOk = true;
            if (row.Quantity is not decimal quantity)
            {
                if (row.QuantityText != "") { errors.Add($"The unit quantity \"{row.QuantityText}\" is not a valid number."); unitsOk = false; }
            }
            else if (quantity <= 0 || quantity > MaxQuantity || Math.Round(quantity, 3) != quantity)
            { errors.Add("The unit quantity must be more than zero, with at most three decimals."); unitsOk = false; }
            if (row.Duration is not decimal duration)
            {
                if (row.DurationText != "") { errors.Add($"The duration \"{row.DurationText}\" is not a valid number."); unitsOk = false; }
            }
            else if (duration <= 0 || duration > MaxDuration || Math.Round(duration, 2) != duration)
            { errors.Add("The duration must be more than zero, with at most two decimals."); unitsOk = false; }
            if (row.UnitCost is not decimal unitCost)
            {
                if (row.UnitCostText != "") { errors.Add($"The unit cost \"{row.UnitCostText}\" is not a valid number."); unitsOk = false; }
            }
            else if (unitCost < 0 || unitCost > MaxAmount || Math.Round(unitCost, 2) != unitCost)
            { errors.Add("The unit cost must be zero or more, with at most two decimals."); unitsOk = false; }

            decimal? worked = null;
            var hasQuantity = row.Quantity is not null;
            var hasCost = row.UnitCost is not null;
            if (unitsOk)
            {
                if (hasQuantity && hasCost) worked = Math.Round(row.Quantity!.Value * (row.Duration ?? 1m) * row.UnitCost!.Value, 2);
                else if (hasQuantity || hasCost || row.Duration is not null)
                    errors.Add("Give both the unit quantity and the unit cost (the duration is optional), or leave all three blank.");
            }

            if (row.Amount is not decimal amount)
            {
                if (row.AmountText != "") errors.Add($"The approved amount \"{row.AmountText}\" is not a valid number.");
                else if (worked is decimal w) { line.Amount = w; line.AmountWorkedOut = true; }
                else if (unitsOk) errors.Add("The approved amount is missing.");
            }
            else if (amount < 0) errors.Add("The approved amount cannot be negative.");
            else if (amount > MaxAmount) errors.Add("The approved amount is too large.");
            else if (Math.Round(amount, 2) != amount) errors.Add("The approved amount has more than two decimals.");
            else if (worked is decimal expected && Math.Abs(expected - amount) > 0.01m)
                errors.Add($"The approved amount {amount:N2} is not unit quantity x duration x unit cost ({expected:N2}).");
            else line.Amount = amount;
            if (line.Amount > MaxAmount) { errors.Add("The approved amount is too large."); line.Amount = null; }

            line.Currency = row.Currency.Trim() == "" ? projectCurrency : row.Currency.Trim().ToUpperInvariant();
            if (!CurrencyPattern().IsMatch(line.Currency)) errors.Add("The currency must be a 3-letter code such as USD.");
            else if (row.Rate is decimal given)
            {
                var rate = Math.Round(given, 6);
                if (rate <= 0) errors.Add("The exchange rate must be greater than zero.");
                else if (rate > MaxRate) errors.Add("The exchange rate is too large.");
                else if (line.Currency == baseCurrency && rate != 1m) errors.Add($"The rate of the base currency ({baseCurrency}) must be 1.");
                else line.Rate = rate;
            }
            else if (row.RateText != "") errors.Add($"The exchange rate \"{row.RateText}\" is not a valid number.");
            else if (line.Currency == baseCurrency) line.Rate = 1m;
            else if (line.Currency == projectCurrency) line.Rate = project.ExchangeRate;
            else errors.Add($"Enter the exchange rate: {line.Currency} is not the project's currency.");

            var accountCode = row.AccountCode.Trim();
            if (accountCode != "")
            {
                var account = accounts.FirstOrDefault(a => string.Equals(a.AccountCode.Trim(), accountCode, StringComparison.OrdinalIgnoreCase));
                if (account is null) errors.Add($"\"{accountCode}\" is not the code of an active expense account that accepts entries.");
                else
                {
                    line.AccountId = account.AccountId;
                    line.AccountName = account.AccountName;
                }
            }
        }
        return lines;
    }

    /// <summary>
    /// Gives each repeated or already used budget code a sequence: 2.1 used three times becomes 2.1-01, 2.1-02, 2.1-03.
    /// A blank code takes the activity's code (the activity text up to its first space, such as "2.1" in "2.1 Cash for work").
    /// Codes used once and new to the project stay as they are. A new code never matches one in the project or the file.
    /// </summary>
    private static void MakeCodesUnique(List<BudgetImportLine> lines, HashSet<string> existing)
    {
        foreach (var line in lines.Where(l => l.Code == ""))
        {
            var activity = line.Source.Activity.Trim();
            var activityCode = activity.Split(' ', 2)[0].Trim();
            if (activityCode.Length is > 0 and <= 40) line.Code = activityCode;
        }
        var taken = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Where(l => l.Code != "")) taken.Add(line.Code);

        foreach (var group in lines.Where(l => l.Code != "").GroupBy(l => l.Code, StringComparer.OrdinalIgnoreCase))
        {
            var isNew = !existing.Contains(group.Key);
            if (group.Count() == 1 && isNew && group.First().Code == group.First().Source.BudgetCode.Trim()) continue;
            var number = 0;
            foreach (var line in group)
            {
                string candidate;
                do candidate = $"{group.Key}-{++number:00}"; while (taken.Contains(candidate));
                taken.Add(candidate);
                line.Code = candidate;
                line.CodeMadeUnique = true;
            }
        }
    }
}

/// <summary>
/// Budgets laid out with group header rows: a row whose code has rows with longer codes under it (3, then 3.1, then 3.1.1)
/// is a group header, not a budget line. Each line takes group levels 1 to 3 from the headers its code starts with.
/// </summary>
public static class BudgetGroupHeaders
{
    private const int Levels = 3;

    /// <summary>"3 1 1", "3.1.1" and "3-1-1" are the same code: its parts are the letters and digits between other characters.</summary>
    public static string[] Parts(string code) =>
        System.Text.RegularExpressions.Regex.Split(code.Trim(), "[^A-Za-z0-9]+").Where(p => p.Length > 0).Select(p => p.ToUpperInvariant()).ToArray();

    private static bool StartsWith(string[] code, string[] prefix) =>
        prefix.Length > 0 && code.Length > prefix.Length && prefix.SequenceEqual(code.Take(prefix.Length));

    /// <summary>Takes the header rows out of <paramref name="sheet"/> and fills the group levels of the lines under them.</summary>
    public static void Apply(BudgetSheet sheet)
    {
        var rows = sheet.Rows;
        var parts = rows.ToDictionary(r => r, r => Parts(r.BudgetCode));

        // a header has a longer code under it, and no units (a row with quantity or unit cost is always a line)
        var headers = new List<BudgetSheetRow>();
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (parts[row].Length == 0 || row.Quantity is not null || row.UnitCost is not null) continue;
            if (rows.Skip(i + 1).Any(r => StartsWith(parts[r], parts[row]))) headers.Add(row);
        }
        if (headers.Count == 0)
        {
            sheet.Warnings.Add("\"Group header rows\" is on, but no header row was found: no code has longer codes under it (such as 3, then 3.1).");
            return;
        }

        string Name(BudgetSheetRow h)
        {
            var text = new[] { h.Activity, h.Description, h.SubActivityFromActivity ? "" : h.SubActivity, h.BudgetGroup }
                .Select(t => t.Trim()).FirstOrDefault(t => t.Length > 0 && t != h.BudgetCode.Trim()) ?? "";
            var name = text.StartsWith(h.BudgetCode.Trim(), StringComparison.OrdinalIgnoreCase) ? text : $"{h.BudgetCode.Trim()} {text}".Trim();
            return name.Length > 150 ? name[..150] : name;
        }
        List<BudgetSheetRow> Chain(BudgetSheetRow h) =>
            headers.Where(x => x == h || StartsWith(parts[h], parts[x])).OrderBy(x => parts[x].Length).ToList();

        var tooDeep = headers.Where(h => Chain(h).Count > Levels).ToList();
        var under = headers.ToDictionary(h => h, _ => new List<BudgetSheetRow>());
        BudgetSheetRow? lastHeader = null;
        foreach (var row in rows)
        {
            if (headers.Contains(row)) { lastHeader = row; continue; }

            // the deepest header the code starts with; prefix wins over position
            var byCode = headers.Where(h => StartsWith(parts[row], parts[h])).OrderByDescending(h => parts[h].Length).FirstOrDefault();
            var header = byCode ?? lastHeader;
            if (header is null) continue;
            if (byCode is null)
            {
                var name = Name(header);
                row.Notes.Add(parts[row].Length == 0
                    ? $"No code: placed in group \"{name}\", the header above it. Check that this is right."
                    : $"The code does not start with a group's code: placed in group \"{name}\", the header above it. Check that this is right.");
            }

            var chain = Chain(header);
            foreach (var h in chain) under[h].Add(row);
            var names = chain.Take(Levels).Select(Name).ToList();
            row.BudgetGroup = names.ElementAtOrDefault(0) ?? "";
            row.BudgetGroup2 = names.ElementAtOrDefault(1) ?? "";
            row.BudgetGroup3 = names.ElementAtOrDefault(2) ?? "";
            if (row.SubActivityFromActivity && row.Activity.Trim() == "")
                row.SubActivity = names.LastOrDefault() ?? row.SubActivity;   // no sub-activity or activity: use the deepest group
        }

        // a header's amount is a subtotal: compare it with its lines
        var mismatched = new List<string>();
        foreach (var h in headers)
        {
            decimal? subtotal = h.Amount;
            if (subtotal is null && h.Quantity is decimal q && h.UnitCost is decimal c) subtotal = q * (h.Duration ?? 1m) * c;
            if (subtotal is not decimal expected) continue;
            var sum = under[h].Sum(r => r.Amount ?? (r.Quantity is decimal q2 && r.UnitCost is decimal c2 ? Math.Round(q2 * (r.Duration ?? 1m) * c2, 2) : 0m));
            if (Math.Abs(sum - expected) > 0.01m) mismatched.Add($"{Name(h)} (row {h.RowNumber}): {expected:N2}, lines {sum:N2}");
        }

        rows.RemoveAll(headers.Contains);
        sheet.Warnings.Add($"{headers.Count} group header {(headers.Count == 1 ? "row was" : "rows were")} found and will not be saved as budget lines " +
                           $"(Excel rows {string.Join(", ", headers.Take(15).Select(h => h.RowNumber))}{(headers.Count > 15 ? ", ..." : "")}).");
        if (tooDeep.Count > 0)
            sheet.Warnings.Add($"Only {Levels} group levels are kept. These deeper headers are not used as groups: " +
                               string.Join(", ", tooDeep.Take(10).Select(Name)) + ".");
        if (mismatched.Count > 0)
            sheet.Warnings.Add("These group totals are not the sum of their lines: " + string.Join("; ", mismatched.Take(10)) +
                               (mismatched.Count > 10 ? "; and others." : "."));
        var placed = rows.Count(r => r.Notes.Count > 0);
        if (placed > 0)
            sheet.Warnings.Add($"{placed} {(placed == 1 ? "line was" : "lines were")} placed in a group by position, not by code. They are marked with ⚠ below.");
    }
}

// ---------------------------------------------------------------- database

/// <summary>Checks uploaded budget lines against the database and adds them to a project's master budget.</summary>
public sealed class BudgetImportService(IDbContextFactory<ErbDbContext> factory, MasterDataService data, PageAccess pages)
{
    public async Task<BudgetImportPreview?> CheckAsync(BudgetSheet sheet, int projectId, bool makeUnique)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await CheckAsync(db, sheet, projectId, makeUnique);
    }

    private async Task<BudgetImportPreview?> CheckAsync(ErbDbContext db, BudgetSheet sheet, int projectId, bool makeUnique)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return null;
        var codes = await db.BudgetLines.AsNoTracking().Where(b => b.ProjectId == projectId).Select(b => b.BudgetCode).ToListAsync();
        var accounts = await data.GetExpenseAccountsAsync();
        var baseCurrency = await data.GetBaseCurrencyAsync();
        var locations = await db.Locations.AsNoTracking().ToListAsync();
        var units = await db.Units.AsNoTracking().ToListAsync();
        return new BudgetImportPreview(project,
            BudgetImportRules.Check(sheet.Rows, project, baseCurrency, codes, accounts, locations, units, makeUnique));
    }

    /// <summary>
    /// Adds every row as a new budget line, or none of them. The rows are checked again first, because the data
    /// may have changed since the preview. Existing budget lines are never changed.
    /// </summary>
    public async Task<(Result Result, BudgetImportPreview? Preview)> ImportAsync(BudgetSheet sheet, int projectId, bool makeUnique, int userId)
    {
        if (await pages.EditBlockedAsync(userId, AppPages.BudgetLines) is { } denied) return (denied, null);
        await using var db = await factory.CreateDbContextAsync();
        if (await LocationRules.SetupBlockedAsync(db, userId) is { } blocked) return (blocked, null);
        var preview = await CheckAsync(db, sheet, projectId, makeUnique);
        if (preview is null) return (Result.Fail("The project no longer exists."), null);
        if (!preview.CanImport) return (Result.Fail("The data has changed since the preview. Check the rows marked in red."), preview);

        foreach (var line in preview.Lines)
        {
            var row = line.Source;
            db.BudgetLines.Add(new BudgetLine
            {
                ProjectId = projectId,
                BudgetCode = line.Code,
                BudgetGroup = Clean(row.BudgetGroup),
                BudgetGroup2 = Clean(row.BudgetGroup2),
                BudgetGroup3 = Clean(row.BudgetGroup3),
                SubActivity = Clean(row.SubActivity),
                Description = Clean(row.Description),
                ApprovedAmount = line.Amount!.Value,
                LocationId = line.LocationId,
                FundCode = Clean(row.FundCode),
                Activity = Clean(row.Activity),
                UnitId = line.UnitId,
                UnitQuantity = row.Quantity,
                Duration = row.Duration,
                UnitCost = row.UnitCost,
                Note = Clean(row.Note),
                CommittedAmount = 0,
                SpentAmount = 0,
                Currency = line.Currency,
                ExchangeRate = line.Rate!.Value,
                AccountId = line.AccountId,
                BudgetAccountType = "Expense"
            });
        }
        // one SaveChanges is one database transaction; a code added meanwhile by someone else fails all of it
        return (await db.TrySaveAsync(), preview);
    }

    // ------------------------------------------------------------ saved column maps

    public async Task<List<BudgetImportFormat>> GetFormatsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.BudgetImportFormats.AsNoTracking().OrderBy(f => f.FormatName).ToListAsync();
    }

    public async Task<BudgetImportFormat?> GetFormatAsync(int formatId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.BudgetImportFormats.AsNoTracking().FirstOrDefaultAsync(f => f.FormatId == formatId);
    }

    /// <summary>The key in a saved map that turns on "Group header rows".</summary>
    public const string GroupHeadersKey = "#GroupHeaders";

    /// <summary>
    /// The saved map as budget line column -> file heading ("@F" for a column without a heading), plus "#" keys:
    /// <see cref="GroupHeadersKey"/> and <see cref="BudgetImportExcel.OrderKey"/> (the column order of the layout).
    /// </summary>
    public static Dictionary<string, string> MapOf(BudgetImportFormat format)
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(format.ColumnMap) ?? new(); }
        catch (JsonException) { return new(); }
    }

    /// <summary>Saves the layout's column map under a name; a map with the same name is replaced.</summary>
    public async Task<Result> SaveFormatAsync(string name, BudgetFileLayout layout, int userId)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return Result.Fail("Enter a name for the column map.");
        if (name.Length > 100) return Result.Fail("The name can have at most 100 characters.");
        if (layout.Map.Count == 0) return Result.Fail("No column is mapped yet.");
        var mapped = layout.Map
            .Select(m => (Field: m.Key, Column: layout.Columns.FirstOrDefault(c => c.Number == m.Value)))
            .Where(m => m.Column is not null)
            .OrderBy(m => m.Column!.Number)   // the layout keeps the file's column order, for its template
            .ToList();
        var headings = mapped.ToDictionary(m => m.Field, m => m.Column!.Heading != "" ? m.Column.Heading : "@" + m.Column.Letter);
        headings[BudgetImportExcel.OrderKey] = string.Join("|", mapped.Select(m => m.Field));
        if (layout.GroupHeaders) headings[GroupHeadersKey] = "on";

        await using var db = await factory.CreateDbContextAsync();
        var format = await db.BudgetImportFormats.FirstOrDefaultAsync(f => f.FormatName == name);
        if (format is null) db.BudgetImportFormats.Add(format = new BudgetImportFormat { FormatName = name });
        format.SheetName = layout.SheetName.Length > 100 ? null : layout.SheetName;
        format.HeadingRow = layout.HeadingRow;
        format.ColumnMap = JsonSerializer.Serialize(headings);
        format.UpdatedAt = DateTime.Now;
        format.UpdatedById = userId;
        return await db.TrySaveAsync();
    }

    /// <summary>
    /// Saves a layout designed on screen (column order, shown columns, Excel headings) under a name; a layout with the same name is
    /// replaced, keeping its sheet, heading row and "Group header rows" option.
    /// </summary>
    public async Task<Result> SaveLayoutAsync(string name, IReadOnlyList<BudgetTemplateColumn> columns, int userId)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) return Result.Fail("Enter a name for the layout.");
        if (name.Length > 100) return Result.Fail("The name can have at most 100 characters.");
        if (BudgetImportExcel.CheckDesign(columns) is { } problem) return Result.Fail(problem);
        var map = BudgetImportExcel.MapOfDesign(columns);

        await using var db = await factory.CreateDbContextAsync();
        var format = await db.BudgetImportFormats.FirstOrDefaultAsync(f => f.FormatName == name);
        if (format is null) db.BudgetImportFormats.Add(format = new BudgetImportFormat { FormatName = name, HeadingRow = 1 });
        else if (MapOf(format).ContainsKey(GroupHeadersKey)) map[GroupHeadersKey] = "on";
        format.ColumnMap = JsonSerializer.Serialize(map);
        format.UpdatedAt = DateTime.Now;
        format.UpdatedById = userId;
        return await db.TrySaveAsync();
    }

    public async Task<Result> DeleteFormatAsync(int formatId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var format = await db.BudgetImportFormats.FindAsync(formatId);
        if (format is null) return Result.Success();
        db.BudgetImportFormats.Remove(format);
        return await db.TrySaveAsync();
    }

    private static string? Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

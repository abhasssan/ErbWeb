using ClosedXML.Excel;
using ErbWeb.Data.Entities;

namespace ErbWeb.Services;

/// <summary>A column of an uploaded file: its number and letter, its heading and an example value.</summary>
public sealed record BudgetFileColumn(int Number, string Letter, string Heading, string Sample)
{
    public string Label => Heading != "" ? $"{Letter}: {Heading}" : $"{Letter} (no heading)";
}

/// <summary>What an uploaded file holds, and which file column each budget line column is read from.</summary>
public sealed class BudgetFileLayout
{
    public List<string> Sheets { get; set; } = new();
    public string SheetName { get; set; } = "";
    public int HeadingRow { get; set; } = 1;
    public List<BudgetFileColumn> Columns { get; } = new();
    /// <summary>The file has group header rows (3, 3.1, 3.1.1 ...) between the budget lines; see <see cref="BudgetGroupHeaders"/>.</summary>
    public bool GroupHeaders { get; set; }
    /// <summary>Budget line column -> file column number. A budget line column that is not here is left blank.</summary>
    public Dictionary<string, int> Map { get; } = new();
}

/// <summary>One column of a budget layout as the user designs it: its place, whether it is in the template, and its Excel heading.</summary>
public sealed class BudgetTemplateColumn
{
    public required string Field { get; init; }
    public string Heading { get; set; } = "";
    public bool Show { get; set; } = true;
    /// <summary>Budget code and Approved amount are always in the template.</summary>
    public bool Required => BudgetImportExcel.IsRequiredColumn(Field);
}

/// <summary>Reads an uploaded .xlsx file of budget lines and makes the empty template.</summary>
public static class BudgetImportExcel
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MaxRows = 1000;
    private const int MaxColumns = 100;
    private const int HeadingSearchRows = 20;
    private const string DataSheetName = "Budget lines";

    private const string Code = "Budget code", Group = "Budget group", SubActivity = "Sub-activity", Description = "Description",
                         Amount = "Approved amount", Currency = "Currency", Rate = "Exchange rate", Account = "Account code",
                         Activity = "Activity", Location = "Location", Fund = "Fund code", Unit = "Unit of measure",
                         Quantity = "Unit quantity", Duration = "Duration", UnitCost = "Unit cost", Note = "Note",
                         Group2 = "Group level 2", Group3 = "Group level 3";

    /// <summary>The template's columns: the budget line's columns, in the order of the Master budget sheet.</summary>
    private static readonly (string Heading, int Width)[] Columns =
    [
        (Group, 26), (Group2, 22), (Group3, 22), (Code, 14), (Location, 18), (Fund, 14), (Activity, 30), (SubActivity, 32), (Description, 36),
        (Unit, 15), (Quantity, 13), (Duration, 11), (UnitCost, 14), (Account, 14), (Currency, 10), (Rate, 13), (Amount, 17), (Note, 40)
    ];

    /// <summary>Other headings accepted for each column, such as the short names of the Master budget sheet.</summary>
    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        [Code] = ["Code", "Budget line code", "Line code"],
        [Group] = ["Group", "Group level 1", "Level 1", "Group 1"],
        [Group2] = ["Group 2", "Level 2", "Sub group", "Subgroup"],
        [Group3] = ["Group 3", "Level 3"],
        [SubActivity] = ["Subactivity"],
        [Account] = ["Expense account", "Account"],
        [Currency] = ["Cur"],
        [Rate] = ["Rate"],
        [Amount] = ["Approved", "Amount", "Approved budget"],
        [Activity] = ["Activity name", "Main activity"],
        [Location] = ["Office"],
        [Fund] = ["Fund", "Fund Codes"],
        [Unit] = ["Unit", "UoM", "Unit of measurement"],
        [Quantity] = ["Quantity", "Qty", "Unit qty", "No of units"],
        [Duration] = ["Frequency", "Freq"],
        [UnitCost] = ["Unit price", "Cost per unit", "Rate per unit"],
        [Note] = ["Notes", "Remarks", "Comment", "Comments"]
    };

    private static readonly string[] Known = [.. Columns.Select(c => c.Heading)];

    /// <summary>Headings are matched on their letters only, so "Sub activity" is the same as "Sub-activity".</summary>
    private static string Letters(string heading) => new string(heading.Where(char.IsLetter).ToArray()).ToLowerInvariant();

    /// <summary>The column a heading stands for, or null. "Rate to USD" (the Master budget heading) is the exchange rate.</summary>
    private static string? ColumnFor(string heading)
    {
        var letters = Letters(heading);
        if (letters == "") return null;
        foreach (var known in Known)
        {
            if (Letters(known) == letters) return known;
            if (Aliases.TryGetValue(known, out var others) && others.Any(a => Letters(a) == letters)) return known;
        }
        return letters.StartsWith("rateto") ? Rate : null;
    }

    /// <summary>The budget line columns a file can fill, in the template's order.</summary>
    public static IReadOnlyList<string> Fields { get; } = [.. Columns.Select(c => c.Heading)];

    /// <summary>Budget line columns that the upload cannot do without (one of each pair).</summary>
    public static string RequiredNote => $"Map \"{Code}\" (or \"{Activity}\" with the unique-code option), and \"{Amount}\" or \"{Quantity}\" with \"{UnitCost}\".";

    // ------------------------------------------------------------ budget layouts (column order, shown columns, headings)

    /// <summary>The key in a saved map that keeps the column order, as budget line columns joined by "|".</summary>
    public const string OrderKey = "#Order";

    public static bool IsRequiredColumn(string field) => field is Code or Amount;

    /// <summary>
    /// The columns of a saved layout in its order, then the columns it leaves out (hidden). With no saved map: every column,
    /// in the standard order, with the standard headings.
    /// </summary>
    public static List<BudgetTemplateColumn> DesignOf(IReadOnlyDictionary<string, string>? saved)
    {
        if (saved is null) return Fields.Select(f => new BudgetTemplateColumn { Field = f, Heading = f }).ToList();
        var order = saved.TryGetValue(OrderKey, out var o) ? o.Split('|') : [];
        var result = order.Concat(saved.Keys)
            .Where(f => Fields.Contains(f) && saved.ContainsKey(f)).Distinct()
            .Select(f => new BudgetTemplateColumn { Field = f, Heading = saved[f].StartsWith('@') ? f : saved[f], Show = true })
            .ToList();
        result.AddRange(Fields.Where(f => result.All(r => r.Field != f))
                              .Select(f => new BudgetTemplateColumn { Field = f, Heading = f, Show = IsRequiredColumn(f) }));
        return result;
    }

    /// <summary>What is wrong with a layout before it is saved, or null.</summary>
    public static string? CheckDesign(IReadOnlyList<BudgetTemplateColumn> columns)
    {
        var shown = columns.Where(c => c.Show || c.Required).ToList();
        var seen = new Dictionary<string, BudgetTemplateColumn>();
        foreach (var c in shown)
        {
            var heading = (c.Heading ?? "").Trim();
            if (heading == "") return $"Enter the Excel heading of \"{c.Field}\".";
            if (heading.Length > 100) return $"The heading of \"{c.Field}\" can have at most 100 characters.";
            var letters = Letters(heading);
            if (letters == "") return $"The heading of \"{c.Field}\" needs at least one letter: headings are matched on their letters.";
            if (seen.TryGetValue(letters, out var other))
                return $"\"{other.Field}\" and \"{c.Field}\" have the same heading (\"{heading}\"). Give each column its own heading.";
            seen[letters] = c;
        }
        return null;
    }

    /// <summary>The map that is saved for a layout: each shown column -> its heading, and the order.</summary>
    public static Dictionary<string, string> MapOfDesign(IReadOnlyList<BudgetTemplateColumn> columns)
    {
        var shown = columns.Where(c => c.Show || c.Required).ToList();
        var map = shown.ToDictionary(c => c.Field, c => c.Heading.Trim());
        map[OrderKey] = string.Join("|", shown.Select(c => c.Field));
        return map;
    }

    private const string FileError = "This file could not be read. Save it in Excel as \"Excel Workbook (.xlsx)\", without a password, and try again.";

    /// <summary>
    /// Looks at a file before it is read: its sheets, the row that holds the headings, each column with an example value,
    /// and a suggested budget line column for each. <paramref name="sheetName"/> and <paramref name="headingRow"/> are found
    /// when not given. <paramref name="saved"/> (budget line column -> file heading) comes from a saved column map.
    /// The stream must be seekable and already in memory: the browser's upload stream cannot be read directly.
    /// </summary>
    public static (Result Result, BudgetFileLayout? Layout) Inspect(Stream stream, string? sheetName = null, int? headingRow = null,
                                                                    IReadOnlyDictionary<string, string>? saved = null)
    {
        try
        {
            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            var visible = workbook.Worksheets.Where(w => w.Visibility == XLWorksheetVisibility.Visible).ToList();
            var sheet = (sheetName is null ? null : visible.FirstOrDefault(w => string.Equals(w.Name, sheetName, StringComparison.OrdinalIgnoreCase)))
                        ?? visible.FirstOrDefault(w => string.Equals(w.Name, DataSheetName, StringComparison.OrdinalIgnoreCase))
                        ?? visible.FirstOrDefault();
            if (sheet is null) return (Result.Fail("The file has no sheet to read."), null);

            var layout = new BudgetFileLayout
            {
                Sheets = visible.Select(w => w.Name).ToList(), SheetName = sheet.Name,
                GroupHeaders = saved?.ContainsKey(BudgetImportService.GroupHeadersKey) ?? false
            };
            var usedRows = sheet.RowsUsed().ToList();
            if (usedRows.Count == 0) return (Result.Success(), layout);
            var lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, MaxColumns);

            var row = headingRow is int given and > 0 ? given : FindHeadingRow(sheet, usedRows, lastColumn);
            if (saved is not null)
            {
                // a layout's headings may stand in another row of this file (its template has them in row 1): take the row with the most of them
                var wanted = saved.Where(s => !s.Key.StartsWith('#') && !s.Value.StartsWith('@'))
                                  .Select(s => Letters(s.Value)).Where(l => l != "").ToHashSet();
                int Hits(int r) => Enumerable.Range(1, lastColumn).Count(c => wanted.Contains(Letters(HeadingText(sheet.Cell(r, c)))));
                if (wanted.Count > 0)
                {
                    var best = usedRows.Select(r => r.RowNumber()).Where(n => n <= HeadingSearchRows)
                                       .OrderByDescending(Hits).ThenBy(n => n).FirstOrDefault(row);
                    if (Hits(best) > Hits(row)) row = best;
                }
            }
            layout.HeadingRow = row;
            var below = usedRows.Where(r => r.RowNumber() > row).Take(50).ToList();
            for (var c = 1; c <= lastColumn; c++)
            {
                var heading = HeadingText(sheet.Cell(row, c));
                var sampleCell = below.Select(r => r.Cell(c)).FirstOrDefault(x => !IsBlank(x));
                var sample = sampleCell is null ? "" : SafeText(sampleCell);
                if (heading == "" && sample == "") continue;
                layout.Columns.Add(new BudgetFileColumn(c, sheet.Cell(row, c).Address.ColumnLetter, heading,
                                                        sample.Length > 40 ? sample[..40] + "…" : sample));
            }

            foreach (var field in Fields)
            {
                BudgetFileColumn? match = null;
                if (saved is not null && saved.TryGetValue(field, out var savedHeading))
                    match = savedHeading.StartsWith('@')   // a column without a heading is saved by its letter, such as "@F"
                        ? layout.Columns.FirstOrDefault(x => string.Equals("@" + x.Letter, savedHeading, StringComparison.OrdinalIgnoreCase))
                        : layout.Columns.FirstOrDefault(x => x.Heading != "" && Letters(x.Heading) == Letters(savedHeading));
                else if (saved is null)
                    match = layout.Columns.FirstOrDefault(x => ColumnFor(x.Heading) == field && !layout.Map.ContainsValue(x.Number));
                if (match is not null) layout.Map[field] = match.Number;
            }
            return (Result.Success(), layout);
        }
        catch (Exception)   // a damaged, protected or renamed file can fail in many ways inside the Excel library
        {
            return (Result.Fail(FileError), null);
        }
    }

    /// <summary>The row of the "Budget code" heading, else the row with the most known headings, else the row with the most text.</summary>
    private static int FindHeadingRow(IXLWorksheet sheet, List<IXLRow> usedRows, int lastColumn)
    {
        var top = usedRows.Where(r => r.RowNumber() <= HeadingSearchRows).ToList();
        var withCode = top.FirstOrDefault(r => Enumerable.Range(1, lastColumn).Any(c => ColumnFor(HeadingText(r.Cell(c))) == Code));
        if (withCode is not null) return withCode.RowNumber();
        int Known(IXLRow r) => Enumerable.Range(1, lastColumn).Count(c => ColumnFor(HeadingText(r.Cell(c))) is not null);
        int Texts(IXLRow r) => Enumerable.Range(1, lastColumn).Count(c => !r.Cell(c).HasFormula && r.Cell(c).Value.IsText);
        var best = top.OrderByDescending(Known).ThenByDescending(Texts).ThenBy(r => r.RowNumber()).FirstOrDefault();
        return best?.RowNumber() ?? 1;
    }

    private static string SafeText(IXLCell cell)
    {
        try { return cell.GetFormattedString().Trim(); }
        catch (Exception) { return ""; }
    }

    /// <summary>
    /// Reads the rows under <paramref name="headingRow"/> of the sheet, taking each budget line column from the file column
    /// that <paramref name="map"/> gives (budget line column -> column number). Columns of the file that are not mapped are left out.
    /// </summary>
    public static (Result Result, BudgetSheet? Sheet) Read(Stream stream, string sheetName, int headingRow, IReadOnlyDictionary<string, int> map,
                                                           bool groupHeaders = false)
    {
        var (result, sheet) = ReadRows(stream, sheetName, headingRow, map);
        if (result.Ok && sheet is not null && groupHeaders)
        {
            if (!map.ContainsKey(Code)) return Fail($"\"Group header rows\" needs the \"{Code}\" column: the headers are found by their codes.");
            BudgetGroupHeaders.Apply(sheet);
            if (sheet.Rows.Count == 0) return Fail("Every row is a group header: no budget line is left.");
        }
        return (result, sheet);
    }

    private static (Result Result, BudgetSheet? Sheet) ReadRows(Stream stream, string sheetName, int headingRow, IReadOnlyDictionary<string, int> map)
    {
        if (!map.ContainsKey(Code) && !map.ContainsKey(Activity))
            return Fail($"Choose the file column for \"{Code}\" (or for \"{Activity}\", with the unique-code option).");
        if (!map.ContainsKey(Amount) && !(map.ContainsKey(Quantity) && map.ContainsKey(UnitCost)))
            return Fail($"Choose the file column for \"{Amount}\", or for \"{Quantity}\" and \"{UnitCost}\" so that it can be worked out.");
        try
        {
            stream.Position = 0;
            using var workbook = new XLWorkbook(stream);
            var sheet = workbook.Worksheets.FirstOrDefault(w => string.Equals(w.Name, sheetName, StringComparison.OrdinalIgnoreCase));
            return sheet is null ? Fail($"The file has no sheet \"{sheetName}\".") : ReadSheet(sheet, headingRow, map);
        }
        catch (Exception)
        {
            return Fail(FileError);
        }
    }

    private static (Result, BudgetSheet?) Fail(string message) => (Result.Fail(message), null);

    private static (Result, BudgetSheet?) ReadSheet(IXLWorksheet sheet, int headingRow, IReadOnlyDictionary<string, int> map)
    {
        var usedRows = sheet.RowsUsed().ToList();
        if (usedRows.Count == 0) return Fail($"Sheet \"{sheet.Name}\" is empty.");
        var lastColumn = Math.Min(sheet.LastColumnUsed()?.ColumnNumber() ?? 1, MaxColumns);
        var below = usedRows.Where(r => r.RowNumber() > headingRow).ToList();
        var columns = map.Values.Distinct().ToList();

        var result = new BudgetSheet { SheetName = sheet.Name };
        var ignored = new List<string>();
        for (var c = 1; c <= lastColumn; c++)
        {
            if (columns.Contains(c) || below.All(r => IsBlank(r.Cell(c)))) continue;
            var text = HeadingText(sheet.Cell(headingRow, c));
            ignored.Add(text != "" ? $"\"{text}\"" : $"column {sheet.Cell(headingRow, c).Address.ColumnLetter}");
        }
        if (ignored.Count > 0) result.Warnings.Add($"These columns are not mapped and will not be uploaded: {string.Join(", ", ignored)}.");
        if (sheet.MergedRanges.Any(m => m.RangeAddress.LastAddress.RowNumber > headingRow))
            result.Warnings.Add("The table has merged cells. Only the first cell of a merged block holds the value, so check the other rows for blanks, " +
                                "for example in Budget group.");

        foreach (var excelRow in below)
        {
            if (columns.All(c => IsBlank(excelRow.Cell(c)))) continue;
            if (result.Rows.Count == MaxRows) return Fail($"The file has more than {MaxRows:N0} rows. Split it into smaller files.");

            var row = new BudgetSheetRow { RowNumber = excelRow.RowNumber() };
            (string Text, double? Number) Value(string heading) =>
                map.TryGetValue(heading, out var c) ? ReadCell(excelRow.Cell(c), row) : ("", null);

            row.BudgetCode = Value(Code).Text;
            row.BudgetGroup = Value(Group).Text;
            row.BudgetGroup2 = Value(Group2).Text;
            row.BudgetGroup3 = Value(Group3).Text;
            row.Activity = Value(Activity).Text;
            row.SubActivity = Value(SubActivity).Text;
            // no sub-activity: use the activity, or else the budget group
            if (row.SubActivity == "")
            {
                row.SubActivity = row.Activity != "" ? row.Activity : row.BudgetGroup;
                row.SubActivityFromActivity = row.SubActivity != "";
            }
            row.Description = Value(Description).Text;
            row.Location = Value(Location).Text;
            row.FundCode = Value(Fund).Text;
            row.Unit = Value(Unit).Text;
            row.Note = Value(Note).Text;
            var quantity = Value(Quantity);
            row.QuantityText = quantity.Text;
            row.Quantity = ToDecimal(quantity);
            var duration = Value(Duration);
            row.DurationText = duration.Text;
            row.Duration = ToDecimal(duration);
            var unitCost = Value(UnitCost);
            row.UnitCostText = unitCost.Text;
            row.UnitCost = ToDecimal(unitCost);
            row.Currency = Value(Currency).Text;
            row.AccountCode = Value(Account).Text;
            var amount = Value(Amount);
            row.AmountText = amount.Text;
            row.Amount = ToDecimal(amount);
            var rate = Value(Rate);
            row.RateText = rate.Text;
            row.Rate = ToDecimal(rate);
            result.Rows.Add(row);
        }
        return result.Rows.Count == 0 ? Fail("There are no rows under the headings.") : (Result.Success(), result);
    }

    private static string HeadingText(IXLCell cell) => cell.HasFormula ? "" : cell.GetString().Trim();

    private static bool IsBlank(IXLCell cell) =>
        !cell.HasFormula && (cell.IsEmpty() || string.IsNullOrWhiteSpace(cell.GetString()));

    /// <summary>The text of a cell as Excel shows it, and its number when it holds one. A formula gives its result.</summary>
    private static (string Text, double? Number) ReadCell(IXLCell cell, BudgetSheetRow row)
    {
        try
        {
            var value = cell.Value;
            if (value.IsError)
            {
                row.ReadErrors.Add($"Cell {cell.Address} shows an Excel error.");
                return ("", null);
            }
            if (value.IsBlank) return ("", null);
            if (value.IsText) return (value.GetText().Trim(), null);
            return (cell.GetFormattedString().Trim(), value.IsNumber ? value.GetNumber() : null);
        }
        catch (Exception)   // a formula the library cannot work out
        {
            row.ReadErrors.Add($"Cell {cell.Address} could not be read. Replace its formula with the value.");
            return ("", null);
        }
    }

    private static decimal? ToDecimal((string Text, double? Number) cell) =>
        cell.Number is double n
            ? (double.IsFinite(n) && Math.Abs(n) < 1e15 ? (decimal?)(decimal)n : null)
            : BudgetImportRules.ParseNumber(cell.Text);

    private static void AddList(XLWorkbook workbook, string sheetName, string heading, IEnumerable<string> names)
    {
        var list = workbook.Worksheets.Add(sheetName);
        list.Column(1).Width = 40;
        list.Cell(1, 1).Value = heading;
        list.Cell(1, 1).Style.Font.Bold = true;
        var row = 2;
        foreach (var name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase)) list.Cell(row++, 1).Value = name;
    }

    /// <summary>
    /// An empty workbook with the headings, a help sheet and the lists of expense accounts, locations and units.
    /// <paramref name="design"/> gives the columns in their order with their headings; without it every column is in, as standard.
    /// </summary>
    public static byte[] Template(IReadOnlyList<ChartOfAccount> accounts, IReadOnlyList<Location> locations, IReadOnlyList<UnitOfMeasure> units,
                                  IReadOnlyList<BudgetTemplateColumn>? design = null)
    {
        var shown = (design ?? DesignOf(null)).Where(c => c.Show || c.Required).ToList();
        string H(string field) => shown.FirstOrDefault(c => c.Field == field)?.Heading.Trim() ?? field;

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(DataSheetName);
        for (var i = 0; i < shown.Count; i++)
        {
            var field = shown[i].Field;
            var heading = shown[i].Heading.Trim();
            var column = sheet.Column(i + 1);
            column.Width = Math.Max(Columns.FirstOrDefault(c => c.Heading == field).Width, Math.Min(heading.Length + 3, 45));
            // text format keeps a code such as 1.10 from turning into 1.1
            if (field is Code or Account or Fund or Activity or SubActivity or Note) column.Style.NumberFormat.Format = "@";
            if (field is Amount or UnitCost) column.Style.NumberFormat.Format = "#,##0.00";
            sheet.Cell(1, i + 1).Value = heading;
        }
        var headings = sheet.Range(1, 1, 1, shown.Count);
        headings.Style.Font.Bold = true;
        headings.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F5E9");
        sheet.SheetView.FreezeRows(1);

        var rules = new Dictionary<string, string>
        {
            [Group] = "budget group (level 1): optional, up to 150 characters, for totals in reports. Write each group the same way on every row.",
            [Group2] = "group level 2: optional, up to 150 characters.",
            [Group3] = "group level 3: optional, up to 150 characters.",
            [Code] = $"budget code: required, up to 50 characters, not repeated. With the unique option, a blank code takes the {H(Activity)}'s code. " +
                     "Group rows numbered like 3, 3.1, 3.1.1 are allowed: tick \"Group header rows\" on the upload screen.",
            [Location] = "location: optional. Use a name from the \"Locations\" sheet.",
            [Fund] = "fund code: optional, up to 50 characters.",
            [Activity] = "activity: optional, up to 300 characters.",
            [SubActivity] = $"sub-activity: optional, up to 300 characters. When it is blank, the {H(Activity)} is used, or else the {H(Group)}.",
            [Description] = "description: optional, up to 300 characters.",
            [Unit] = "unit of measure: optional. Use a name from the \"Units\" sheet.",
            [Quantity] = "number of units, more than zero, up to three decimals.",
            [Duration] = "how many times (months, trips, ...): optional, more than zero. Blank counts as 1.",
            [UnitCost] = "cost of one unit, zero or more, at most two decimals.",
            [Amount] = $"approved amount = {H(Quantity)} x {H(Duration)} x {H(UnitCost)} when those are given (blank: worked out for you). " +
                       "Otherwise required, zero or more, at most two decimals.",
            [Note] = "note: optional free text, up to 1,000 characters.",
            [Account] = "expense account: optional. Use a code from the \"Expense accounts\" sheet.",
            [Currency] = "currency: optional 3-letter code. Blank means the project's currency.",
            [Rate] = "exchange rate: base-currency units for 1 unit of the line's currency. Blank is allowed for the base currency (1) and the project's currency."
        };

        var help = workbook.Worksheets.Add("How to fill");
        var text = new List<string>
        {
            $"Fill the \"{DataSheetName}\" sheet, one budget line per row. Keep the headings and their order.",
            "The project is not in this file. You choose it on the upload screen. Choose the same budget layout there, so the columns are matched by these headings.",
            "The upload only adds new lines. A budget code that already exists in the project is refused, unless you tick " +
                "\"Make repeated budget codes unique\" on the upload screen: then a sequence is added (2.1-01, 2.1-02, ...).",
            ""
        };
        text.AddRange(shown.Select(c => $"{c.Heading.Trim()}: {rules.GetValueOrDefault(c.Field, "")}"));
        text.Add("");
        text.Add($"Up to {MaxRows:N0} rows in one file. Do not add a total row.");
        help.Column(1).Width = 100;
        for (var i = 0; i < text.Count; i++) help.Cell(i + 1, 1).Value = text[i];
        help.Column(1).Style.Alignment.WrapText = true;

        var list = workbook.Worksheets.Add("Expense accounts");
        list.Column(1).Width = 16;
        list.Column(2).Width = 60;
        list.Cell(1, 1).Value = Account;
        list.Cell(1, 2).Value = "Account name";
        list.Range(1, 1, 1, 2).Style.Font.Bold = true;
        for (var i = 0; i < accounts.Count; i++)
        {
            list.Cell(i + 2, 1).Value = accounts[i].AccountCode;
            list.Cell(i + 2, 2).Value = accounts[i].AccountName;
        }

        AddList(workbook, "Locations", Location, locations.Select(l => l.LocationName));
        AddList(workbook, "Units", Unit, units.Where(u => u.IsActive).Select(u => u.UnitName));

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}

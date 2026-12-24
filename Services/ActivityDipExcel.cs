using ClosedXML.Excel;

namespace ErbWeb.Services;

/// <summary>
/// The monthly DIP (detailed implementation plan) in the donor's layout, as an Excel file (ClosedXML, the library of the budget upload).
/// One sheet "DIP Mon YYYY": the header rows, one row per output, activity, sub-activity and budget line, the working weeks of the month,
/// and at the end the activities out of plan.
/// </summary>
public static class ActivityDipExcel
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    // the colours of the tracker's status chips (wwwroot/app.css .act-st)
    private static (string Back, string Fore) StatusColors(ActivityStatus s) => s switch
    {
        ActivityStatus.NotYetStarted => ("#E1F5FE", "#0277BD"),
        ActivityStatus.DelayedStart => ("#E53935", "#FFFFFF"),
        ActivityStatus.Started => ("#FFF59D", "#6D5D00"),
        ActivityStatus.Ongoing => ("#66BB6A", "#FFFFFF"),
        ActivityStatus.Delayed => ("#FB8C00", "#FFFFFF"),
        ActivityStatus.OnHold => ("#8E24AA", "#FFFFFF"),
        ActivityStatus.Postponed => ("#00897B", "#FFFFFF"),
        ActivityStatus.Completed => ("#1B5E20", "#FFFFFF"),
        ActivityStatus.PartiallyCompleted => ("#827717", "#FFFFFF"),
        ActivityStatus.Cancelled => ("#616161", "#FFFFFF"),
        _ => ("#ECEFF1", "#546E7A")
    };

    private static readonly XLColor GroupFill = XLColor.FromHtml("#D9D9D9");
    private static readonly XLColor HeadFill = XLColor.FromHtml("#BDD7EE");
    private static readonly XLColor PlannedFill = XLColor.FromHtml("#FFF2CC");
    private static readonly XLColor DoneFill = XLColor.FromHtml("#70AD47");

    /// <summary>Budget utilisation: red below 60%, amber from 60% to 85%, green above 85% (the rule of the donor's old sheet).</summary>
    public static string UtilisationColor(decimal rate) => rate < 0.60m ? "#F8696B" : rate <= 0.85m ? "#FFC000" : "#63BE7B";

    public static string FileName(SnapshotView v) =>
        $"DIP-{Safe(v.Project.ProjectCode)}-{v.Month:yyyy-MM}" + (v.Snapshot is { } s ? $"-v{s.Version}" : "-draft") + ".xlsx";

    private static string Safe(string s) => string.Concat(s.Trim().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-'));

    public static string SheetName(DateOnly month) => $"DIP {month:MMM yyyy}";

    private static readonly string[] Headings =
    [
        "Code", "Main activity", "Sub activity", "Approved target", "Approved budget", "Activity status",
        "Responsible / accountable person", "Updates on activity implementation progress",
        "PR#", "PR date", "PR amount", "PR status", "PR remarks",
        "PO#", "PO date", "PO amount", "PO status", "PO remarks",
        "Budget utilisation rate", "Indicator progress (actual against target)"
    ];

    private static readonly double[] Widths = [12, 34, 28, 14, 15, 16, 22, 50, 15, 11, 13, 16, 16, 15, 11, 13, 16, 16, 12, 34];

    public static byte[] Build(SnapshotView v)
    {
        var weeks = ActivitySnapshotService.MonthWeeks(v.Month);
        var cols = Headings.Length + weeks.Count;
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add(SheetName(v.Month));
        ws.Style.Font.FontName = "Calibri";
        ws.Style.Font.FontSize = 10;

        // ---------------------------------------------------------------- header rows
        ws.Cell(1, 1).Value = "Monthly DIP";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        if (v.Draft)
        {
            ws.Cell(1, 3).Value = "Draft – not frozen";
            ws.Cell(1, 3).Style.Font.Bold = true;
            ws.Cell(1, 3).Style.Font.FontColor = XLColor.FromHtml("#C00000");
        }
        var quarter = (v.Month.Month - 1) / 3 + 1;
        var info = new List<(string Label, string Value)>
        {
            ("Date of the update", v.TakenAt.ToString("dd MMM yyyy HH:mm")),
            ("Project name & locations", $"{v.Project.ProjectCode} - {v.Project.ProjectName}"),
            ("Project duration", $"{v.Project.StartDate?.ToString("dd MMM yyyy") ?? "?"} to {v.Project.EndDate?.ToString("dd MMM yyyy") ?? "?"}"),
            ("Quarter", $"Q{quarter} {v.Month.Year}"),
            ("Month", v.Month.ToString("MMMM yyyy")),
            ("Version", v.Snapshot is { } s
                ? $"Frozen, version {s.Version}, by {v.FrozenByName} on {s.FrozenAt:dd MMM yyyy HH:mm}" + (s.Reason is { Length: > 0 } r ? $" (frozen again: {r})" : "")
                : "Draft – not frozen: the live data at the date of the update")
        };
        for (var i = 0; i < info.Count; i++)
        {
            ws.Cell(i + 2, 1).Value = info[i].Label;
            ws.Cell(i + 2, 1).Style.Font.Bold = true;
            ws.Cell(i + 2, 3).Value = info[i].Value;
            ws.Range(i + 2, 1, i + 2, 2).Merge();
        }
        var legendRow = info.Count + 2;
        ws.Cell(legendRow, 1).Value = "Weeks:";
        ws.Cell(legendRow, 1).Style.Font.Bold = true;
        ws.Cell(legendRow, 3).Value = "planned";
        ws.Cell(legendRow, 3).Style.Fill.BackgroundColor = PlannedFill;
        ws.Cell(legendRow, 4).Value = "done";
        ws.Cell(legendRow, 4).Style.Fill.BackgroundColor = DoneFill;
        ws.Cell(legendRow, 4).Style.Font.FontColor = XLColor.White;

        // ---------------------------------------------------------------- column headings (two rows: the week columns have their start date below)
        var head = legendRow + 2;
        for (var c = 0; c < Headings.Length; c++)
        {
            ws.Cell(head, c + 1).Value = Headings[c];
            ws.Range(head, c + 1, head + 1, c + 1).Merge();
            ws.Column(c + 1).Width = Widths[c];
        }
        for (var i = 0; i < weeks.Count; i++)
        {
            var col = Headings.Length + i + 1;
            ws.Cell(head, col).Value = $"W{i + 1}";
            ws.Cell(head + 1, col).Value = weeks[i].ToDateTime(TimeOnly.MinValue);
            ws.Cell(head + 1, col).Style.DateFormat.Format = "dd MMM";
            ws.Column(col).Width = 8;
        }
        var heading = ws.Range(head, 1, head + 1, cols);
        heading.Style.Font.Bold = true;
        heading.Style.Fill.BackgroundColor = HeadFill;
        heading.Style.Alignment.WrapText = true;
        heading.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        heading.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Row(head).Height = 30;

        // ---------------------------------------------------------------- rows
        var row = head + 2;
        var firstData = row;
        foreach (var l in v.Lines)
        {
            var group = l.RowLevel > 0;
            var status = ActivityStatuses.Parse(l.Status) ?? ActivityStatus.NotPlanned;
            var indent = new string(' ', l.Depth * 3);
            ws.Cell(row, 1).Value = l.Code;
            ws.Cell(row, 1).Style.NumberFormat.Format = "@";
            if (group)
            {
                ws.Cell(row, 2).Value = indent + (l.RowLevel switch { 1 => "Output: ", 2 => "Activity: ", _ => "Sub-activity: " }) + l.Title;
                // alter_35: the group's % done (budget-weighted over its budget lines) and the count of its lines without a budget line
                if (l.SubActivity is { Length: > 0 } progress) ws.Cell(row, 4).Value = progress;
            }
            else
            {
                ws.Cell(row, 2).Value = indent + (l.Title.Length > 0 ? l.Title : l.SubActivity);
                ws.Cell(row, 3).Value = l.Title.Length > 0 && !string.Equals(l.Title, l.SubActivity, StringComparison.OrdinalIgnoreCase) ? l.SubActivity : "";
                if (l.Target is decimal t) ws.Cell(row, 4).Value = $"{t:0.###}{(l.Unit is { Length: > 0 } u ? " " + u : "")}";
            }
            if (l.Approved is decimal approved)
            {
                ws.Cell(row, 5).Value = approved;
                ws.Cell(row, 5).Style.NumberFormat.Format = "#,##0.00";
            }
            else if (l.Currency == "mixed") ws.Cell(row, 5).Value = "several currencies";
            else if (!group && l.TrackedLineId is not null) ws.Cell(row, 5).Value = "No budget";   // alter_35: a tracked line
            ws.Cell(row, 6).Value = ActivityStatuses.Label(status) + (l.AtRisk ? " (at risk)" : "");
            var (back, fore) = StatusColors(status);
            ws.Cell(row, 6).Style.Fill.BackgroundColor = XLColor.FromHtml(back);
            ws.Cell(row, 6).Style.Font.FontColor = XLColor.FromHtml(fore);
            ws.Cell(row, 7).Value = l.Followers ?? "";
            var updates = l.Narratives ?? "";
            if (l.IssueTitles is { Length: > 0 } iss) updates += (updates.Length > 0 ? "\n" : "") + "Open issues: " + iss.Replace("\n", "; ");
            ws.Cell(row, 8).Value = updates;
            if (!group)
            {
                if (l.PrNumber is not null)
                {
                    ws.Cell(row, 9).Value = l.PrNumber;
                    if (l.PrDate is DateOnly pd) { ws.Cell(row, 10).Value = pd.ToDateTime(TimeOnly.MinValue); ws.Cell(row, 10).Style.DateFormat.Format = "dd/MM/yyyy"; }
                    if (l.PrAmount is decimal pa) { ws.Cell(row, 11).Value = pa; ws.Cell(row, 11).Style.NumberFormat.Format = "#,##0.00"; }
                    ws.Cell(row, 12).Value = l.PrStatus ?? "";
                    ws.Cell(row, 13).Value = l.PrMore > 0 ? $"+{l.PrMore} more" : "";
                }
                if (l.PoNumber is not null)
                {
                    ws.Cell(row, 14).Value = l.PoNumber;
                    if (l.PoDate is DateOnly od) { ws.Cell(row, 15).Value = od.ToDateTime(TimeOnly.MinValue); ws.Cell(row, 15).Style.DateFormat.Format = "dd/MM/yyyy"; }
                    if (l.PoAmount is decimal oa) { ws.Cell(row, 16).Value = oa; ws.Cell(row, 16).Style.NumberFormat.Format = "#,##0.00"; }
                    ws.Cell(row, 17).Value = l.PoStatus ?? "";
                    ws.Cell(row, 18).Value = l.PoMore > 0 ? $"+{l.PoMore} more" : "";
                }
            }
            if (l.Approved is > 0m)
            {
                var rate = ((l.Committed ?? 0) + (l.Spent ?? 0)) / l.Approved.Value;
                ws.Cell(row, 19).Value = rate;
                ws.Cell(row, 19).Style.NumberFormat.Format = "0%";
                ws.Cell(row, 19).Style.Fill.BackgroundColor = XLColor.FromHtml(UtilisationColor(rate));
            }
            ws.Cell(row, 20).Value = l.IndicatorProgress ?? "";   // alter_32: the indicators linked to this row
            var planned = ActivitySnapshotService.ParseWeeks(l.PlannedWeeks);
            var done = ActivitySnapshotService.ParseWeeks(l.DoneWeeks);
            for (var i = 0; i < weeks.Count; i++)
            {
                var cell = ws.Cell(row, Headings.Length + i + 1);
                if (done.Contains(weeks[i])) cell.Style.Fill.BackgroundColor = DoneFill;
                else if (planned.Contains(weeks[i])) cell.Style.Fill.BackgroundColor = PlannedFill;
            }
            if (group)
            {
                var range = ws.Range(row, 1, row, cols);
                range.Style.Font.Bold = true;
                // the grey fill of a group row, except the coloured status, utilisation and week cells
                foreach (var c in new[] { 1, 2, 3, 4, 5, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 20 }) ws.Cell(row, c).Style.Fill.BackgroundColor = GroupFill;
                if (l.Approved is not > 0m) ws.Cell(row, 19).Style.Fill.BackgroundColor = GroupFill;
            }
            row++;
        }
        if (row > firstData)
        {
            var body = ws.Range(firstData, 1, row - 1, cols);
            body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            body.Style.Alignment.WrapText = true;
        }
        var table = ws.Range(head, 1, Math.Max(row - 1, head + 1), cols);
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.InsideBorderColor = XLColor.FromHtml("#A6A6A6");
        table.Style.Border.OutsideBorderColor = XLColor.FromHtml("#808080");
        ws.SheetView.Freeze(head + 1, 2);

        // ---------------------------------------------------------------- activities out of plan
        row += 2;
        ws.Cell(row, 1).Value = "Activities out of plan";
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Cell(row, 1).Style.Font.FontSize = 12;
        row++;
        var outOfPlan = v.Lines.Where(l => l.RowLevel == 0 && l.OutOfPlan is { Length: > 0 }).ToList();
        if (outOfPlan.Count == 0)
            ws.Cell(row, 1).Value = "None: every line with documents has planned weeks, and no document is on a line on hold or cancelled.";
        else
        {
            ws.Cell(row, 1).Value = "Code";
            ws.Cell(row, 2).Value = "Activity";
            ws.Cell(row, 6).Value = "Activity status";
            ws.Cell(row, 8).Value = "Why it is out of plan";
            var h = ws.Range(row, 1, row, 8);
            h.Style.Font.Bold = true;
            h.Style.Fill.BackgroundColor = HeadFill;
            var top = row;
            foreach (var l in outOfPlan)
            {
                row++;
                ws.Cell(row, 1).Value = l.Code;
                ws.Cell(row, 2).Value = l.Title.Length > 0 ? l.Title : l.SubActivity;
                var st = ActivityStatuses.Parse(l.Status) ?? ActivityStatus.NotPlanned;
                ws.Cell(row, 6).Value = ActivityStatuses.Label(st);
                var (back, fore) = StatusColors(st);
                ws.Cell(row, 6).Style.Fill.BackgroundColor = XLColor.FromHtml(back);
                ws.Cell(row, 6).Style.Font.FontColor = XLColor.FromHtml(fore);
                ws.Cell(row, 8).Value = l.OutOfPlan;
            }
            var block = ws.Range(top, 1, row, 8);
            block.Style.Alignment.WrapText = true;
            block.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            block.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            block.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        }

        ws.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        ws.PageSetup.FitToPages(1, 0);
        ws.PageSetup.SetRowsToRepeatAtTop(head, head + 1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}

using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>An allowance or deduction of one employee in one month, already in the salary currency and for a full month.</summary>
public sealed record PayLine(PayrollItem Item, decimal Amount);

/// <summary>What the pay of one employee is worked out from.</summary>
public sealed record PayInput(decimal MonthlySalary, int PaidDays, decimal ExchangeRate, bool HasInsurance, bool PaysZakat, IReadOnlyList<PayLine> Lines);

/// <summary>
/// The pay of one employee in one month. The formulas are those of the old payroll system, with its faults corrected:
///   gross = salary / 30 x paid days; cost of living and transport are parts of the gross; basic = gross less the two;
///   insurance = percent of the gross; income tax = (basic - insurance - exempt amount) x percent + the fixed amount;
///   allowance tax = percent of the taxed allowances; zakat = (gross - basic needs) x percent when that reaches the nissab, and it
///   lowers the tax to pay; net = gross + allowances - insurance - tax to pay - zakat - other deductions.
/// Every step is rounded to 2 decimals, so the figures of a pay slip add up.
/// </summary>
public static class PayrollCalculator
{
    public const int MonthDays = 30;

    private static decimal R(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    /// <summary>Fills the amounts and items of <paramref name="sheet"/>.</summary>
    public static void Fill(PayrollSheet sheet, PayInput input, PayrollRule rule, decimal nissabBase, decimal basicNeedsBase)
    {
        var part = Math.Clamp(input.PaidDays, 0, MonthDays) / (decimal)MonthDays;
        sheet.MonthlySalary = input.MonthlySalary;
        sheet.PaidDays = Math.Clamp(input.PaidDays, 0, MonthDays);
        sheet.ExchangeRate = input.ExchangeRate;
        sheet.Gross = R(input.MonthlySalary * part);
        sheet.CostOfLiving = R(sheet.Gross * rule.CostOfLivingPercent / 100m);
        sheet.Transport = R(sheet.Gross * rule.TransportPercent / 100m);
        sheet.Basic = sheet.Gross - sheet.CostOfLiving - sheet.Transport;

        var lines = input.Lines.Select(l => (l.Item, Amount: R(l.Item.IsProrated ? l.Amount * part : l.Amount))).Where(l => l.Amount > 0 && sheet.Gross > 0).ToList();
        sheet.Items = lines.Select(l => new PayrollSheetItem { ItemId = l.Item.ItemId, Kind = l.Item.IsTax ? PayrollItem.Tax : l.Item.Kind, Name = l.Item.Name, Amount = l.Amount }).ToList();
        var allowances = lines.Where(l => l.Item.Kind == PayrollItem.Allowance).ToList();
        var deductions = lines.Where(l => l.Item.Kind == PayrollItem.Deduction).ToList();
        sheet.Allowances = allowances.Sum(l => l.Amount);

        sheet.EmployeeNsi = input.HasInsurance ? R(sheet.Gross * rule.EmployeeNsiPercent / 100m) : 0m;
        sheet.EmployerNsi = input.HasInsurance ? R(sheet.Gross * rule.EmployerNsiPercent / 100m) : 0m;
        sheet.TaxableAmount = R(Math.Max(0m, sheet.Basic - sheet.EmployeeNsi - rule.TaxExemptAmount / input.ExchangeRate));
        sheet.IncomeTax = sheet.Gross > 0 ? R(sheet.TaxableAmount * rule.TaxPercent / 100m + rule.TaxFixedAmount / input.ExchangeRate) : 0m;
        sheet.AllowanceTax = R(allowances.Where(l => l.Item.IsTaxed).Sum(l => l.Amount) * rule.AllowanceTaxPercent / 100m);
        sheet.OtherTax = deductions.Where(l => l.Item.IsTax).Sum(l => l.Amount);

        var zakatBase = sheet.Gross - basicNeedsBase / input.ExchangeRate;
        sheet.Zakat = input.PaysZakat && zakatBase > 0 && zakatBase >= nissabBase / input.ExchangeRate ? R(zakatBase * rule.ZakatPercent / 100m) : 0m;
        sheet.TaxToPay = Math.Max(0m, sheet.IncomeTax + sheet.AllowanceTax + sheet.OtherTax - sheet.Zakat);
        sheet.OtherDeductions = deductions.Where(l => !l.Item.IsTax).Sum(l => l.Amount);
        sheet.TotalDeductions = sheet.EmployeeNsi + sheet.TaxToPay + sheet.Zakat + sheet.OtherDeductions;
        sheet.Net = sheet.Gross + sheet.Allowances - sheet.TotalDeductions;
        sheet.Cost = sheet.Gross + sheet.Allowances + sheet.EmployerNsi - deductions.Where(l => l.Item.ReducesCost).Sum(l => l.Amount);
    }

    /// <summary>
    /// The paid days of a month of 30 days. Unpaid leave counts calendar days, weekends inside it too. Somebody who starts in the month
    /// is paid from the hire date, somebody who leaves until the last working day. No day worked or on paid leave = 0.
    /// </summary>
    public static int PaidDays(DateOnly monthStart, DateOnly? hired, DateOnly? left, IEnumerable<(DateOnly From, DateOnly To)> unpaidLeave)
    {
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var from = hired is { } h && h > monthStart ? h : monthStart;
        var to = left is { } l && l < monthEnd ? l : monthEnd;
        if (from > to) return 0;
        var unpaid = new HashSet<DateOnly>();
        foreach (var leave in unpaidLeave)
            for (var d = leave.From > from ? leave.From : from; d <= leave.To && d <= to; d = d.AddDays(1)) unpaid.Add(d);
        var calendar = to.DayNumber - from.DayNumber + 1;
        if (unpaid.Count >= calendar) return 0;
        // 30 - first day + 1 for a new employee, as in the old system; the day before the start counts as day (first - 1) of 30
        var lastDay = to == monthEnd ? MonthDays : Math.Min(to.Day, MonthDays);
        var days = lastDay - Math.Min(from.Day, MonthDays) + 1 - unpaid.Count;
        return Math.Clamp(days, 1, MonthDays);
    }

    /// <summary>Divides an amount by weights so that the parts add up exactly; the largest part takes the rounding.</summary>
    public static decimal[] Split(decimal total, IReadOnlyList<decimal> weights)
    {
        var parts = new decimal[weights.Count];
        var sum = weights.Sum();
        if (weights.Count == 0 || sum <= 0) return parts;
        var largest = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = R(total * weights[i] / sum);
            if (weights[i] > weights[largest]) largest = i;
        }
        parts[largest] += total - parts.Sum();
        return parts;
    }
}

/// <summary>What a part of an approved timesheet costs: the salary part, or the full payroll cost when the month has a payroll.</summary>
/// <param name="MonthId">The payroll month, or null when the month has no payroll for this employee.</param>
public sealed record SalaryPart(decimal Amount, string Currency, decimal Rate, decimal HeldBack, int? MonthId, bool PayrollApproved);

/// <summary>Links the payroll to the salary charges of the timesheets, so a month is never charged twice.</summary>
public static class PayrollLinks
{
    private static volatile bool _ready;

    /// <summary>alter_41 was run on this database.</summary>
    public static async Task<bool> ReadyAsync(ErbDbContext db)
    {
        if (_ready) return true;
        return _ready = await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.PayrollCharges', N'U') IS NULL THEN 0 ELSE 1 END AS Value").SingleAsync() == 1;
    }

    /// <summary>
    /// For every part of the given timesheets what is charged for it. With a payroll sheet for that employee and month it is the share of
    /// the full cost (salary, allowances and employer insurance) in the rate of that month; without one it is the salary part itself.
    /// </summary>
    public static async Task<Dictionary<int, SalaryPart>> PartsAsync(ErbDbContext db, IReadOnlyCollection<TsTimesheet> timesheets)
    {
        var ids = timesheets.Select(t => t.TimesheetId).Distinct().ToList();
        var allocations = (await db.TsAllocations.AsNoTracking().Where(a => ids.Contains(a.TimesheetId)).ToListAsync()).ToLookup(a => a.TimesheetId);
        var sheets = new Dictionary<(int UserId, DateOnly Month), (PayrollSheet Sheet, bool Approved)>();
        if (timesheets.Count > 0 && await ReadyAsync(db))
        {
            var months = timesheets.Select(t => new DateOnly(t.Year, t.Month, 1)).Distinct().ToList();
            var rows = await (from s in db.PayrollSheets.AsNoTracking()
                              join m in db.PayrollMonths.AsNoTracking() on s.MonthId equals m.MonthId
                              where months.Contains(m.MonthStart)
                              select new { s, m.MonthStart, m.Status }).ToListAsync();
            foreach (var r in rows) sheets[(r.s.UserId, r.MonthStart)] = (r.s, r.Status == PayrollMonth.Approved);
        }
        var result = new Dictionary<int, SalaryPart>();
        foreach (var t in timesheets.DistinctBy(t => t.TimesheetId))
        {
            var mine = allocations[t.TimesheetId].OrderBy(a => a.AllocationId).ToList();
            if (sheets.TryGetValue((t.UserId, new DateOnly(t.Year, t.Month, 1)), out var pay))
            {
                var weights = Weights(mine);
                var cost = PayrollCalculator.Split(pay.Sheet.Cost, weights);
                var held = PayrollCalculator.Split(pay.Sheet.Cost - pay.Sheet.Net, weights);
                for (var i = 0; i < mine.Count; i++)
                    result[mine[i].AllocationId] = new SalaryPart(cost[i], pay.Sheet.Currency.Trim(), pay.Sheet.ExchangeRate, Math.Clamp(held[i], 0m, Math.Max(0m, cost[i])), pay.Sheet.MonthId, pay.Approved);
            }
            else
                foreach (var a in mine) result[a.AllocationId] = new SalaryPart(a.Amount, t.SalaryCurrency.Trim(), t.SalaryExchangeRate, 0m, null, false);
        }
        return result;
    }

    /// <summary>The weights of a timesheet's split: its amounts, or its percents when it was made without a salary.</summary>
    public static List<decimal> Weights(IReadOnlyList<TsAllocation> split) =>
        split.Any(a => a.Amount > 0) ? split.Select(a => a.Amount).ToList() : split.Select(a => a.Percentage).ToList();
}

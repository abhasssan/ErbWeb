namespace ErbWeb.Services;

/// <summary>
/// What the user has chosen to see while editing one document: the sub-budgets ticked at the top, whether lines
/// without money are shown, and which group headers are open. It is not saved with the document.
/// </summary>
public sealed class BudgetViewState
{
    /// <summary>The ticked sub-budgets. None ticked means all open sub-budgets are shown.</summary>
    public HashSet<int> TickedSubBudgets { get; } = new();
    public bool OnlyWithMoney { get; set; } = true;
    /// <summary>Open group headers, shared by all rows so the next row looks the same.</summary>
    public HashSet<string> OpenGroups { get; } = new();

    /// <summary>
    /// The starting view: the open sub-budgets the document already uses, or the only open one.
    /// Otherwise nothing is ticked.
    /// </summary>
    public static BudgetViewState For(IReadOnlyCollection<BudgetLineOption> options, IEnumerable<int?> usedSubBudgetLineIds)
    {
        var state = new BudgetViewState();
        var used = usedSubBudgetLineIds.Where(i => i is not null).Select(i => i!.Value).ToHashSet();
        var open = options.Where(o => o.IsOpen && o.SubBudgetId is not null).ToList();
        foreach (var o in open.Where(o => used.Contains(o.SubBudgetLineId!.Value)))
            state.TickedSubBudgets.Add(o.SubBudgetId!.Value);
        var all = open.Select(o => o.SubBudgetId!.Value).Distinct().ToList();
        if (state.TickedSubBudgets.Count == 0 && all.Count == 1) state.TickedSubBudgets.Add(all[0]);
        return state;
    }
}

/// <summary>A sub-budget that can be ticked in the filter at the top of a document.</summary>
public sealed record SubBudgetChip(int SubBudgetId, string Text);

/// <summary>The lines under one group header.</summary>
public sealed record BudgetLineGroup(string Key, string Title, List<BudgetLineOption> Lines)
{
    /// <summary>"3 lines · 12,500.00 USD left", with one total for each currency.</summary>
    public string Summary =>
        (Lines.Count == 1 ? "1 line" : $"{Lines.Count} lines") + " · "
        + string.Join(", ", Lines.GroupBy(l => l.Currency).Select(c => $"{c.Sum(l => Math.Max(0m, l.Available)):N2} {c.Key}")) + " left";
}

public sealed record BudgetPickerList(List<BudgetLineGroup> Groups, int HiddenWithoutMoney);

/// <summary>Which lines the budget line picker shows, and under which headers.</summary>
public static class BudgetPickerRules
{
    private const string NoGroup = "No budget group";

    public static List<SubBudgetChip> Chips(IEnumerable<BudgetLineOption> options)
    {
        var first = options.Where(o => o.IsOpen && o.SubBudgetId is not null).DistinctBy(o => o.SubBudgetId).ToList();
        var severalProjects = first.Select(o => o.ProjectCode).Distinct().Count() > 1;
        return first.Select(o => new SubBudgetChip(o.SubBudgetId!.Value,
            severalProjects ? $"{o.ProjectCode} · {o.SubBudgetName}" : o.SubBudgetName ?? "")).ToList();
    }

    /// <summary>The ticked sub-budgets that can still be chosen. Empty means no filter.</summary>
    public static HashSet<int> ActiveFilter(IEnumerable<BudgetLineOption> options, BudgetViewState state)
    {
        var offered = Chips(options).Select(c => c.SubBudgetId).ToHashSet();
        offered.IntersectWith(state.TickedSubBudgets);
        return offered;
    }

    /// <summary>
    /// The lines to show in one row's picker. The line the row already has stays in the list whatever the filter
    /// says (unless a search does not match it). <paramref name="currency"/> empty means any currency.
    /// </summary>
    public static BudgetPickerList Build(IReadOnlyCollection<BudgetLineOption> options, BudgetViewState state,
                                         int? selectedId, string currency, string? search)
    {
        var filter = ActiveFilter(options, state);
        var words = (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool IsSelected(BudgetLineOption o) => selectedId is not null && o.SubBudgetLineId == selectedId;
        bool Matches(BudgetLineOption o)
        {
            var text = $"{o.ProjectCode} {o.SubBudgetName} {o.BudgetGroup} {o.BudgetCode} {o.SubActivity} {o.Activity} {o.Unit}";
            return words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
        }

        var offered = options.Where(o => IsSelected(o)
                                         || (o.IsOpen && (currency == "" || o.Currency == currency)
                                             && (filter.Count == 0 || filter.Contains(o.SubBudgetId ?? 0))))
                             .ToList();
        // decided before the search, so headers do not change their wording while the user types
        var severalBudgets = offered.Select(o => o.SubBudgetId).Distinct().Count() > 1;
        var severalProjects = offered.Select(o => o.ProjectCode).Distinct().Count() > 1;

        var matching = offered.Where(Matches).ToList();
        var shown = matching.Where(o => !state.OnlyWithMoney || o.Available > 0 || IsSelected(o)).ToList();

        // sub-budgets keep the order of the list; inside each, groups are alphabetical and "no group" is last
        var groups = shown.GroupBy(o => o.SubBudgetId)
            .SelectMany(budget => budget
                .GroupBy(o => string.IsNullOrWhiteSpace(o.BudgetGroup) ? "" : o.BudgetGroup.Trim(), StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key == "").ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var any = g.First();
                    var name = g.Key == "" ? NoGroup : g.Key;
                    var title = !severalBudgets ? name
                        : (severalProjects ? $"{any.ProjectCode} · " : "") + $"{any.SubBudgetName} › {name}";
                    if (!any.IsOpen) title += $" [{any.Status}]";
                    return new BudgetLineGroup($"{budget.Key}|{g.Key.ToUpperInvariant()}", title, g.OrderBy(o => o.BudgetCode).ToList());
                }))
            .ToList();

        return new BudgetPickerList(groups, matching.Count - shown.Count);
    }
}

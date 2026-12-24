using ErbWeb.Data;
using ErbWeb.Data.Entities;

namespace ErbWeb.Services;

public static class LogFrame
{
    public const int MaxLevel = 4;

    /// <summary>Returns the nodes depth-first, siblings ordered by code.</summary>
    public static List<LogFrameNode> Flatten(IEnumerable<LogFrameNode> nodes)
    {
        var lookup = nodes.ToLookup(n => n.ParentId);
        var result = new List<LogFrameNode>();
        Add(null);
        return result;

        void Add(int? parentId)
        {
            foreach (var node in lookup[parentId].OrderBy(n => n.Code, NaturalCodeComparer.Instance))
            {
                result.Add(node);
                Add(node.NodeId);
            }
        }
    }

    public static string LevelLabel(int level) => level switch
    {
        1 => "Goal",
        2 => "Outcome",
        3 => "Output",
        4 => "Activity",
        _ => $"L{level}"
    };
}

/// <summary>
/// Who may change the indicator tracking data: the roles with Edit on "Indicator tracking" on the Roles page.
/// A role without a row for the page there keeps the older rule (Administrator, Finance Officer, Project Manager).
/// The role is read from the database for every action, like the location rule.
/// </summary>
public static class IttRules
{
    public const string Refused = "You do not have permission to change this.";

    /// <summary>LogFrame items, indicators and their links: shared setup, so the main office only when the location rule is on.</summary>
    public static async Task<bool> CanSetupAsync(ErbDbContext db, PageAccess pages, int userId)
    {
        var scope = await LocationRules.ScopeAsync(db, userId);
        return scope.Unlimited && await MayEditAsync(pages, scope.RoleName);
    }

    /// <summary>Progress entries of every indicator: the same roles, in any office.</summary>
    public static async Task<bool> CanRecordAsync(ErbDbContext db, PageAccess pages, int userId) =>
        await MayEditAsync(pages, (await LocationRules.ScopeAsync(db, userId)).RoleName);

    private static async Task<bool> MayEditAsync(PageAccess pages, string role) =>
        await pages.StoredLevelAsync(role, AppPages.IndicatorTracking) is { } level ? level == PageLevel.Edit : IsOlderEditor(role);

    private static bool IsOlderEditor(string role) => role is LocationRules.AdminRole or "Finance Officer" or "Project Manager";
}

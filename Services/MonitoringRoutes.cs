using Microsoft.AspNetCore.Http;

namespace ErbWeb.Services;

/// <summary>
/// Monitoring redesign (2026-12-23): the old addresses of the Monitoring pages and their new homes. A browser that loads an old
/// address (a bookmark, a link in a mail) is sent to the new page with the same query (project, mine ...). The old pages stay in the
/// code for one release, so a link followed inside the app (the Inbox) still opens. Only exact list addresses move: /issues/5,
/// /issues/new, /main-office-requests/7, /activity-reports/3 and /activity-snapshots/9 are unchanged.
/// </summary>
public static class MonitoringRoutes
{
    private static readonly Dictionary<string, (string To, string? Extra)> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/activity-dashboard"] = ("/monitoring", null),
        ["/activity-tracker"] = ("/monitoring/workplan", null),
        ["/itt"] = ("/monitoring/workplan", "lens=indicators"),
        ["/issues"] = ("/monitoring/issues", null),
        ["/main-office-requests"] = ("/monitoring/issues", "tab=requests"),
        ["/my-reports"] = ("/monitoring/reports", null),
        ["/reports-review"] = ("/monitoring/reports", "tab=review"),
        ["/activity-snapshots"] = ("/monitoring/archive", null)
    };

    /// <summary>The new address for an old one, or null when the address did not move.</summary>
    public static string? NewAddress(PathString path, QueryString query)
    {
        var p = (path.Value ?? "").TrimEnd('/');
        var q = query.HasValue ? query.Value!.TrimStart('?') : "";
        string? extra = null;
        string to;
        if (Map.TryGetValue(p, out var hit)) (to, extra) = hit;
        else if (p.StartsWith("/itt/", StringComparison.OrdinalIgnoreCase) && int.TryParse(p[5..], out var projectId))
        {
            to = "/monitoring/workplan";
            extra = $"project={projectId}&lens=indicators";   // /itt/{project}: the Indicators lens of the project (/itt/{id}/setup is unchanged)
        }
        else return null;
        var all = string.Join("&", new[] { extra, q }.Where(s => !string.IsNullOrEmpty(s)));
        return all.Length > 0 ? $"{to}?{all}" : to;
    }

    /// <summary>Sends GET requests for an old address to the new one (302, so nothing is cached for good).</summary>
    public static IApplicationBuilder UseMonitoringRedirects(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (HttpMethods.IsGet(context.Request.Method) && NewAddress(context.Request.Path, context.Request.QueryString) is { } to)
        {
            context.Response.Redirect(context.Request.PathBase + to, permanent: false);
            return;
        }
        await next();
    });
}

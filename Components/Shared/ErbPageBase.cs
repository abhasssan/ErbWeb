using System.Security.Claims;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using ErbWeb.Services;

namespace ErbWeb.Components.Shared;

/// <summary>Base class for pages that need to know who is signed in.</summary>
public abstract class ErbPageBase : ComponentBase
{
    [CascadingParameter]
    public Task<AuthenticationState>? AuthState { get; set; }

    [Inject]
    protected LocationAccess Access { get; set; } = null!;

    /// <summary>True when the location rule does not limit the signed-in user.</summary>
    protected async Task<bool> InMainOfficeAsync() => (await Access.ScopeAsync(CurrentUserId)).Unlimited;

    /// <summary>The locations the signed-in user may choose.</summary>
    protected async Task<List<ErbWeb.Data.Entities.Location>> MyLocationsAsync(List<ErbWeb.Data.Entities.Location> all)
    {
        var scope = await Access.ScopeAsync(CurrentUserId);
        return scope.Unlimited ? all : all.Where(l => l.LocationId == scope.LocationId).ToList();
    }

    protected ClaimsPrincipal CurrentUser { get; private set; } = new(new ClaimsIdentity());

    /// <summary>Id of the signed-in user, or 0 when nobody is signed in.</summary>
    protected int CurrentUserId =>
        int.TryParse(CurrentUser.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

    [Inject]
    protected PageAccess PageAccess { get; set; } = null!;

    /// <summary>The ticks of the user's role on the Roles page (see Services/AppPages.cs).</summary>
    protected PageRights Rights { get; private set; } = PageRights.Nothing;

    /// <summary>True when the user's role has Edit on the page: show its New, Edit and Delete buttons.</summary>
    protected bool MayEdit(string page) => Rights.CanEdit(page);

    protected override async Task OnInitializedAsync()
    {
        if (AuthState is not null) CurrentUser = (await AuthState).User;
        Rights = await PageAccess.ForUserAsync(CurrentUser);
        await OnPageInitializedAsync();
    }

    /// <summary>Override this instead of OnInitializedAsync; CurrentUser is already filled in.</summary>
    protected virtual Task OnPageInitializedAsync() => Task.CompletedTask;

    protected bool InAnyRole(params string[] roles) => roles.Any(CurrentUser.IsInRole);

    /// <summary>The signed-in user and what their role allows in purchasing.</summary>
    protected Actor Actor => new(CurrentUserId, CurrentUser.IsInRole("Administrator"), CurrentUser.IsInRole("Procurement Officer"), CurrentUser.IsInRole("Finance Officer"));

    /// <summary>The signed-in user and what their role allows in the stores.</summary>
    protected StockActor StockActor => new(CurrentUserId, CurrentUser.IsInRole("Administrator"), CurrentUser.IsInRole("Store Keeper"),
        CurrentUser.IsInRole("Project Manager") || CurrentUser.IsInRole("Admin Manager"));
}

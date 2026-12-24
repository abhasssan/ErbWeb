namespace ErbWeb.Data.Entities;

/// <summary>
/// A page ticked for a role on the Roles page (alter_26). A row = the role may open the page; CanEdit = also its
/// New, Edit and Delete buttons. No row = the page is hidden. The page keys are in Services/AppPages.cs.
/// </summary>
public partial class RolePageAccess
{
    public int RoleId { get; set; }

    public string PageKey { get; set; } = null!;

    public bool CanEdit { get; set; }
}

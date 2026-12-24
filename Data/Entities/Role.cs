using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class Role
{
    public int RoleId { get; set; }

    public string RoleName { get; set; } = null!;

    public virtual ICollection<User> Users { get; set; } = new List<User>();

    public virtual ICollection<WorkflowTemplateStep> TemplateSteps { get; set; } = new List<WorkflowTemplateStep>();
}

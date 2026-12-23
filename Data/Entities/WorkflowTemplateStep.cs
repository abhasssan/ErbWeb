using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class WorkflowTemplateStep
{
    public int TemplateStepId { get; set; }

    public int TemplateId { get; set; }

    public byte StepOrder { get; set; }

    public string StepName { get; set; } = null!;

    public string ActionType { get; set; } = null!;

    public bool RequiresSignature { get; set; }

    public int? SlaHours { get; set; }

    public virtual WorkflowTemplate Template { get; set; } = null!;

    public virtual ICollection<Role> Roles { get; set; } = new List<Role>();
}

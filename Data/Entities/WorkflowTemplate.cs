using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class WorkflowTemplate
{
    public int TemplateId { get; set; }

    public string DocType { get; set; } = null!;

    public string TemplateName { get; set; } = null!;

    public decimal? MinAmount { get; set; }

    public decimal? MaxAmount { get; set; }

    public string? Currency { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<WorkflowInstance> WorkflowInstances { get; set; } = new List<WorkflowInstance>();

    public virtual ICollection<WorkflowTemplateStep> WorkflowTemplateSteps { get; set; } = new List<WorkflowTemplateStep>();
}

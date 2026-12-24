using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class WorkflowInstance
{
    public int InstanceId { get; set; }

    public string DocType { get; set; } = null!;

    public int DocumentId { get; set; }

    public int TemplateId { get; set; }

    public string Status { get; set; } = null!;

    public byte? CurrentStepOrder { get; set; }

    public int StartedById { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public int? ArchivedById { get; set; }

    public virtual User? ArchivedBy { get; set; }

    public virtual User StartedBy { get; set; } = null!;

    public virtual WorkflowTemplate Template { get; set; } = null!;

    public virtual ICollection<WorkflowHistory> WorkflowHistories { get; set; } = new List<WorkflowHistory>();

    public virtual WorkflowTask? WorkflowTask { get; set; }
}

using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class WorkflowTask
{
    public int TaskId { get; set; }

    public int InstanceId { get; set; }

    public byte StepOrder { get; set; }

    public string StepName { get; set; } = null!;

    public int AssignedToId { get; set; }

    public int AssignedById { get; set; }

    public string Status { get; set; } = null!;

    public DateTime AssignedAt { get; set; }

    public DateTime? OpenedAt { get; set; }

    public DateTime? DueAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? Comments { get; set; }

    public byte[]? SignatureImage { get; set; }

    public DateTime? SignedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual User AssignedBy { get; set; } = null!;

    public virtual User AssignedTo { get; set; } = null!;

    public virtual WorkflowInstance Instance { get; set; } = null!;

    public virtual ICollection<WorkflowHistory> WorkflowHistories { get; set; } = new List<WorkflowHistory>();
}

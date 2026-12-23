using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class WorkflowHistory
{
    public long HistoryId { get; set; }

    public int InstanceId { get; set; }

    public int? TaskId { get; set; }

    public string Action { get; set; } = null!;

    public int? FromUserId { get; set; }

    public int? ToUserId { get; set; }

    public DateTime ActionAt { get; set; }

    public string? Note { get; set; }

    public virtual User? FromUser { get; set; }

    public virtual WorkflowInstance Instance { get; set; } = null!;

    public virtual WorkflowTask? Task { get; set; }

    public virtual User? ToUser { get; set; }
}

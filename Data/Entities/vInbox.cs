using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vInbox
{
    public int TaskId { get; set; }

    public int AssignedToId { get; set; }

    public int InstanceId { get; set; }

    public string DocType { get; set; } = null!;

    public int DocumentId { get; set; }

    public string? DocNumber { get; set; }

    public string? Priority { get; set; }

    public string? Currency { get; set; }

    public decimal? Amount { get; set; }

    public string StepName { get; set; } = null!;

    public string SentBy { get; set; } = null!;

    public DateTime AssignedAt { get; set; }

    public DateTime? DueAt { get; set; }

    public int IsRead { get; set; }

    public int IsOverdue { get; set; }
}

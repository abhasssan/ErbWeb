using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class AuditLog
{
    public long AuditId { get; set; }

    public string TableName { get; set; } = null!;

    public int RecordId { get; set; }

    public string Action { get; set; } = null!;

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    public int? ChangedById { get; set; }

    public DateTime ChangedAt { get; set; }

    public virtual User? ChangedBy { get; set; }
}

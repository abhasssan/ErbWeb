using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class JournalEntry
{
    public int JEId { get; set; }

    public string JENumber { get; set; } = null!;

    public DateOnly EntryDate { get; set; }

    public string JEType { get; set; } = null!;

    public string? Description { get; set; }

    public int? PVId { get; set; }

    public int? SettlementId { get; set; }

    public int? ReversalOfJEId { get; set; }

    public DateOnly? AutoReverseDate { get; set; }

    public string Status { get; set; } = null!;

    public int CreatedById { get; set; }

    public DateTime CreatedAt { get; set; }

    public int? PostedById { get; set; }

    public DateTime? PostedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual User CreatedBy { get; set; } = null!;

    public virtual JournalEntry? InverseReversalOfJE { get; set; }

    public virtual ICollection<JournalEntryLine> JournalEntryLines { get; set; } = new List<JournalEntryLine>();

    public virtual PaymentVoucher? PV { get; set; }

    public virtual User? PostedBy { get; set; }

    public virtual JournalEntry? ReversalOfJE { get; set; }

    public virtual AdvanceSettlement? Settlement { get; set; }
}

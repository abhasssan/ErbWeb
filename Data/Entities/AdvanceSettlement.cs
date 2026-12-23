using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class AdvanceSettlement
{
    public int SettlementId { get; set; }

    public string SettlementNumber { get; set; } = null!;

    public int AdvanceId { get; set; }

    public DateOnly SettlementDate { get; set; }

    public string Currency { get; set; } = null!;

    public decimal AdvanceAmount { get; set; }

    public decimal ExpensesTotal { get; set; }

    public decimal? RefundAmount { get; set; }

    public string? Notes { get; set; }

    public string Status { get; set; } = null!;

    public int CreatedById { get; set; }

    public int? CurrentHolderId { get; set; }

    public string? RefundMethod { get; set; }

    public DateOnly? RefundDate { get; set; }

    public string? RefundReference { get; set; }

    /// <summary>For a cash refund: the branch whose cash box received it. Blank = main office.</summary>
    public int? RefundCashLocationId { get; set; }

    public int? ClosedById { get; set; }

    public DateTime? ClosedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual Advance Advance { get; set; } = null!;

    public virtual ICollection<AdvanceSettlementLine> AdvanceSettlementLines { get; set; } = new List<AdvanceSettlementLine>();

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual User? ClosedBy { get; set; }

    public virtual User CreatedBy { get; set; } = null!;

    public virtual User? CurrentHolder { get; set; }

    public virtual ICollection<JournalEntry> JournalEntries { get; set; } = new List<JournalEntry>();
}

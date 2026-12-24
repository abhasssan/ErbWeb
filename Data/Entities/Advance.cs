using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class Advance
{
    public int AdvanceId { get; set; }

    public string AdvanceNumber { get; set; } = null!;

    public int RequesterId { get; set; }

    public int? LocationId { get; set; }

    public int? ProjectId { get; set; }

    public string Purpose { get; set; } = null!;

    public DateOnly AdvanceDate { get; set; }

    public DateOnly? RequiredByDate { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; } = null!;

    public decimal ExchangeRate { get; set; }

    public string Priority { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int? CurrentHolderId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public virtual ICollection<AdvanceSettlement> AdvanceSettlements { get; set; } = new List<AdvanceSettlement>();

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual User? CurrentHolder { get; set; }

    public virtual Location? Location { get; set; }

    public virtual ICollection<PaymentVoucher> PaymentVouchers { get; set; } = new List<PaymentVoucher>();

    public virtual Project? Project { get; set; }

    public virtual User Requester { get; set; } = null!;
}

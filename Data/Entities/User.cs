using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class User
{
    public int UserId { get; set; }

    public string FullName { get; set; } = null!;

    public string Email { get; set; } = null!;

    public int RoleId { get; set; }

    public byte[]? SignatureImage { get; set; }

    public bool IsActive { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public string? PasswordHash { get; set; }

    public int FailedLoginCount { get; set; }

    public DateTime? LockoutEnd { get; set; }

    public DateTime? LastLoginAt { get; set; }

    public int? LocationId { get; set; }

    public virtual ICollection<Advance> AdvanceCurrentHolders { get; set; } = new List<Advance>();

    public virtual ICollection<Advance> AdvanceRequesters { get; set; } = new List<Advance>();

    public virtual ICollection<AdvanceSettlement> AdvanceSettlementClosedBies { get; set; } = new List<AdvanceSettlement>();

    public virtual ICollection<AdvanceSettlement> AdvanceSettlementCreatedBies { get; set; } = new List<AdvanceSettlement>();

    public virtual ICollection<AdvanceSettlement> AdvanceSettlementCurrentHolders { get; set; } = new List<AdvanceSettlement>();

    public virtual ICollection<Attachment> Attachments { get; set; } = new List<Attachment>();

    public virtual ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();

    public virtual ICollection<FixedAsset> FixedAssetCreatedBies { get; set; } = new List<FixedAsset>();

    public virtual ICollection<FixedAsset> FixedAssetCustodians { get; set; } = new List<FixedAsset>();

    public virtual ICollection<GoodsReceipt> GoodsReceipts { get; set; } = new List<GoodsReceipt>();

    public virtual ICollection<JournalEntry> JournalEntryCreatedBies { get; set; } = new List<JournalEntry>();

    public virtual ICollection<JournalEntryLine> JournalEntryLines { get; set; } = new List<JournalEntryLine>();

    public virtual ICollection<JournalEntry> JournalEntryPostedBies { get; set; } = new List<JournalEntry>();

    public virtual ICollection<PaymentVoucher> PaymentVoucherCurrentHolders { get; set; } = new List<PaymentVoucher>();

    public virtual ICollection<PaymentVoucher> PaymentVoucherPreparedBies { get; set; } = new List<PaymentVoucher>();

    public virtual ICollection<ProcurementDetail> ProcurementDetails { get; set; } = new List<ProcurementDetail>();

    public virtual ICollection<PurchaseDocument> PurchaseDocumentCreatedBies { get; set; } = new List<PurchaseDocument>();

    public virtual ICollection<PurchaseDocument> PurchaseDocumentCurrentHolders { get; set; } = new List<PurchaseDocument>();

    public virtual Role Role { get; set; } = null!;

    public virtual ICollection<WorkflowHistory> WorkflowHistoryFromUsers { get; set; } = new List<WorkflowHistory>();

    public virtual ICollection<WorkflowHistory> WorkflowHistoryToUsers { get; set; } = new List<WorkflowHistory>();

    public virtual ICollection<WorkflowInstance> WorkflowInstanceArchivedBies { get; set; } = new List<WorkflowInstance>();

    public virtual ICollection<WorkflowInstance> WorkflowInstanceStartedBies { get; set; } = new List<WorkflowInstance>();

    public virtual ICollection<WorkflowTask> WorkflowTaskAssignedBies { get; set; } = new List<WorkflowTask>();

    public virtual ICollection<WorkflowTask> WorkflowTaskAssignedTos { get; set; } = new List<WorkflowTask>();
}

using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class ProcurementDetail
{
    public int ProcurementId { get; set; }

    public int DocumentId { get; set; }

    public string DocType { get; set; } = null!;

    public int MethodId { get; set; }

    public string? MethodJustification { get; set; }

    public string? TenderReference { get; set; }

    public DateOnly? IssueDate { get; set; }

    public DateOnly? ClosingDate { get; set; }

    public byte? QuotationsReceived { get; set; }

    public DateOnly? EvaluationDate { get; set; }

    public string? EvaluationSummary { get; set; }

    public DateOnly? AwardDate { get; set; }

    public string? AwardJustification { get; set; }

    public string? ContractNumber { get; set; }

    public DateOnly? ContractStartDate { get; set; }

    public DateOnly? ContractEndDate { get; set; }

    public decimal? ContractValue { get; set; }

    public string? Currency { get; set; }

    public string? WarrantyPeriod { get; set; }

    public decimal? LatePenaltyPercent { get; set; }

    public decimal? AdvancePaymentPercent { get; set; }

    public decimal? RetentionPercent { get; set; }

    public bool PerformanceGuaranteeRequired { get; set; }

    public string? SpecialConditions { get; set; }

    public string? DonorRulesApplied { get; set; }

    public bool WaiverRequired { get; set; }

    public string? WaiverReference { get; set; }

    public bool ConflictOfInterestDeclared { get; set; }

    public int? ProcurementOfficerId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual ProcurementMethod Method { get; set; } = null!;

    public virtual ICollection<ProcurementBid> ProcurementBids { get; set; } = new List<ProcurementBid>();

    public virtual User? ProcurementOfficer { get; set; }

    public virtual PurchaseDocument PurchaseDocument { get; set; } = null!;
}

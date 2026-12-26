namespace ErbWeb.Data.Entities;

// Hand-written classes of the company budget (alter_36) and the HR module (alter_37), mapped in Data/HrModel.cs.
// A re-scaffold adds classes for these tables itself: then keep only one of the two.

/// <summary>One row: which project is the permanent company budget, and the line that takes salaries by default.</summary>
public class CompanyBudget
{
    public byte SettingId { get; set; } = 1;
    public int ProjectId { get; set; }
    public int SalaryBudgetLineId { get; set; }
}

public class HrSetting
{
    public byte SettingId { get; set; } = 1;
    public decimal AnnualLeaveDays { get; set; } = 21;
    /// <summary>English day names separated by commas.</summary>
    public string WeekendDays { get; set; } = "Friday,Saturday";
    public decimal StandardMonthlyHours { get; set; } = 160;
    public decimal WeeklyTolerancePercent { get; set; } = 5;
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>The HR part of a user. Name, email, role, office and active are in <see cref="User"/>.</summary>
public class HrEmployeeProfile
{
    public int UserId { get; set; }
    public string EmployeeCode { get; set; } = "";
    /// <summary>Approves leave and timesheets. Activity reports use the supervisor in ProjectTeamMembers.</summary>
    public int? SupervisorUserId { get; set; }
    public string? JobTitle { get; set; }
    public string? Department { get; set; }
    public string? Phone { get; set; }
    public string? NationalId { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Gender { get; set; }
    public DateOnly? HireDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public decimal MonthlySalary { get; set; }
    public string SalaryCurrency { get; set; } = "";
    public decimal SalaryExchangeRate { get; set; } = 1;
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public class HrEmployeeFile
{
    public int FileId { get; set; }
    public int UserId { get; set; }
    /// <summary>Contract, ID, Certificate, CV, Medical or Other.</summary>
    public string Category { get; set; } = "Other";
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string? ContentType { get; set; }
    public long SizeBytes { get; set; }
    public int UploadedById { get; set; }
    public DateTime UploadedAt { get; set; }
}

public class HrVacation
{
    public int VacationId { get; set; }
    public int UserId { get; set; }
    /// <summary>Annual, Sick, Unpaid, Emergency, Maternity or Other.</summary>
    public string LeaveType { get; set; } = "Annual";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal Days { get; set; }
    public string? Reason { get; set; }
    /// <summary>Pending, Approved, Rejected or Cancelled.</summary>
    public string Status { get; set; } = "Pending";
    public int? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionComment { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public class HrPromotion
{
    public int PromotionId { get; set; }
    public int UserId { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public string? OldJobTitle { get; set; }
    public string? NewJobTitle { get; set; }
    public decimal OldSalary { get; set; }
    public decimal NewSalary { get; set; }
    public string? Reason { get; set; }
    /// <summary>When the profile was changed. Null while the effective date is still ahead.</summary>
    public DateTime? AppliedAt { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public class TsTimesheet
{
    public int TimesheetId { get; set; }
    public int UserId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public decimal SalarySnapshot { get; set; }
    public string SalaryCurrency { get; set; } = "";
    public decimal SalaryExchangeRate { get; set; } = 1;
    /// <summary>Draft, Submitted, Approved, Rejected or Locked.</summary>
    public string Status { get; set; } = "Draft";
    public DateTime? SubmittedAt { get; set; }
    public int? DecidedById { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? RejectionComment { get; set; }
    /// <summary>Not used since alter_42: the signed copies are in TsTimesheetFiles.</summary>
    public string? SignedFilePath { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
    public List<TsAllocation> Allocations { get; set; } = [];
    public List<TsDailyEntry> DailyEntries { get; set; } = [];
}

/// <summary>A paper attached to a timesheet by the supervisor (alter_42). A deleted one keeps its row.</summary>
public class TsTimesheetFile
{
    public int FileId { get; set; }
    public int TimesheetId { get; set; }
    /// <summary>SignedTimesheet, LeaveRequest, SickLeave or Other.</summary>
    public string FileType { get; set; } = "";
    public string FileName { get; set; } = "";
    public string FilePath { get; set; } = "";
    public long SizeBytes { get; set; }
    /// <summary>Null only for signed copies added before alter_42.</summary>
    public int? UploadedById { get; set; }
    public DateTime UploadedAt { get; set; }
    public int? DeletedById { get; set; }
    public DateTime? DeletedAt { get; set; }
}

/// <summary>A day of leave as it was when the timesheet was submitted (alter_42).</summary>
public class TsLeaveEntry
{
    public int LeaveEntryId { get; set; }
    public int TimesheetId { get; set; }
    public string LeaveType { get; set; } = "";
    public DateOnly EntryDate { get; set; }
    public decimal Hours { get; set; }
}

/// <summary>A part of the month's salary, in the timesheet's salary currency.</summary>
public class TsAllocation
{
    public int AllocationId { get; set; }
    public int TimesheetId { get; set; }
    public int ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    public decimal Amount { get; set; }
    public decimal Percentage { get; set; }
}

public class TsDailyEntry
{
    public int EntryId { get; set; }
    public int TimesheetId { get; set; }
    public int ProjectId { get; set; }
    public DateOnly EntryDate { get; set; }
    public decimal Hours { get; set; }
}

/// <summary>A salary amount added to Spent on a budget line. It is reversed, never edited or deleted.</summary>
public class HrSalaryCharge
{
    public int ChargeId { get; set; }
    public int TimesheetId { get; set; }
    public int ProjectId { get; set; }
    public int BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    public decimal Amount { get; set; }
    public string SalaryCurrency { get; set; } = "";
    public decimal SalaryExchangeRate { get; set; }
    /// <summary>Computed by the database.</summary>
    public decimal AmountBase { get; set; }
    public string LineCurrency { get; set; } = "";
    public decimal LineExchangeRate { get; set; }
    /// <summary>What was added to SpentAmount, in the budget line's currency.</summary>
    public decimal LineAmount { get; set; }
    public DateOnly PaymentDate { get; set; }
    public int ChargedById { get; set; }
    public DateTime ChargedAt { get; set; }
    public int? JEId { get; set; }
    public int? ReversedById { get; set; }
    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

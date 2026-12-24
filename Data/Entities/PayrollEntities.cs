namespace ErbWeb.Data.Entities;

// Hand-written classes of the payroll tables (alter_41), mapped in Data/PayrollModel.cs.

/// <summary>One row: the payroll currency, the values proposed for the first month, and the account for tax and insurance to pay.</summary>
public class PayrollSetting
{
    public byte SettingId { get; set; } = 1;
    public string Currency { get; set; } = "USD";
    public decimal StartExchangeRate { get; set; } = 1;
    public decimal StartNissab { get; set; }
    public decimal StartBasicNeeds { get; set; }
    public int? PayableAccountId { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>Pay rules valid from a month. Percents are written as 8.5, amounts are in the base currency per month.</summary>
public class PayrollRule
{
    public int RuleId { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public decimal CostOfLivingPercent { get; set; }
    public decimal TransportPercent { get; set; }
    public decimal EmployeeNsiPercent { get; set; }
    public decimal EmployerNsiPercent { get; set; }
    public decimal TaxPercent { get; set; }
    public decimal TaxExemptAmount { get; set; }
    public decimal TaxFixedAmount { get; set; }
    public decimal AllowanceTaxPercent { get; set; }
    public decimal ZakatPercent { get; set; }
    /// <summary>Finance checked the values. A month cannot be approved before.</summary>
    public int? CheckedById { get; set; }
    public DateTime? CheckedAt { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>A type of allowance or deduction.</summary>
public class PayrollItem
{
    public const string Allowance = "Allowance";
    public const string Deduction = "Deduction";
    /// <summary>Only on pay sheets: a deduction that is a tax, so it is inside "tax to pay".</summary>
    public const string Tax = "Tax";

    public int ItemId { get; set; }
    public string Kind { get; set; } = Allowance;
    public string Name { get; set; } = "";
    public string? NameAr { get; set; }
    /// <summary>Per month, in the payroll currency.</summary>
    public decimal DefaultAmount { get; set; }
    public bool IsForAll { get; set; }
    public bool IsTaxed { get; set; }
    public bool IsProrated { get; set; }
    public bool IsTax { get; set; }
    /// <summary>A deduction that corrects the pay: the projects pay less too.</summary>
    public bool ReducesCost { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; } = 100;
    public int? OldId { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>Pay details of an employee. Without a row the defaults apply.</summary>
public class PayrollEmployee
{
    public int UserId { get; set; }
    /// <summary>Programme or Service.</summary>
    public string StaffGroup { get; set; } = "Programme";
    public bool OnPayroll { get; set; } = true;
    public bool HasInsurance { get; set; } = true;
    public bool PaysZakat { get; set; }
    public string? BankName { get; set; }
    public string? BankBranch { get; set; }
    public string? BankAccount { get; set; }
    /// <summary>When the account is in somebody else's name.</summary>
    public string? AccountHolder { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>An amount of one type for one employee: from a month on, or for that month only.</summary>
public class PayrollAmount
{
    public int AmountId { get; set; }
    public int UserId { get; set; }
    public int ItemId { get; set; }
    public DateOnly FromMonth { get; set; }
    public bool OneMonth { get; set; }
    public decimal Amount { get; set; }
    public int UpdatedById { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

public class PayrollMonth
{
    public const string Draft = "Draft";
    public const string Calculated = "Calculated";
    public const string Approved = "Approved";

    public int MonthId { get; set; }
    public DateOnly MonthStart { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal Nissab { get; set; }
    public decimal BasicNeeds { get; set; }
    public string Status { get; set; } = Draft;
    public int? CalculatedById { get; set; }
    public DateTime? CalculatedAt { get; set; }
    public int? ApprovedById { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public int? ReopenedById { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public string? ReopenReason { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = null!;
}

/// <summary>The pay of one employee in one month, with a copy of what it was worked out from. Amounts are in <see cref="Currency"/>.</summary>
public class PayrollSheet
{
    public int SheetId { get; set; }
    public int MonthId { get; set; }
    public int UserId { get; set; }
    public string EmployeeCode { get; set; } = "";
    public string EmployeeName { get; set; } = "";
    public string? JobTitle { get; set; }
    public int? LocationId { get; set; }
    public string StaffGroup { get; set; } = "Programme";
    public string? BankName { get; set; }
    public string? BankBranch { get; set; }
    public string? BankAccount { get; set; }
    public string? AccountHolder { get; set; }
    public string Currency { get; set; } = "";
    public decimal ExchangeRate { get; set; }
    public decimal MonthlySalary { get; set; }
    public int PaidDays { get; set; }
    public decimal Gross { get; set; }
    public decimal CostOfLiving { get; set; }
    public decimal Transport { get; set; }
    public decimal Basic { get; set; }
    public decimal Allowances { get; set; }
    public decimal EmployeeNsi { get; set; }
    public decimal EmployerNsi { get; set; }
    public decimal TaxableAmount { get; set; }
    public decimal IncomeTax { get; set; }
    public decimal AllowanceTax { get; set; }
    public decimal OtherTax { get; set; }
    public decimal Zakat { get; set; }
    public decimal TaxToPay { get; set; }
    public decimal OtherDeductions { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal Net { get; set; }
    /// <summary>Gross, allowances and employer insurance, less the deductions that correct the pay.</summary>
    public decimal Cost { get; set; }
    public List<PayrollSheetItem> Items { get; set; } = [];
}

public class PayrollSheetItem
{
    public int SheetItemId { get; set; }
    public int SheetId { get; set; }
    public int ItemId { get; set; }
    /// <summary>Allowance, Deduction or Tax.</summary>
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Amount { get; set; }
}

/// <summary>Marks a salary charge that was made from an approved payroll month.</summary>
public class PayrollCharge
{
    public int ChargeId { get; set; }
    public int MonthId { get; set; }
    /// <summary>The part of the charge not paid to the employee: tax, zakat, insurance and other deductions.</summary>
    public decimal HeldBack { get; set; }
    public HrSalaryCharge Charge { get; set; } = null!;
}

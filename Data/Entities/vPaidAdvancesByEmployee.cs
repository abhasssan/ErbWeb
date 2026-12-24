using System;
using System.Collections.Generic;

namespace ErbWeb.Data.Entities;

public partial class vPaidAdvancesByEmployee
{
    public int EmployeeId { get; set; }

    public string EmployeeName { get; set; } = null!;

    public string Currency { get; set; } = null!;

    public int? AdvanceCount { get; set; }

    public decimal? TotalPaid { get; set; }

    public decimal? TotalPaidBase { get; set; }

    public DateOnly? FirstPaidOn { get; set; }

    public DateOnly? LastPaidOn { get; set; }
}

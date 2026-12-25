using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ErbWeb.Data.Entities;

/// <summary>HR's default salary split for one employee and project (alter_41). The company budget takes the rest.</summary>
[Table("HrSalaryDefaults")]
public class HrSalaryDefault
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public int DefaultId { get; set; }
    public int UserId { get; set; }
    public int ProjectId { get; set; }
    public int? BudgetLineId { get; set; }
    public int? SubBudgetLineId { get; set; }
    [Column(TypeName = "decimal(9,2)")]
    public decimal Percentage { get; set; }
    [Column(TypeName = "decimal(18,2)")]
    public decimal? Amount { get; set; }
    public int? UpdatedById { get; set; }
    public DateTime UpdatedAt { get; set; }
    [Timestamp]
    public byte[]? RowVersion { get; set; }
}

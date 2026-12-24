namespace ErbWeb.Data.Entities;

public partial class SubBudgetLine
{
    public int SubBudgetLineId { get; set; }

    public int SubBudgetId { get; set; }

    public int ProjectId { get; set; }

    public int BudgetLineId { get; set; }

    public decimal Amount { get; set; }

    public decimal CommittedAmount { get; set; }

    public decimal SpentAmount { get; set; }

    public byte[] RowVersion { get; set; } = null!;
}

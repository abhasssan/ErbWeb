using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Data;

public partial class ErbDbContext
{
    public virtual DbSet<HrSalaryDefault> HrSalaryDefaults { get; set; } = null!;
}

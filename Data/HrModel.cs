using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Data;

/// <summary>
/// The EF mapping of the company budget (alter_36) and the HR module (alter_37), kept out of ErbDbContext.Custom.cs so that file
/// needs one line only: <c>HrModel.Configure(modelBuilder);</c> at the end of OnModelCreatingPartial.
/// </summary>
internal static class HrModel
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CompanyBudget>(entity =>
        {
            // the trigger must be declared, or EF saves with an OUTPUT clause that SQL Server refuses
            entity.ToTable("CompanyBudget", t => t.HasTrigger("TR_CompanyBudget_Protect"));
            entity.HasKey(e => e.SettingId);
            entity.Property(e => e.SettingId).ValueGeneratedNever();
            Link<CompanyBudget, Project>(modelBuilder, nameof(CompanyBudget.ProjectId));
            Link<CompanyBudget, BudgetLine>(modelBuilder, nameof(CompanyBudget.SalaryBudgetLineId));
        });

        modelBuilder.Entity<HrSetting>(entity =>
        {
            entity.ToTable("HrSettings");
            entity.HasKey(e => e.SettingId);
            entity.Property(e => e.SettingId).ValueGeneratedNever();
            entity.Property(e => e.AnnualLeaveDays).HasColumnType("decimal(5, 1)");
            entity.Property(e => e.WeekendDays).HasMaxLength(60).IsUnicode(false);
            entity.Property(e => e.StandardMonthlyHours).HasColumnType("decimal(6, 2)");
            entity.Property(e => e.WeeklyTolerancePercent).HasColumnType("decimal(5, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<HrEmployeeProfile>(entity =>
        {
            entity.ToTable("HrEmployeeProfiles");
            entity.HasKey(e => e.UserId);
            entity.Property(e => e.UserId).ValueGeneratedNever();
            entity.HasIndex(e => e.EmployeeCode, "UQ_HrProfile_Code").IsUnique();
            entity.Property(e => e.EmployeeCode).HasMaxLength(20);
            entity.Property(e => e.JobTitle).HasMaxLength(150);
            entity.Property(e => e.Department).HasMaxLength(150);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.NationalId).HasMaxLength(50);
            entity.Property(e => e.Gender).HasMaxLength(10);
            entity.Property(e => e.MonthlySalary).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SalaryCurrency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.SalaryExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.RowVersion).IsRowVersion();
            entity.HasOne<User>().WithOne().HasForeignKey<HrEmployeeProfile>(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull);
            Link<HrEmployeeProfile, User>(modelBuilder, nameof(HrEmployeeProfile.SupervisorUserId));
        });

        modelBuilder.Entity<HrEmployeeFile>(entity =>
        {
            entity.ToTable("HrEmployeeFiles");
            entity.HasKey(e => e.FileId);
            entity.Property(e => e.Category).HasMaxLength(30);
            entity.Property(e => e.FileName).HasMaxLength(260);
            entity.Property(e => e.FilePath).HasMaxLength(500);
            entity.Property(e => e.ContentType).HasMaxLength(100);
            entity.Property(e => e.UploadedAt).HasDefaultValueSql("(sysdatetime())");
            Link<HrEmployeeFile, HrEmployeeProfile>(modelBuilder, nameof(HrEmployeeFile.UserId));
        });

        modelBuilder.Entity<HrVacation>(entity =>
        {
            entity.ToTable("HrVacations");
            entity.HasKey(e => e.VacationId);
            entity.Property(e => e.LeaveType).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Days).HasColumnType("decimal(5, 1)");
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.DecisionComment).HasMaxLength(500);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.RowVersion).IsRowVersion();
            Link<HrVacation, HrEmployeeProfile>(modelBuilder, nameof(HrVacation.UserId));
        });

        modelBuilder.Entity<HrPromotion>(entity =>
        {
            entity.ToTable("HrPromotions");
            entity.HasKey(e => e.PromotionId);
            entity.Property(e => e.OldJobTitle).HasMaxLength(150);
            entity.Property(e => e.NewJobTitle).HasMaxLength(150);
            entity.Property(e => e.OldSalary).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.NewSalary).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.RowVersion).IsRowVersion();
            Link<HrPromotion, HrEmployeeProfile>(modelBuilder, nameof(HrPromotion.UserId));
        });

        modelBuilder.Entity<TsTimesheet>(entity =>
        {
            entity.ToTable("TsTimesheets");
            entity.HasKey(e => e.TimesheetId);
            entity.HasIndex(e => new { e.UserId, e.Year, e.Month }, "UQ_Ts_OnePerMonth").IsUnique();
            entity.Property(e => e.SalarySnapshot).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SalaryCurrency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.SalaryExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.RejectionComment).HasMaxLength(500);
            entity.Property(e => e.SignedFilePath).HasMaxLength(500);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.RowVersion).IsRowVersion();
            entity.HasMany(e => e.Allocations).WithOne().HasForeignKey(a => a.TimesheetId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.DailyEntries).WithOne().HasForeignKey(d => d.TimesheetId).OnDelete(DeleteBehavior.Cascade);
            Link<TsTimesheet, HrEmployeeProfile>(modelBuilder, nameof(TsTimesheet.UserId));
        });

        modelBuilder.Entity<TsTimesheetFile>(entity =>
        {
            entity.ToTable("TsTimesheetFiles");
            entity.HasKey(e => e.FileId);
            entity.Property(e => e.FileType).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.FileName).HasMaxLength(260);
            entity.Property(e => e.FilePath).HasMaxLength(500);
            entity.Property(e => e.UploadedAt).HasDefaultValueSql("(sysdatetime())");
            Link<TsTimesheetFile, TsTimesheet>(modelBuilder, nameof(TsTimesheetFile.TimesheetId));
        });

        modelBuilder.Entity<TsLeaveEntry>(entity =>
        {
            entity.ToTable("TsLeaveEntries");
            entity.HasKey(e => e.LeaveEntryId);
            entity.Property(e => e.LeaveType).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Hours).HasColumnType("decimal(5, 2)");
            Link<TsLeaveEntry, TsTimesheet>(modelBuilder, nameof(TsLeaveEntry.TimesheetId));
        });

        // The database also checks that the budget line is of the project and the sub-budget line of the budget line.
        modelBuilder.Entity<TsAllocation>(entity =>
        {
            entity.ToTable("TsAllocations");
            entity.HasKey(e => e.AllocationId);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Percentage).HasColumnType("decimal(7, 2)");
            Link<TsAllocation, Project>(modelBuilder, nameof(TsAllocation.ProjectId));
            Link<TsAllocation, BudgetLine>(modelBuilder, nameof(TsAllocation.BudgetLineId));
            Link<TsAllocation, SubBudgetLine>(modelBuilder, nameof(TsAllocation.SubBudgetLineId));
        });

        modelBuilder.Entity<TsDailyEntry>(entity =>
        {
            entity.ToTable("TsDailyEntries");
            entity.HasKey(e => e.EntryId);
            entity.Property(e => e.Hours).HasColumnType("decimal(5, 2)");
            Link<TsDailyEntry, Project>(modelBuilder, nameof(TsDailyEntry.ProjectId));
        });

        modelBuilder.Entity<HrSalaryCharge>(entity =>
        {
            entity.ToTable("HrSalaryCharges");
            entity.HasKey(e => e.ChargeId);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SalaryCurrency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.SalaryExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.AmountBase).HasColumnType("decimal(18, 2)").ValueGeneratedOnAddOrUpdate();
            entity.Property(e => e.LineCurrency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.LineExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.LineAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.ChargedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.ReversalReason).HasMaxLength(500);
            entity.Property(e => e.RowVersion).IsRowVersion();
            Link<HrSalaryCharge, TsTimesheet>(modelBuilder, nameof(HrSalaryCharge.TimesheetId));
            Link<HrSalaryCharge, BudgetLine>(modelBuilder, nameof(HrSalaryCharge.BudgetLineId));
            Link<HrSalaryCharge, SubBudgetLine>(modelBuilder, nameof(HrSalaryCharge.SubBudgetLineId));
            Link<HrSalaryCharge, JournalEntry>(modelBuilder, nameof(HrSalaryCharge.JEId));
        });
    }

    /// <summary>Tells EF the order of inserts and deletes. There are no navigations: the code joins on the ids.</summary>
    private static void Link<TChild, TParent>(ModelBuilder modelBuilder, string foreignKey) where TChild : class where TParent : class =>
        modelBuilder.Entity<TChild>().HasOne<TParent>().WithMany().HasForeignKey(foreignKey).OnDelete(DeleteBehavior.ClientSetNull);
}

public partial class ErbDbContext
{
    public virtual DbSet<CompanyBudget> CompanyBudgets { get; set; }

    public virtual DbSet<HrSetting> HrSettings { get; set; }

    public virtual DbSet<HrEmployeeProfile> HrEmployeeProfiles { get; set; }

    public virtual DbSet<HrEmployeeFile> HrEmployeeFiles { get; set; }

    public virtual DbSet<HrVacation> HrVacations { get; set; }

    public virtual DbSet<TsTimesheetFile> TsTimesheetFiles { get; set; }

    public virtual DbSet<TsLeaveEntry> TsLeaveEntries { get; set; }

    public virtual DbSet<HrPromotion> HrPromotions { get; set; }

    public virtual DbSet<TsTimesheet> TsTimesheets { get; set; }

    public virtual DbSet<TsAllocation> TsAllocations { get; set; }

    public virtual DbSet<TsDailyEntry> TsDailyEntries { get; set; }

    public virtual DbSet<HrSalaryCharge> HrSalaryCharges { get; set; }
}

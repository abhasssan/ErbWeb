using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Data;

/// <summary>Mapping of the payroll tables (alter_41). Called from HrModel's caller, ErbDbContext.Custom.cs.</summary>
internal static class PayrollModel
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PayrollSetting>(entity =>
        {
            entity.ToTable("PayrollSettings");
            entity.HasKey(e => e.SettingId);
            entity.Property(e => e.SettingId).ValueGeneratedNever();
            entity.Property(e => e.Currency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.StartExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.StartNissab).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.StartBasicNeeds).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollRule>(entity =>
        {
            entity.ToTable("PayrollRules");
            entity.HasKey(e => e.RuleId);
            foreach (var p in new[] { nameof(PayrollRule.CostOfLivingPercent), nameof(PayrollRule.TransportPercent), nameof(PayrollRule.EmployeeNsiPercent),
                                      nameof(PayrollRule.EmployerNsiPercent), nameof(PayrollRule.TaxPercent), nameof(PayrollRule.AllowanceTaxPercent), nameof(PayrollRule.ZakatPercent) })
                entity.Property(p).HasColumnType("decimal(7, 4)");
            entity.Property(e => e.TaxExemptAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.TaxFixedAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollItem>(entity =>
        {
            entity.ToTable("PayrollItems");
            entity.HasKey(e => e.ItemId);
            entity.Property(e => e.Kind).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.NameAr).HasMaxLength(100);
            entity.Property(e => e.DefaultAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollEmployee>(entity =>
        {
            entity.ToTable("PayrollEmployees");
            entity.HasKey(e => e.UserId);
            entity.Property(e => e.UserId).ValueGeneratedNever();
            entity.Property(e => e.StaffGroup).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.BankName).HasMaxLength(100);
            entity.Property(e => e.BankBranch).HasMaxLength(100);
            entity.Property(e => e.BankAccount).HasMaxLength(50);
            entity.Property(e => e.AccountHolder).HasMaxLength(150);
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollAmount>(entity =>
        {
            entity.ToTable("PayrollAmounts");
            entity.HasKey(e => e.AmountId);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollMonth>(entity =>
        {
            entity.ToTable("PayrollMonths");
            entity.HasKey(e => e.MonthId);
            entity.Property(e => e.Currency).HasMaxLength(3).IsFixedLength();
            entity.Property(e => e.ExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.Nissab).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.BasicNeeds).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.ReopenReason).HasMaxLength(500);
            entity.Property(e => e.RowVersion).IsRowVersion();
        });

        modelBuilder.Entity<PayrollSheet>(entity =>
        {
            entity.ToTable("PayrollSheets");
            entity.HasKey(e => e.SheetId);
            entity.Property(e => e.EmployeeCode).HasMaxLength(20);
            entity.Property(e => e.EmployeeName).HasMaxLength(200);
            entity.Property(e => e.JobTitle).HasMaxLength(150);
            entity.Property(e => e.StaffGroup).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.BankName).HasMaxLength(100);
            entity.Property(e => e.BankBranch).HasMaxLength(100);
            entity.Property(e => e.BankAccount).HasMaxLength(50);
            entity.Property(e => e.AccountHolder).HasMaxLength(150);
            entity.Property(e => e.Currency).HasMaxLength(3).IsFixedLength();
            foreach (var p in typeof(PayrollSheet).GetProperties().Where(p => p.PropertyType == typeof(decimal)))
                entity.Property(p.Name).HasColumnType(p.Name == nameof(PayrollSheet.ExchangeRate) ? "decimal(18, 6)" : "decimal(18, 2)");
            entity.HasOne<PayrollMonth>().WithMany().HasForeignKey(e => e.MonthId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Items).WithOne().HasForeignKey(i => i.SheetId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PayrollSheetItem>(entity =>
        {
            entity.ToTable("PayrollSheetItems");
            entity.HasKey(e => e.SheetItemId);
            entity.Property(e => e.Kind).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
        });

        modelBuilder.Entity<PayrollCharge>(entity =>
        {
            entity.ToTable("PayrollCharges");
            entity.HasKey(e => e.ChargeId);
            entity.Property(e => e.HeldBack).HasColumnType("decimal(18, 2)");
            entity.HasOne(e => e.Charge).WithOne().HasForeignKey<PayrollCharge>(e => e.ChargeId).OnDelete(DeleteBehavior.ClientSetNull);
        });
    }
}

public partial class ErbDbContext
{
    public virtual DbSet<PayrollSetting> PayrollSettings { get; set; }

    public virtual DbSet<PayrollRule> PayrollRules { get; set; }

    public virtual DbSet<PayrollItem> PayrollItems { get; set; }

    public virtual DbSet<PayrollEmployee> PayrollEmployees { get; set; }

    public virtual DbSet<PayrollAmount> PayrollAmounts { get; set; }

    public virtual DbSet<PayrollMonth> PayrollMonths { get; set; }

    public virtual DbSet<PayrollSheet> PayrollSheets { get; set; }

    public virtual DbSet<PayrollSheetItem> PayrollSheetItems { get; set; }

    public virtual DbSet<PayrollCharge> PayrollCharges { get; set; }
}

using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Data;

// Hand-written additions to the scaffolded ErbDbContext. This file is not touched by
// "dotnet ef dbcontext scaffold --force", so keep it when you re-scaffold.
public partial class ErbDbContext
{
    /// <summary>Donors (alter_24).</summary>
    public virtual DbSet<Donor> Donors { get; set; }

    /// <summary>Pages ticked for each role on the Roles page (alter_26).</summary>
    public virtual DbSet<RolePageAccess> RolePageAccesses { get; set; }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        // Page access per role (alter_26). Deleting a role deletes its ticks (ON DELETE CASCADE in the database).
        modelBuilder.Entity<RolePageAccess>(entity =>
        {
            entity.ToTable("RolePageAccess");
            entity.HasKey(e => new { e.RoleId, e.PageKey }).HasName("PK_RolePageAccess");
            entity.Property(e => e.PageKey).HasMaxLength(40);
            entity.HasOne<Role>().WithMany().HasForeignKey(e => e.RoleId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_RolePageAccess_Role");
        });

        // Donors (alter_24): the table, and the donor of projects, requests/orders and vouchers.
        modelBuilder.Entity<Donor>(entity =>
        {
            entity.ToTable("Donors");
            entity.HasKey(e => e.DonorId);
            entity.HasIndex(e => e.DonorName, "UQ_Donors_Name").IsUnique();
            entity.Property(e => e.DonorName).HasMaxLength(200);
            entity.Property(e => e.LogoContentType).HasMaxLength(50);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<Project>().HasOne<Donor>().WithMany().HasForeignKey(p => p.DonorId).HasConstraintName("FK_Projects_Donor");
        modelBuilder.Entity<PurchaseDocument>().HasOne<Donor>().WithMany().HasForeignKey(d => d.DonorId).HasConstraintName("FK_PD_Donor");
        modelBuilder.Entity<PaymentVoucher>().HasOne<Donor>().WithMany().HasForeignKey(v => v.DonorId).HasConstraintName("FK_PV_Donor");

        // PurchaseDocuments.PayableType is a computed column. The database uses it in the unique key
        // UQ_PD_IdPayable, which FK_GR_Source (GoodsReceipts) and FK_PV_Source (PaymentVouchers) point to.
        // EF cannot have a computed column inside a key, so these two relationships are left out of the
        // EF model. The foreign keys still exist and are enforced in the database; the code joins on
        // DocumentId directly and never uses these navigations.
        var pd = modelBuilder.Entity<PurchaseDocument>().Metadata;
        foreach (var fk in pd.GetReferencingForeignKeys()
                     .Where(f => f.PrincipalKey.Properties.Any(p => p.Name == nameof(PurchaseDocument.PayableType)))
                     .ToList())
        {
            fk.DeclaringEntityType.RemoveForeignKey(fk);
        }

        modelBuilder.Entity<GoodsReceipt>().Ignore(e => e.PurchaseDocument);
        modelBuilder.Entity<PaymentVoucher>().Ignore(e => e.PurchaseDocument);
        modelBuilder.Entity<PurchaseDocument>().Ignore(e => e.GoodsReceipts);
        modelBuilder.Entity<PurchaseDocument>().Ignore(e => e.PaymentVouchers);

        foreach (var key in pd.GetKeys()
                     .Where(k => !k.IsPrimaryKey() && k.Properties.Any(p => p.Name == nameof(PurchaseDocument.PayableType)))
                     .ToList())
        {
            pd.RemoveKey(key);
        }

        // PayableType is NULL for a PR fulfilled through a PO. Its part in the keys above made EF treat it as
        // required, and reading such a PR threw "Data is Null" (the PR page hung on its progress bar).
        // If a re-scaffold turns the entity property back into a non-nullable string, make it string? again.
        modelBuilder.Entity<PurchaseDocument>().Property(e => e.PayableType).IsRequired(false);

        // The scaffolder turns a FILTERED unique index on a foreign key into a one-to-one relationship,
        // ignoring the filter. These two are really one-to-many:
        //   UX_WTask_OnePending : one PENDING task per workflow instance (an instance has many tasks over time)
        //   UX_JE_OnePerPV      : one non-reversed journal entry per payment voucher (reversed ones stay)
        // Left as one-to-one, EF deletes the old row when a new one is added for the same parent
        // (approving a step tried to DELETE the previous WorkflowTask and failed on FK__WorkflowH__TaskI).
        modelBuilder.Entity<WorkflowInstance>().Ignore(i => i.WorkflowTask);
        modelBuilder.Entity<WorkflowTask>()
            .HasOne(t => t.Instance).WithMany()
            .HasForeignKey(t => t.InstanceId)
            .HasConstraintName("FK__WorkflowT__Insta__4959E263");

        // FK_PVL_Voucher is (PVId, DocumentId) -> PaymentVouchers(PVId, DocumentId). EF turns that into an
        // alternate key on PaymentVouchers, and an EF key may not contain NULL - but an advance voucher has no
        // DocumentId, so saving one failed ("alternate key property 'DocumentId' is null"). In the EF model the
        // lines point to the voucher by PVId alone (its primary key); the database still enforces the composite FK.
        var pvl = modelBuilder.Entity<PaymentVoucherLine>().Metadata;
        foreach (var fk in pvl.GetForeignKeys().Where(f => f.PrincipalEntityType.ClrType == typeof(PaymentVoucher)).ToList())
            pvl.RemoveForeignKey(fk);
        var pvType = modelBuilder.Entity<PaymentVoucher>().Metadata;
        foreach (var key in pvType.GetKeys().Where(k => !k.IsPrimaryKey()).ToList())
            pvType.RemoveKey(key);
        // Being in that key made EF treat DocumentId as required, and that stays after the key is removed. An advance
        // voucher has no DocumentId, so reading one threw "Data is Null" and broke the payment voucher list and page.
        modelBuilder.Entity<PaymentVoucher>().Property(e => e.DocumentId).IsRequired(false);
        modelBuilder.Entity<PaymentVoucherLine>()
            .HasOne(l => l.PaymentVoucher).WithMany(v => v.PaymentVoucherLines)
            .HasForeignKey(l => l.PVId)
            .HasConstraintName("FK_PVL_Voucher");

        // Sub-budgets. No navigation properties: the code joins on the ids. The database also has composite foreign keys
        // (same project; same master budget line on the document lines) that the EF model does not need to know about.
        modelBuilder.Entity<SubBudget>(entity =>
        {
            entity.HasKey(e => e.SubBudgetId);
            entity.Property(e => e.SubBudgetName).HasMaxLength(150);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<SubBudgetLine>(entity =>
        {
            entity.HasKey(e => e.SubBudgetLineId);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CommittedAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SpentAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        // Tell EF the order of inserts and deletes between these tables.
        modelBuilder.Entity<SubBudgetLine>().HasOne<SubBudget>().WithMany().HasForeignKey(l => l.SubBudgetId);
        modelBuilder.Entity<SubBudgetLine>().HasOne<BudgetLine>().WithMany().HasForeignKey(l => l.BudgetLineId)
            .OnDelete(DeleteBehavior.ClientSetNull);
        modelBuilder.Entity<PurchaseDocumentItem>().HasOne<SubBudgetLine>().WithMany().HasForeignKey(i => i.SubBudgetLineId);
        modelBuilder.Entity<PaymentVoucherLine>().HasOne<SubBudgetLine>().WithMany().HasForeignKey(l => l.SubBudgetLineId);
        modelBuilder.Entity<AdvanceSettlementLine>().HasOne<SubBudgetLine>().WithMany().HasForeignKey(l => l.SubBudgetLineId);

        // Access by location. A re-scaffold adds Users.LocationId, Locations.IsMainOffice and AccessSettings itself:
        // then remove the hand-written members and this block.
        modelBuilder.Entity<AccessSetting>(entity =>
        {
            entity.ToTable("AccessSettings");
            entity.HasKey(e => e.SettingId);
            entity.Property(e => e.SettingId).ValueGeneratedNever();
        });
        modelBuilder.Entity<User>().HasOne<Location>().WithMany().HasForeignKey(u => u.LocationId);

        // Office on journal lines and branch cash boxes. A re-scaffold adds these columns itself (with navigations and the
        // unique index UQ_PaymentAccounts_Office): then remove the hand-written members and this block.
        modelBuilder.Entity<JournalEntryLine>().HasOne<Location>().WithMany().HasForeignKey(l => l.LocationId);
        modelBuilder.Entity<PaymentAccount>().HasOne<Location>().WithMany().HasForeignKey(a => a.LocationId);
        modelBuilder.Entity<PaymentVoucher>().HasOne<Location>().WithMany().HasForeignKey(v => v.CashLocationId);
        // direct payment vouchers (alter_21): the office, and the employee paid
        modelBuilder.Entity<PaymentVoucher>().HasOne<Location>().WithMany().HasForeignKey(v => v.LocationId).HasConstraintName("FK_PV_Location");
        // the office of a sub-budget (alter_22)
        modelBuilder.Entity<SubBudget>().HasOne<Location>().WithMany().HasForeignKey(s => s.LocationId).HasConstraintName("FK_SubBudgets_Location");
        modelBuilder.Entity<PaymentVoucher>().HasOne<User>().WithMany().HasForeignKey(v => v.PayeeUserId).HasConstraintName("FK_PV_PayeeUser");
        modelBuilder.Entity<AdvanceSettlement>().HasOne<Location>().WithMany().HasForeignKey(s => s.RefundCashLocationId);

        // Units. A re-scaffold names this table's class Unit: remove that class and its mapping, and keep this one.
        modelBuilder.Entity<UnitOfMeasure>(entity =>
        {
            entity.ToTable("Units");
            entity.HasKey(e => e.UnitId);
            entity.HasIndex(e => e.UnitName, "UQ_Units_Name").IsUnique();
            entity.Property(e => e.UnitName).HasMaxLength(30);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<PurchaseDocumentItem>().HasOne<UnitOfMeasure>().WithMany().HasForeignKey(i => i.UnitId);
        modelBuilder.Entity<AdvanceSettlementLine>().HasOne<UnitOfMeasure>().WithMany().HasForeignKey(l => l.UnitId);
        modelBuilder.Entity<StockItem>().HasOne<UnitOfMeasure>().WithMany().HasForeignKey(s => s.UnitId);

        // Budget line details (alter_17). A re-scaffold adds these columns itself: then remove this block and BudgetLineDetails.cs.
        modelBuilder.Entity<BudgetLine>(entity =>
        {
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.FundCode).HasMaxLength(50);
            entity.Property(e => e.Activity).HasMaxLength(300);
            entity.Property(e => e.UnitQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Duration).HasColumnType("decimal(9, 2)");
            entity.Property(e => e.UnitCost).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Note).HasMaxLength(1000);
            entity.HasOne<Location>().WithMany().HasForeignKey(e => e.LocationId).HasConstraintName("FK_BL_Location");
            entity.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(e => e.UnitId).HasConstraintName("FK_BL_Unit");
        });

        // Stock management. No navigation properties: the code joins on the ids.
        modelBuilder.Entity<StockItem>(entity =>
        {
            entity.HasKey(e => e.StockItemId);
            entity.HasIndex(e => e.ItemCode, "UQ_StockItems_Code").IsUnique();
            entity.Property(e => e.ItemCode).HasMaxLength(30);
            entity.Property(e => e.ItemName).HasMaxLength(200);
            entity.Property(e => e.Category).HasMaxLength(20);
            entity.Property(e => e.Unit).HasMaxLength(30);
            entity.Property(e => e.ReorderLevel).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<StockIssue>(entity =>
        {
            entity.HasKey(e => e.IssueId);
            entity.HasIndex(e => e.IssueNumber, "UQ_StockIssues_Number").IsUnique();
            entity.Property(e => e.IssueNumber).HasMaxLength(30);
            entity.Property(e => e.Purpose).HasMaxLength(1000);
            entity.Property(e => e.Priority).HasMaxLength(10);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<StockIssueLine>(entity =>
        {
            entity.HasKey(e => e.IssueLineId);
            entity.Property(e => e.Quantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.IssuedQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Notes).HasMaxLength(300);
        });
        modelBuilder.Entity<StockIssueLine>().HasOne<StockIssue>().WithMany().HasForeignKey(l => l.IssueId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StockIssueLine>().HasOne<StockItem>().WithMany().HasForeignKey(l => l.StockItemId).OnDelete(DeleteBehavior.ClientSetNull);
        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.HasKey(e => e.MovementId);
            entity.Property(e => e.BatchNumber).HasMaxLength(50);
            entity.Property(e => e.MovementType).HasMaxLength(20);
            entity.Property(e => e.Quantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Reference).HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(500);
        });
        modelBuilder.Entity<StockMovement>().HasOne<StockItem>().WithMany().HasForeignKey(m => m.StockItemId).OnDelete(DeleteBehavior.ClientSetNull);
        modelBuilder.Entity<StockMovement>().HasOne<StockIssue>().WithMany().HasForeignKey(m => m.IssueId).OnDelete(DeleteBehavior.ClientSetNull);

        modelBuilder.Entity<PaymentVoucher>().Ignore(v => v.JournalEntry);
        modelBuilder.Entity<JournalEntry>()
            .HasOne(j => j.PV).WithMany()
            .HasForeignKey(j => j.PVId)
            .HasConstraintName("FK__JournalEnt__PVId__76619304");

        // Indicator Tracking Tool (alter_15). The database also checks that a parent item is of the same project.
        // A re-scaffold maps these tables itself: then remove IttEntities.cs, these sets and this block, or keep only these.
        modelBuilder.Entity<LogFrameNode>(entity =>
        {
            entity.ToTable("LogFrameNodes");
            entity.HasKey(e => e.NodeId);
            entity.Property(e => e.MigratedAt).HasPrecision(0);   // alter_35
            entity.HasIndex(e => new { e.ProjectId, e.Code }, "UQ_LFN_Code").IsUnique();
            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.Title).HasMaxLength(300);
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.ClientSetNull);
            entity.HasOne(e => e.Parent).WithMany(e => e.Children).HasForeignKey(e => e.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Indicator>(entity =>
        {
            entity.ToTable("Indicators");
            entity.HasKey(e => e.IndicatorId);
            entity.Property(e => e.Name).HasMaxLength(250);
            entity.Property(e => e.Unit).HasMaxLength(50);
            entity.Property(e => e.Baseline).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Target).HasColumnType("decimal(18, 2)");
            entity.HasOne(e => e.Node).WithMany(n => n.Indicators).HasForeignKey(e => e.NodeId).OnDelete(DeleteBehavior.Cascade);
            // alter_35: an indicator on a line (budget or tracked) or a budget group
            entity.Ignore(e => e.LineKey);
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.Frequency).HasMaxLength(12).IsUnicode(false);
            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_Indicators_Project");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_Indicators_BudgetLine");
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_Indicators_TrackedLine");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedById).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_Indicators_CreatedBy");
        });
        // alter_32: LogFrame items linked to tracker lines and groups. Only used when SchemaStatus says alter_32 was run.
        modelBuilder.Entity<LogFrameActivityLink>(entity =>
        {
            entity.ToTable("LogFrameActivityLinks");
            entity.HasKey(e => e.LinkId);
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<LogFrameNode>().WithMany().HasForeignKey(e => new { e.LogFrameNodeId, e.ProjectId })
                .HasPrincipalKey(n => new { n.NodeId, n.ProjectId }).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_LogFrameActivityLinks_Node");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_LogFrameActivityLinks_BudgetLine");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_LogFrameActivityLinks_User");
        });
        modelBuilder.Entity<ProgressEntry>(entity =>
        {
            entity.ToTable("ProgressEntries");
            entity.HasKey(e => e.EntryId);
            entity.Property(e => e.ReportingPeriod).HasMaxLength(20);
            entity.Property(e => e.ActualValue).HasColumnType("decimal(18, 2)");
            entity.HasOne(e => e.Indicator).WithMany(i => i.Entries).HasForeignKey(e => e.IndicatorId).OnDelete(DeleteBehavior.Cascade);
        });

        // Over-budget note on purchase requests (alter_19). NULL: the request is within budget.
        modelBuilder.Entity<PurchaseDocument>().Property(e => e.OverBudgetNote).HasMaxLength(1000);

        // Procurement method limit warning on purchase orders (alter_23). NULL: within the method's limits.
        modelBuilder.Entity<PurchaseDocument>().Property(e => e.MethodLimitNote).HasMaxLength(1000);

        // Assets in the accounts (alter_25). A re-scaffold adds these columns itself: then remove this block and the
        // hand-written properties (AssetCategory accounts, PurchaseDocumentItem.AssetCategoryId/AssetOwnership,
        // FixedAsset.PVLineId, JournalEntryLine.AssetId).
        modelBuilder.Entity<AssetCategory>(entity =>
        {
            entity.HasOne<ChartOfAccount>().WithMany().HasForeignKey(c => c.AssetAccountId).HasConstraintName("FK_AssetCat_AssetAccount");
            entity.HasOne<ChartOfAccount>().WithMany().HasForeignKey(c => c.AccumDepAccountId).HasConstraintName("FK_AssetCat_AccumAccount");
            entity.HasOne<ChartOfAccount>().WithMany().HasForeignKey(c => c.DepExpenseAccountId).HasConstraintName("FK_AssetCat_DepAccount");
        });
        modelBuilder.Entity<PurchaseDocumentItem>(entity =>
        {
            entity.Property(e => e.AssetOwnership).HasMaxLength(20);
            entity.HasOne<AssetCategory>().WithMany().HasForeignKey(i => i.AssetCategoryId).HasConstraintName("FK_PDI_AssetCategory");
        });
        modelBuilder.Entity<FixedAsset>().HasOne<PaymentVoucherLine>().WithMany().HasForeignKey(a => a.PVLineId).HasConstraintName("FK_FA_PVLine");
        modelBuilder.Entity<JournalEntryLine>().HasOne<FixedAsset>().WithMany().HasForeignKey(l => l.AssetId).HasConstraintName("FK_JEL_Asset");

        // Saved column maps of the budget upload (alter_18).
        modelBuilder.Entity<BudgetImportFormat>(entity =>
        {
            entity.ToTable("BudgetImportFormats");
            entity.HasKey(e => e.FormatId);
            entity.HasIndex(e => e.FormatName, "UQ_BudgetImportFormats_Name").IsUnique();
            entity.Property(e => e.FormatName).HasMaxLength(100);
            entity.Property(e => e.SheetName).HasMaxLength(100);
        });

        // Activity tracking (alter_28). Reporting only. No navigation properties: the code joins on the ids.
        // Deleting a budget line or a project deletes its tracking rows, team and followers (ON DELETE CASCADE in the database).
        modelBuilder.Entity<TrackingTemplate>(entity =>
        {
            entity.ToTable("TrackingTemplates");
            entity.HasKey(e => e.TemplateId);
            entity.HasIndex(e => e.TemplateName, "UQ_TrackingTemplates_Name").IsUnique();
            entity.Property(e => e.TemplateName).HasMaxLength(100);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
        });
        modelBuilder.Entity<ActivityTracking>(entity =>
        {
            entity.ToTable("ActivityTracking");
            entity.HasKey(e => e.TrackingId);   // alter_35 (it was the budget line)
            entity.Ignore(e => e.LineKey);
            entity.HasIndex(e => e.BudgetLineId, "UX_ActivityTracking_BudgetLine").IsUnique().HasFilter("[BudgetLineId] IS NOT NULL");
            entity.HasIndex(e => e.TrackedLineId, "UX_ActivityTracking_TrackedLine").IsUnique().HasFilter("[TrackedLineId] IS NOT NULL");
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityTracking_TrackedLine");
            entity.Property(e => e.UpdatedAt).HasPrecision(0);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityTracking_BudgetLine");
            entity.HasOne<TrackingTemplate>().WithMany().HasForeignKey(e => e.TemplateId).HasConstraintName("FK_ActivityTracking_Template");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedById).HasConstraintName("FK_ActivityTracking_User");
            // alter_29
            entity.Property(e => e.BaselineSavedAt).HasPrecision(0);
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.StatusSetBy).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.StatusReason).HasMaxLength(500);
            entity.Property(e => e.StatusSetAt).HasPrecision(0);
            entity.Property(e => e.AchievedQuantity).HasColumnType("decimal(18, 2)");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.StatusSetById).HasConstraintName("FK_ActivityTracking_StatusUser");
        });
        // Activity plan, status, reports and notes (alter_29)
        modelBuilder.Entity<ActivityWeek>(entity =>
        {
            entity.ToTable("ActivityWeeks");
            entity.HasKey(e => e.WeekId);
            entity.Ignore(e => e.LineKey);
            entity.HasIndex(e => new { e.BudgetLineId, e.WeekStart, e.IsBaseline }, "UX_ActivityWeeks_BudgetLine").IsUnique().HasFilter("[BudgetLineId] IS NOT NULL");
            entity.HasIndex(e => new { e.TrackedLineId, e.WeekStart, e.IsBaseline }, "UX_ActivityWeeks_TrackedLine").IsUnique().HasFilter("[TrackedLineId] IS NOT NULL");
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityWeeks_TrackedLine");
            entity.Property(e => e.PlannedQuantity).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityWeeks_BudgetLine");
            entity.HasOne<Location>().WithMany().HasForeignKey(e => e.LocationId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityWeeks_Location");
        });
        modelBuilder.Entity<ActivityReport>(entity =>
        {
            entity.ToTable("ActivityReports");
            entity.HasKey(e => e.ReportId);
            entity.HasIndex(e => new { e.ProjectId, e.WrittenById, e.PeriodStart, e.PeriodEnd }, "UQ_ActivityReports").IsUnique();
            entity.Property(e => e.PeriodKind).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Status).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.SubmittedAt).HasPrecision(0);
            entity.Property(e => e.ReviewedAt).HasPrecision(0);
            entity.Property(e => e.ReviewComment).HasMaxLength(1000);
            entity.Property(e => e.Narrative).HasMaxLength(4000);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityReports_Project");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.WrittenById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityReports_Writer");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ReviewedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityReports_Reviewer");
        });
        modelBuilder.Entity<ActivityReportLine>(entity =>
        {
            entity.ToTable("ActivityReportLines");
            entity.HasKey(e => e.ReportLineId);
            entity.Ignore(e => e.LineKey);
            entity.HasIndex(e => new { e.ReportId, e.BudgetLineId }, "UX_ActivityReportLines_BudgetLine").IsUnique().HasFilter("[BudgetLineId] IS NOT NULL");
            entity.HasIndex(e => new { e.ReportId, e.TrackedLineId }, "UX_ActivityReportLines_TrackedLine").IsUnique().HasFilter("[TrackedLineId] IS NOT NULL");
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityReportLines_TrackedLine");
            entity.Property(e => e.AchievedQuantity).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Narrative).HasMaxLength(2000);
            entity.Property(e => e.StatusAtTime).HasMaxLength(20).IsUnicode(false);
            entity.HasOne<ActivityReport>().WithMany().HasForeignKey(e => e.ReportId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityReportLines_Report");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityReportLines_BudgetLine");
        });
        modelBuilder.Entity<ActivityNote>(entity =>
        {
            entity.ToTable("ActivityNotes");
            entity.HasKey(e => e.NoteId);
            entity.Ignore(e => e.LineKey);
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityNotes_TrackedLine");
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.Body).HasMaxLength(2000);
            entity.Property(e => e.WrittenAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.EditedAt).HasPrecision(0);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityNotes_Project");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityNotes_BudgetLine");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.WrittenById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityNotes_Writer");
        });
        modelBuilder.Entity<ProjectTeamMember>(entity =>
        {
            entity.ToTable("ProjectTeamMembers");
            entity.HasKey(e => e.TeamMemberId);
            entity.HasIndex(e => new { e.ProjectId, e.UserId }, "UQ_ProjectTeamMembers").IsUnique();
            entity.Property(e => e.TeamRole).HasMaxLength(100);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ProjectTeamMembers_Project");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ProjectTeamMembers_User");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.SupervisorUserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ProjectTeamMembers_Supervisor");
        });
        modelBuilder.Entity<ActivityFollower>(entity =>
        {
            entity.ToTable("ActivityFollowers");
            entity.HasKey(e => e.FollowerId);
            entity.Ignore(e => e.LineKey);
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityFollowers_TrackedLine");
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityFollowers_Project");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityFollowers_User");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityFollowers_BudgetLine");
        });
        modelBuilder.Entity<ActivityIssue>(entity =>
        {
            entity.ToTable("ActivityIssues");
            entity.HasKey(e => e.IssueId);
            entity.Ignore(e => e.LineKey);
            entity.HasOne<ProjectTrackedLine>().WithMany().HasForeignKey(e => e.TrackedLineId).HasConstraintName("FK_ActivityIssues_TrackedLine");
            entity.HasIndex(e => e.IssueNumber, "UQ_ActivityIssues_Number").IsUnique();
            entity.Property(e => e.IssueNumber).HasMaxLength(20);
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.IssueType).HasMaxLength(12).IsUnicode(false);
            entity.Property(e => e.Category).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.Severity).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Likelihood).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(4000);
            entity.Property(e => e.RaisedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Status).HasMaxLength(12).IsUnicode(false);
            entity.Property(e => e.Resolution).HasMaxLength(2000);
            entity.Property(e => e.ResolvedAt).HasPrecision(0);
            entity.Property(e => e.ClosedAt).HasPrecision(0);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityIssues_Project");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityIssues_BudgetLine");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.RaisedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssues_RaisedBy");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.OwnerUserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssues_Owner");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CurrentHolderId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssues_Holder");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ResolvedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssues_ResolvedBy");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssues_ClosedBy");
        });
        modelBuilder.Entity<ActivityIssueComment>(entity =>
        {
            entity.ToTable("ActivityIssueComments");
            entity.HasKey(e => e.CommentId);
            entity.Property(e => e.Body).HasMaxLength(4000);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.StatusChangedTo).HasMaxLength(12).IsUnicode(false);
            entity.HasOne<ActivityIssue>().WithMany().HasForeignKey(e => e.IssueId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityIssueComments_Issue");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssueComments_User");
        });
        modelBuilder.Entity<ActivityIssueMention>(entity =>
        {
            entity.ToTable("ActivityIssueMentions");
            entity.HasKey(e => new { e.CommentId, e.UserId });
            entity.HasOne<ActivityIssueComment>().WithMany().HasForeignKey(e => e.CommentId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityIssueMentions_Comment");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityIssueMentions_User");
        });
        modelBuilder.Entity<IssueAttachment>(entity =>
        {
            entity.ToTable("IssueAttachments");
            entity.HasKey(e => e.AttachmentId);
            entity.Property(e => e.FileName).HasMaxLength(260);
            entity.Property(e => e.FilePath).HasMaxLength(500);
            entity.Property(e => e.UploadedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<ActivityIssue>().WithMany().HasForeignKey(e => e.IssueId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_IssueAttachments_Issue");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_IssueAttachments_User");
            // alter_33: voice notes
            entity.Property(e => e.Kind).HasMaxLength(5).IsUnicode(false);
            entity.Property(e => e.MimeType).HasMaxLength(60).IsUnicode(false);
            entity.Ignore(e => e.IsVoice);
            entity.HasOne<ActivityIssueComment>().WithMany().HasForeignKey(e => e.CommentId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_IssueAttachments_Comment");
        });
        modelBuilder.Entity<IssueVoiceListen>(entity =>
        {
            entity.ToTable("IssueVoiceListens");
            entity.HasKey(e => e.ListenId);
            entity.HasIndex(e => new { e.AttachmentId, e.UserId }, "UQ_IssueVoiceListens").IsUnique();
            entity.Property(e => e.ListenedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<IssueAttachment>().WithMany().HasForeignKey(e => e.AttachmentId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_IssueVoiceListens_Attachment");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_IssueVoiceListens_User");
        });
        // Requests to main office (alter_40)
        modelBuilder.Entity<MainOfficeRequest>(entity =>
        {
            entity.ToTable("MainOfficeRequests");
            entity.HasKey(e => e.RequestId);
            entity.HasIndex(e => e.RequestNumber, "UQ_MainOfficeRequests_Number").IsUnique();
            entity.Property(e => e.RequestNumber).HasMaxLength(20);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Problem).HasMaxLength(4000);
            entity.Property(e => e.Needed).HasMaxLength(4000);
            entity.Property(e => e.Priority).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Status).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.SentAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.AnsweredAt).HasPrecision(0);
            entity.Property(e => e.ClosedAt).HasPrecision(0);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequests_Project");
            entity.HasOne<ActivityIssue>().WithMany().HasForeignKey(e => e.SourceIssueId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequests_SourceIssue");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.SentById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequests_SentBy");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.RecipientId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequests_Recipient");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ClosedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequests_ClosedBy");
        });
        modelBuilder.Entity<MainOfficeRequestMessage>(entity =>
        {
            entity.ToTable("MainOfficeRequestMessages");
            entity.HasKey(e => e.MessageId);
            entity.Property(e => e.Kind).HasMaxLength(10).IsUnicode(false);
            entity.Property(e => e.Body).HasMaxLength(4000);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<MainOfficeRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_MainOfficeRequestMessages_Request");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequestMessages_User");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.ToUserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequestMessages_ToUser");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.FromUserId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequestMessages_FromUser");
        });
        modelBuilder.Entity<MainOfficeRequestFile>(entity =>
        {
            entity.ToTable("MainOfficeRequestFiles");
            entity.HasKey(e => e.FileId);
            entity.Ignore(e => e.IsVoice);
            entity.Property(e => e.Kind).HasMaxLength(5).IsUnicode(false);
            entity.Property(e => e.FileName).HasMaxLength(260);
            entity.Property(e => e.FilePath).HasMaxLength(500);
            entity.Property(e => e.MimeType).HasMaxLength(100).IsUnicode(false);
            entity.Property(e => e.UploadedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<MainOfficeRequest>().WithMany().HasForeignKey(e => e.RequestId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_MainOfficeRequestFiles_Request");
            entity.HasOne<MainOfficeRequestMessage>().WithMany().HasForeignKey(e => e.MessageId).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequestFiles_Message");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UploadedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MainOfficeRequestFiles_User");
        });
        modelBuilder.Entity<ActivitySnapshot>(entity =>
        {
            entity.ToTable("ActivitySnapshots");
            entity.HasKey(e => e.SnapshotId);
            entity.HasIndex(e => new { e.ProjectId, e.Month, e.Version }, "UQ_ActivitySnapshots_Version").IsUnique();
            entity.Property(e => e.Version).HasDefaultValue(1);
            entity.Property(e => e.IsCurrent).HasDefaultValue(true);
            entity.Property(e => e.FrozenAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Note).HasMaxLength(1000);
            entity.Property(e => e.Reason).HasMaxLength(500);
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivitySnapshots_Project");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.FrozenById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivitySnapshots_FrozenBy");
        });
        modelBuilder.Entity<ActivitySnapshotLine>(entity =>
        {
            entity.ToTable("ActivitySnapshotLines");
            entity.HasKey(e => e.SnapshotLineId);
            entity.Ignore(e => e.IndicatorProgress);   // alter_32: read and written with SQL (ActivitySnapshotService)
            entity.Property(e => e.Code).HasMaxLength(50);
            entity.Property(e => e.Title).HasMaxLength(300);
            entity.Property(e => e.SubActivity).HasMaxLength(300);
            entity.Property(e => e.Currency).HasMaxLength(10);
            entity.Property(e => e.Target).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Unit).HasMaxLength(30);
            entity.Property(e => e.Achieved).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Approved).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Committed).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Spent).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Stage).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.PrNumber).HasMaxLength(30);
            entity.Property(e => e.PrAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.PrStatus).HasMaxLength(60);
            entity.Property(e => e.PoNumber).HasMaxLength(30);
            entity.Property(e => e.PoAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.PoStatus).HasMaxLength(60);
            entity.Property(e => e.Status).HasMaxLength(20).IsUnicode(false);
            entity.Property(e => e.StatusReason).HasMaxLength(500);
            entity.Property(e => e.Followers).HasMaxLength(1000);
            entity.Property(e => e.IssueTitles).HasMaxLength(2000);
            entity.Property(e => e.PlannedWeeks).HasMaxLength(200).IsUnicode(false);
            entity.Property(e => e.DoneWeeks).HasMaxLength(200).IsUnicode(false);
            entity.Property(e => e.OutOfPlan).HasMaxLength(500);
            entity.HasOne<ActivitySnapshot>().WithMany().HasForeignKey(e => e.SnapshotId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivitySnapshotLines_Snapshot");
        });
        // alter_35: lines of the tracker without a budget line
        modelBuilder.Entity<ProjectTrackedLine>(entity =>
        {
            entity.ToTable("ProjectTrackedLines");
            entity.HasKey(e => e.TrackedLineId);
            entity.HasIndex(e => new { e.ProjectId, e.Code }, "UQ_ProjectTrackedLines_Code").IsUnique();
            entity.Property(e => e.Code).HasMaxLength(50);
            entity.Property(e => e.Description).HasMaxLength(300);
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup2).HasMaxLength(150);
            entity.Property(e => e.BudgetGroup3).HasMaxLength(150);
            entity.Property(e => e.TargetQuantity).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Note).HasMaxLength(1000);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.UpdatedAt).HasPrecision(0);
            entity.Property(e => e.RowVersion).IsRowVersion().IsConcurrencyToken();
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_ProjectTrackedLines_Project");
            entity.HasOne<BudgetLine>().WithMany().HasForeignKey(e => e.BudgetLineId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_ProjectTrackedLines_BudgetLine");
            entity.HasOne<UnitOfMeasure>().WithMany().HasForeignKey(e => e.UnitId).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_ProjectTrackedLines_Unit");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.CreatedById).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_ProjectTrackedLines_CreatedBy");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedById).OnDelete(DeleteBehavior.ClientSetNull).HasConstraintName("FK_ProjectTrackedLines_UpdatedBy");
        });
        modelBuilder.Entity<ActivityProjectSetting>(entity =>
        {
            entity.ToTable("ActivityProjectSettings");
            entity.HasKey(e => e.ProjectId);
            entity.Property(e => e.ProjectId).ValueGeneratedNever();
            entity.Property(e => e.ReportPeriod).HasMaxLength(5).IsUnicode(false).HasDefaultValue("Week");
            entity.Property(e => e.RemindersOn).HasDefaultValue(true);
            entity.Property(e => e.UpdatedAt).HasPrecision(0).HasDefaultValueSql("(sysdatetime())");
            entity.HasOne<Project>().WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_ActivityProjectSettings_Project");
            entity.HasOne<User>().WithMany().HasForeignKey(e => e.UpdatedById).OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ActivityProjectSettings_User");
        });
        modelBuilder.Entity<vActivityProcurement>(entity =>
        {
            entity.HasNoKey().ToView("vActivityProcurement");
            entity.Property(e => e.OpenPrEstimate).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.FurthestStage).HasMaxLength(20).IsUnicode(false);
        });
        HrModel.Configure(modelBuilder);   // company budget (alter_36) and HR (alter_37)
        PayrollModel.Configure(modelBuilder);   // payroll (alter_41)
    }

    public virtual DbSet<TrackingTemplate> TrackingTemplates { get; set; }

    public virtual DbSet<ActivityTracking> ActivityTrackings { get; set; }

    public virtual DbSet<ProjectTeamMember> ProjectTeamMembers { get; set; }

    public virtual DbSet<ActivityFollower> ActivityFollowers { get; set; }

    public virtual DbSet<vActivityProcurement> vActivityProcurements { get; set; }
    public virtual DbSet<ActivityWeek> ActivityWeeks { get; set; }
    public virtual DbSet<ActivityReport> ActivityReports { get; set; }
    public virtual DbSet<ActivityReportLine> ActivityReportLines { get; set; }
    public virtual DbSet<ActivityNote> ActivityNotes { get; set; }
    public virtual DbSet<ActivityIssue> ActivityIssues { get; set; }
    public virtual DbSet<ActivityIssueComment> ActivityIssueComments { get; set; }
    public virtual DbSet<ActivityIssueMention> ActivityIssueMentions { get; set; }
    public virtual DbSet<IssueAttachment> IssueAttachments { get; set; }
    public virtual DbSet<IssueVoiceListen> IssueVoiceListens { get; set; }
    public virtual DbSet<MainOfficeRequest> MainOfficeRequests { get; set; }
    public virtual DbSet<MainOfficeRequestMessage> MainOfficeRequestMessages { get; set; }
    public virtual DbSet<MainOfficeRequestFile> MainOfficeRequestFiles { get; set; }
    public virtual DbSet<ActivitySnapshot> ActivitySnapshots { get; set; }
    public virtual DbSet<ActivitySnapshotLine> ActivitySnapshotLines { get; set; }
    public virtual DbSet<ActivityProjectSetting> ActivityProjectSettings { get; set; }
    public virtual DbSet<ProjectTrackedLine> ProjectTrackedLines { get; set; }

    public virtual DbSet<LogFrameNode> LogFrameNodes { get; set; }

    public virtual DbSet<Indicator> Indicators { get; set; }
    public virtual DbSet<LogFrameActivityLink> LogFrameActivityLinks { get; set; }

    public virtual DbSet<ProgressEntry> ProgressEntries { get; set; }

    public virtual DbSet<BudgetImportFormat> BudgetImportFormats { get; set; }
}

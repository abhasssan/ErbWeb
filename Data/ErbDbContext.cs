using System;
using System.Collections.Generic;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Data;

public partial class ErbDbContext : DbContext
{
    public ErbDbContext(DbContextOptions<ErbDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<AccountingSetting> AccountingSettings { get; set; }

    public virtual DbSet<Advance> Advances { get; set; }

    public virtual DbSet<AdvanceSettlement> AdvanceSettlements { get; set; }

    public virtual DbSet<AdvanceSettlementLine> AdvanceSettlementLines { get; set; }

    public virtual DbSet<ApprovalThreshold> ApprovalThresholds { get; set; }

    public virtual DbSet<AssetCategory> AssetCategories { get; set; }

    public virtual DbSet<Attachment> Attachments { get; set; }

    public virtual DbSet<AuditLog> AuditLogs { get; set; }

    public virtual DbSet<BudgetLine> BudgetLines { get; set; }

    public virtual DbSet<ChartOfAccount> ChartOfAccounts { get; set; }

    public virtual DbSet<FixedAsset> FixedAssets { get; set; }

    public virtual DbSet<GoodsReceipt> GoodsReceipts { get; set; }

    public virtual DbSet<GoodsReceiptLine> GoodsReceiptLines { get; set; }

    public virtual DbSet<JournalEntry> JournalEntries { get; set; }

    public virtual DbSet<JournalEntryLine> JournalEntryLines { get; set; }

    public virtual DbSet<Location> Locations { get; set; }

    public virtual DbSet<PaymentAccount> PaymentAccounts { get; set; }

    public virtual DbSet<PaymentVoucher> PaymentVouchers { get; set; }

    public virtual DbSet<PaymentVoucherLine> PaymentVoucherLines { get; set; }

    public virtual DbSet<ProcurementBid> ProcurementBids { get; set; }

    public virtual DbSet<ProcurementDetail> ProcurementDetails { get; set; }

    public virtual DbSet<ProcurementMethod> ProcurementMethods { get; set; }

    public virtual DbSet<Project> Projects { get; set; }

    public virtual DbSet<PurchaseDocument> PurchaseDocuments { get; set; }

    public virtual DbSet<PurchaseDocumentItem> PurchaseDocumentItems { get; set; }

    public virtual DbSet<Role> Roles { get; set; }

    public virtual DbSet<SubBudget> SubBudgets { get; set; }

    public virtual DbSet<SubBudgetLine> SubBudgetLines { get; set; }

    public virtual DbSet<StockItem> StockItems { get; set; }

    public virtual DbSet<UnitOfMeasure> Units { get; set; }

    public virtual DbSet<AccessSetting> AccessSettings { get; set; }

    public virtual DbSet<StockIssue> StockIssues { get; set; }

    public virtual DbSet<StockIssueLine> StockIssueLines { get; set; }

    public virtual DbSet<StockMovement> StockMovements { get; set; }

    public virtual DbSet<Supplier> Suppliers { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<WorkflowHistory> WorkflowHistories { get; set; }

    public virtual DbSet<WorkflowInstance> WorkflowInstances { get; set; }

    public virtual DbSet<WorkflowTask> WorkflowTasks { get; set; }

    public virtual DbSet<WorkflowTemplate> WorkflowTemplates { get; set; }

    public virtual DbSet<WorkflowTemplateStep> WorkflowTemplateSteps { get; set; }

    public virtual DbSet<vBudgetReconciliation> vBudgetReconciliations { get; set; }

    public virtual DbSet<vFixedAsset> vFixedAssets { get; set; }

    public virtual DbSet<vInbox> vInboxes { get; set; }

    public virtual DbSet<vJournalBalance> vJournalBalances { get; set; }

    public virtual DbSet<vLedger> vLedgers { get; set; }

    public virtual DbSet<vPaidAdvance> vPaidAdvances { get; set; }

    public virtual DbSet<vPaidAdvancesByEmployee> vPaidAdvancesByEmployees { get; set; }

    public virtual DbSet<vPurchaseOrderReceipt> vPurchaseOrderReceipts { get; set; }

    public virtual DbSet<vTrialBalance> vTrialBalances { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AccountingSetting>(entity =>
        {
            entity.HasKey(e => e.SettingId).HasName("PK__Accounti__54372B1DF727BC53");

            entity.Property(e => e.SettingId).HasDefaultValue((byte)1);
            entity.Property(e => e.BaseCurrency)
                .HasMaxLength(3)
                .HasDefaultValue("USD")
                .IsFixedLength();
            entity.Property(e => e.RequireSeparatePoster).HasDefaultValue(true);

            entity.HasOne(d => d.AdvancesAccount).WithMany(p => p.AccountingSettingAdvancesAccounts)
                .HasForeignKey(d => d.AdvancesAccountId)
                .HasConstraintName("FK__Accountin__Advan__5165187F");

            entity.HasOne(d => d.FxGainAccount).WithMany(p => p.AccountingSettingFxGainAccounts)
                .HasForeignKey(d => d.FxGainAccountId)
                .HasConstraintName("FK__Accountin__FxGai__534D60F1");

            entity.HasOne(d => d.FxLossAccount).WithMany(p => p.AccountingSettingFxLossAccounts)
                .HasForeignKey(d => d.FxLossAccountId)
                .HasConstraintName("FK__Accountin__FxLos__5441852A");

            entity.HasOne(d => d.WithholdingTaxAccount).WithMany(p => p.AccountingSettingWithholdingTaxAccounts)
                .HasForeignKey(d => d.WithholdingTaxAccountId)
                .HasConstraintName("FK__Accountin__Withh__52593CB8");
        });

        modelBuilder.Entity<Advance>(entity =>
        {
            entity.HasKey(e => e.AdvanceId).HasName("PK__Advances__27C9D2A0702C2684");

            entity.HasIndex(e => new { e.CurrentHolderId, e.Status }, "IX_Advances_Holder");

            entity.HasIndex(e => new { e.RequesterId, e.Status }, "IX_Advances_Requester");

            entity.HasIndex(e => new { e.AdvanceId, e.Currency, e.Amount }, "UQ_Advances_Voucher").IsUnique();

            entity.HasIndex(e => e.AdvanceNumber, "UQ__Advances__D7D8906BA3A0BA6D").IsUnique();

            entity.Property(e => e.AdvanceDate).HasDefaultValueSql("(CONVERT([date],sysdatetime()))");
            entity.Property(e => e.AdvanceNumber).HasMaxLength(30);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.Priority)
                .HasMaxLength(10)
                .HasDefaultValue("Normal");
            entity.Property(e => e.Purpose).HasMaxLength(4000);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Draft");

            entity.HasOne(d => d.CurrentHolder).WithMany(p => p.AdvanceCurrentHolders)
                .HasForeignKey(d => d.CurrentHolderId)
                .HasConstraintName("FK__Advances__Curren__29221CFB");

            entity.HasOne(d => d.Location).WithMany(p => p.Advances)
                .HasForeignKey(d => d.LocationId)
                .HasConstraintName("FK__Advances__Locati__236943A5");

            entity.HasOne(d => d.Project).WithMany(p => p.Advances)
                .HasForeignKey(d => d.ProjectId)
                .HasConstraintName("FK__Advances__Projec__245D67DE");

            entity.HasOne(d => d.Requester).WithMany(p => p.AdvanceRequesters)
                .HasForeignKey(d => d.RequesterId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Advances__Reques__22751F6C");
        });

        modelBuilder.Entity<AdvanceSettlement>(entity =>
        {
            entity.HasKey(e => e.SettlementId).HasName("PK__AdvanceS__7712545A36B7EAA2");

            entity.HasIndex(e => new { e.CurrentHolderId, e.Status }, "IX_Settlement_Holder");

            entity.HasIndex(e => new { e.SettlementId, e.Currency }, "UQ_Settlement_IdCur").IsUnique();

            entity.HasIndex(e => e.SettlementNumber, "UQ__AdvanceS__3C9D6A7DDF25522C").IsUnique();

            entity.HasIndex(e => e.AdvanceId, "UX_Settlement_OnePerAdvance")
                .IsUnique()
                .HasFilter("([Status]<>'Rejected' AND [Status]<>'Cancelled')");

            entity.Property(e => e.AdvanceAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.ExpensesTotal).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.RefundAmount)
                .HasComputedColumnSql("([AdvanceAmount]-[ExpensesTotal])", true)
                .HasColumnType("decimal(19, 2)");
            entity.Property(e => e.RefundMethod).HasMaxLength(30);
            entity.Property(e => e.RefundReference).HasMaxLength(100);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SettlementDate).HasDefaultValueSql("(CONVERT([date],sysdatetime()))");
            entity.Property(e => e.SettlementNumber).HasMaxLength(30);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Draft");

            entity.HasOne(d => d.ClosedBy).WithMany(p => p.AdvanceSettlementClosedBies)
                .HasForeignKey(d => d.ClosedById)
                .HasConstraintName("FK__AdvanceSe__Close__4F47C5E3");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.AdvanceSettlementCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__AdvanceSe__Creat__4D5F7D71");

            entity.HasOne(d => d.CurrentHolder).WithMany(p => p.AdvanceSettlementCurrentHolders)
                .HasForeignKey(d => d.CurrentHolderId)
                .HasConstraintName("FK__AdvanceSe__Curre__4E53A1AA");

            entity.HasOne(d => d.Advance).WithMany(p => p.AdvanceSettlements)
                .HasPrincipalKey(p => new { p.AdvanceId, p.Currency, p.Amount })
                .HasForeignKey(d => new { d.AdvanceId, d.Currency, d.AdvanceAmount })
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Settlement_Advance");
        });

        modelBuilder.Entity<AdvanceSettlementLine>(entity =>
        {
            entity.HasKey(e => e.SettlementLineId).HasName("PK__AdvanceS__7F54BD502573C79B");

            entity.HasIndex(e => e.BudgetLineId, "IX_SettlementLine_Budget");

            entity.HasIndex(e => new { e.SettlementId, e.LineNumber }, "UQ_SettlementLine").IsUnique();

            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.AmountBase)
                .HasComputedColumnSql("(CONVERT([decimal](18,2),round([Amount]*[ExchangeRate],(2))))", true)
                .HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.Frequency).HasColumnType("decimal(9, 2)");
            entity.Property(e => e.Quantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.ReceiptNumber).HasMaxLength(100);
            entity.Property(e => e.Unit).HasMaxLength(30);
            entity.Property(e => e.UnitCost).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.BudgetLine).WithMany(p => p.AdvanceSettlementLines)
                .HasForeignKey(d => d.BudgetLineId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__AdvanceSe__Budge__59C55456");

            entity.HasOne(d => d.Settlement).WithMany(p => p.AdvanceSettlementLines)
                .HasForeignKey(d => d.SettlementId)
                .HasConstraintName("FK__AdvanceSe__Settl__58D1301D");
        });

        modelBuilder.Entity<ApprovalThreshold>(entity =>
        {
            entity.HasKey(e => e.ThresholdId).HasName("PK__Approval__8E87A7D06447850D");

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .HasDefaultValue("PR")
                .IsFixedLength();
            entity.Property(e => e.MaxAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.MinAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.RequiredRole).HasMaxLength(100);
            entity.Property(e => e.SmallPurchaseLimit).HasColumnType("decimal(18, 2)");
        });

        modelBuilder.Entity<AssetCategory>(entity =>
        {
            entity.HasKey(e => e.CategoryId).HasName("PK__AssetCat__19093A0BF4E26B59");

            entity.HasIndex(e => e.CategoryName, "UQ__AssetCat__8517B2E01A70B9CD").IsUnique();

            entity.Property(e => e.CategoryName).HasMaxLength(100);
            entity.Property(e => e.CategoryNameAr).HasMaxLength(100);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
        });

        modelBuilder.Entity<Attachment>(entity =>
        {
            entity.HasKey(e => e.AttachmentId).HasName("PK__Attachme__442C64BE50C41540");

            entity.Property(e => e.AttachmentType).HasMaxLength(30);
            entity.Property(e => e.FileName).HasMaxLength(260);
            entity.Property(e => e.FilePath).HasMaxLength(500);
            entity.Property(e => e.UploadedAt).HasDefaultValueSql("(sysdatetime())");

            entity.HasOne(d => d.Advance).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.AdvanceId)
                .HasConstraintName("FK__Attachmen__Advan__5A846E65");

            entity.HasOne(d => d.Asset).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.AssetId)
                .HasConstraintName("FK__Attachmen__Asset__5D60DB10");

            entity.HasOne(d => d.Document).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.DocumentId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK__Attachmen__Docum__589C25F3");

            entity.HasOne(d => d.GR).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.GRId)
                .HasConstraintName("FK__Attachment__GRId__5B78929E");

            entity.HasOne(d => d.Item).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.ItemId)
                .HasConstraintName("FK__Attachmen__ItemI__5F492382");

            entity.HasOne(d => d.JE).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.JEId)
                .HasConstraintName("FK__Attachment__JEId__5C6CB6D7");

            entity.HasOne(d => d.PV).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.PVId)
                .HasConstraintName("FK__Attachment__PVId__59904A2C");

            entity.HasOne(d => d.Settlement).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.SettlementId)
                .HasConstraintName("FK__Attachmen__Settl__5E54FF49");

            entity.HasOne(d => d.UploadedBy).WithMany(p => p.Attachments)
                .HasForeignKey(d => d.UploadedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Attachmen__Uploa__603D47BB");
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasKey(e => e.AuditId).HasName("PK__AuditLog__A17F2398204B3B5B");

            entity.ToTable("AuditLog");

            entity.HasIndex(e => new { e.TableName, e.RecordId }, "IX_Audit_Record");

            entity.Property(e => e.Action).HasMaxLength(20);
            entity.Property(e => e.ChangedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.TableName).HasMaxLength(100);

            entity.HasOne(d => d.ChangedBy).WithMany(p => p.AuditLogs)
                .HasForeignKey(d => d.ChangedById)
                .HasConstraintName("FK__AuditLog__Change__68D28DBC");
        });

        modelBuilder.Entity<BudgetLine>(entity =>
        {
            entity.HasKey(e => e.BudgetLineId).HasName("PK__BudgetLi__321CF54240344375");

            entity.HasIndex(e => new { e.ProjectId, e.BudgetCode }, "UQ_BudgetLines").IsUnique();

            entity.HasIndex(e => new { e.BudgetLineId, e.ProjectId }, "UQ_BudgetLines_IdProject").IsUnique();

            entity.Property(e => e.ApprovedAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.BudgetAccountType)
                .HasMaxLength(12)
                .HasDefaultValue("Expense");
            entity.Property(e => e.BudgetCode).HasMaxLength(50);
            entity.Property(e => e.BudgetGroup).HasMaxLength(150);
            entity.Property(e => e.SubActivity).HasMaxLength(300);
            entity.Property(e => e.CommittedAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.Description).HasMaxLength(300);
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SpentAmount).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.Project).WithMany(p => p.BudgetLines)
                .HasForeignKey(d => d.ProjectId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__BudgetLin__Proje__5FB337D6");

            entity.HasOne(d => d.ChartOfAccount).WithMany(p => p.BudgetLines)
                .HasPrincipalKey(p => new { p.AccountId, p.AccountType })
                .HasForeignKey(d => new { d.AccountId, d.BudgetAccountType })
                .HasConstraintName("FK_BL_Account");
        });

        modelBuilder.Entity<ChartOfAccount>(entity =>
        {
            entity.HasKey(e => e.AccountId).HasName("PK__ChartOfA__349DA5A62C0C9EB9");

            entity.HasIndex(e => new { e.AccountId, e.AccountType }, "UQ_COA_IdType").IsUnique();

            entity.HasIndex(e => e.AccountCode, "UQ__ChartOfA__38D0C56AD9636420").IsUnique();

            entity.Property(e => e.AccountCode).HasMaxLength(20);
            entity.Property(e => e.AccountName).HasMaxLength(200);
            entity.Property(e => e.AccountNameAr).HasMaxLength(200);
            entity.Property(e => e.AccountType).HasMaxLength(12);
            entity.Property(e => e.FunctionalClass).HasMaxLength(20);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.IsPostable).HasDefaultValue(true);
            entity.Property(e => e.NormalBalance)
                .HasMaxLength(1)
                .IsUnicode(false)
                .HasComputedColumnSql("(CONVERT([char](1),case when [AccountType]='Expense' OR [AccountType]='Asset' then 'D' else 'C' end))", true)
                .IsFixedLength();
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();

            entity.HasOne(d => d.ParentAccount).WithMany(p => p.InverseParentAccount)
                .HasForeignKey(d => d.ParentAccountId)
                .HasConstraintName("FK__ChartOfAc__Paren__48CFD27E");
        });

        modelBuilder.Entity<FixedAsset>(entity =>
        {
            entity.HasKey(e => e.AssetId).HasName("PK__FixedAss__4349235236564BE1");

            entity.HasIndex(e => e.CustodianId, "IX_FA_Custodian");

            entity.HasIndex(e => e.LocationId, "IX_FA_Location");

            entity.HasIndex(e => e.ProjectId, "IX_FA_Project");

            entity.HasIndex(e => new { e.Status, e.CategoryId }, "IX_FA_Status");

            entity.HasIndex(e => e.AssetTag, "UQ__FixedAss__89F276AB74867754").IsUnique();

            entity.Property(e => e.AssetName).HasMaxLength(200);
            entity.Property(e => e.AssetTag).HasMaxLength(30);
            entity.Property(e => e.Brand).HasMaxLength(100);
            entity.Property(e => e.Condition)
                .HasMaxLength(20)
                .HasDefaultValue("Good");
            entity.Property(e => e.Cost).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CostBase)
                .HasComputedColumnSql("(CONVERT([decimal](18,2),round([Cost]*[ExchangeRate],(2))))", true)
                .HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DisposalMethod).HasMaxLength(30);
            entity.Property(e => e.DisposalNotes).HasMaxLength(500);
            entity.Property(e => e.DisposalProceeds).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.OwnershipType)
                .HasMaxLength(20)
                .HasDefaultValue("Organisation");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SalvageValue).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SerialNumber).HasMaxLength(100);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Active");

            entity.HasOne(d => d.Category).WithMany(p => p.FixedAssets)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FixedAsse__Categ__1A9EF37A");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.FixedAssetCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__FixedAsse__Creat__251C81ED");

            entity.HasOne(d => d.Custodian).WithMany(p => p.FixedAssetCustodians)
                .HasForeignKey(d => d.CustodianId)
                .HasConstraintName("FK__FixedAsse__Custo__214BF109");

            entity.HasOne(d => d.Location).WithMany(p => p.FixedAssets)
                .HasForeignKey(d => d.LocationId)
                .HasConstraintName("FK__FixedAsse__Locat__2057CCD0");

            entity.HasOne(d => d.PV).WithMany(p => p.FixedAssets)
                .HasForeignKey(d => d.PVId)
                .HasConstraintName("FK__FixedAsset__PVId__1F63A897");

            entity.HasOne(d => d.Project).WithMany(p => p.FixedAssets)
                .HasForeignKey(d => d.ProjectId)
                .HasConstraintName("FK__FixedAsse__Proje__1E6F845E");

            entity.HasOne(d => d.Supplier).WithMany(p => p.FixedAssets)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("FK__FixedAsse__Suppl__1D7B6025");

            entity.HasOne(d => d.BudgetLine).WithMany(p => p.FixedAssets)
                .HasPrincipalKey(p => new { p.BudgetLineId, p.ProjectId })
                .HasForeignKey(d => new { d.BudgetLineId, d.ProjectId })
                .HasConstraintName("FK_FA_BudgetProject");
        });

        modelBuilder.Entity<GoodsReceipt>(entity =>
        {
            entity.HasKey(e => e.GRId).HasName("PK__GoodsRec__5FF951A64AC4B6AC");

            entity.HasIndex(e => new { e.DocumentId, e.Status }, "IX_GR_Document");

            entity.HasIndex(e => new { e.GRId, e.DocumentId }, "UQ_GR_IdDoc").IsUnique();

            entity.HasIndex(e => e.GRNumber, "UQ__GoodsRec__3BD6BD8C4715DA23").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.DeliveryNoteNumber).HasMaxLength(100);
            entity.Property(e => e.GRNumber).HasMaxLength(30);
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.Property(e => e.ReceiptDate).HasDefaultValueSql("(CONVERT([date],sysdatetime()))");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SourceType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .HasDefaultValue("PO")
                .IsFixedLength();
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Draft");

            entity.HasOne(d => d.Location).WithMany(p => p.GoodsReceipts)
                .HasForeignKey(d => d.LocationId)
                .HasConstraintName("FK__GoodsRece__Locat__634EBE90");

            entity.HasOne(d => d.ReceivedBy).WithMany(p => p.GoodsReceipts)
                .HasForeignKey(d => d.ReceivedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__GoodsRece__Recei__65370702");

            entity.HasOne(d => d.Supplier).WithMany(p => p.GoodsReceipts)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("FK__GoodsRece__Suppl__625A9A57");

            entity.HasOne(d => d.PurchaseDocument).WithMany(p => p.GoodsReceipts)
                .HasPrincipalKey(p => new { p.DocumentId, p.PayableType })
                .HasForeignKey(d => new { d.DocumentId, d.SourceType })
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_GR_Source");
        });

        modelBuilder.Entity<GoodsReceiptLine>(entity =>
        {
            entity.HasKey(e => e.GRLineId).HasName("PK__GoodsRec__B5797842358301FD");

            entity.HasIndex(e => e.ItemId, "IX_GRL_Item");

            entity.HasIndex(e => new { e.GRId, e.ItemId }, "UQ_GRL_ItemPerReceipt").IsUnique();

            entity.Property(e => e.AcceptedQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.RejectedQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Remarks).HasMaxLength(500);

            entity.HasOne(d => d.GoodsReceipt).WithMany(p => p.GoodsReceiptLines)
                .HasPrincipalKey(p => new { p.GRId, p.DocumentId })
                .HasForeignKey(d => new { d.GRId, d.DocumentId })
                .HasConstraintName("FK_GRL_Receipt");

            entity.HasOne(d => d.PurchaseDocumentItem).WithMany(p => p.GoodsReceiptLines)
                .HasPrincipalKey(p => new { p.ItemId, p.DocumentId })
                .HasForeignKey(d => new { d.ItemId, d.DocumentId })
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_GRL_Item");
        });

        modelBuilder.Entity<JournalEntry>(entity =>
        {
            entity.HasKey(e => e.JEId).HasName("PK__JournalE__703C594CAFB56149");

            entity.ToTable(tb => tb.HasTrigger("TR_JE_Protect"));

            entity.HasIndex(e => new { e.EntryDate, e.Status }, "IX_JE_Date");

            entity.HasIndex(e => e.JENumber, "UQ__JournalE__4047B8CF7C43AE1C").IsUnique();

            entity.HasIndex(e => e.PVId, "UX_JE_OnePerPV")
                .IsUnique()
                .HasFilter("([PVId] IS NOT NULL AND [Status]<>'Reversed')");

            entity.HasIndex(e => e.ReversalOfJEId, "UX_JE_OneReversal")
                .IsUnique()
                .HasFilter("([ReversalOfJEId] IS NOT NULL)");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.JENumber).HasMaxLength(30);
            entity.Property(e => e.JEType)
                .HasMaxLength(20)
                .HasDefaultValue("Manual");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Draft");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.JournalEntryCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__JournalEn__Creat__7A3223E8");

            entity.HasOne(d => d.PV).WithOne(p => p.JournalEntry)
                .HasForeignKey<JournalEntry>(d => d.PVId)
                .HasConstraintName("FK__JournalEnt__PVId__76619304");

            entity.HasOne(d => d.PostedBy).WithMany(p => p.JournalEntryPostedBies)
                .HasForeignKey(d => d.PostedById)
                .HasConstraintName("FK__JournalEn__Poste__7C1A6C5A");

            entity.HasOne(d => d.ReversalOfJE).WithOne(p => p.InverseReversalOfJE)
                .HasForeignKey<JournalEntry>(d => d.ReversalOfJEId)
                .HasConstraintName("FK__JournalEn__Rever__7849DB76");

            entity.HasOne(d => d.Settlement).WithMany(p => p.JournalEntries)
                .HasForeignKey(d => d.SettlementId)
                .HasConstraintName("FK__JournalEn__Settl__7755B73D");
        });

        modelBuilder.Entity<JournalEntryLine>(entity =>
        {
            entity.HasKey(e => e.JELineId).HasName("PK__JournalE__95B8AB17443DD03B");

            entity.ToTable(tb => tb.HasTrigger("TR_JEL_Protect"));

            entity.HasIndex(e => e.AccountId, "IX_JEL_Account");

            entity.HasIndex(e => e.BudgetLineId, "IX_JEL_Budget");

            entity.HasIndex(e => new { e.JEId, e.LineNumber }, "UQ_JEL_Line").IsUnique();

            entity.Property(e => e.CreditAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreditBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DebitAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.DebitBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");

            entity.HasOne(d => d.Account).WithMany(p => p.JournalEntryLines)
                .HasForeignKey(d => d.AccountId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__JournalEn__Accou__0697FACD");

            entity.HasOne(d => d.Employee).WithMany(p => p.JournalEntryLines)
                .HasForeignKey(d => d.EmployeeId)
                .HasConstraintName("FK__JournalEn__Emplo__0880433F");

            entity.HasOne(d => d.JE).WithMany(p => p.JournalEntryLines)
                .HasForeignKey(d => d.JEId)
                .HasConstraintName("FK__JournalEnt__JEId__05A3D694");

            entity.HasOne(d => d.Project).WithMany(p => p.JournalEntryLines)
                .HasForeignKey(d => d.ProjectId)
                .HasConstraintName("FK__JournalEn__Proje__078C1F06");

            entity.HasOne(d => d.Supplier).WithMany(p => p.JournalEntryLines)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("FK__JournalEn__Suppl__09746778");

            entity.HasOne(d => d.BudgetLine).WithMany(p => p.JournalEntryLines)
                .HasPrincipalKey(p => new { p.BudgetLineId, p.ProjectId })
                .HasForeignKey(d => new { d.BudgetLineId, d.ProjectId })
                .HasConstraintName("FK_JEL_BudgetProject");
        });

        modelBuilder.Entity<Location>(entity =>
        {
            entity.HasKey(e => e.LocationId).HasName("PK__Location__E7FEA49789341791");

            entity.Property(e => e.Country).HasMaxLength(100);
            entity.Property(e => e.LocationName).HasMaxLength(200);
        });

        modelBuilder.Entity<PaymentAccount>(entity =>
        {
            entity.HasKey(e => e.PaymentAccountId).HasName("PK__PaymentA__0CFE65A568C9FC38");

            entity.HasIndex(e => new { e.PaymentMethod, e.Currency, e.LocationId }, "UQ_PaymentAccounts_Office").IsUnique().HasFilter(null);

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.PaymentMethod).HasMaxLength(30);

            entity.HasOne(d => d.Account).WithMany(p => p.PaymentAccounts)
                .HasForeignKey(d => d.AccountId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__PaymentAc__Accou__59FA5E80");
        });

        modelBuilder.Entity<PaymentVoucher>(entity =>
        {
            entity.HasKey(e => e.PVId).HasName("PK__PaymentV__BD4089540A67AC72");

            entity.HasIndex(e => new { e.PVId, e.DocumentId }, "UQ_PV_IdDoc").IsUnique();

            entity.HasIndex(e => e.PVNumber, "UQ__PaymentV__F6CBE1ECCF6F3971").IsUnique();

            entity.HasIndex(e => e.AdvanceId, "UX_PV_OnePerAdvance")
                .IsUnique()
                .HasFilter("([AdvanceId] IS NOT NULL AND [Status]<>'Rejected' AND [Status]<>'Cancelled')");

            entity.Property(e => e.BankAccount).HasMaxLength(100);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.DocumentId).IsRequired();
            entity.Property(e => e.GrossAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.InvoiceNumber).HasMaxLength(100);
            entity.Property(e => e.NetAmount)
                .HasComputedColumnSql("([GrossAmount]-[TaxWithheld])", true)
                .HasColumnType("decimal(19, 2)");
            entity.Property(e => e.PVDate).HasDefaultValueSql("(CONVERT([date],sysdatetime()))");
            entity.Property(e => e.PVNumber).HasMaxLength(30);
            entity.Property(e => e.PaymentMethod).HasMaxLength(30);
            entity.Property(e => e.PaymentReference).HasMaxLength(100);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SourceType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .HasDefaultValue("PO")
                .IsFixedLength();
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Draft");
            entity.Property(e => e.TaxWithheld).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.CurrentHolder).WithMany(p => p.PaymentVoucherCurrentHolders)
                .HasForeignKey(d => d.CurrentHolderId)
                .HasConstraintName("FK__PaymentVo__Curre__3864608B");

            entity.HasOne(d => d.PreparedBy).WithMany(p => p.PaymentVoucherPreparedBies)
                .HasForeignKey(d => d.PreparedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__PaymentVo__Prepa__37703C52");

            entity.HasOne(d => d.Supplier).WithMany(p => p.PaymentVouchers)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("FK__PaymentVo__Suppl__339FAB6E");

            entity.HasOne(d => d.PurchaseDocument).WithMany(p => p.PaymentVouchers)
                .HasPrincipalKey(p => new { p.DocumentId, p.PayableType })
                .HasForeignKey(d => new { d.DocumentId, d.SourceType })
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_PV_Source");

            entity.HasOne(d => d.Advance).WithMany(p => p.PaymentVouchers)
                .HasPrincipalKey(p => new { p.AdvanceId, p.Currency, p.Amount })
                .HasForeignKey(d => new { d.AdvanceId, d.Currency, d.GrossAmount })
                .HasConstraintName("FK_PV_Advance");
        });

        modelBuilder.Entity<PaymentVoucherLine>(entity =>
        {
            entity.HasKey(e => e.PVLineId).HasName("PK__PaymentV__30349C27B6E00225");

            entity.HasIndex(e => e.ItemId, "IX_PVL_Item");

            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.AmountBase)
                .HasComputedColumnSql("(CONVERT([decimal](18,2),round([Amount]*[ExchangeRate],(2))))", true)
                .HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.PaidQuantity).HasColumnType("decimal(18, 3)");

            entity.HasOne(d => d.BudgetLine).WithMany(p => p.PaymentVoucherLines)
                .HasForeignKey(d => d.BudgetLineId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__PaymentVo__Budge__40F9A68C");

            entity.HasOne(d => d.PurchaseDocumentItem).WithMany(p => p.PaymentVoucherLinePurchaseDocumentItems)
                .HasPrincipalKey(p => new { p.ItemId, p.BudgetLineId })
                .HasForeignKey(d => new { d.ItemId, d.BudgetLineId })
                .HasConstraintName("FK_PVL_ItemBudget");

            entity.HasOne(d => d.PurchaseDocumentItemNavigation).WithMany(p => p.PaymentVoucherLinePurchaseDocumentItemNavigations)
                .HasPrincipalKey(p => new { p.ItemId, p.DocumentId })
                .HasForeignKey(d => new { d.ItemId, d.DocumentId })
                .HasConstraintName("FK_PVL_ItemDoc");

            entity.HasOne(d => d.PaymentVoucher).WithMany(p => p.PaymentVoucherLines)
                .HasPrincipalKey(p => new { p.PVId, p.DocumentId })
                .HasForeignKey(d => new { d.PVId, d.DocumentId })
                .HasConstraintName("FK_PVL_Voucher");
        });

        modelBuilder.Entity<ProcurementBid>(entity =>
        {
            entity.HasKey(e => e.BidId).HasName("PK__Procurem__4A733D923DC96B2A");

            entity.HasIndex(e => new { e.ProcurementId, e.SupplierId }, "UQ_Bid_Supplier").IsUnique();

            entity.Property(e => e.BidAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.QuotationFilePath).HasMaxLength(500);
            entity.Property(e => e.Remarks).HasMaxLength(1000);
            entity.Property(e => e.Score).HasColumnType("decimal(5, 2)");

            entity.HasOne(d => d.Procurement).WithMany(p => p.ProcurementBids)
                .HasForeignKey(d => d.ProcurementId)
                .HasConstraintName("FK__Procureme__Procu__1BC821DD");

            entity.HasOne(d => d.Supplier).WithMany(p => p.ProcurementBids)
                .HasForeignKey(d => d.SupplierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Procureme__Suppl__1CBC4616");
        });

        modelBuilder.Entity<ProcurementDetail>(entity =>
        {
            entity.HasKey(e => e.ProcurementId).HasName("PK__Procurem__95B451EC4A34A791");

            entity.HasIndex(e => e.DocumentId, "UQ_ProcDetails_PO").IsUnique();

            entity.HasIndex(e => e.ContractNumber, "UX_ProcDetails_Contract")
                .IsUnique()
                .HasFilter("([ContractNumber] IS NOT NULL)");

            entity.Property(e => e.AdvancePaymentPercent).HasColumnType("decimal(5, 2)");
            entity.Property(e => e.AwardJustification).HasMaxLength(1000);
            entity.Property(e => e.ContractNumber).HasMaxLength(50);
            entity.Property(e => e.ContractValue).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .HasDefaultValue("PO")
                .IsFixedLength();
            entity.Property(e => e.DonorRulesApplied).HasMaxLength(200);
            entity.Property(e => e.EvaluationSummary).HasMaxLength(2000);
            entity.Property(e => e.LatePenaltyPercent).HasColumnType("decimal(5, 2)");
            entity.Property(e => e.MethodJustification).HasMaxLength(1000);
            entity.Property(e => e.RetentionPercent).HasColumnType("decimal(5, 2)");
            entity.Property(e => e.SpecialConditions).HasMaxLength(2000);
            entity.Property(e => e.TenderReference).HasMaxLength(100);
            entity.Property(e => e.WaiverReference).HasMaxLength(100);
            entity.Property(e => e.WarrantyPeriod).HasMaxLength(100);

            entity.HasOne(d => d.Method).WithMany(p => p.ProcurementDetails)
                .HasForeignKey(d => d.MethodId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Procureme__Metho__114A936A");

            entity.HasOne(d => d.ProcurementOfficer).WithMany(p => p.ProcurementDetails)
                .HasForeignKey(d => d.ProcurementOfficerId)
                .HasConstraintName("FK__Procureme__Procu__151B244E");

            entity.HasOne(d => d.PurchaseDocument).WithMany(p => p.ProcurementDetails)
                .HasPrincipalKey(p => new { p.DocumentId, p.DocType })
                .HasForeignKey(d => new { d.DocumentId, d.DocType })
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ProcDetails_PO");
        });

        modelBuilder.Entity<ProcurementMethod>(entity =>
        {
            entity.HasKey(e => e.MethodId).HasName("PK__Procurem__FC681851FD109AB7");

            entity.HasIndex(e => e.MethodName, "UQ__Procurem__218CFB178CD17E75").IsUnique();

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.MaxAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.MethodName).HasMaxLength(100);
            entity.Property(e => e.MinAmount).HasColumnType("decimal(18, 2)");
        });

        modelBuilder.Entity<Project>(entity =>
        {
            entity.HasKey(e => e.ProjectId).HasName("PK__Projects__761ABEF0C8E413CE");

            entity.HasIndex(e => e.ProjectCode, "UQ__Projects__2F3A4948073E5BE9").IsUnique();

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DonorName).HasMaxLength(200);
            entity.Property(e => e.ExchangeRate)
                .HasDefaultValue(1m)
                .HasColumnType("decimal(18, 6)");
            entity.Property(e => e.ProjectCode).HasMaxLength(50);
            entity.Property(e => e.ProjectName).HasMaxLength(200);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
        });

        modelBuilder.Entity<PurchaseDocument>(entity =>
        {
            entity.HasKey(e => e.DocumentId).HasName("PK__Purchase__1ABEEF0F9796D70A");

            entity.HasIndex(e => new { e.CurrentHolderId, e.Status }, "IX_PD_CurrentHolder");

            entity.HasIndex(e => new { e.DocType, e.Status }, "IX_PD_TypeStatus");

            entity.HasIndex(e => new { e.DocumentId, e.PayableType }, "UQ_PD_IdPayable").IsUnique();

            entity.HasIndex(e => new { e.DocumentId, e.DocType }, "UQ_PD_IdType").IsUnique();

            entity.HasIndex(e => new { e.DocType, e.DocNumber }, "UQ_PurchaseDocuments_Number").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DeliveryTerms).HasMaxLength(200);
            entity.Property(e => e.DocDate).HasDefaultValueSql("(CONVERT([date],sysdatetime()))");
            entity.Property(e => e.DocNumber).HasMaxLength(30);
            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.FulfilmentType).HasMaxLength(20);
            entity.Property(e => e.Justification).HasMaxLength(1000);
            entity.Property(e => e.PayableType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .HasComputedColumnSql("(CONVERT([char](2),case when [DocType]='PO' then 'PO' when [DocType]='PR' AND [FulfilmentType]='DirectPurchase' then 'DP'  end))", true)
                .IsFixedLength();
            entity.Property(e => e.PaymentTerms).HasMaxLength(200);
            entity.Property(e => e.Priority)
                .HasMaxLength(10)
                .HasDefaultValue("Normal");
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.Status)
                .HasMaxLength(30)
                .HasDefaultValue("Draft");
            entity.Property(e => e.TaxAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.TotalActualAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.TotalEstimatedAmount).HasColumnType("decimal(18, 2)");

            entity.HasOne(d => d.CreatedBy).WithMany(p => p.PurchaseDocumentCreatedBies)
                .HasForeignKey(d => d.CreatedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__PurchaseD__Creat__70DDC3D8");

            entity.HasOne(d => d.CurrentHolder).WithMany(p => p.PurchaseDocumentCurrentHolders)
                .HasForeignKey(d => d.CurrentHolderId)
                .HasConstraintName("FK__PurchaseD__Curre__75A278F5");

            entity.HasOne(d => d.Location).WithMany(p => p.PurchaseDocuments)
                .HasForeignKey(d => d.LocationId)
                .HasConstraintName("FK__PurchaseD__Locat__71D1E811");

            entity.HasOne(d => d.SourceDocument).WithMany(p => p.InverseSourceDocument)
                .HasForeignKey(d => d.SourceDocumentId)
                .HasConstraintName("FK__PurchaseD__Sourc__6FE99F9F");

            entity.HasOne(d => d.Supplier).WithMany(p => p.PurchaseDocuments)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("FK__PurchaseD__Suppl__778AC167");
        });

        modelBuilder.Entity<PurchaseDocumentItem>(entity =>
        {
            entity.HasKey(e => e.ItemId).HasName("PK__Purchase__727E838B4D46F484");

            entity.HasIndex(e => e.BudgetLineId, "IX_PDI_Budget");

            entity.HasIndex(e => e.SourceItemId, "IX_PDI_Source");

            entity.HasIndex(e => new { e.ItemId, e.BudgetLineId }, "UQ_PDI_ItemBudget").IsUnique();

            entity.HasIndex(e => new { e.ItemId, e.DocumentId }, "UQ_PDI_ItemDoc").IsUnique();

            entity.HasIndex(e => new { e.DocumentId, e.LineNumber }, "UQ_PDI_Line").IsUnique();

            entity.Property(e => e.ActualFrequency).HasColumnType("decimal(9, 2)");
            entity.Property(e => e.ActualQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.ActualTotal)
                .HasComputedColumnSql("(CONVERT([decimal](18,2),round(([ActualQuantity]*isnull([ActualFrequency],(1)))*[ActualUnitPrice],(2))))", true)
                .HasColumnType("decimal(18, 2)");
            entity.Property(e => e.ActualUnitPrice).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.AgreedUnitPrice).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.EstimatedTotal)
                .HasComputedColumnSql("(CONVERT([decimal](18,2),round(([Quantity]*[Frequency])*[EstimatedUnitPrice],(2))))", true)
                .HasColumnType("decimal(18, 2)");
            entity.Property(e => e.EstimatedUnitPrice).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.ItemDescription).HasMaxLength(500);
            entity.Property(e => e.Frequency).HasColumnType("decimal(9, 2)");
            entity.Property(e => e.Quantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.ReceiptNumber).HasMaxLength(100);
            entity.Property(e => e.ReceivedQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.Unit).HasMaxLength(50);

            entity.HasOne(d => d.ActualSupplier).WithMany(p => p.PurchaseDocumentItems)
                .HasForeignKey(d => d.ActualSupplierId)
                .HasConstraintName("FK__PurchaseD__Actua__06CD04F7");

            entity.HasOne(d => d.BudgetLine).WithMany(p => p.PurchaseDocumentItems)
                .HasForeignKey(d => d.BudgetLineId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__PurchaseD__Budge__03F0984C");

            entity.HasOne(d => d.Document).WithMany(p => p.PurchaseDocumentItems)
                .HasForeignKey(d => d.DocumentId)
                .HasConstraintName("FK__PurchaseD__Docum__02FC7413");

            entity.HasOne(d => d.SourceItem).WithMany(p => p.InverseSourceItem)
                .HasForeignKey(d => d.SourceItemId)
                .HasConstraintName("FK__PurchaseD__Sourc__05D8E0BE");
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.RoleId).HasName("PK__Roles__8AFACE1A54816579");

            entity.HasIndex(e => e.RoleName, "UQ__Roles__8A2B616048BDB712").IsUnique();

            entity.Property(e => e.RoleName).HasMaxLength(100);
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.HasKey(e => e.SupplierId).HasName("PK__Supplier__4BE666B49742FDDD");

            entity.Property(e => e.Address).HasMaxLength(500);
            entity.Property(e => e.ContactPerson).HasMaxLength(200);
            entity.Property(e => e.ContactPosition).HasMaxLength(150);
            entity.Property(e => e.SupplierGroup).HasMaxLength(150);
            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SupplierName).HasMaxLength(200);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.UserId).HasName("PK__Users__1788CC4C5041A1A3");

            entity.HasIndex(e => e.Email, "UQ__Users__A9D10534F53D6EB2").IsUnique();

            entity.Property(e => e.Email).HasMaxLength(200);
            entity.Property(e => e.FullName).HasMaxLength(200);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.PasswordHash).HasMaxLength(500);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();

            entity.HasOne(d => d.Role).WithMany(p => p.Users)
                .HasForeignKey(d => d.RoleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Users__RoleId__3B75D760");
        });

        modelBuilder.Entity<WorkflowHistory>(entity =>
        {
            entity.HasKey(e => e.HistoryId).HasName("PK__Workflow__4D7B4ABD67645A4C");

            entity.ToTable("WorkflowHistory");

            entity.HasIndex(e => new { e.InstanceId, e.ActionAt }, "IX_WH_Instance");

            entity.Property(e => e.Action).HasMaxLength(30);
            entity.Property(e => e.ActionAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Note).HasMaxLength(1000);

            entity.HasOne(d => d.FromUser).WithMany(p => p.WorkflowHistoryFromUsers)
                .HasForeignKey(d => d.FromUserId)
                .HasConstraintName("FK__WorkflowH__FromU__52E34C9D");

            entity.HasOne(d => d.Instance).WithMany(p => p.WorkflowHistories)
                .HasForeignKey(d => d.InstanceId)
                .HasConstraintName("FK__WorkflowH__Insta__50FB042B");

            entity.HasOne(d => d.Task).WithMany(p => p.WorkflowHistories)
                .HasForeignKey(d => d.TaskId)
                .HasConstraintName("FK__WorkflowH__TaskI__51EF2864");

            entity.HasOne(d => d.ToUser).WithMany(p => p.WorkflowHistoryToUsers)
                .HasForeignKey(d => d.ToUserId)
                .HasConstraintName("FK__WorkflowH__ToUse__53D770D6");
        });

        modelBuilder.Entity<WorkflowInstance>(entity =>
        {
            entity.HasKey(e => e.InstanceId).HasName("PK__Workflow__5C51994F91E069D2");

            entity.HasIndex(e => new { e.DocType, e.DocumentId }, "UX_WI_ActivePerDocument")
                .IsUnique()
                .HasFilter("([Status]='InProgress')");

            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.StartedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("InProgress");

            entity.HasOne(d => d.ArchivedBy).WithMany(p => p.WorkflowInstanceArchivedBies)
                .HasForeignKey(d => d.ArchivedById)
                .HasConstraintName("FK__WorkflowI__Archi__44952D46");

            entity.HasOne(d => d.StartedBy).WithMany(p => p.WorkflowInstanceStartedBies)
                .HasForeignKey(d => d.StartedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__WorkflowI__Start__42ACE4D4");

            entity.HasOne(d => d.Template).WithMany(p => p.WorkflowInstances)
                .HasForeignKey(d => d.TemplateId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__WorkflowI__Templ__40C49C62");
        });

        modelBuilder.Entity<WorkflowTask>(entity =>
        {
            entity.HasKey(e => e.TaskId).HasName("PK__Workflow__7C6949B1092199CE");

            entity.HasIndex(e => new { e.AssignedToId, e.Status }, "IX_WTask_Inbox");

            entity.HasIndex(e => e.InstanceId, "UX_WTask_OnePending")
                .IsUnique()
                .HasFilter("([Status]='Pending')");

            entity.Property(e => e.AssignedAt).HasDefaultValueSql("(sysdatetime())");
            entity.Property(e => e.Comments).HasMaxLength(1000);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Pending");
            entity.Property(e => e.StepName).HasMaxLength(100);

            entity.HasOne(d => d.AssignedBy).WithMany(p => p.WorkflowTaskAssignedBies)
                .HasForeignKey(d => d.AssignedById)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__WorkflowT__Assig__4B422AD5");

            entity.HasOne(d => d.AssignedTo).WithMany(p => p.WorkflowTaskAssignedTos)
                .HasForeignKey(d => d.AssignedToId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__WorkflowT__Assig__4A4E069C");

            entity.HasOne(d => d.Instance).WithOne(p => p.WorkflowTask)
                .HasForeignKey<WorkflowTask>(d => d.InstanceId)
                .HasConstraintName("FK__WorkflowT__Insta__4959E263");
        });

        modelBuilder.Entity<WorkflowTemplate>(entity =>
        {
            entity.HasKey(e => e.TemplateId).HasName("PK__Workflow__F87ADD275E308649");

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.MaxAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.MinAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.TemplateName).HasMaxLength(100);
        });

        modelBuilder.Entity<WorkflowTemplateStep>(entity =>
        {
            entity.HasKey(e => e.TemplateStepId).HasName("PK__Workflow__6772FDCA2E6832EE");

            entity.HasIndex(e => new { e.TemplateId, e.StepOrder }, "UQ_WTS_Order").IsUnique();

            entity.Property(e => e.ActionType)
                .HasMaxLength(20)
                .HasDefaultValue("Sign");
            entity.Property(e => e.RequiresSignature).HasDefaultValue(true);
            entity.Property(e => e.StepName).HasMaxLength(100);

            entity.HasOne(d => d.Template).WithMany(p => p.WorkflowTemplateSteps)
                .HasForeignKey(d => d.TemplateId)
                .HasConstraintName("FK__WorkflowT__Templ__373B3228");

            entity.HasMany(d => d.Roles).WithMany(p => p.TemplateSteps)
                .UsingEntity<Dictionary<string, object>>(
                    "WorkflowStepRole",
                    r => r.HasOne<Role>().WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("FK__WorkflowS__RoleI__3DE82FB7"),
                    l => l.HasOne<WorkflowTemplateStep>().WithMany()
                        .HasForeignKey("TemplateStepId")
                        .HasConstraintName("FK__WorkflowS__Templ__3CF40B7E"),
                    j =>
                    {
                        j.HasKey("TemplateStepId", "RoleId").HasName("PK__Workflow__DFDD512BB6940BED");
                        j.ToTable("WorkflowStepRoles");
                    });
        });

        modelBuilder.Entity<vBudgetReconciliation>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vBudgetReconciliation");

            entity.Property(e => e.AccountCode).HasMaxLength(20);
            entity.Property(e => e.BudgetCode).HasMaxLength(50);
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.NotYetPosted).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.PostedInLedger).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.ProjectCode).HasMaxLength(50);
            entity.Property(e => e.SpentAmount).HasColumnType("decimal(18, 2)");
        });

        modelBuilder.Entity<vFixedAsset>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vFixedAssets");

            entity.Property(e => e.AccumDepreciation).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.AssetName).HasMaxLength(200);
            entity.Property(e => e.AssetTag).HasMaxLength(30);
            entity.Property(e => e.Brand).HasMaxLength(100);
            entity.Property(e => e.CategoryName).HasMaxLength(100);
            entity.Property(e => e.Condition).HasMaxLength(20);
            entity.Property(e => e.Cost).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CostBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.CustodianName).HasMaxLength(200);
            entity.Property(e => e.ExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.LocationName).HasMaxLength(200);
            entity.Property(e => e.NetBookValue).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.NetBookValueBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.OwnershipType).HasMaxLength(20);
            entity.Property(e => e.ProjectCode).HasMaxLength(50);
            entity.Property(e => e.SalvageValue).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.SerialNumber).HasMaxLength(100);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.SupplierName).HasMaxLength(200);
        });

        modelBuilder.Entity<vInbox>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vInbox");

            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DocNumber).HasMaxLength(30);
            entity.Property(e => e.DocType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.Priority).HasMaxLength(10);
            entity.Property(e => e.SentBy).HasMaxLength(200);
            entity.Property(e => e.StepName).HasMaxLength(100);
        });

        modelBuilder.Entity<vJournalBalance>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vJournalBalance");

            entity.Property(e => e.Difference).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.JENumber).HasMaxLength(30);
            entity.Property(e => e.JEType).HasMaxLength(20);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.TotalCredit).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.TotalDebit).HasColumnType("decimal(38, 2)");
        });

        modelBuilder.Entity<vLedger>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vLedger");

            entity.Property(e => e.AccountCode).HasMaxLength(20);
            entity.Property(e => e.AccountName).HasMaxLength(200);
            entity.Property(e => e.AccountType).HasMaxLength(12);
            entity.Property(e => e.CreditAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.CreditBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.DebitAmount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.DebitBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.FunctionalClass).HasMaxLength(20);
            entity.Property(e => e.JEDescription).HasMaxLength(1000);
            entity.Property(e => e.JENumber).HasMaxLength(30);
            entity.Property(e => e.JEStatus).HasMaxLength(20);
            entity.Property(e => e.JEType).HasMaxLength(20);
            entity.Property(e => e.ProjectCode).HasMaxLength(50);
        });

        modelBuilder.Entity<vPaidAdvance>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vPaidAdvances");

            entity.Property(e => e.AdvanceNumber).HasMaxLength(30);
            entity.Property(e => e.AdvanceStatus).HasMaxLength(20);
            entity.Property(e => e.Amount).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.AmountBase).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.EmployeeName).HasMaxLength(200);
            entity.Property(e => e.ExchangeRate).HasColumnType("decimal(18, 6)");
            entity.Property(e => e.ExpensesTotal).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.LocationName).HasMaxLength(200);
            entity.Property(e => e.PVNumber).HasMaxLength(30);
            entity.Property(e => e.PaymentMethod).HasMaxLength(30);
            entity.Property(e => e.PaymentReference).HasMaxLength(100);
            entity.Property(e => e.ProjectCode).HasMaxLength(50);
            entity.Property(e => e.Purpose).HasMaxLength(4000);
            entity.Property(e => e.RefundAmount).HasColumnType("decimal(19, 2)");
            entity.Property(e => e.SettlementNumber).HasMaxLength(30);
            entity.Property(e => e.SettlementStatus).HasMaxLength(20);
            entity.Property(e => e.VoucherStatus).HasMaxLength(20);
        });

        modelBuilder.Entity<vPaidAdvancesByEmployee>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vPaidAdvancesByEmployee");

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsFixedLength();
            entity.Property(e => e.EmployeeName).HasMaxLength(200);
            entity.Property(e => e.TotalPaid).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.TotalPaidBase).HasColumnType("decimal(38, 2)");
        });

        modelBuilder.Entity<vPurchaseOrderReceipt>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vPurchaseOrderReceipts");

            entity.Property(e => e.DocNumber).HasMaxLength(30);
            entity.Property(e => e.DocStatus).HasMaxLength(30);
            entity.Property(e => e.ItemDescription).HasMaxLength(500);
            entity.Property(e => e.ItemValue).HasColumnType("decimal(18, 2)");
            entity.Property(e => e.OrderedQuantity).HasColumnType("decimal(18, 3)");
            entity.Property(e => e.OutstandingQuantity).HasColumnType("decimal(38, 3)");   // negative: more received than ordered
            entity.Property(e => e.PaidAmount).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.PayableType)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.ReceivedQuantity).HasColumnType("decimal(38, 3)");
            entity.Property(e => e.RejectedQuantity).HasColumnType("decimal(38, 3)");
            entity.Property(e => e.Unit).HasMaxLength(50);
        });

        modelBuilder.Entity<vTrialBalance>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vTrialBalance");

            entity.Property(e => e.AccountCode).HasMaxLength(20);
            entity.Property(e => e.AccountName).HasMaxLength(200);
            entity.Property(e => e.AccountType).HasMaxLength(12);
            entity.Property(e => e.Balance).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.TotalCredit).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.TotalDebit).HasColumnType("decimal(38, 2)");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}

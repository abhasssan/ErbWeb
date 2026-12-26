using ErbWeb.Data;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>The upgrade scripts that were missing when the app started. Filled once in Program.cs, shown by MainLayout.</summary>
public sealed class SchemaStatus
{
    public List<string> Missing { get; set; } = new();

    /// <summary>alter_32 was run: LogFrame items can be linked to the tracker (and the snapshots keep indicator progress).</summary>
    public bool LinksReady => !Missing.Any(s => s.Contains("alter_32", StringComparison.OrdinalIgnoreCase));

    /// <summary>alter_33 was run: progress entered on the lines (and voice notes on issues).</summary>
    public bool ProgressReady => !Missing.Any(s => s.Contains("alter_33", StringComparison.OrdinalIgnoreCase));

    /// <summary>alter_34 was run: the "See all projects" tick is on the Roles page and lines have their own tracking target.</summary>
    public bool AccessReady => !Missing.Any(s => s.Contains("alter_34", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// alter_35 was run: tracked lines (lines without a budget line) and indicators on lines and groups. The tracking tools need it:
    /// their tables changed shape (ActivityTracking has its own key, every line table has TrackedLineId).
    /// </summary>
    public bool TrackedLinesReady => !Missing.Any(s => s.Contains("alter_35", StringComparison.OrdinalIgnoreCase));
}

/// <summary>The part of <see cref="SchemaStatus"/> for the HR module.</summary>
/// <summary>The part of <see cref="SchemaStatus"/> for the HR module.</summary>
public static class HrSchema
{
    public const string Message = "The database needs the scripts alter_36, alter_37 and alter_38 (Database\\upgrade_scripts) before the HR pages can open.";

    public const string PayrollMessage = "The database needs the payroll scripts alter_42 and alter_43 (Database\\upgrade_scripts) before the payroll pages can open.";

    public const string TimesheetMessage = "The database needs the script alter_42 (Database\\upgrade_scripts) before the papers of a timesheet can be added or printed.";

    /// <summary>alter_36 and alter_37 were run: the company budget and the HR tables are there.</summary>
    public static bool HrReady(this SchemaStatus schema) =>
        !schema.Missing.Any(s => s.Contains("alter_36", StringComparison.OrdinalIgnoreCase) || s.Contains("alter_37", StringComparison.OrdinalIgnoreCase));

    /// <summary>alter_42 was run: the papers of a timesheet are there.</summary>
    public static bool TimesheetsReady(this SchemaStatus schema) =>
        schema.HrReady() && !schema.Missing.Any(s => s.Contains("alter_42", StringComparison.OrdinalIgnoreCase));

    /// <summary>alter_42 and alter_43 were run: the timesheet papers and the payroll tables are there.</summary>
    public static bool PayrollReady(this SchemaStatus schema) =>
        schema.HrReady() && !schema.Missing.Any(s => s.Contains("alter_42", StringComparison.OrdinalIgnoreCase)
                                                || s.Contains("alter_43", StringComparison.OrdinalIgnoreCase));
}
/// <summary>Finds the upgrade scripts (Database\upgrade_scripts) that have not been run on the database. It only reads.</summary>
public static class SchemaCheck
{
    private const string Sql = """
        SELECT s.Script AS Value
        FROM (VALUES
            (N'ngo_procurement_alter_14_supplier_group_position.sql',
                 CASE WHEN COL_LENGTH(N'dbo.Suppliers', N'SupplierGroup') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_15_itt.sql',
                 CASE WHEN OBJECT_ID(N'dbo.LogFrameNodes', N'U') IS NULL OR OBJECT_ID(N'dbo.ProgressEntries', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_17_budget_line_details.sql',
                 CASE WHEN COL_LENGTH(N'dbo.BudgetLines', N'UnitCost') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_18_budget_import_formats.sql',
                 CASE WHEN COL_LENGTH(N'dbo.BudgetLines', N'BudgetGroup2') IS NULL
                        OR OBJECT_ID(N'dbo.BudgetImportFormats', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_19_over_budget_flag.sql',
                 CASE WHEN COL_LENGTH(N'dbo.PurchaseDocuments', N'OverBudgetNote') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_21_direct_payment_vouchers.sql',
                 CASE WHEN COL_LENGTH(N'dbo.PaymentVouchers', N'PayeeType') IS NULL
                        OR OBJECT_ID(N'dbo.FK_PVL_PV', N'F') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_22_sub_budget_office.sql',
                 CASE WHEN COL_LENGTH(N'dbo.SubBudgets', N'LocationId') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_23_method_amount_limits.sql',
                 CASE WHEN COL_LENGTH(N'dbo.PurchaseDocuments', N'MethodLimitNote') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_24_donors.sql',
                 CASE WHEN OBJECT_ID(N'dbo.Donors', N'U') IS NULL OR COL_LENGTH(N'dbo.PaymentVouchers', N'DonorId') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_26_role_page_access.sql',
                 CASE WHEN OBJECT_ID(N'dbo.RolePageAccess', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_27_work_queues_notices.sql',
                 CASE WHEN OBJECT_ID(N'dbo.WorkflowQueueRoles', N'U') IS NULL OR OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_28_activity_tracking.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ActivityFollowers', N'U') IS NULL OR OBJECT_ID(N'dbo.vActivityProcurement', N'V') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_29_activity_plan_status.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ActivityNotes', N'U') IS NULL OR COL_LENGTH(N'dbo.ActivityTracking', N'AtRisk') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_30_activity_issues.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ActivityIssues', N'U') IS NULL OR OBJECT_ID(N'dbo.IssueAttachments', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_31_activity_snapshots.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ActivitySnapshotLines', N'U') IS NULL OR OBJECT_ID(N'dbo.ActivityProjectSettings', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_32_followers_indicators_links.sql',
                 CASE WHEN OBJECT_ID(N'dbo.LogFrameActivityLinks', N'U') IS NULL
                        OR COL_LENGTH(N'dbo.ActivitySnapshotLines', N'IndicatorProgress') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_33_progress_voice.sql',
                 CASE WHEN OBJECT_ID(N'dbo.IssueVoiceListens', N'U') IS NULL OR COL_LENGTH(N'dbo.IssueAttachments', N'Kind') IS NULL
                        OR COL_LENGTH(N'dbo.ActivityTracking', N'ProgressReviewed') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_36_company_budget.sql',
                 CASE WHEN OBJECT_ID(N'dbo.CompanyBudget', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_37_hr_module.sql',
                 CASE WHEN OBJECT_ID(N'dbo.HrEmployeeProfiles', N'U') IS NULL OR OBJECT_ID(N'dbo.HrSalaryCharges', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_34_project_access_target.sql',
                 CASE WHEN COL_LENGTH(N'dbo.ActivityTracking', N'TrackingTarget') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_35_tracked_lines.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ProjectTrackedLines', N'U') IS NULL OR COL_LENGTH(N'dbo.ActivityTracking', N'TrackingId') IS NULL
                        OR COL_LENGTH(N'dbo.Indicators', N'TrackedLineId') IS NULL OR COL_LENGTH(N'dbo.ActivityIssues', N'TrackedLineId') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_39_issue_escalation_setting.sql',
                 CASE WHEN OBJECT_ID(N'dbo.ActivityIssueSettings', N'U') IS NULL THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_40_main_office_requests.sql',
                 CASE WHEN OBJECT_ID(N'dbo.MainOfficeRequestFiles', N'U') IS NULL
                        OR NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_ActivityIssues_Status' AND definition LIKE N'%WithPM%') THEN 1 ELSE 0 END),
            (N'ngo_procurement_alter_42_timesheet_files.sql',
                 CASE WHEN OBJECT_ID(N'dbo.TsTimesheetFiles', N'U') IS NULL THEN 1 ELSE 0 END)
        ) AS s (Script, IsMissing)        ) AS s (Script, IsMissing)
        WHERE s.IsMissing = 1
        """;

    /// <summary>The missing scripts in the order to run them. Empty when the check itself fails: it must never stop the app.</summary>
    public static async Task<List<string>> MissingScriptsAsync(ErbDbContext db)
    {
        try
        {
            var missing = await db.Database.SqlQueryRaw<string>(Sql).ToListAsync();
            return missing.OrderBy(s => s, StringComparer.Ordinal).ToList();   // the names carry the two-digit script number
        }
        catch (Exception)
        {
            return new();
        }
    }
}

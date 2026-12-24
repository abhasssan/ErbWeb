namespace ErbWeb.Services;

/// <summary>
/// The pages whose access is set per role with ticks on the Roles page (table RolePageAccess, alter_26).
///   No tick  = the page is hidden from the menu and refused when its address is typed.
///   View     = the page opens, read only: its New, Edit and Delete buttons are not shown.
///   Edit     = the page opens with its buttons. For a document list (requests, orders, vouchers ...) Edit means
///              the person may start new documents; a document sent to someone for approval opens for them from the Inbox
///              whatever their ticks, and the approval routes still decide who signs.
/// The Administrator role always has every page; the Administration pages (users, roles, routes ...) are for it only
/// and are not in this list. Home, Inbox and My account are open to every signed-in user.
/// The services keep their own role checks (only a finance officer posts journal entries, only a store keeper hands out stock ...):
/// a tick shows a page, it does not give a role's powers.
/// </summary>
public static class AppPages
{
    // Page keys: stored in RolePageAccess.PageKey. Never rename one; add new keys instead.
    public const string Projects = "projects";
    public const string Donors = "donors";
    public const string BudgetLines = "budget-lines";
    public const string SubBudgets = "sub-budgets";
    public const string Suppliers = "suppliers";
    public const string Locations = "locations";
    public const string PurchaseRequests = "pr";
    public const string PurchaseOrders = "po";
    public const string GoodsReceipts = "receipts";
    public const string Advances = "advances";
    public const string Settlements = "settlements";
    public const string PaymentVouchers = "pv";
    public const string BudgetReport = "budget-report";
    public const string ChartOfAccounts = "chart";
    public const string BudgetTransactions = "budget-transactions";
    public const string OfficeExpenses = "office-expenses";
    public const string BranchCash = "branch-cash";
    public const string JournalSheet = "journal-sheet";
    public const string PaidVouchers = "paid-vouchers";
    public const string JournalEntries = "journal";
    public const string FinanceReports = "finance-reports";
    public const string AccountingSettings = "accounting-settings";
    public const string AssetRegister = "assets";
    public const string AssetReport = "asset-report";
    public const string StockOnHand = "stock";
    public const string StockIssues = "stock-issues";
    public const string StockItems = "stock-items";
    public const string StockReport = "stock-report";
    public const string IndicatorTracking = "itt";
    public const string ActivityTracker = "activity-tracker";
    public const string ProjectTeam = "project-team";
    public const string MyReports = "my-reports";
    public const string ReportsReview = "reports-review";
    public const string Issues = "issues";
    public const string ActivityDashboard = "activity-dashboard";
    public const string ActivitySnapshots = "activity-snapshots";
    /// <summary>Not a page: "See all projects" in the tracking tools (alter_34).</summary>
    public const string AllProjects = "all-projects";
    /// <summary>Requests to main office (alter_40). Edit: send them (project managers of the project; the administrator always may).</summary>
    public const string MainOfficeRequests = "main-office-requests";
    /// <summary>Not a page: the role's users can be chosen to receive requests to main office (alter_40).</summary>
    public const string MainOfficeReceive = "main-office-requests-receive";

    // Human resources (alter_37). HrSalaries is not a page: View shows other people's salaries, Edit changes them.
    public const string HrEmployees = "hr-employees";
    public const string HrSalaries = "hr-salaries";
    public const string HrLeave = "hr-leave";
    public const string HrPromotions = "hr-promotions";
    public const string HrTimesheets = "hr-timesheets";
    public const string HrReports = "hr-reports";
    public const string HrProjectCosts = "hr-project-costs";
    public const string HrSettings = "hr-settings";

    // Payroll (alter_41). All of it needs "See salaries" too, except the own pay slips.
    public const string HrPayroll = "hr-payroll";
    /// <summary>Not a page: the role may approve and reopen a payroll month.</summary>
    public const string HrPayrollApprove = "hr-payroll-approve";
    public const string HrPayslips = "hr-payslips";
    public const string HrPayrollSettings = "hr-payroll-settings";

    public const string AdminRole = "Administrator";

    // Built-in role names, for the default ticks below.
    private const string FO = "Finance Officer", PO = "Procurement Officer", BA = "Budget Approver", PM = "Project Manager",
                         AM = "Admin Manager", ST = "Staff", SK = "Store Keeper";
    private static readonly string[] AllRoles = [FO, PO, BA, PM, AM, ST, SK];

    /// <param name="HasEdit">False for reports: only View is offered.</param>
    /// <param name="NewPath">The address that starts a new document; it needs Edit (null when the page has none).</param>
    /// <param name="DefaultEdit">Roles ticked Edit by alter_26 (and used while that script has not run).</param>
    /// <param name="DefaultView">Roles ticked View only by default.</param>
    public sealed record PageInfo(string Key, string Section, string Title, string TitleAr, bool HasEdit, string? NewPath,
                                  string[] DefaultEdit, string[] DefaultView);

    public static readonly IReadOnlyList<PageInfo> All =
    [
        // Master data
        new(Projects,    "Master data", "Projects",       "المشاريع",          true, null, [FO], [BA, PM]),
        new(Donors,      "Master data", "Donors",         "المانحون",          true, null, [FO], [BA, PM]),
        new(BudgetLines, "Master data", "Master budget",  "الموازنة الرئيسية", true, null, [FO], [BA, PM]),
        new(SubBudgets,  "Master data", "Sub-budgets",    "الموازنات الفرعية", true, "/sub-budgets/new", [FO, BA, PM], []),
        new(Suppliers,   "Master data", "Suppliers",      "الموردون",          true, null, [FO, PO], [BA, PM, AM, ST, SK]),
        new(Locations,   "Master data", "Locations",      "المواقع",           true, null, [FO], []),
        // Procurement: everyone, as before; the approval routes decide who signs
        new(PurchaseRequests, "Procurement", "Purchase requests",   "طلبات الشراء",   true, "/pr/new",          AllRoles, []),
        new(PurchaseOrders,   "Procurement", "Purchase orders",     "أوامر الشراء",   true, "/po/new",          AllRoles, []),
        new(GoodsReceipts,    "Procurement", "Goods receipts",      "استلام البضائع", true, "/receipts/new",    AllRoles, []),
        new(Advances,         "Procurement", "Advances",            "السلف",          true, "/advances/new",    AllRoles, []),
        new(Settlements,      "Procurement", "Advance settlements", "تسوية السلف",    true, "/settlements/new", AllRoles, []),
        new(PaymentVouchers,  "Procurement", "Payment vouchers",    "سندات الصرف",    true, "/pv/new",          AllRoles, []),
        // Accounting
        new(BudgetReport,       "Accounting", "Budget report",        "تقرير الموازنة",     false, null, [], AllRoles),
        new(ChartOfAccounts,    "Accounting", "Chart of accounts",    "دليل الحسابات",      true,  null, [FO], []),
        new(BudgetTransactions, "Accounting", "Budget transactions",  "حركات الموازنة",     false, null, [], [FO]),
        new(OfficeExpenses,     "Accounting", "Office expenses",      "مصروفات المكاتب",    false, null, [], [FO]),
        new(BranchCash,         "Accounting", "Branch cash",          "نقدية الفروع",       false, null, [], [FO]),
        new(JournalSheet,       "Accounting", "Journal datasheet",    "كشف قيود اليومية",   false, null, [], [FO]),
        new(PaidVouchers,       "Accounting", "Paid vouchers",        "السندات المدفوعة",   false, null, [], [FO]),
        new(JournalEntries,     "Accounting", "Journal entries",      "قيود اليومية",       true,  "/journal/new", [FO], []),
        new(FinanceReports,     "Accounting", "Finance reports",      "التقارير المالية",   false, null, [], [FO]),
        new(AccountingSettings, "Accounting", "Accounting settings",  "إعدادات المحاسبة",   true,  null, [FO], []),
        // Assets
        new(AssetRegister, "Assets", "Asset register", "سجل الأصول",  true,  null, [FO, AM], [PM]),
        new(AssetReport,   "Assets", "Asset report",   "تقرير الأصول", false, null, [], [FO, AM, PM]),
        // Stores
        new(StockOnHand, "Stores", "Stock on hand (Edit: receive and adjust)", "المخزون المتوفر", true, null, [SK], [FO, PO, BA, PM, AM, ST]),
        new(StockIssues, "Stores", "Stock issues",  "صرف المخزون",   true,  "/stock/issues/new", AllRoles, []),
        new(StockItems,  "Stores", "Stock items",   "أصناف المخزون", true,  null, [FO, SK], [PO, BA, PM, AM, ST]),
        new(StockReport, "Stores", "Stock report",  "تقرير المخزون", false, null, [], [FO, PM, AM, SK]),
        // Monitoring (the tracking tools): the project and editing tools first, the reporting after them, as in the menu.
        // In all of them a user sees only the projects whose team they are on, unless their role has "See all projects" (alter_34).
        // Dashboard (alter_31): read only.
        new(ActivityDashboard, "Monitoring", "Activity dashboard", "لوحة متابعة الأنشطة", false, null, [], AllRoles),
        // Activity tracking (alter_28): reporting only. Edit = set templates and followers on the tracker; add or remove the project team.
        new(ActivityTracker, "Monitoring", "Activity tracker", "متابعة الأنشطة", true, null, [FO, PM], [BA, AM, PO, ST, SK]),
        new(ProjectTeam,     "Monitoring", "Project team",     "فريق المشروع",   true, null, [PM], [FO, BA, AM]),
        new(IndicatorTracking, "Monitoring", "Indicator tracking", "متابعة المؤشرات", true, null, AllRoles, []),
        // Issues, risks and action points (alter_30). Who may act on one is decided by the issue (raised by, holder, owner) and the project team.
        new(Issues,        "Monitoring", "Issues",              "المشكلات والمخاطر",        true, null, AllRoles, []),
        // Activity progress reports (alter_29). Who writes and who reviews is decided by the project team (member, supervisor).
        new(MyReports,     "Monitoring", "My progress reports", "تقارير الإنجاز الخاصة بي", true, null, AllRoles, []),
        new(ReportsReview, "Monitoring", "Reports to review",   "تقارير للمراجعة",          true, null, AllRoles, []),
        // Monthly snapshots (alter_31): read only. Freezing a month needs Edit on the Activity tracker.
        new(ActivitySnapshots, "Monitoring", "Monthly snapshots",  "اللقطات الشهرية",     false, null, [], AllRoles),
        // Not a page: the role sees every project in the tracking tools (alter_34). The Administrator always does.
        new(AllProjects, "Monitoring", "See all projects (tracking tools; without it, only the projects whose team the user is on)",
            "رؤية كل المشاريع", false, null, [], [FO, AM]),
        // Requests to main office (alter_40). Sending also needs being a project manager on the project team; whoever receives a request
        // opens it whatever their ticks, and never the issue it came from.
        new(MainOfficeRequests, "Monitoring", "Main office requests (Edit: send them, project managers)", "طلبات إلى المكتب الرئيسي", true,
            "/main-office-requests/new", [PM], [FO, AM]),
        new(MainOfficeReceive, "Monitoring", "Main office requests: receive (the role's users can be sent requests)", "استلام طلبات المكتب الرئيسي",
            false, null, [], [FO, AM]),
        // Human resources (alter_37, first ticks in alter_38). Everybody reaches their own leave and timesheets; other people's need the tick
        // Employees, or being their HR supervisor.
        new(HrEmployees,    "Human resources", "Employees",             "الموظفون",              true,  null, [AM], [FO]),
        new(HrSalaries,     "Human resources", "See salaries (Edit: change them)", "الاطلاع على الرواتب", true, null, [AM, FO], []),
        new(HrLeave,        "Human resources", "Leave",                 "الإجازات",              true,  null, AllRoles, []),
        new(HrPromotions,   "Human resources", "Promotions",            "الترقيات",              true,  null, [AM], [FO]),
        new(HrTimesheets,   "Human resources", "Timesheets",            "كشوف ساعات العمل",      true,  null, AllRoles, []),
        new(HrProjectCosts, "Human resources", "Project salary costs (Edit: charge the budget)", "تكاليف الرواتب على المشاريع", true, null, [FO], [AM]),
        new(HrReports,      "Human resources", "HR reports",            "تقارير الموارد البشرية", false, null, [], [AM, FO]),
        new(HrSettings,     "Human resources", "HR settings",           "إعدادات الموارد البشرية", true, null, [AM], []),
        // Payroll (alter_41). The person who approves a month is never the one who calculated it.
        new(HrPayroll,         "Human resources", "Payroll (also needs See salaries)", "الرواتب", true, null, [FO], [AM]),
        new(HrPayrollApprove,  "Human resources", "Payroll: approve and reopen a month", "اعتماد الرواتب", false, null, [], [AM]),
        new(HrPayslips,        "Human resources", "Pay slips (their own)", "قسائم الراتب",           false, null, [], AllRoles),
        new(HrPayrollSettings, "Human resources", "Payroll settings",      "إعدادات الرواتب",        true, null, [FO], [AM]),
    ];

    public static readonly IReadOnlyDictionary<string, PageInfo> ByKey = All.ToDictionary(p => p.Key, StringComparer.OrdinalIgnoreCase);

    /// <summary>The page whose "new document" address this is, or null.</summary>
    public static PageInfo? ByNewPath(string path) =>
        All.FirstOrDefault(p => p.NewPath is not null && string.Equals(p.NewPath, path.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------ authorization policies
    // [Authorize(Policy = AppPages.View + AppPages.Projects)] opens the page with a View or Edit tick;
    // [Authorize(Policy = AppPages.Edit + AppPages.Projects)] needs Edit. PagePolicyProvider builds them on demand.
    public const string View = "Page:";
    public const string Edit = "PageEdit:";
}

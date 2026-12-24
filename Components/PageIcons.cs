using MudBlazor;

namespace ErbWeb.Components;

/// <summary>An icon with its color, shared by the menu link and the heading of a page.</summary>
public sealed record PageIcon(string Icon, string Color)
{
    /// <summary>The style for a menu link with Class="nav-ico" (see wwwroot/app.css).</summary>
    public string NavStyle => $"--ico:{Color}";
}

/// <summary>The icon of each page. The menu (MainLayout) and the page headings (PageHeading) both use these, so they always match.</summary>
public static class PageIcons
{
    public static readonly PageIcon Home = new(Icons.Material.Filled.Home, "#1E88E5");
    public static readonly PageIcon Inbox = new(Icons.Material.Filled.Inbox, "#FB8C00");

    // Master data
    public static readonly PageIcon Projects = new(Icons.Material.Filled.Folder, "#F9A825");
    public static readonly PageIcon Donors = new(Icons.Material.Filled.VolunteerActivism, "#2E7D32");
    public static readonly PageIcon BudgetLines = new(Icons.Material.Filled.AccountBalanceWallet, "#43A047");
    public static readonly PageIcon SubBudgets = new(Icons.Material.Filled.PieChart, "#1E88E5");
    public static readonly PageIcon ActivityTracker = new(Icons.Material.Filled.Timeline, "#00897B");
    public static readonly PageIcon ProjectTeam = new(Icons.Material.Filled.Groups, "#5E35B1");
    public static readonly PageIcon MyReports = new(Icons.Material.Filled.EditNote, "#2E7D32");
    public static readonly PageIcon ReportsReview = new(Icons.Material.Filled.FactCheck, "#EF6C00");
    public static readonly PageIcon Issues = new(Icons.Material.Filled.ReportProblem, "#C62828");
    public static readonly PageIcon ActivityDashboard = new(Icons.Material.Filled.Dashboard, "#3949AB");
    public static readonly PageIcon ActivitySnapshots = new(Icons.Material.Filled.CalendarMonth, "#00838F");
    public static readonly PageIcon MainOfficeRequests = new(Icons.Material.Filled.ForwardToInbox, "#1565C0");   // alter_40
    public static readonly PageIcon ActivitySettings = new(Icons.Material.Filled.NotificationsActive, "#6D4C41");
    public static readonly PageIcon Suppliers = new(Icons.Material.Filled.LocalShipping, "#6D4C41");
    public static readonly PageIcon Locations = new(Icons.Material.Filled.Place, "#E53935");

    // Procurement
    public static readonly PageIcon PurchaseRequests = new(Icons.Material.Filled.RequestQuote, "#8E24AA");
    public static readonly PageIcon PurchaseOrders = new(Icons.Material.Filled.ShoppingCart, "#00897B");
    public static readonly PageIcon GoodsReceipts = new(Icons.Material.Filled.MoveToInbox, "#3949AB");
    public static readonly PageIcon Advances = new(Icons.Material.Filled.AccountBalanceWallet, "#7CB342");
    public static readonly PageIcon Settlements = new(Icons.Material.Filled.ReceiptLong, "#F4511E");
    public static readonly PageIcon PaymentVouchers = new(Icons.Material.Filled.Payments, "#2E7D32");

    // Accounting
    public static readonly PageIcon ChartOfAccounts = new(Icons.Material.Filled.AccountTree, "#5E35B1");
    public static readonly PageIcon PaidVouchers = new(Icons.Material.Filled.Payments, "#00ACC1");
    public static readonly PageIcon JournalEntries = new(Icons.Material.Filled.MenuBook, "#D81B60");
    public static readonly PageIcon JournalSheet = new(AppIcons.JournalSheet, "#3949AB");
    public static readonly PageIcon AccountingSettings = new(Icons.Material.Filled.Settings, "#546E7A");
    public static readonly PageIcon BudgetReport = new(Icons.Material.Filled.Insights, "#1E88E5");
    public static readonly PageIcon BudgetTransactions = new(Icons.Material.Filled.ListAlt, "#8E24AA");
    public static readonly PageIcon FinanceReports = new(Icons.Material.Filled.RequestPage, "#00897B");
    public static readonly PageIcon OfficeExpenses = new(Icons.Material.Filled.Storefront, "#6D4C41");
    public static readonly PageIcon BranchCash = new(Icons.Material.Filled.LocalAtm, "#2E7D32");

    // Assets
    public static readonly PageIcon AssetRegister = new(Icons.Material.Filled.Inventory2, "#8D6E63");
    public static readonly PageIcon AssetReport = new(Icons.Material.Filled.Assessment, "#039BE5");

    // Stores
    public static readonly PageIcon StockOnHand = new(Icons.Material.Filled.Warehouse, "#5D4037");
    public static readonly PageIcon StockItems = new(Icons.Material.Filled.Medication, "#C62828");
    public static readonly PageIcon StockIssues = new(Icons.Material.Filled.Outbox, "#00838F");
    public static readonly PageIcon StockReport = new(Icons.Material.Filled.Summarize, "#6A1B9A");

    // Monitoring
    public static readonly PageIcon IndicatorTracking = new(Icons.Material.Filled.TrackChanges, "#0277BD");

    // Human resources
    public static readonly PageIcon HrEmployees = new(Icons.Material.Filled.Badge, "#1565C0");
    public static readonly PageIcon HrLeave = new(Icons.Material.Filled.BeachAccess, "#00897B");
    public static readonly PageIcon HrPromotions = new(Icons.Material.Filled.TrendingUp, "#EF6C00");
    public static readonly PageIcon HrTimesheets = new(Icons.Material.Filled.Schedule, "#5E35B1");
    public static readonly PageIcon HrProjectCosts = new(Icons.Material.Filled.PriceCheck, "#2E7D32");
    public static readonly PageIcon HrReports = new(Icons.Material.Filled.Assessment, "#6A1B9A");
    public static readonly PageIcon HrSettings = new(Icons.Material.Filled.Tune, "#546E7A");
    public static readonly PageIcon HrPayroll = new(Icons.Material.Filled.Payments, "#2E7D32");
    public static readonly PageIcon HrPayAmounts = new(Icons.Material.Filled.PlaylistAdd, "#00838F");
    public static readonly PageIcon HrPayrollReports = new(Icons.Material.Filled.TableChart, "#6A1B9A");
    public static readonly PageIcon HrPayslips = new(Icons.Material.Filled.ReceiptLong, "#EF6C00");
    public static readonly PageIcon HrPayrollSettings = new(Icons.Material.Filled.Percent, "#546E7A");

    // Administration
    public static readonly PageIcon Users = new(Icons.Material.Filled.People, "#1565C0");
    public static readonly PageIcon Roles = new(Icons.Material.Filled.Badge, "#AD1457");
    public static readonly PageIcon ApprovalRoutes = new(Icons.Material.Filled.Rule, "#EF6C00");
    public static readonly PageIcon Units = new(Icons.Material.Filled.Straighten, "#00796B");
    public static readonly PageIcon ProcurementMethods = new(Icons.Material.Filled.Gavel, "#6A1B9A");
    public static readonly PageIcon LocationAccess = new(Icons.Material.Filled.LockPerson, "#C62828");

    /// <summary>The icon of a document kind as the workflow names it: PR, PO, PV, AD (advance), SE (settlement).</summary>
    public static PageIcon ForKind(string? kind) => kind switch
    {
        "PR" => PurchaseRequests,
        "PO" => PurchaseOrders,
        "PV" => PaymentVouchers,
        "AD" => Advances,
        "SE" => Settlements,
        "SI" => StockIssues,
        _ => Inbox
    };
}

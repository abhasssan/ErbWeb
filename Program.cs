using System.Security.Claims;
using ErbWeb.Components;
using ErbWeb.Data;
using ErbWeb.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddMudServices();
builder.Services.AddMemoryCache();

// Connection string comes from user secrets (development) or an environment variable (production):
//   ConnectionStrings:Erb
builder.Services.AddDbContextFactory<ErbDbContext>(options =>
    // the journal tables have triggers; the scaffolded ErbDbContext declares them with HasTrigger,
    // so EF does not use the OUTPUT clause for those tables
    options.UseSqlServer(builder.Configuration.GetConnectionString("Erb")));

builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<MasterDataService>();
builder.Services.AddScoped<SubBudgetService>();
builder.Services.AddScoped<BudgetImportService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddSingleton<FileStore>();
builder.Services.AddSingleton<SchemaStatus>();
builder.Services.AddScoped<AssetService>();
builder.Services.AddScoped<AccountingService>();
builder.Services.AddScoped<JournalSheetService>();
builder.Services.AddScoped<BudgetReportService>();
builder.Services.AddScoped<BudgetTransactionService>();
builder.Services.AddScoped<FinanceReportService>();
builder.Services.AddScoped<ReceiptService>();
builder.Services.AddScoped<WorkflowService>();
builder.Services.AddScoped<WorkQueueService>();
builder.Services.AddScoped<PurchasingService>();
builder.Services.AddScoped<AttachmentService>();
builder.Services.AddScoped<PaymentVoucherService>();
builder.Services.AddScoped<AdvanceService>();
builder.Services.AddScoped<SettlementService>();
builder.Services.AddScoped<WorkflowAdminService>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<UnitService>();
builder.Services.AddScoped<DonorService>();
builder.Services.AddScoped<LocationAccess>();
builder.Services.AddScoped<LocationAdminService>();
builder.Services.AddScoped<OfficeReportService>();
builder.Services.AddScoped<ProjectScope>();              // project access in the tracking tools: the project team, or "See all projects" (alter_34)
builder.Services.AddScoped<ActivityTrackingService>();   // activity tracker and project teams (alter_28), reporting only
builder.Services.AddScoped<ActivityReportService>();     // activity progress reports (alter_29), reporting only
builder.Services.AddScoped<IssueService>();              // activity issues and escalation (alter_30), reporting only
builder.Services.AddScoped<IndicatorLinkService>();      // LogFrame items linked to tracker lines and groups, indicator progress (alter_32)
builder.Services.AddScoped<MainOfficeRequestService>();  // requests to main office (alter_40)
builder.Services.AddScoped<IssueVoiceService>();         // voice notes on issues (alter_33)
builder.Services.AddScoped<ActivitySnapshotService>();   // monthly snapshots and the DIP export (alter_31), reporting only
builder.Services.AddScoped<ActivityDashboardService>();  // the activity dashboard (alter_31), reporting only
builder.Services.AddScoped<ActivityReminderService>();   // weekly report reminders and reporting settings (alter_31)
builder.Services.AddScoped<CompanyBudgetService>();      // the permanent company budget (alter_36)
builder.Services.AddScoped<HrService>();                 // employees, leave, promotions, HR reports and settings (alter_37)
builder.Services.AddScoped<TimesheetService>();          // monthly timesheets and the split of a salary between projects (alter_37)
builder.Services.AddScoped<SalaryChargeService>();       // salaries charged to budget lines (alter_37)
builder.Services.AddScoped<PayrollService>();            // payroll months, amounts, pay slips and pay rules (alter_41)
builder.Services.AddScoped<PayrollReportService>();      // payroll reports and their Excel file (alter_41)
builder.Services.AddScoped<IAuthorizationHandler, MainOfficeHandler>();
// Page access per role: the ticks of the Roles page (alter_26). [Authorize(Policy = AppPages.View + AppPages.Projects)] etc.
builder.Services.AddSingleton<PageAccess>();
builder.Services.AddSingleton<PrintJobs>();                 // PDFs made for printing timesheet files, in memory for a few minutes (alter_42)
builder.Services.AddScoped<IAuthorizationHandler, PageHandler>();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PagePolicyProvider>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.Name = "erb.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        // On every request, make sure the user is still active and refresh the role.
        // AuthService caches the lookup for one minute, so this is not a database hit per request.
        options.Events.OnValidatePrincipal = async context =>
        {
            var idText = context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            ClaimsPrincipal? fresh = null;
            if (int.TryParse(idText, out var userId))
            {
                var auth = context.HttpContext.RequestServices.GetRequiredService<AuthService>();
                fresh = await auth.BuildPrincipalAsync(userId);
            }

            if (fresh is null)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
            else
            {
                context.ReplacePrincipal(fresh);
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    // Pages use the ticks of the Roles page ([Authorize(Policy = AppPages.View + ...)], see PagePolicyProvider); the Administration pages use [Authorize(Roles = "Administrator")].
    // "MainOffice" adds the location limit: pages and downloads that are not yet split by location,
    // or that hold shared setup (see Services/LocationAccess.cs).
    options.AddPolicy(LocationRules.MainOfficePolicy,
        policy => policy.RequireAuthenticatedUser().AddRequirements(new MainOfficeRequirement()));
});
builder.Services.AddCascadingAuthenticationState();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseMonitoringRedirects();   // old Monitoring addresses -> the new pages (Services/MonitoringRoutes.cs)
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.MapPost("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/login");
});

static int UserIdOf(HttpContext context) =>
    int.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;

// Attached files (assets, goods receipts, purchase documents, payment vouchers, advances, settlements),
// served only to a user who may open the record the file belongs to.
app.MapGet("/files/{id:int}", async (int id, HttpContext context, IDbContextFactory<ErbDbContext> factory, FileStore files) =>
{
    await using var db = await factory.CreateDbContextAsync();
    var file = await db.Attachments.AsNoTracking()
        .Where(a => a.AttachmentId == id)
        .Select(a => new { a.FilePath, a.AssetId, a.GRId, a.DocumentId, a.PVId, a.AdvanceId, a.SettlementId })
        .FirstOrDefaultAsync();
    if (file is null) return Results.NotFound();

    var (kind, recordId) = file switch
    {
        { GRId: not null } => ("GR", file.GRId),
        { AssetId: not null } => ("FA", file.AssetId),
        { PVId: not null } => ("PV", file.PVId),
        { AdvanceId: not null } => ("AD", file.AdvanceId),
        { SettlementId: not null } => ("SE", file.SettlementId),
        { DocumentId: not null } => ((await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == file.DocumentId)
            .Select(d => d.DocType).FirstOrDefaultAsync())?.Trim(), file.DocumentId),
        _ => ((string?)null, (int?)null)
    };
    if (kind is null || recordId is null || !await LocationRules.CanViewAsync(db, kind, recordId.Value, UserIdOf(context)))
        return Results.NotFound();
    var path = file.FilePath;

    var stream = await files.OpenReadAsync(path, context.RequestAborted);
    if (stream is null) return Results.NotFound();

    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    return Results.File(stream, files.ContentType(path));
}).RequireAuthorization();

// Files of activity issues (alter_30), served only to a user who may open the issue.
app.MapGet("/issue-files/{id:int}", async (int id, HttpContext context, IssueService issues, FileStore files) =>
{
    var path = await issues.FilePathAsync(id, UserIdOf(context));
    if (path is null) return Results.StatusCode(StatusCodes.Status403Forbidden);   // no such file, or not the user's project (alter_34)
    var stream = await files.OpenReadAsync(path, context.RequestAborted);
    if (stream is null) return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    return Results.File(stream, files.ContentType(path));
}).RequireAuthorization();

// Voice notes on issues (alter_32). Sent by wwwroot/js/voice-notes.js with the sign-in cookie; the header X-Erb-Voice is required so that
// another site cannot post here (a cross-site request with a custom header needs CORS, which this app does not allow).
app.MapPost("/issues/{id:int}/voice", async (int id, HttpContext context, IssueService issues, IssueVoiceService voices) =>
{
    if (context.Request.Headers["X-Erb-Voice"] != "1") return Results.BadRequest(new { error = "Missing header." });
    var userId = UserIdOf(context);
    var detail = await issues.GetAsync(id, userId);
    if (detail is null || !detail.MayComment)
        return Results.Json(new { error = "Only the project team and the people of this issue can add voice notes." }, statusCode: StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType) return Results.BadRequest(new { error = "Send the voice note as a form." });
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var audio = form.Files.GetFile("audio");
    if (audio is null) return Results.BadRequest(new { error = "No voice note was sent." });
    if (audio.Length > IssueVoiceService.MaxBytes) return Results.BadRequest(new { error = "The voice note is larger than 1 MB." });
    using var buffer = new MemoryStream();
    await audio.CopyToAsync(buffer, context.RequestAborted);
    decimal.TryParse(form["seconds"], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var seconds);
    var (result, attachmentId) = await voices.AddAsync(new VoiceUpload(id, buffer.ToArray(), form["type"].ToString() is { Length: > 0 } t ? t : audio.ContentType,
        seconds, form["text"], form["clientId"], form["onIssue"] == "1"), userId);
    return result.Ok ? Results.Ok(new { id = attachmentId }) : Results.BadRequest(new { error = result.Error });
}).RequireAuthorization(AppPages.View + AppPages.Issues).DisableAntiforgery();

// A voice note, streamed with Range support so that the iPhone player can seek.
app.MapGet("/issue-voice/{id:int}", async (int id, HttpContext context, IssueVoiceService voices) =>
{
    var note = await voices.ReadAsync(id, UserIdOf(context), context.RequestAborted);
    if (note is not { } n) return Results.StatusCode(StatusCodes.Status403Forbidden);
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers.CacheControl = "private, max-age=3600";
    return Results.File(n.Bytes, n.File.MimeType ?? "application/octet-stream", enableRangeProcessing: true);
}).RequireAuthorization(AppPages.View + AppPages.Issues);

app.MapPost("/issue-voice/{id:int}/listened", async (int id, HttpContext context, IssueVoiceService voices) =>
{
    // replies carry a body: an empty error is re-run by the status-code pages as a POST to a page
    if (context.Request.Headers["X-Erb-Voice"] != "1") return Results.Json(new { error = "Missing header." }, statusCode: StatusCodes.Status400BadRequest);
    var result = await voices.ListenedAsync(id, UserIdOf(context));
    return result.Ok ? Results.Json(new { ok = true }) : Results.Json(new { error = result.Error }, statusCode: StatusCodes.Status403Forbidden);
}).RequireAuthorization(AppPages.View + AppPages.Issues).DisableAntiforgery();

// Files and voice notes of requests to main office (alter_40): only for the people of the request (the sender side and the receiver).
app.MapGet("/main-office-requests/files/{id:int}", async (int id, HttpContext context, MainOfficeRequestService requests, FileStore files) =>
{
    var f = await requests.FileAsync(id, UserIdOf(context));
    if (f is null) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var stream = await files.OpenReadAsync(f.FilePath, context.RequestAborted);
    if (stream is null) return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";   // a shared computer must not keep it for the next person
    return Results.File(stream, f.MimeType ?? files.ContentType(f.FilePath), enableRangeProcessing: f.IsVoice);
}).RequireAuthorization();

app.MapPost("/main-office-requests/{id:int}/voice", async (int id, HttpContext context, MainOfficeRequestService requests) =>
{
    if (context.Request.Headers["X-Erb-Voice"] != "1") return Results.BadRequest(new { error = "Missing header." });
    var userId = UserIdOf(context);
    var detail = await requests.GetAsync(id, userId);
    if (detail is null || !detail.MayReply)
        return Results.Json(new { error = "Only the people of this request can add voice notes, while it is not closed." }, statusCode: StatusCodes.Status403Forbidden);
    if (!context.Request.HasFormContentType) return Results.BadRequest(new { error = "Send the voice note as a form." });
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    var audio = form.Files.GetFile("audio");
    if (audio is null) return Results.BadRequest(new { error = "No voice note was sent." });
    if (audio.Length > IssueVoiceService.MaxBytes) return Results.BadRequest(new { error = "The voice note is larger than 1 MB." });
    using var buffer = new MemoryStream();
    await audio.CopyToAsync(buffer, context.RequestAborted);
    decimal.TryParse(form["seconds"], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var seconds);
    var (result, fileId) = await requests.AddVoiceAsync(id, buffer.ToArray(), form["type"].ToString() is { Length: > 0 } t ? t : audio.ContentType,
        seconds, form["text"], form["clientId"], userId);
    return result.Ok ? Results.Ok(new { id = fileId }) : Results.BadRequest(new { error = result.Error });
}).RequireAuthorization().DisableAntiforgery();

// The monthly DIP in Excel (alter_31): a frozen month, or the live data of a month marked "Draft – not frozen".
// Same access as the Monthly snapshots page; the documents of the live export are the ones the user may see on the tracker.
// A project whose team the user is not on (and without "See all projects", alter_34) gets 403.
app.MapGet("/activity-dip/{id:int}.xlsx", async (int id, HttpContext context, ActivitySnapshotService snapshots, ProjectScope scope,
                                                IDbContextFactory<ErbDbContext> factory) =>
{
    await using (var db = await factory.CreateDbContextAsync())
    {
        var projectId = await db.ActivitySnapshots.AsNoTracking().Where(s => s.SnapshotId == id).Select(s => (int?)s.ProjectId).FirstOrDefaultAsync();
        if (projectId is null) return Results.NotFound();
        if (!await scope.CanSeeAsync(UserIdOf(context), projectId.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    var view = await snapshots.GetAsync(id, UserIdOf(context));
    return view is null ? Results.NotFound() : Results.File(ActivityDipExcel.Build(view), ActivityDipExcel.ContentType, ActivityDipExcel.FileName(view));
}).RequireAuthorization(AppPages.View + AppPages.ActivitySnapshots);
app.MapGet("/activity-dip/live.xlsx", async (HttpContext context, ActivitySnapshotService snapshots, ProjectScope scope, int project, string? month) =>
{
    if (!await scope.CanSeeAsync(UserIdOf(context), project)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var first = DateOnly.TryParseExact(month ?? "", "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var m)
        ? m : DateOnly.FromDateTime(DateTime.Today);
    var view = await snapshots.BuildLiveAsync(project, first, UserIdOf(context));
    return view is null ? Results.NotFound() : Results.File(ActivityDipExcel.Build(view), ActivityDipExcel.ContentType, ActivityDipExcel.FileName(view));
}).RequireAuthorization(AppPages.View + AppPages.ActivitySnapshots);

// Empty Excel template for uploading budget lines (the button on /budget-lines/import); same access as the page (Edit on the master budget).
// ?format= builds it from a saved budget layout: its columns, in its order, with its headings.
app.MapGet("/budget-lines/import-template.xlsx", async (MasterDataService data, UnitService units, BudgetImportService importer, int? format) =>
{
    var saved = format is int id ? await importer.GetFormatAsync(id) : null;
    if (format is not null && saved is null) return Results.NotFound();
    var design = saved is null ? null : BudgetImportExcel.DesignOf(BudgetImportService.MapOf(saved));
    var fileName = saved is null ? "budget-lines-template.xlsx"
        : $"budget-template-{string.Concat(saved.FormatName.Trim().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-'))}.xlsx";
    return Results.File(BudgetImportExcel.Template(await data.GetExpenseAccountsAsync(), await data.GetLocationsAsync(), await units.GetAllAsync(), design),
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
})
    .RequireAuthorization(AppPages.Edit + AppPages.BudgetLines)
    .RequireAuthorization(LocationRules.MainOfficePolicy);

// Asset report as a CSV file (opens in Excel)
app.MapGet("/reports/assets.csv", async (HttpContext context, AssetService assets, string? status, int? categoryId, int? projectId, int? locationId, string? q) =>
{
    var bytes = await assets.BuildCsvAsync(new AssetFilter(status, categoryId, projectId, locationId, q), UserIdOf(context));
    return Results.File(bytes, "text/csv; charset=utf-8", $"assets-{DateTime.Now:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.AssetReport);

// Journal datasheet as a CSV file (the CSV button on /journalsheet); same roles as the page, and the same office limit
app.MapGet("/reports/journal-lines.csv", async (HttpContext context, JournalSheetService sheet, AccountingService accounting, string? view, string? status, string? type,
                                                DateOnly? fromDate, DateOnly? toDate, int? projectId, int? office, string? q) =>
{
    var baseCurrency = (await accounting.GetSettingsAsync())?.BaseCurrency.Trim() ?? "USD";
    var filter = new JeSheetFilter(status, type, fromDate, toDate, projectId, office ?? Offices.AllOffices, q, BudgetOnly: view == "budget");
    var bytes = await sheet.BuildCsvAsync(filter, baseCurrency, UserIdOf(context));
    return Results.File(bytes, "text/csv; charset=utf-8", $"journal-lines-{DateTime.Now:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.JournalSheet);

// Office expenses and branch cash as CSV; same roles as the pages. The service limits a branch user to the own office.
app.MapGet("/reports/office-expenses.csv", async (HttpContext context, OfficeReportService reports, DateOnly? fromDate, DateOnly? toDate,
                                                  int? projectId, int? office) =>
{
    var to = toDate ?? DateOnly.FromDateTime(DateTime.Today);
    var from = fromDate ?? new DateOnly(to.Year, 1, 1);
    var bytes = await reports.BuildExpenseCsvAsync(new ExpenseReportFilter(from, to, projectId, office ?? Offices.AllOffices), UserIdOf(context));
    return bytes is null ? Results.Forbid() : Results.File(bytes, "text/csv; charset=utf-8", $"office-expenses-{to:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.OfficeExpenses);

app.MapGet("/reports/branch-cash.csv", async (HttpContext context, OfficeReportService reports, DateOnly? fromDate, DateOnly? toDate, int? office) =>
{
    var to = toDate ?? DateOnly.FromDateTime(DateTime.Today);
    var from = fromDate ?? new DateOnly(to.Year, 1, 1);
    var bytes = await reports.BuildCashCsvAsync(new CashReportFilter(from, to, office ?? Offices.AllOffices), UserIdOf(context));
    return bytes is null ? Results.Forbid() : Results.File(bytes, "text/csv; charset=utf-8", $"branch-cash-{to:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.BranchCash);

// HR (alter_37). Employee files and signed timesheets: the services check that the user may open the employee's record.
app.MapGet("/hr-files/{id:int}", async (int id, HttpContext context, HrService hr, FileStore files) =>
{
    var path = await hr.FilePathAsync(id, UserIdOf(context));
    var stream = path is null ? null : await files.OpenReadAsync(path, context.RequestAborted);
    if (stream is null) return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(stream, files.ContentType(path!));
}).RequireAuthorization();
app.MapGet("/hr-timesheets/files/{id:int}", async (int id, HttpContext context, TimesheetService sheets, FileStore files) =>
{
    var file = await sheets.FileAsync(id, UserIdOf(context));
    var stream = file is null ? null : await files.OpenReadAsync(file.Value.Path, context.RequestAborted);
    if (stream is null) return Results.NotFound();
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(stream, files.ContentType(file!.Value.Path));
}).RequireAuthorization(AppPages.View + AppPages.HrTimesheets);
app.MapGet("/hr-timesheets/print/{id:guid}", (Guid id, HttpContext context, PrintJobs jobs) =>
{
    if (jobs.Get(id, UserIdOf(context)) is not { } pdf) return Results.NotFound("This PDF is no longer kept. Go back to Timesheet files and prepare it again.");
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(pdf, "application/pdf");
}).RequireAuthorization(AppPages.View + AppPages.HrTimesheets);
app.MapGet("/hr/reports/leave.csv", async (HttpContext context, HrService hr, int? year, int? office) =>
{
    var y = year ?? DateTime.Today.Year;
    return Results.File(await hr.LeaveCsvAsync(y, office, UserIdOf(context)), "text/csv; charset=utf-8", $"leave-{y}.csv");
}).RequireAuthorization(AppPages.View + AppPages.HrReports);
app.MapGet("/hr/reports/headcount.csv", async (HttpContext context, HrService hr, int? office) =>
    Results.File(await hr.HeadcountCsvAsync(office, UserIdOf(context)), "text/csv; charset=utf-8", $"employees-{DateTime.Now:yyyyMMdd}.csv"))
    .RequireAuthorization(AppPages.View + AppPages.HrReports);
app.MapGet("/hr/project-costs.csv", async (HttpContext context, SalaryChargeService salaries, int year, int month, int? projectId) =>
    year is < 2000 or > 2100 || month is < 1 or > 12 ? Results.NotFound()
        : Results.File(await salaries.SummaryCsvAsync(year, month, projectId, UserIdOf(context)), "text/csv; charset=utf-8", $"salary-costs-{year}-{month:00}.csv"))
    .RequireAuthorization(AppPages.View + AppPages.HrProjectCosts);

// Payroll reports as Excel (alter_41): one report, or all of them without "kind". The service checks the ticks again.
app.MapGet("/hr/payroll/reports.xlsx", async (HttpContext context, PayrollReportService reports, int year, int month, string? kind) =>
{
    if (year is < 2000 or > 2100 || month is < 1 or > 12) return Results.NotFound();
    if (await reports.ExcelAsync(kind, new DateOnly(year, month, 1), UserIdOf(context)) is not { } file) return Results.NotFound();
    context.Response.Headers.CacheControl = "private, no-store";
    return Results.File(file.Bytes, PayrollReportService.ContentType, file.FileName);
}).RequireAuthorization(AppPages.View + AppPages.HrPayroll);

// Budget report as a CSV file (the CSV button on /reports/budget)
app.MapGet("/reports/budget.csv", async (HttpContext context, BudgetReportService reports, int? projectId, DateOnly? fromDate, DateOnly? toDate) =>
{
    var to = toDate ?? DateOnly.FromDateTime(DateTime.Today);
    var from = fromDate ?? new DateOnly(to.Year, 1, 1);
    var bytes = await reports.BuildCsvAsync(new BudgetReportFilter(projectId, from, to), UserIdOf(context));
    return Results.File(bytes, "text/csv; charset=utf-8", $"budget-report-{DateTime.Now:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.BudgetReport);

// Budget transactions as a CSV file; same roles as the page, and the service limits a branch user to the own office
app.MapGet("/reports/budget-transactions.csv", async (HttpContext context, BudgetTransactionService reports, int? projectId, int? office, string? type,
                                                      string? state, int? year, int? quarter, DateOnly? fromDate, DateOnly? toDate, string? q, bool? hideEmpty) =>
{
    var filter = new BudgetTxFilter(projectId, office ?? Offices.AllOffices, type, state, year, quarter, fromDate, toDate, q, hideEmpty ?? false);
    var bytes = await reports.BuildCsvAsync(filter, UserIdOf(context), $"{context.Request.Scheme}://{context.Request.Host}{context.Request.PathBase}");
    return bytes is null ? Results.Forbid() : Results.File(bytes, "text/csv; charset=utf-8", $"budget-transactions-{DateTime.Now:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.BudgetTransactions);

// Finance reports as CSV (the CSV button on /reports/finance): report = tb, ie, bs, gl or cash; same roles as the page
app.MapGet("/reports/finance.csv", async (FinanceReportService finance, string? report, DateOnly? fromDate, DateOnly? toDate,
                                          int? accountId, int? projectId, bool? all) =>
{
    var to = toDate ?? DateOnly.FromDateTime(DateTime.Today);
    var from = fromDate ?? new DateOnly(to.Year, 1, 1);
    var kind = report is "tb" or "ie" or "bs" or "gl" or "cash" ? report : "tb";
    var data = await finance.LoadAsync(new FinFilter(from, to));
    var bytes = FinanceReportService.Csv(kind, data, accountId, all ?? false, projectId);
    return Results.File(bytes, "text/csv; charset=utf-8", $"{kind}-{to:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.FinanceReports).RequireAuthorization(LocationRules.MainOfficePolicy);

// Stock report as CSV (the CSV button on /reports/stock): kind = summary, card, expiry, low or project; same roles as the page
app.MapGet("/reports/stock.csv", async (HttpContext context, StockService stock, string? kind, DateOnly? fromDate, DateOnly? toDate, int? locationId,
                                        string? category, int? itemId, int? expiryDays) =>
{
    var to = toDate ?? DateOnly.FromDateTime(DateTime.Today);
    var from = fromDate ?? new DateOnly(to.Year, to.Month, 1);
    var cat = category is StockCategories.Drug or StockCategories.NonMedical ? category : null;
    var k = kind is "summary" or "card" or "expiry" or "low" or "project" ? kind : "summary";
    var bytes = await stock.BuildCsvAsync(k, new StockReportFilter(from, to, locationId, cat, itemId, Math.Clamp(expiryDays ?? 90, 0, 3650)), UserIdOf(context));
    return Results.File(bytes, "text/csv; charset=utf-8", $"stock-{k}-{to:yyyyMMdd}.csv");
}).RequireAuthorization(AppPages.View + AppPages.StockReport);

await DbSeeder.SeedAsync(app.Services, app.Configuration, app.Logger);

// Sample data only: "dotnet run -- --sample-payments [directCount] [poCount]" takes approved requests through
// purchase, receipt, payment and posting, then exits without starting the web server. See Tools/SamplePaymentsRunner.cs.
if (args.Length > 0 && args[0] == "--sample-payments")
{
    await ErbWeb.Tools.SamplePaymentsRunner.RunAsync(app.Services, args, app.Logger);
    return;
}

// Demo data only: "dotnet run -- --sample-demo" adds a year of transactions to the UNICEF, WFP and UNESCO projects of
// Database/ERB6_04_demo_donors_budget.sql, then exits. Runs only when there are no vouchers or journal entries yet. See Tools/SampleDemoRunner.cs.
if (args.Length > 0 && args[0] == "--sample-demo")
{
    await ErbWeb.Tools.SampleDemoRunner.RunAsync(app.Services, app.Logger);
    return;
}

// Sample data only: "dotnet run -- --sample-stock" adds stock items, receipts, adjustments and stock issue requests
// in every state, then exits. Runs only when there are no stock items yet. See Tools/SampleStockRunner.cs.
if (args.Length > 0 && args[0] == "--sample-stock")
{
    await ErbWeb.Tools.SampleStockRunner.RunAsync(app.Services, app.Logger);
    return;
}

// Upgrade scripts that were not run yet are listed at the top of every page (see MainLayout.razor). The check never stops the app.
try
{
    await using var schemaDb = await app.Services.GetRequiredService<IDbContextFactory<ErbDbContext>>().CreateDbContextAsync();
    app.Services.GetRequiredService<SchemaStatus>().Missing = await SchemaCheck.MissingScriptsAsync(schemaDb);
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "The check for missing upgrade scripts failed.");
}

app.Run();

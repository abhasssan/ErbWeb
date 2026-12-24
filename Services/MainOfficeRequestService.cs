using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// Requests to main office (alter_40).
//   Who sends:    a project manager on the project team (with the Edit tick of "Main office requests"), or the System
//                 Administrator as a backup ("Sent by administrator"). Never the employee who raised an issue, nor a supervisor.
//   What is sent: a NEW text written by the sender. Nothing is copied from an issue (no text, comments, files or names).
//   Who receives: an active user whose role has the tick "Main office requests: receive".
//   Who sees:     the sender, the project managers of the project, the administrator and the receiver. The issue a request came from
//                 (SourceIssueId) is shown only to the project managers of the project and the administrator; the receiver can never
//                 open that issue (IssueService hides it from them).
// Every change is written to the audit log; notices go both ways (DocType 'MR' in WorkflowNotices).
// Nothing here touches purchasing, budgets, vouchers, journals or accounts.

public static class RequestTexts
{
    public static readonly string[] Priorities = ["Normal", "Urgent"];
    public static readonly string[] Statuses = ["Open", "Answered", "Closed", "Reopened"];
    public static bool IsOpen(string status) => status is "Open" or "Reopened";
    public const string Reminder = "Write in your own words. Don't include the employee's name or personal details unless necessary. The employee's issue is not shared.";
    public static string StatusCss(string s) => "iss-st " + s.ToLowerInvariant();
    public static string KindLabel(string k) => k switch
    {
        "Answer" => "Answer", "Reassign" => "Reassigned", "Close" => "Closed", "Reopen" => "Reopened", _ => "Reply"
    };
}

public sealed record RequestPerson(int UserId, string Name, string Role);

public sealed record RequestRow(MainOfficeRequest Request, string ProjectCode, string ProjectName, string SentByName, string RecipientName,
                                bool Overdue, bool IMayAct, string? SourceIssueNumber);

public sealed record RequestMessageView(MainOfficeRequestMessage Message, string Who, string? ToName);

public sealed record RequestNew(int ProjectId, int? SourceIssueId, string Title, string Problem, string Needed, string Priority,
                                DateOnly? NeededBy, int RecipientId);

public sealed class RequestDetail
{
    public MainOfficeRequest Request { get; init; } = null!;
    public Project Project { get; init; } = null!;
    public string SentByName { get; init; } = "";
    public string RecipientName { get; init; } = "";
    public string? ClosedByName { get; init; }
    /// <summary>The issue it came from: only for the project managers of the project and the administrator.</summary>
    public int? SourceIssueId { get; init; }
    public string? SourceIssueNumber { get; init; }
    public List<RequestMessageView> Messages { get; init; } = new();
    public List<MainOfficeRequestFile> Files { get; init; } = new();
    public IEnumerable<MainOfficeRequestFile> Documents(int? messageId) => Files.Where(f => !f.IsVoice && f.MessageId == messageId);
    public IEnumerable<MainOfficeRequestFile> Voices(int? messageId) => Files.Where(f => f.IsVoice && f.MessageId == messageId);
    /// <summary>The people the request can be given to (reassign).</summary>
    public List<RequestPerson> Receivers { get; init; } = new();
    public bool Overdue { get; init; }

    public bool IsAdmin { get; init; }
    /// <summary>The sender, a project manager of the project, or the administrator.</summary>
    public bool IsSenderSide { get; init; }
    public bool IsRecipient { get; init; }

    private string Status => Request.Status;
    public bool MayReply => Status != "Closed" && (IsSenderSide || IsRecipient);
    public bool MayAnswer => IsRecipient && RequestTexts.IsOpen(Status);
    public bool MayClose => IsSenderSide && Status != "Closed";
    public bool MayReopen => IsSenderSide && Status is "Answered" or "Closed";
    public bool MayReassign => (IsRecipient || IsAdmin) && Status != "Closed";
}

public sealed class MainOfficeRequestService(IDbContextFactory<ErbDbContext> factory, PageAccess pages, FileStore files)
{
    public const string NoticeType = "MR";
    public const int MaxTitleLength = 200;
    public const int MaxTextLength = 4000;
    public const int MaxFiles = 10;
    public const int MaxVoices = 50;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    private static bool MissingTable(SqlException ex) => ex.Number is 208 or 207;
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string Short(string s) => s.Length > 120 ? s[..119] + "…" : s;

    /// <summary>alter_40 was run.</summary>
    public async Task<bool> ReadyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Database.SqlQueryRaw<int>("SELECT CASE WHEN OBJECT_ID(N'dbo.MainOfficeRequests', N'U') IS NULL THEN 0 ELSE 1 END AS Value").SingleAsync() == 1;
    }

    // ============================================================ who

    private static Task<bool> IsAdminAsync(ErbDbContext db, int userId) =>
        db.Users.AnyAsync(u => u.UserId == userId && u.IsActive && u.Role.RoleName == AppPages.AdminRole);

    /// <summary>The active project managers on the project team (by role).</summary>
    private static Task<List<int>> ManagersAsync(ErbDbContext db, int projectId) =>
        (from m in db.ProjectTeamMembers
         join u in db.Users on m.UserId equals u.UserId
         join r in db.Roles on u.RoleId equals r.RoleId
         where m.ProjectId == projectId && m.IsActive && u.IsActive && r.RoleName == "Project Manager"
         select u.UserId).Distinct().ToListAsync();

    /// <summary>May send a request for this project: the administrator, or a project manager on its team with the Edit tick.</summary>
    private async Task<Result> SendBlockedAsync(ErbDbContext db, int projectId, int userId)
    {
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
        if (project is null) return Result.Fail("Choose the project.");
        if (ActivityTrackingService.HasEnded(project)) return Result.Fail($"This project ended on {project.EndDate:dd MMM yyyy}.");
        if (await IsAdminAsync(db, userId)) return Result.Success();
        if (!(await ManagersAsync(db, projectId)).Contains(userId))
            return Result.Fail("Only a project manager of this project (or the administrator) can send a request to main office.");
        if (await pages.EditBlockedAsync(userId, AppPages.MainOfficeRequests) is { } blocked) return blocked;
        return Result.Success();
    }

    public async Task<bool> MaySendAsync(int projectId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return (await SendBlockedAsync(db, projectId, userId)).Ok;
    }

    /// <summary>The projects the user may send requests for: where they are a project manager on the team (all for the administrator).</summary>
    public async Task<List<Project>> ProjectsToSendAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var admin = await IsAdminAsync(db, userId);
        if (!admin && await pages.EditBlockedAsync(userId, AppPages.MainOfficeRequests) is not null) return new();
        var q = db.Projects.AsNoTracking();
        if (!admin)
        {
            var ids = await (from m in db.ProjectTeamMembers
                             join u in db.Users on m.UserId equals u.UserId
                             join r in db.Roles on u.RoleId equals r.RoleId
                             where m.UserId == userId && m.IsActive && r.RoleName == "Project Manager"
                             select m.ProjectId).Distinct().ToListAsync();
            q = q.Where(p => ids.Contains(p.ProjectId));
        }
        var list = await q.OrderBy(p => p.ProjectCode).ToListAsync();
        return list.Where(p => !ActivityTrackingService.HasEnded(p)).ToList();
    }

    /// <summary>The users who may receive requests: active, their role has "Main office requests: receive".</summary>
    public async Task<List<RequestPerson>> ReceiversAsync(int? except = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await ReceiversAsync(db, except);
    }

    private static async Task<List<RequestPerson>> ReceiversAsync(ErbDbContext db, int? except)
    {
        try
        {
            return await (from u in db.Users
                          join r in db.Roles on u.RoleId equals r.RoleId
                          where u.IsActive && u.UserId != except
                                && db.RolePageAccesses.Any(a => a.RoleId == u.RoleId && a.PageKey == AppPages.MainOfficeReceive)
                          orderby u.FullName
                          select new RequestPerson(u.UserId, u.FullName, r.RoleName)).ToListAsync();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    private sealed record Who(bool Admin, bool Manager, bool SenderSide, bool Recipient)
    {
        public bool MaySee => SenderSide || Recipient;
        public bool SeesSource => Admin || Manager;
    }

    private static async Task<Who> WhoAsync(ErbDbContext db, MainOfficeRequest r, int userId)
    {
        var admin = await IsAdminAsync(db, userId);
        var manager = (await ManagersAsync(db, r.ProjectId)).Contains(userId);
        return new Who(admin, manager, admin || manager || r.SentById == userId, r.RecipientId == userId);
    }

    // ============================================================ notices and history

    private static async Task NotifyAsync(ErbDbContext db, MainOfficeRequest r, string message, int actorId, IEnumerable<int> people)
    {
        var text = $"{r.RequestNumber}: {message}";
        if (text.Length > 500) text = text[..499] + "…";
        var now = DateTime.Now;
        foreach (var userId in people.Where(p => p != actorId).Distinct().ToList())
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO dbo.WorkflowNotices (UserId, InstanceId, DocType, DocumentId, Message, CreatedAt)
                VALUES ({0}, NULL, {1}, {2}, {3}, {4});
                """, userId, NoticeType, r.RequestId, text, now);
    }

    /// <summary>The sender side to tell: the sender, and the project managers of the project too when the administrator sent it.</summary>
    private static async Task<List<int>> SenderSideAsync(ErbDbContext db, MainOfficeRequest r)
    {
        var people = new List<int> { r.SentById };
        if (r.SentByAdmin) people.AddRange(await ManagersAsync(db, r.ProjectId));
        return people;
    }

    private static void Audit(ErbDbContext db, MainOfficeRequest r, string action, string? before, string? after, int actorId) =>
        db.AuditLogs.Add(new AuditLog
        {
            TableName = "MainOfficeRequests", RecordId = r.RequestId, Action = action, OldValue = before, NewValue = after,
            ChangedById = actorId, ChangedAt = DateTime.Now
        });

    private static async Task<string> NameAsync(ErbDbContext db, int userId) =>
        await db.Users.AsNoTracking().Where(u => u.UserId == userId).Select(u => u.FullName).FirstOrDefaultAsync() ?? "?";

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"MOR-{year}-";
        var numbers = await db.MainOfficeRequests.AsNoTracking().Where(r => r.RequestNumber.StartsWith(prefix)).Select(r => r.RequestNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    // ============================================================ reading

    /// <summary>Requests the user sent (or may act on as a project manager of the project / the administrator), received, or all of these.</summary>
    public async Task<List<RequestRow>> ListAsync(int userId, string tab)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var admin = await IsAdminAsync(db, userId);
            var managed = await (from m in db.ProjectTeamMembers
                                 join u in db.Users on m.UserId equals u.UserId
                                 join r in db.Roles on u.RoleId equals r.RoleId
                                 where m.UserId == userId && m.IsActive && u.IsActive && r.RoleName == "Project Manager"
                                 select m.ProjectId).Distinct().ToListAsync();
            var q = db.MainOfficeRequests.AsNoTracking();
            q = tab switch
            {
                "Sent" => q.Where(r => r.SentById == userId || managed.Contains(r.ProjectId) || (admin && r.SentByAdmin)),
                "Received" => q.Where(r => r.RecipientId == userId),
                _ => admin ? q : q.Where(r => r.SentById == userId || managed.Contains(r.ProjectId) || r.RecipientId == userId)
            };
            var rows = await q.OrderByDescending(r => r.RequestId).Take(1000).ToListAsync();
            if (rows.Count == 0) return new();
            var projectIds = rows.Select(r => r.ProjectId).Distinct().ToList();
            var projects = await db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.ProjectId))
                .ToDictionaryAsync(p => p.ProjectId, p => new { p.ProjectCode, p.ProjectName });
            var userIds = rows.SelectMany(r => new[] { r.SentById, r.RecipientId }).Distinct().ToList();
            var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
            var issueIds = rows.Where(r => r.SourceIssueId != null && (admin || managed.Contains(r.ProjectId))).Select(r => r.SourceIssueId!.Value).Distinct().ToList();
            var issueNumbers = await db.ActivityIssues.AsNoTracking().Where(i => issueIds.Contains(i.IssueId)).ToDictionaryAsync(i => i.IssueId, i => i.IssueNumber);
            var today = Today;
            return rows.Select(r =>
            {
                var p = projects.GetValueOrDefault(r.ProjectId);
                var seesSource = admin || managed.Contains(r.ProjectId);
                var mayAct = r.RecipientId == userId ? RequestTexts.IsOpen(r.Status) : r.Status == "Answered";
                return new RequestRow(r, p?.ProjectCode.Trim() ?? "", p?.ProjectName ?? "", names.GetValueOrDefault(r.SentById, "?"),
                    names.GetValueOrDefault(r.RecipientId, "?"), RequestTexts.IsOpen(r.Status) && r.NeededBy < today, mayAct,
                    seesSource && r.SourceIssueId is int s ? issueNumbers.GetValueOrDefault(s) : null);
            }).OrderByDescending(x => x.Overdue).ThenByDescending(x => x.Request.Priority == "Urgent" && RequestTexts.IsOpen(x.Request.Status))
              .ThenByDescending(x => x.Request.RequestId).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    /// <summary>How many requests wait for the user to answer (the menu count).</summary>
    public async Task<int> WaitingCountAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try { return await db.MainOfficeRequests.CountAsync(r => r.RecipientId == userId && (r.Status == "Open" || r.Status == "Reopened")); }
        catch (SqlException ex) when (MissingTable(ex)) { return 0; }
    }

    /// <summary>A request, or null when it does not exist or the user is not one of its people.</summary>
    public async Task<RequestDetail?> GetAsync(int requestId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        MainOfficeRequest? r;
        try { r = await db.MainOfficeRequests.AsNoTracking().FirstOrDefaultAsync(x => x.RequestId == requestId); }
        catch (SqlException ex) when (MissingTable(ex)) { return null; }
        if (r is null) return null;
        var who = await WhoAsync(db, r, userId);
        if (!who.MaySee) return null;
        var messages = await (from m in db.MainOfficeRequestMessages.AsNoTracking()
                              join u in db.Users on m.UserId equals u.UserId
                              join t in db.Users on m.ToUserId equals t.UserId into ts
                              from t in ts.DefaultIfEmpty()
                              where m.RequestId == requestId
                              orderby m.CreatedAt, m.MessageId
                              select new RequestMessageView(m, u.FullName, t == null ? null : t.FullName)).ToListAsync();
        string? sourceNumber = null;
        if (who.SeesSource && r.SourceIssueId is int sid)
            sourceNumber = await db.ActivityIssues.AsNoTracking().Where(i => i.IssueId == sid).Select(i => i.IssueNumber).FirstOrDefaultAsync();
        return new RequestDetail
        {
            Request = r,
            Project = await db.Projects.AsNoTracking().FirstAsync(p => p.ProjectId == r.ProjectId),
            SentByName = await NameAsync(db, r.SentById),
            RecipientName = await NameAsync(db, r.RecipientId),
            ClosedByName = r.ClosedById is int c ? await NameAsync(db, c) : null,
            SourceIssueId = who.SeesSource ? r.SourceIssueId : null,
            SourceIssueNumber = sourceNumber,
            Messages = messages,
            Files = await db.MainOfficeRequestFiles.AsNoTracking().Where(f => f.RequestId == requestId).OrderBy(f => f.FileId).ToListAsync(),
            Receivers = who.Recipient || who.Admin ? await ReceiversAsync(db, r.RecipientId) : new(),
            Overdue = RequestTexts.IsOpen(r.Status) && r.NeededBy < Today,
            IsAdmin = who.Admin,
            IsSenderSide = who.SenderSide,
            IsRecipient = who.Recipient
        };
    }

    /// <summary>The requests made from an issue: only for the project managers of its project and the administrator.</summary>
    public async Task<List<RequestRow>> ForIssueAsync(int issueId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var projectId = await db.ActivityIssues.AsNoTracking().Where(i => i.IssueId == issueId).Select(i => (int?)i.ProjectId).FirstOrDefaultAsync();
            if (projectId is not int p) return new();
            if (!await IsAdminAsync(db, userId) && !(await ManagersAsync(db, p)).Contains(userId)) return new();
            var rows = await db.MainOfficeRequests.AsNoTracking().Where(r => r.SourceIssueId == issueId).OrderBy(r => r.RequestId).ToListAsync();
            var userIds = rows.SelectMany(r => new[] { r.SentById, r.RecipientId }).Distinct().ToList();
            var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
            var today = Today;
            return rows.Select(r => new RequestRow(r, "", "", names.GetValueOrDefault(r.SentById, "?"), names.GetValueOrDefault(r.RecipientId, "?"),
                RequestTexts.IsOpen(r.Status) && r.NeededBy < today, false, null)).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    // ============================================================ sending

    public async Task<(Result Result, int RequestId)> SendAsync(RequestNew n, IReadOnlyList<IBrowserFile> attach, int userId)
    {
        var title = Clean(n.Title);
        if (title is null) return (Result.Fail("Give the request a short title."), 0);
        if (title.Length > MaxTitleLength) return (Result.Fail($"The title can have at most {MaxTitleLength} characters."), 0);
        var problem = Clean(n.Problem);
        if (problem is null) return (Result.Fail("Describe the problem."), 0);
        var needed = Clean(n.Needed);
        if (needed is null) return (Result.Fail("Write what is needed from main office."), 0);
        if (problem.Length > MaxTextLength || needed.Length > MaxTextLength) return (Result.Fail($"A text can have at most {MaxTextLength} characters."), 0);
        if (!RequestTexts.Priorities.Contains(n.Priority)) return (Result.Fail("Choose the priority."), 0);
        if (n.NeededBy is DateOnly d && d < Today) return (Result.Fail("The needed-by date cannot be in the past."), 0);
        if (attach.Count > MaxFiles) return (Result.Fail($"At most {MaxFiles} files can be attached."), 0);

        await using var db = await factory.CreateDbContextAsync();
        if (await SendBlockedAsync(db, n.ProjectId, userId) is { Ok: false } blocked) return (blocked, 0);
        if (n.SourceIssueId is int sid && !await db.ActivityIssues.AnyAsync(i => i.IssueId == sid && i.ProjectId == n.ProjectId))
            return (Result.Fail("The issue is not one of this project."), 0);
        var receivers = await ReceiversAsync(db, userId);
        if (receivers.All(p => p.UserId != n.RecipientId)) return (Result.Fail("Choose who receives the request (a main office person)."), 0);

        var admin = await IsAdminAsync(db, userId);
        var request = new MainOfficeRequest
        {
            ProjectId = n.ProjectId, SourceIssueId = n.SourceIssueId, Title = title, Problem = problem, Needed = needed, Priority = n.Priority,
            NeededBy = n.NeededBy, Status = "Open", SentById = userId, SentByAdmin = admin && !(await ManagersAsync(db, n.ProjectId)).Contains(userId),
            SentAt = DateTime.Now, RecipientId = n.RecipientId
        };
        await using var tx = await db.Database.BeginTransactionAsync();
        request.RequestNumber = await NextNumberAsync(db, DateTime.Now.Year);
        db.MainOfficeRequests.Add(request);
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        var sender = await NameAsync(db, userId);
        var to = receivers.First(p => p.UserId == n.RecipientId).Name;
        Audit(db, request, "Send", null,
            $"{request.Priority}: {title} | to {to}" + (request.SentByAdmin ? " | sent by administrator" : "")
            + (request.NeededBy is { } nb ? $" | needed by {nb:yyyy-MM-dd}" : "") + (request.SourceIssueId is { } s ? $" | from issue {s}" : ""), userId);
        await NotifyAsync(db, request, $"{sender} sent you a request{(request.Priority == "Urgent" ? " (urgent)" : "")}: \"{title}\".", userId, [n.RecipientId]);
        if (request.SentByAdmin)
            await NotifyAsync(db, request, $"The administrator sent \"{title}\" to {to} for your project.", userId, await ManagersAsync(db, n.ProjectId));
        saved = await db.TrySaveAsync();
        if (!saved.Ok) return (saved, 0);
        await tx.CommitAsync();

        foreach (var f in attach)
        {
            var r = await SaveFileAsync(request.RequestId, null, f, userId);
            if (!r.Ok) return (Result.Fail($"The request was sent, but a file was not saved: {r.Error}"), request.RequestId);
        }
        return (Result.Success(), request.RequestId);
    }

    // ============================================================ acting

    private sealed record Ctx(ErbDbContext Db, MainOfficeRequest Request, Who Who, int UserId);

    private async Task<Result> ActAsync(int requestId, byte[] rowVersion, int userId, Func<Ctx, Task<Result>> action)
    {
        await using var db = await factory.CreateDbContextAsync();
        var r = await db.MainOfficeRequests.FirstOrDefaultAsync(x => x.RequestId == requestId);
        if (r is null) return Result.Fail("This request no longer exists.");
        var who = await WhoAsync(db, r, userId);
        if (!who.MaySee) return Result.Fail("This request is not one you may open.");
        if (!r.RowVersion.SequenceEqual(rowVersion)) return Result.Fail("Someone changed this request meanwhile. Reload the page and try again.");
        db.Entry(r).Property(x => x.RowVersion).OriginalValue = rowVersion;
        await using var tx = await db.Database.BeginTransactionAsync();
        var result = await action(new Ctx(db, r, who, userId));
        if (!result.Ok) return result;
        db.Entry(r).State = EntityState.Modified;   // a reply alone also changes the row version, so two people do not cross
        var saved = await db.TrySaveAsync();
        if (!saved.Ok) return saved;
        await tx.CommitAsync();
        return Result.Success();
    }

    private static MainOfficeRequestMessage Message(MainOfficeRequest r, int userId, string kind, string body, int? to = null, int? from = null) =>
        new() { RequestId = r.RequestId, UserId = userId, Kind = kind, Body = body.Length > MaxTextLength ? body[..MaxTextLength] : body, ToUserId = to, FromUserId = from, CreatedAt = DateTime.Now };

    /// <summary>A reply from either side; the receiver's reply can be the answer (the request becomes Answered).</summary>
    public async Task<(Result Result, int MessageId)> ReplyAsync(int requestId, string? body, bool answer, IReadOnlyList<IBrowserFile> attach, byte[] rowVersion, int userId)
    {
        var text = Clean(body);
        if (text is null) return (Result.Fail(answer ? "Write the answer." : "Write the reply."), 0);
        if (text.Length > MaxTextLength) return (Result.Fail($"A reply can have at most {MaxTextLength} characters."), 0);
        if (attach.Count > MaxFiles) return (Result.Fail($"At most {MaxFiles} files can be attached."), 0);
        MainOfficeRequestMessage? m = null;
        var result = await ActAsync(requestId, rowVersion, userId, async c =>
        {
            var r = c.Request;
            if (r.Status == "Closed") return Result.Fail("This request is closed. Reopen it first.");
            if (answer && !c.Who.Recipient) return Result.Fail("Only the person who received the request can answer it.");
            if (answer && !RequestTexts.IsOpen(r.Status)) return Result.Fail("This request is already answered.");
            m = Message(r, c.UserId, answer ? "Answer" : "Reply", text);
            c.Db.MainOfficeRequestMessages.Add(m);
            var name = await NameAsync(c.Db, c.UserId);
            if (answer)
            {
                Audit(c.Db, r, "Answer", r.Status, "Answered | " + Short(text), c.UserId);
                r.Status = "Answered";
                r.AnsweredAt = DateTime.Now;
            }
            else Audit(c.Db, r, "Reply", null, Short(text), c.UserId);
            var people = c.Who.Recipient && !c.Who.SenderSide ? await SenderSideAsync(c.Db, r) : [r.RecipientId];
            if (c.Who.Recipient && c.Who.SenderSide) people = [.. await SenderSideAsync(c.Db, r), r.RecipientId];
            await NotifyAsync(c.Db, r, answer ? $"{name} answered \"{r.Title}\": {Short(text)}" : $"{name} replied on \"{r.Title}\": {Short(text)}", c.UserId, people);
            return Result.Success();
        });
        if (!result.Ok || m is null) return (result, 0);
        foreach (var f in attach)
        {
            var r = await SaveFileAsync(requestId, m.MessageId, f, userId);
            if (!r.Ok) return (Result.Fail($"The reply was saved, but a file was not: {r.Error}"), m.MessageId);
        }
        return (Result.Success(), m.MessageId);
    }

    /// <summary>The sender side closes the request (with an optional note).</summary>
    public Task<Result> CloseAsync(int requestId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(requestId, rowVersion, userId, async c =>
        {
            var r = c.Request;
            if (!c.Who.SenderSide) return Result.Fail("Only the sender, a project manager of the project or the administrator can close the request.");
            if (r.Status == "Closed") return Result.Fail("This request is already closed.");
            var text = Clean(note) ?? "Closed.";
            Audit(c.Db, r, "Close", r.Status, "Closed | " + Short(text), c.UserId);
            r.Status = "Closed";
            r.ClosedAt = DateTime.Now;
            r.ClosedById = c.UserId;
            c.Db.MainOfficeRequestMessages.Add(Message(r, c.UserId, "Close", text));
            await NotifyAsync(c.Db, r, $"{await NameAsync(c.Db, c.UserId)} closed \"{r.Title}\".", c.UserId, [r.RecipientId, .. await SenderSideAsync(c.Db, r)]);
            return Result.Success();
        });

    /// <summary>The sender side reopens an answered or closed request, with a reason.</summary>
    public Task<Result> ReopenAsync(int requestId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(requestId, rowVersion, userId, async c =>
        {
            var r = c.Request;
            if (!c.Who.SenderSide) return Result.Fail("Only the sender, a project manager of the project or the administrator can reopen the request.");
            if (r.Status is not ("Answered" or "Closed")) return Result.Fail("Only an answered or closed request can be reopened.");
            var text = Clean(note);
            if (text is null) return Result.Fail("Write why the request is reopened.");
            Audit(c.Db, r, "Reopen", r.Status, "Reopened | " + Short(text), c.UserId);
            r.Status = "Reopened";
            r.ClosedAt = null;
            r.ClosedById = null;
            c.Db.MainOfficeRequestMessages.Add(Message(r, c.UserId, "Reopen", text));
            await NotifyAsync(c.Db, r, $"{await NameAsync(c.Db, c.UserId)} reopened \"{r.Title}\": {Short(text)}", c.UserId, [r.RecipientId]);
            return Result.Success();
        });

    /// <summary>The receiver (or the administrator) gives the request to another main office person, with a note.</summary>
    public Task<Result> ReassignAsync(int requestId, int newRecipientId, string? note, byte[] rowVersion, int userId) =>
        ActAsync(requestId, rowVersion, userId, async c =>
        {
            var r = c.Request;
            if (!c.Who.Recipient && !c.Who.Admin) return Result.Fail("Only the person who received the request (or the administrator) can give it to someone else.");
            if (r.Status == "Closed") return Result.Fail("This request is closed.");
            if (newRecipientId == r.RecipientId) return Result.Fail("This person already has the request.");
            if ((await ReceiversAsync(c.Db, null)).All(p => p.UserId != newRecipientId)) return Result.Fail("Choose a main office person who can receive requests.");
            var text = Clean(note);
            if (text is null) return Result.Fail("Write why you give the request to someone else.");
            var fromName = await NameAsync(c.Db, r.RecipientId);
            var toName = await NameAsync(c.Db, newRecipientId);
            Audit(c.Db, r, "Reassign", $"to {fromName}", $"to {toName} | {Short(text)}", c.UserId);
            var previous = r.RecipientId;
            r.RecipientId = newRecipientId;
            if (r.Status == "Answered") r.Status = "Reopened";
            c.Db.MainOfficeRequestMessages.Add(Message(r, c.UserId, "Reassign", $"Gave the request to {toName} (it was with {fromName}). {text}", newRecipientId, previous));
            var by = await NameAsync(c.Db, c.UserId);
            await NotifyAsync(c.Db, r, $"{by} gave you the request \"{r.Title}\": {Short(text)}", c.UserId, [newRecipientId]);
            await NotifyAsync(c.Db, r, $"{by} gave \"{r.Title}\" to {toName}.", c.UserId, [previous, .. await SenderSideAsync(c.Db, r)]);
            return Result.Success();
        });

    // ============================================================ files and voice notes

    private async Task<Result> SaveFileAsync(int requestId, int? messageId, IBrowserFile file, int userId)
    {
        var (saved, path) = await files.SaveAsync($"main-office-requests/{requestId}", file);
        if (!saved.Ok) return saved;
        await using var db = await factory.CreateDbContextAsync();
        var name = Path.GetFileName(file.Name);
        db.MainOfficeRequestFiles.Add(new MainOfficeRequestFile
        {
            RequestId = requestId, MessageId = messageId, Kind = "File", FileName = name.Length > 260 ? name[^260..] : name, FilePath = path!,
            SizeBytes = (int)Math.Min(int.MaxValue, file.Size), UploadedById = userId, UploadedAt = DateTime.Now
        });
        var result = await db.TrySaveAsync();
        if (!result.Ok) await files.DeleteAsync(path!);
        return result;
    }

    /// <summary>Adds files to an open request (either side).</summary>
    public async Task<Result> AddFilesAsync(int requestId, IReadOnlyList<IBrowserFile> attach, int userId)
    {
        var d = await GetAsync(requestId, userId);
        if (d is null || !d.MayReply) return Result.Fail("Only the people of this request can add files, while it is not closed.");
        if (d.Files.Count(f => !f.IsVoice) + attach.Count > MaxFiles * 5) return Result.Fail("This request has too many files.");
        foreach (var f in attach)
        {
            var r = await SaveFileAsync(requestId, null, f, userId);
            if (!r.Ok) return r;
        }
        return Result.Success();
    }

    /// <summary>A voice note (sent by wwwroot/js/voice-notes.js): a reply of its own ("Voice note (m:ss)" or its text).</summary>
    public async Task<(Result Result, int FileId)> AddVoiceAsync(int requestId, byte[] bytes, string? mimeType, decimal clientSeconds, string? text,
                                                                 string? clientId, int userId)
    {
        var d = await GetAsync(requestId, userId);
        if (d is null) return (Result.Fail("This request does not exist, or it is not one you may open."), 0);
        if (!d.MayReply) return (Result.Fail("This request is closed."), 0);
        var type = IssueVoiceService.NormaliseType(mimeType);
        if (type is null) return (Result.Fail("This sound type is not accepted (use WebM, Ogg or MP4 audio)."), 0);
        if (bytes.Length == 0) return (Result.Fail("The voice note is empty."), 0);
        if (bytes.Length > IssueVoiceService.MaxBytes) return (Result.Fail("The voice note is larger than 1 MB."), 0);
        if (!IssueVoiceService.LooksLike(type, bytes)) return (Result.Fail("The file is not a real voice recording."), 0);
        var measured = AudioDuration.TryRead(type, bytes);
        if (measured is > IssueVoiceService.MaxServerSeconds) return (Result.Fail("A voice note can be at most two minutes long."), 0);
        var seconds = measured ?? (double)Math.Min(clientSeconds, IssueVoiceService.MaxServerSeconds);
        if (seconds < (double)IssueVoiceService.MinSeconds) return (Result.Fail("The voice note is too short (less than 2 seconds)."), 0);
        var duration = (short)Math.Clamp((int)Math.Round(seconds), 2, IssueVoiceService.MaxServerSeconds);
        var note = Clean(text);
        if (note?.Length > IssueVoiceService.MaxTextLength) return (Result.Fail($"The text of a voice note can have at most {IssueVoiceService.MaxTextLength} characters."), 0);
        var cid = Guid.TryParse(clientId, out var g) ? g.ToString("N") : null;
        var fileName = $"voice-{cid ?? Guid.NewGuid().ToString("N")}{IssueVoiceService.Types[type]}";

        await using var db = await factory.CreateDbContextAsync();
        if (cid is not null)
        {
            var same = await db.MainOfficeRequestFiles.AsNoTracking()
                .Where(f => f.RequestId == requestId && f.UploadedById == userId && f.FileName == fileName).Select(f => f.FileId).FirstOrDefaultAsync();
            if (same != 0) return (Result.Success(), same);
        }
        if (await db.MainOfficeRequestFiles.CountAsync(f => f.RequestId == requestId && f.Kind == "Voice") >= MaxVoices)
            return (Result.Fail($"A request can have at most {MaxVoices} voice notes."), 0);
        var (saved, path) = await files.WriteAsync($"main-office-requests/{requestId}/voice", IssueVoiceService.Types[type], bytes);
        if (!saved.Ok) return (saved, 0);

        var r = await db.MainOfficeRequests.FirstAsync(x => x.RequestId == requestId);
        await using var tx = await db.Database.BeginTransactionAsync();
        var m = Message(r, userId, "Reply", note ?? $"Voice note ({IssueVoiceService.Length(duration)})");
        db.MainOfficeRequestMessages.Add(m);
        var ok = await db.TrySaveAsync();
        if (!ok.Ok) { await files.DeleteAsync(path!); return (ok, 0); }
        var row = new MainOfficeRequestFile
        {
            RequestId = requestId, MessageId = m.MessageId, Kind = "Voice", FileName = fileName, FilePath = path!, MimeType = type,
            DurationSeconds = duration, SizeBytes = bytes.Length, UploadedById = userId, UploadedAt = DateTime.Now
        };
        db.MainOfficeRequestFiles.Add(row);
        Audit(db, r, "Voice", null, $"voice note {IssueVoiceService.Length(duration)}", userId);
        var who = await WhoAsync(db, r, userId);
        var name = await NameAsync(db, userId);
        var people = who.Recipient ? await SenderSideAsync(db, r) : [r.RecipientId];
        await NotifyAsync(db, r, $"{name} sent a voice note on \"{r.Title}\".", userId, people);
        db.Entry(r).State = EntityState.Modified;
        ok = await db.TrySaveAsync();
        if (!ok.Ok) { await files.DeleteAsync(path!); return (ok, 0); }
        await tx.CommitAsync();
        return (Result.Success(), row.FileId);
    }

    /// <summary>A file of a request, for one of its people only (otherwise null: the address answers 403).</summary>
    public async Task<MainOfficeRequestFile?> FileAsync(int fileId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        MainOfficeRequestFile? f;
        try { f = await db.MainOfficeRequestFiles.AsNoTracking().FirstOrDefaultAsync(x => x.FileId == fileId); }
        catch (SqlException ex) when (MissingTable(ex)) { return null; }
        if (f is null) return null;
        var r = await db.MainOfficeRequests.AsNoTracking().FirstAsync(x => x.RequestId == f.RequestId);
        return (await WhoAsync(db, r, userId)).MaySee ? f : null;
    }

    /// <summary>Of the requests of a user's notices, the ones the user may no longer open.</summary>
    public static async Task<HashSet<int>> HiddenNoticesAsync(ErbDbContext db, IReadOnlyCollection<int> requestIds, int userId)
    {
        var hidden = new HashSet<int>();
        try
        {
            foreach (var r in await db.MainOfficeRequests.AsNoTracking().Where(x => requestIds.Contains(x.RequestId)).ToListAsync())
                if (!(await WhoAsync(db, r, userId)).MaySee) hidden.Add(r.RequestId);
        }
        catch (SqlException ex) when (MissingTable(ex)) { }
        return hidden;
    }
}

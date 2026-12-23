using ErbWeb.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>An approved document waiting for the user's team to do the next step.</summary>
public sealed class QueueRow
{
    public string DocType { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocNumber { get; set; } = "";
    public string Currency { get; set; } = "";
    public decimal Amount { get; set; }
    public string Priority { get; set; } = "Normal";
    public string Requester { get; set; } = "";
    public DateTime? ApprovedAt { get; set; }
    public string NextAction { get; set; } = "";
}

/// <summary>A read-only notice, such as "your request was approved".</summary>
public sealed class NoticeRow
{
    public int NoticeId { get; set; }
    public string DocType { get; set; } = "";
    public int DocumentId { get; set; }
    public string DocNumber { get; set; } = "";
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
}

public sealed record QueueRoleRow(string DocType, int RoleId);

/// <summary>
/// Where a document goes after its last approval (alter_27).
/// The role(s) set for its kind (WorkflowQueueRoles) see it in their Inbox until the next step is done; the queue is worked
/// out from the documents' status, so nothing has to be closed by hand. The person who prepared it gets a read-only notice
/// (WorkflowNotices). While alter_27 has not run, the queue and the notices are empty and approving works as before.
/// </summary>
public sealed class WorkQueueService(IDbContextFactory<ErbDbContext> factory)
{
    public static readonly string[] Kinds = ["PR", "PO", "PV", "AD", "SE", "SI"];

    /// <summary>The next step, as shown in the queue and in the notice.</summary>
    public static string NextAction(string kind) => kind.Trim() switch
    {
        "PR" => "make the purchase order or record the purchase",
        "PO" => "receive the goods",
        "PV" => "pay the voucher",
        "AD" => "prepare the payment voucher",
        "SE" => "close the settlement",
        "SI" => "hand out the items",
        _ => "take the next step"
    };

    /// <summary>The page of a document.</summary>
    public static string DocUrl(string kind, int id) => kind.Trim() switch
    {
        "PR" => $"/pr/{id}",
        "PO" => $"/po/{id}",
        "PV" => $"/pv/{id}",
        "AD" => $"/advances/{id}",
        "SE" => $"/settlements/{id}",
        "SI" => $"/stock/issues/{id}",
        "IS" => $"/issues/{id}",   // notices about activity issues (alter_30)
        "RM" => ActivityReminderService.Url(id),   // report reminders (alter_31)
        "MR" => $"/main-office-requests/{id}",     // requests to main office (alter_40)
        _ => "/inbox"
    };

    private static bool MissingTable(SqlException ex) => ex.Number == 208;   // invalid object name: alter_27 not run yet

    // ============================================================ Final approval (called inside the approval's transaction)

    /// <summary>
    /// Tells the preparer that the document is approved and who takes it from here. Nothing happens when the preparer
    /// approved it themselves or alter_27 has not run.
    /// </summary>
    internal static async Task NotifyApprovedAsync(ErbDbContext db, string kind, int documentId, int instanceId,
                                                   int creatorId, int approverId, DateTime at)
    {
        if (creatorId == approverId) return;
        var approver = await db.Users.AsNoTracking().Where(u => u.UserId == approverId).Select(u => u.FullName).FirstOrDefaultAsync() ?? "";
        var roles = await QueueRoleNamesAsync(db, kind);
        var next = roles.Count == 0
            ? "."
            : $". It went to {string.Join(" / ", roles)} to {NextAction(kind)}.";
        var message = $"Approved by {approver}{next}";
        if (message.Length > 500) message = message[..499] + "…";

        await db.Database.ExecuteSqlRawAsync("""
            IF OBJECT_ID(N'dbo.WorkflowNotices', N'U') IS NOT NULL
                INSERT INTO dbo.WorkflowNotices (UserId, InstanceId, DocType, DocumentId, Message, CreatedAt)
                VALUES ({0}, {1}, {2}, {3}, {4}, {5});
            """, creatorId, instanceId, kind, documentId, message, at);
    }

    /// <summary>Names of the roles that receive a kind of document after its last approval; empty before alter_27.</summary>
    internal static async Task<List<string>> QueueRoleNamesAsync(ErbDbContext db, string kind)
    {
        try
        {
            return await db.Database.SqlQueryRaw<string>("""
                SELECT r.RoleName AS Value FROM dbo.WorkflowQueueRoles q JOIN dbo.Roles r ON r.RoleId = q.RoleId
                WHERE q.DocType = {0} ORDER BY r.RoleName
                """, kind).ToListAsync();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    // ============================================================ Queue

    /// <summary>The approved documents the user's role takes from here, at the user's location (or all, for a main office).</summary>
    public async Task<List<QueueRow>> GetQueueAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var roleId = await db.Users.AsNoTracking().Where(u => u.UserId == userId && u.IsActive).Select(u => (int?)u.RoleId).FirstOrDefaultAsync();
        if (roleId is null) return new();

        List<string> kinds;
        try
        {
            kinds = (await db.Database.SqlQueryRaw<string>(
                "SELECT DocType AS Value FROM dbo.WorkflowQueueRoles WHERE RoleId = {0}", roleId.Value).ToListAsync())
                .Select(k => k.Trim()).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
        if (kinds.Count == 0) return new();

        var scope = await LocationRules.ScopeAsync(db, userId);
        var rows = new List<(QueueRow Row, int? LocationId)>();

        if (kinds.Contains("PR") || kinds.Contains("PO"))
        {
            var wanted = kinds.Where(k => k is "PR" or "PO").ToList();
            var docs = await db.PurchaseDocuments.AsNoTracking()
                .Where(d => (d.DocType == "PR" && wanted.Contains("PR") && d.Status == "Approved")
                         || (d.DocType == "PO" && wanted.Contains("PO") && (d.Status == "Issued" || d.Status == "PartiallyDelivered")))
                .Select(d => new { d.DocumentId, d.DocType, d.DocNumber, d.Currency, d.TotalEstimatedAmount, d.TotalAmount, d.Priority,
                                   d.LocationId, d.CreatedById, d.FulfilmentType })
                .ToListAsync();

            // a request that goes to an order leaves the queue once every unit is on an order
            var prToOrder = docs.Where(d => d.DocType == "PR" && d.FulfilmentType == "PO").Select(d => d.DocumentId).ToList();
            var open = new HashSet<int>();
            if (prToOrder.Count > 0)
            {
                var items = await db.PurchaseDocumentItems.AsNoTracking().Where(i => prToOrder.Contains(i.DocumentId)).ToListAsync();
                var ordered = await PurchasingService.OrderedByOthersAsync(db, items.Select(i => i.ItemId).ToList(), 0);
                foreach (var i in items)
                    if (ItemUnits.Requested(i) - ordered.GetValueOrDefault(i.ItemId) > 0) open.Add(i.DocumentId);
            }

            foreach (var d in docs)
            {
                if (d.DocType == "PR" && d.FulfilmentType == "PO" && !open.Contains(d.DocumentId)) continue;
                rows.Add((new QueueRow
                {
                    DocType = d.DocType.Trim(), DocumentId = d.DocumentId, DocNumber = d.DocNumber, Currency = d.Currency.Trim(),
                    Amount = d.DocType == "PO" ? d.TotalAmount ?? d.TotalEstimatedAmount : d.TotalEstimatedAmount,
                    Priority = d.Priority ?? "Normal", Requester = d.CreatedById.ToString()
                }, d.LocationId));
            }
        }

        if (kinds.Contains("PV"))
        {
            var pvs = await (from v in db.PaymentVouchers.AsNoTracking()
                             where v.Status == "Approved"
                             let docLocation = db.PurchaseDocuments.Where(d => d.DocumentId == v.DocumentId).Select(d => d.LocationId).FirstOrDefault()
                             let adLocation = db.Advances.Where(a => a.AdvanceId == v.AdvanceId).Select(a => a.LocationId).FirstOrDefault()
                             select new { v.PVId, v.PVNumber, v.Currency, v.GrossAmount, v.PreparedById, v.DocumentId, v.AdvanceId,
                                          v.LocationId, DocLocation = docLocation, AdLocation = adLocation })
                .ToListAsync();
            foreach (var v in pvs)
            {
                var location = v.DocumentId is not null ? v.DocLocation : v.AdvanceId is not null ? v.AdLocation : v.LocationId;
                rows.Add((new QueueRow
                {
                    DocType = "PV", DocumentId = v.PVId, DocNumber = v.PVNumber, Currency = v.Currency.Trim(), Amount = v.GrossAmount,
                    Requester = v.PreparedById.ToString()
                }, location));
            }
        }

        if (kinds.Contains("AD"))
        {
            // an advance leaves the queue once its payment voucher is prepared (the voucher then goes through its own route)
            var ads = await db.Advances.AsNoTracking()
                .Where(a => a.Status == "Approved" && a.RequesterId != userId
                         && !db.PaymentVouchers.Any(v => v.AdvanceId == a.AdvanceId && v.Status != "Cancelled"))
                .Select(a => new { a.AdvanceId, a.AdvanceNumber, a.Currency, a.Amount, a.Priority, a.LocationId, a.RequesterId })
                .ToListAsync();
            rows.AddRange(ads.Select(a => (new QueueRow
            {
                DocType = "AD", DocumentId = a.AdvanceId, DocNumber = a.AdvanceNumber, Currency = a.Currency.Trim(), Amount = a.Amount,
                Priority = a.Priority ?? "Normal", Requester = a.RequesterId.ToString()
            }, a.LocationId)));
        }

        if (kinds.Contains("SE"))
        {
            var ses = await (from s in db.AdvanceSettlements.AsNoTracking()
                             join a in db.Advances.AsNoTracking() on s.AdvanceId equals a.AdvanceId
                             where s.Status == "Approved" && s.CreatedById != userId
                             select new { s.SettlementId, s.SettlementNumber, s.Currency, s.ExpensesTotal, a.LocationId, s.CreatedById })
                .ToListAsync();
            rows.AddRange(ses.Select(s => (new QueueRow
            {
                DocType = "SE", DocumentId = s.SettlementId, DocNumber = s.SettlementNumber, Currency = s.Currency.Trim(), Amount = s.ExpensesTotal,
                Requester = s.CreatedById.ToString()
            }, s.LocationId)));
        }

        if (kinds.Contains("SI"))
        {
            var sis = await db.StockIssues.AsNoTracking()
                .Where(s => s.Status == "Approved" && s.RequestedById != userId)
                .Select(s => new { s.IssueId, s.IssueNumber, s.Priority, s.LocationId, s.RequestedById })
                .ToListAsync();
            rows.AddRange(sis.Select(s => (new QueueRow
            {
                DocType = "SI", DocumentId = s.IssueId, DocNumber = s.IssueNumber, Priority = s.Priority ?? "Normal",
                Requester = s.RequestedById.ToString()
            }, (int?)s.LocationId)));
        }

        var result = rows.Where(r => scope.Allows(r.LocationId)).Select(r => r.Row).ToList();
        if (result.Count == 0) return result;

        // who asked for it, and when the route finished
        var userIds = result.Select(r => int.Parse(r.Requester)).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.UserId)).ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var docIds = result.Select(r => r.DocumentId).Distinct().ToList();
        var finished = await db.WorkflowInstances.AsNoTracking()
            .Where(i => i.Status == "Completed" && docIds.Contains(i.DocumentId))
            .Select(i => new { i.DocType, i.DocumentId, i.CompletedAt }).ToListAsync();
        foreach (var r in result)
        {
            r.Requester = names.GetValueOrDefault(int.Parse(r.Requester), "");
            r.ApprovedAt = finished.Where(f => f.DocType.Trim() == r.DocType && f.DocumentId == r.DocumentId).Max(f => f.CompletedAt);
            r.NextAction = NextAction(r.DocType);
        }
        return result.OrderByDescending(r => r.Priority == "Urgent").ThenBy(r => r.ApprovedAt ?? DateTime.MaxValue).ToList();
    }

    // ============================================================ Notices

    public async Task<List<NoticeRow>> GetNoticesAsync(int userId, int take = 50)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var rows = await db.Database.SqlQueryRaw<NoticeRow>("""
                SELECT TOP ({1}) n.NoticeId, n.DocType, n.DocumentId,
                       COALESCE(pd.DocNumber, pv.PVNumber, ad.AdvanceNumber, se.SettlementNumber, si.IssueNumber, N'') AS DocNumber,
                       n.Message, n.CreatedAt, CAST(CASE WHEN n.ReadAt IS NULL THEN 0 ELSE 1 END AS BIT) AS IsRead
                FROM dbo.WorkflowNotices n
                LEFT JOIN dbo.PurchaseDocuments  pd ON n.DocType IN ('PR','PO') AND pd.DocumentId = n.DocumentId
                LEFT JOIN dbo.PaymentVouchers    pv ON n.DocType = 'PV' AND pv.PVId = n.DocumentId
                LEFT JOIN dbo.Advances           ad ON n.DocType = 'AD' AND ad.AdvanceId = n.DocumentId
                LEFT JOIN dbo.AdvanceSettlements se ON n.DocType = 'SE' AND se.SettlementId = n.DocumentId
                LEFT JOIN dbo.StockIssues        si ON n.DocType = 'SI' AND si.IssueId = n.DocumentId
                WHERE n.UserId = {0}
                ORDER BY CASE WHEN n.ReadAt IS NULL THEN 0 ELSE 1 END, n.CreatedAt DESC
                """, userId, take).ToListAsync();
            // notices about activity issues (DocType IS, alter_30): their number comes from the issue
            var issueIds = rows.Where(r => r.DocType.Trim() == IssueService.NoticeType).Select(r => r.DocumentId).Distinct().ToList();
            if (issueIds.Count > 0)
            {
                // only the issues of projects the user may still see (ProjectScope, alter_34): the notices of a team they left are
                // hidden and marked read, so that the count of unread notices matches the list
                var hidden = await IssueService.OutOfScopeNoticesAsync(db, issueIds, userId);
                if (hidden.Count > 0)
                {
                    var hiddenRows = rows.Where(r => r.DocType.Trim() == IssueService.NoticeType && hidden.Contains(r.DocumentId)).ToList();
                    foreach (var r in hiddenRows.Where(r => !r.IsRead))
                        await db.Database.ExecuteSqlRawAsync("UPDATE dbo.WorkflowNotices SET ReadAt = SYSDATETIME() WHERE NoticeId = {0} AND UserId = {1} AND ReadAt IS NULL", r.NoticeId, userId);
                    rows = rows.Except(hiddenRows).ToList();
                }
                var numbers = await IssueService.NumbersAsync(db, issueIds);
                foreach (var r in rows.Where(r => r.DocType.Trim() == IssueService.NoticeType)) r.DocNumber = numbers.GetValueOrDefault(r.DocumentId, "");
            }
            foreach (var r in rows.Where(r => r.DocType.Trim() == ActivityReminderService.NoticeType)) r.DocNumber = "Reminder";
            // requests to main office (DocType MR, alter_40): their number, and only the requests the user may still open
            var requestIds = rows.Where(r => r.DocType.Trim() == MainOfficeRequestService.NoticeType).Select(r => r.DocumentId).Distinct().ToList();
            if (requestIds.Count > 0)
            {
                var hidden = await MainOfficeRequestService.HiddenNoticesAsync(db, requestIds, userId);
                rows = rows.Where(r => r.DocType.Trim() != MainOfficeRequestService.NoticeType || !hidden.Contains(r.DocumentId)).ToList();
                try
                {
                    var numbers = await db.MainOfficeRequests.AsNoTracking().Where(m => requestIds.Contains(m.RequestId))
                        .ToDictionaryAsync(m => m.RequestId, m => m.RequestNumber);
                    foreach (var r in rows.Where(r => r.DocType.Trim() == MainOfficeRequestService.NoticeType)) r.DocNumber = numbers.GetValueOrDefault(r.DocumentId, "");
                }
                catch (SqlException ex) when (MissingTable(ex)) { }
            }
            return rows;
        }
        catch (SqlException ex) when (MissingTable(ex)) { return new(); }
    }

    public async Task MarkReadAsync(int noticeId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE dbo.WorkflowNotices SET ReadAt = SYSDATETIME() WHERE NoticeId = {0} AND UserId = {1} AND ReadAt IS NULL", noticeId, userId);
        }
        catch (SqlException ex) when (MissingTable(ex)) { }
    }

    public async Task MarkAllReadAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE dbo.WorkflowNotices SET ReadAt = SYSDATETIME() WHERE UserId = {0} AND ReadAt IS NULL", userId);
        }
        catch (SqlException ex) when (MissingTable(ex)) { }
    }

    /// <summary>Unread notices, for the menu count. (The team queue is not counted there: it can hold a long backlog.)</summary>
    public async Task<int> GetUnreadCountAsync(int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            return await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS Value FROM dbo.WorkflowNotices WHERE UserId = {0} AND ReadAt IS NULL", userId).SingleAsync();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return 0; }
    }

    // ============================================================ Settings (Approval routes page)

    /// <summary>Null when alter_27 has not run.</summary>
    public async Task<List<QueueRoleRow>?> GetQueueRolesAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        try
        {
            var rows = await db.Database.SqlQueryRaw<QueueRoleRow>("SELECT DocType, RoleId FROM dbo.WorkflowQueueRoles").ToListAsync();
            return rows.Select(r => r with { DocType = r.DocType.Trim() }).ToList();
        }
        catch (SqlException ex) when (MissingTable(ex)) { return null; }
    }

    public async Task<Result> SaveQueueRolesAsync(string kind, IEnumerable<int> roleIds)
    {
        kind = kind.Trim();
        if (!Kinds.Contains(kind)) return Result.Fail("Unknown kind of document.");
        var ids = roleIds.Distinct().ToList();
        await using var db = await factory.CreateDbContextAsync();
        var known = await db.Roles.AsNoTracking().Where(r => ids.Contains(r.RoleId)).Select(r => r.RoleId).ToListAsync();
        if (known.Count != ids.Count) return Result.Fail("A role you chose no longer exists. Reload the page.");
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.WorkflowQueueRoles WHERE DocType = {0}", kind);
            foreach (var id in ids)
                await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.WorkflowQueueRoles (DocType, RoleId) VALUES ({0}, {1})", kind, id);
            await tx.CommitAsync();
            return Result.Success();
        }
        catch (SqlException ex) when (MissingTable(ex))
        {
            return Result.Fail("Run ngo_procurement_alter_27_work_queues_notices.sql on the database first.");
        }
    }
}

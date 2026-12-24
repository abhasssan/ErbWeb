using System.Globalization;
using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

// ---------------------------------------------------------------- models

public sealed class AdvanceEdit
{
    public int AdvanceId { get; set; }
    public int? ProjectId { get; set; }
    public int? LocationId { get; set; }
    public string Purpose { get; set; } = "";
    public DateOnly AdvanceDate { get; set; }
    public DateOnly? RequiredByDate { get; set; }
    public decimal Amount { get; set; }
    public string Priority { get; set; } = "Normal";
    public byte[]? RowVersion { get; set; }
}

public sealed record AdvanceProjectOption(int Id, string Code, string Name, string Currency, decimal ExchangeRate)
{
    public string Label => $"{Code} - {Name} ({Currency})";
}

public sealed class AdvanceListRow
{
    public int AdvanceId { get; set; }
    public string AdvanceNumber { get; set; } = "";
    public DateOnly AdvanceDate { get; set; }
    public string Requester { get; set; } = "";
    public string? Project { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public string Priority { get; set; } = "";
    public string Status { get; set; } = "";
    public string? Holder { get; set; }
    public string? VoucherNumber { get; set; }
    public string? VoucherStatus { get; set; }
}

public sealed class AdvanceDetail
{
    public Advance Advance { get; set; } = null!;
    public string Requester { get; set; } = "";
    public string? Project { get; set; }
    public string? Location { get; set; }
    public string? Holder { get; set; }
    public int? PendingTaskId { get; set; }
    public int? PendingAssigneeId { get; set; }
    public int? VoucherId { get; set; }
    public string? VoucherNumber { get; set; }
    public string? VoucherStatus { get; set; }
    public int? SettlementId { get; set; }
    public string? SettlementNumber { get; set; }
    public string? SettlementStatus { get; set; }

    public bool Editable { get; set; }
    public bool CanSubmit { get; set; }
    public bool CanDelete { get; set; }
    public bool CanCancel { get; set; }
    public bool CanAttach { get; set; }
    /// <summary>Approved, no live voucher yet, and the viewer may prepare vouchers (and is not the requester).</summary>
    public bool CanPrepareVoucher { get; set; }
    /// <summary>Paid, nothing started yet, and the viewer is the employee who received the money.</summary>
    public bool CanSettle { get; set; }
}

/// <summary>
/// Advances: an employee asks for money. Approval only; the budget is not touched. After approval a payment voucher
/// (source type AD) pays it, and paying the voucher marks the advance Paid. The employee then settles it (SettlementService).
/// </summary>
public sealed class AdvanceService(IDbContextFactory<ErbDbContext> factory, WorkflowService workflow)
{
    /// <summary>Administrator and Finance Officer see every advance; others see their own or ones routed to them.</summary>
    private static bool SeesAll(Actor actor) => actor.IsAdmin || actor.IsFinance;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ============================================================ Lookups and lists

    public async Task<List<AdvanceProjectOption>> GetProjectOptionsAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.Projects.AsNoTracking().OrderBy(p => p.ProjectCode).ToListAsync();
        return rows.Select(p => new AdvanceProjectOption(p.ProjectId, p.ProjectCode, p.ProjectName, p.Currency.Trim(), p.ExchangeRate)).ToList();
    }

    public async Task<string> GetBaseCurrencyAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        var value = await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync();
        return (value ?? "USD").Trim();
    }

    public async Task<List<AdvanceListRow>> GetListAsync(string? status, bool onlyMine, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        IQueryable<Advance> query = db.Advances.AsNoTracking();
        if (!string.IsNullOrEmpty(status)) query = query.Where(a => a.Status == status);
        if (onlyMine || !SeesAll(actor))
        {
            var uid = actor.UserId;
            var routed = from t in db.WorkflowTasks
                         join w in db.WorkflowInstances on t.InstanceId equals w.InstanceId
                         where w.DocType == "AD" && t.AssignedToId == uid
                         select w.DocumentId;
            query = onlyMine && SeesAll(actor)
                ? query.Where(a => a.RequesterId == uid)
                : query.Where(a => a.RequesterId == uid || routed.Contains(a.AdvanceId));
        }
        query = query.InScope(db, await LocationRules.ScopeAsync(db, actor.UserId));
        var rows = await query.OrderByDescending(a => a.AdvanceId).Take(500).ToListAsync();

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var projects = await db.Projects.AsNoTracking().ToDictionaryAsync(p => p.ProjectId, p => p.ProjectCode);
        var ids = rows.Select(r => r.AdvanceId).ToList();
        var vouchers = await db.PaymentVouchers.AsNoTracking()
            .Where(v => v.AdvanceId != null && ids.Contains(v.AdvanceId.Value) && v.Status != "Rejected" && v.Status != "Cancelled")
            .ToListAsync();

        return rows.Select(r =>
        {
            var v = vouchers.FirstOrDefault(x => x.AdvanceId == r.AdvanceId);
            return new AdvanceListRow
            {
                AdvanceId = r.AdvanceId, AdvanceNumber = r.AdvanceNumber, AdvanceDate = r.AdvanceDate,
                Requester = users.GetValueOrDefault(r.RequesterId, ""),
                Project = r.ProjectId is int p ? projects.GetValueOrDefault(p) : null,
                Amount = r.Amount, Currency = r.Currency.Trim(), Priority = r.Priority, Status = r.Status,
                Holder = r.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null,
                VoucherNumber = v?.PVNumber, VoucherStatus = v?.Status
            };
        }).ToList();
    }

    // ============================================================ One advance

    public async Task<AdvanceDetail?> GetDetailAsync(int id, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == id);
        if (ad is null || !await LocationRules.CanViewAsync(db, "AD", id, actor.UserId)) return null;
        var here = await LocationRules.CanUseAsync(db, "AD", id, actor.UserId);
        if (!SeesAll(actor) && ad.RequesterId != actor.UserId)
        {
            var routedToMe = await (from t in db.WorkflowTasks.AsNoTracking()
                                    join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                                    where w.DocType == "AD" && w.DocumentId == id && t.AssignedToId == actor.UserId
                                    select t.TaskId).AnyAsync();
            if (!routedToMe) return null;
        }

        var users = await db.Users.AsNoTracking().ToDictionaryAsync(u => u.UserId, u => u.FullName);
        var detail = new AdvanceDetail
        {
            Advance = ad, Requester = users.GetValueOrDefault(ad.RequesterId, ""),
            Holder = ad.CurrentHolderId is int h ? users.GetValueOrDefault(h) : null
        };
        if (ad.ProjectId is int pid)
            detail.Project = await db.Projects.AsNoTracking().Where(p => p.ProjectId == pid).Select(p => p.ProjectCode + " - " + p.ProjectName).FirstOrDefaultAsync();
        if (ad.LocationId is int lid)
            detail.Location = await db.Locations.AsNoTracking().Where(l => l.LocationId == lid).Select(l => l.LocationName).FirstOrDefaultAsync();

        var task = await (from t in db.WorkflowTasks.AsNoTracking()
                          join w in db.WorkflowInstances.AsNoTracking() on t.InstanceId equals w.InstanceId
                          where w.DocType == "AD" && w.DocumentId == id && w.Status == "InProgress" && t.Status == "Pending"
                          select new { t.TaskId, t.AssignedToId }).FirstOrDefaultAsync();
        detail.PendingTaskId = task?.TaskId;
        detail.PendingAssigneeId = task?.AssignedToId;

        var voucher = await db.PaymentVouchers.AsNoTracking()
            .Where(v => v.AdvanceId == id && v.Status != "Rejected" && v.Status != "Cancelled")
            .Select(v => new { v.PVId, v.PVNumber, v.Status }).FirstOrDefaultAsync();
        detail.VoucherId = voucher?.PVId;
        detail.VoucherNumber = voucher?.PVNumber;
        detail.VoucherStatus = voucher?.Status;

        var settlement = await db.AdvanceSettlements.AsNoTracking()
            .Where(x => x.AdvanceId == id && x.Status != "Rejected" && x.Status != "Cancelled")
            .Select(x => new { x.SettlementId, x.SettlementNumber, x.Status }).FirstOrDefaultAsync();
        detail.SettlementId = settlement?.SettlementId;
        detail.SettlementNumber = settlement?.SettlementNumber;
        detail.SettlementStatus = settlement?.Status;
        detail.CanSettle = ad.Status == "Paid" && settlement is null && ad.RequesterId == actor.UserId;

        var ownerOrAdmin = actor.IsAdmin || ad.RequesterId == actor.UserId;
        var hasRoute = await db.WorkflowInstances.AnyAsync(w => w.DocType == "AD" && w.DocumentId == id);
        var editableState = ad.Status is "Draft" or "Returned";
        detail.Editable = ownerOrAdmin && editableState;
        detail.CanSubmit = ad.RequesterId == actor.UserId && editableState;
        detail.CanDelete = ownerOrAdmin && ad.Status == "Draft" && !hasRoute;
        detail.CanCancel = ownerOrAdmin && ad.Status is "Draft" or "Returned" or "Submitted" or "Approved" && voucher is null;
        detail.CanAttach = (ownerOrAdmin || (SeesAll(actor) && here)) && ad.Status != "Cancelled";
        detail.CanPrepareVoucher = here && actor.CanPrepareVoucher && ad.Status == "Approved" && voucher is null && ad.RequesterId != actor.UserId;
        return detail;
    }

    public async Task<AdvanceEdit?> GetEditAsync(int id)
    {
        await using var db = await factory.CreateDbContextAsync();
        var a = await db.Advances.AsNoTracking().FirstOrDefaultAsync(x => x.AdvanceId == id);
        return a is null ? null : new AdvanceEdit
        {
            AdvanceId = a.AdvanceId, ProjectId = a.ProjectId, LocationId = a.LocationId, Purpose = a.Purpose,
            AdvanceDate = a.AdvanceDate, RequiredByDate = a.RequiredByDate, Amount = a.Amount, Priority = a.Priority, RowVersion = a.RowVersion
        };
    }

    // ============================================================ Save

    private static async Task<string> NextNumberAsync(ErbDbContext db, int year)
    {
        var prefix = $"AD-{year}-";
        var numbers = await db.Advances.AsNoTracking().Where(a => a.AdvanceNumber.StartsWith(prefix)).Select(a => a.AdvanceNumber).ToListAsync();
        var max = numbers.Select(n => int.TryParse(n.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0).Max();
        return prefix + (max + 1).ToString("D4", CultureInfo.InvariantCulture);
    }

    /// <summary>A new advance is for the signed-in user. Only the requester (or an administrator) edits it, and only while it is a draft or returned.</summary>
    public async Task<(Result Result, int AdvanceId)> SaveAsync(AdvanceEdit e, Actor actor)
    {
        var purpose = Clean(e.Purpose);
        if (purpose is null) return (Result.Fail("Write what the advance is for."), 0);
        if (purpose.Length > 4000) return (Result.Fail("The purpose is too long (at most 4000 characters)."), 0);
        if (e.Amount <= 0) return (Result.Fail("Enter an amount greater than zero."), 0);
        if (Math.Round(e.Amount, 2) != e.Amount) return (Result.Fail("Use at most two decimals in the amount."), 0);
        if (e.Amount > 9_999_999_999m) return (Result.Fail("The amount is too large."), 0);
        if (e.AdvanceDate == default) return (Result.Fail("Enter the date."), 0);
        if (e.RequiredByDate is DateOnly req && req < e.AdvanceDate) return (Result.Fail("The date it is needed by cannot be before the advance date."), 0);
        if (e.Priority is not ("Normal" or "Urgent")) return (Result.Fail("Choose the priority."), 0);
        if (e.AdvanceId != 0 && e.RowVersion is null) return (Result.Fail("Reload the page and try again."), 0);

        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        string currency;
        decimal rate;
        if (e.ProjectId is int projectId)
        {
            var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.ProjectId == projectId);
            if (project is null) return (Result.Fail("The project no longer exists."), 0);
            currency = project.Currency.Trim();
            rate = project.ExchangeRate;
        }
        else
        {
            currency = await db.AccountingSettings.AsNoTracking().Select(s => s.BaseCurrency).FirstOrDefaultAsync() is { } b ? b.Trim() : "USD";
            rate = 1m;
        }
        if (e.LocationId is int locationId && !await db.Locations.AnyAsync(l => l.LocationId == locationId))
            return (Result.Fail("The location no longer exists."), 0);

        Advance ad;
        var isNew = e.AdvanceId == 0;
        if (isNew)
        {
            ad = new Advance { RequesterId = actor.UserId, Status = "Draft", CreatedAt = DateTime.Now };
        }
        else
        {
            var existing = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == e.AdvanceId);
            if (existing is null) return (Result.Fail("This advance no longer exists."), 0);
            if (!(actor.IsAdmin || existing.RequesterId == actor.UserId)) return (Result.Fail("Only the person who asked for the advance (or an administrator) can edit it."), 0);
            if (existing.Status is not ("Draft" or "Returned")) return (Result.Fail($"A {existing.Status} advance cannot be edited."), 0);
            ad = existing;
            db.Entry(ad).Property(a => a.RowVersion).OriginalValue = e.RowVersion!;
            ad.UpdatedAt = DateTime.Now;
        }
        ad.ProjectId = e.ProjectId;
        var (location, locationError) = LocationRules.ForSave(await LocationRules.ScopeAsync(db, actor.UserId), e.LocationId, isNew, ad.LocationId);
        if (locationError is not null) return (Result.Fail(locationError), 0);
        ad.LocationId = location;
        ad.Purpose = purpose;
        ad.AdvanceDate = e.AdvanceDate;
        ad.RequiredByDate = e.RequiredByDate;
        ad.Amount = e.Amount;
        ad.Currency = currency;
        ad.ExchangeRate = rate;
        ad.Priority = e.Priority;

        if (isNew)
        {
            db.Advances.Add(ad);
            for (var attempt = 0; ; attempt++)
            {
                ad.AdvanceNumber = await NextNumberAsync(db, DateTime.Now.Year);
                var created = await db.TrySaveAsync();
                if (created.Ok) break;
                if (attempt == 4) return (created, 0);
            }
        }
        else
        {
            var saved = await db.TrySaveAsync();
            if (!saved.Ok) return (saved, 0);
        }
        await tx.CommitAsync();
        return (Result.Success(), ad.AdvanceId);
    }

    // ============================================================ Submit, delete, cancel

    public async Task<Result> SubmitAsync(int id, Actor actor, int? nextUserId)
    {
        await using (var db = await factory.CreateDbContextAsync())
        {
            var ad = await db.Advances.AsNoTracking().FirstOrDefaultAsync(a => a.AdvanceId == id);
            if (ad is null) return Result.Fail("The advance no longer exists.");
            if (ad.RequesterId != actor.UserId) return Result.Fail("Only the person who asked for the advance can submit it.");
            if (ad.Status is not ("Draft" or "Returned")) return Result.Fail($"A {ad.Status} advance cannot be submitted.");
            if (ad.Amount <= 0 || string.IsNullOrWhiteSpace(ad.Purpose)) return Result.Fail("The advance needs a purpose and an amount.");
        }
        return await workflow.SubmitAsync("AD", id, actor.UserId, nextUserId);
    }

    public async Task<Result> DeleteDraftAsync(int id, Actor actor, FileStore files)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var ad = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == id);
        if (ad is null) return Result.Success();
        if (!(actor.IsAdmin || ad.RequesterId == actor.UserId)) return Result.Fail("Only the person who asked for the advance (or an administrator) can delete it.");
        if (ad.Status != "Draft") return Result.Fail("Only a draft can be deleted. Cancel the advance instead.");
        if (await db.WorkflowInstances.AnyAsync(w => w.DocType == "AD" && w.DocumentId == id))
            return Result.Fail("This advance has been through approval, so it cannot be deleted. Cancel it instead.");

        var attachments = await db.Attachments.Where(a => a.AdvanceId == id).ToListAsync();
        db.Attachments.RemoveRange(attachments);
        db.Advances.Remove(ad);
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        foreach (var a in attachments) await files.DeleteAsync(a.FilePath);
        return result;
    }

    /// <summary>Cancels an advance that has no live payment voucher. Stops a running approval.</summary>
    public async Task<Result> CancelAsync(int id, Actor actor)
    {
        await using var db = await factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var ad = await db.Advances.FirstOrDefaultAsync(a => a.AdvanceId == id);
        if (ad is null) return Result.Fail("The advance no longer exists.");
        if (!(actor.IsAdmin || ad.RequesterId == actor.UserId)) return Result.Fail("Only the person who asked for the advance (or an administrator) can cancel it.");
        if (ad.Status is not ("Draft" or "Returned" or "Submitted" or "Approved")) return Result.Fail($"A {ad.Status} advance cannot be cancelled.");
        if (await db.PaymentVouchers.AnyAsync(v => v.AdvanceId == id && v.Status != "Rejected" && v.Status != "Cancelled"))
            return Result.Fail("A payment voucher exists for this advance. Cancel the voucher first.");

        var now = DateTime.Now;
        var running = await db.WorkflowInstances.FirstOrDefaultAsync(w => w.DocType == "AD" && w.DocumentId == id && w.Status == "InProgress");
        if (running is not null)
        {
            foreach (var t in await db.WorkflowTasks.Where(t => t.InstanceId == running.InstanceId && t.Status == "Pending").ToListAsync())
            { t.Status = "Skipped"; t.CompletedAt = now; }
            running.Status = "Cancelled"; running.CompletedAt = now; running.CurrentStepOrder = null;
            db.Set<WorkflowHistory>().Add(new WorkflowHistory { InstanceId = running.InstanceId, Action = "Cancelled", FromUserId = actor.UserId, ActionAt = now, Note = "Advance cancelled." });
        }
        ad.Status = "Cancelled";
        ad.CurrentHolderId = null;
        ad.UpdatedAt = now;
        var result = await db.TrySaveAsync();
        if (!result.Ok) return result;
        await tx.CommitAsync();
        return result;
    }
}

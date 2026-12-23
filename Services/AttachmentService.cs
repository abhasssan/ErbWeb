using ErbWeb.Data;
using ErbWeb.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;

namespace ErbWeb.Services;

/// <summary>The documents of one transaction whose files are shown together.</summary>
public sealed record RelatedDocs(int? PRId, int? POId, int? PVId, int? AdvanceId, int? SettlementId);

/// <summary>The files of one related document; Link opens the document itself.</summary>
public sealed record RelatedFileGroup(string Label, string? Link, List<Attachment> Files);

/// <summary>One file of a transaction, with the number of the document it is attached to.</summary>
public sealed record RelatedFile(string DocNumber, int AttachmentId, string FileName, string? AttachmentType);

/// <summary>Files attached to a purchase request / order ("Document"), a payment voucher ("PV"), an advance ("AD") or an advance settlement ("SE").</summary>
public sealed class AttachmentService(IDbContextFactory<ErbDbContext> factory, FileStore files)
{
    public const int MaxFilesPerOwner = 20;
    public static readonly string[] Types = ["Quotation", "Specification", "Invoice", "Receipt", "Other"];

    private static IQueryable<Attachment> Owned(ErbDbContext db, string owner, int id) =>
        owner switch
        {
            "PV" => db.Attachments.Where(a => a.PVId == id),
            "AD" => db.Attachments.Where(a => a.AdvanceId == id),
            "SE" => db.Attachments.Where(a => a.SettlementId == id),
            _ => db.Attachments.Where(a => a.DocumentId == id)
        };

    /// <summary>Files follow the record they belong to.</summary>
    private static async Task<bool> AllowedAsync(ErbDbContext db, string owner, int id, int userId)
    {
        var kind = owner is "PV" or "AD" or "SE" ? owner
            : (await db.PurchaseDocuments.AsNoTracking().Where(d => d.DocumentId == id).Select(d => d.DocType).FirstOrDefaultAsync())?.Trim();
        return kind is not null && await LocationRules.CanViewAsync(db, kind, id, userId);
    }

    public async Task<List<Attachment>> GetAsync(string owner, int id, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await AllowedAsync(db, owner, id, userId)) return new();
        return await Owned(db, owner, id).AsNoTracking().OrderBy(a => a.AttachmentId).ToListAsync();
    }

    /// <summary>
    /// Every file attached to the documents of one transaction: the PR, the PO, their goods receipts, the payment voucher,
    /// the advance and its settlement. Each document is checked on its own: one the user may not open is left out.
    /// </summary>
    public async Task<List<RelatedFileGroup>> RelatedAsync(RelatedDocs docs, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        var owners = new List<(string Kind, int Id, string Label, string? Link)>();
        void Add(string kind, int? id, string label, string? link)
        {
            if (id is int i && !owners.Any(o => o.Kind == kind && o.Id == i)) owners.Add((kind, i, label, link));
        }

        var docIds = new[] { docs.PRId, docs.POId }.Where(i => i is not null).Select(i => i!.Value).ToList();
        var numbers = await db.PurchaseDocuments.AsNoTracking().Where(d => docIds.Contains(d.DocumentId))
            .ToDictionaryAsync(d => d.DocumentId, d => d.DocNumber);
        if (docs.PRId is int pr) Add("PR", pr, $"Purchase request {numbers.GetValueOrDefault(pr)}", $"/pr/{pr}");
        if (docs.POId is int po) Add("PO", po, $"Purchase order {numbers.GetValueOrDefault(po)}", $"/po/{po}");

        // delivery notes of the goods received against the PO (or the direct-purchase PR)
        var receivedAgainst = docs.POId ?? docs.PRId;
        if (receivedAgainst is int ra)
            foreach (var gr in await db.GoodsReceipts.AsNoTracking().Where(g => g.DocumentId == ra && g.Status != "Cancelled")
                                 .OrderBy(g => g.GRId).Select(g => new { g.GRId, g.GRNumber }).ToListAsync())
                Add("GR", gr.GRId, $"Goods receipt {gr.GRNumber}", $"/receipts/{gr.GRId}");

        if (docs.PVId is int pv)
        {
            var number = await db.PaymentVouchers.AsNoTracking().Where(v => v.PVId == pv).Select(v => v.PVNumber).FirstOrDefaultAsync();
            Add("PV", pv, $"Payment voucher {number}", $"/pv/{pv}");
        }
        if (docs.AdvanceId is int ad)
        {
            var number = await db.Advances.AsNoTracking().Where(a => a.AdvanceId == ad).Select(a => a.AdvanceNumber).FirstOrDefaultAsync();
            Add("AD", ad, $"Advance {number}", $"/advances/{ad}");
        }
        if (docs.SettlementId is int se)
        {
            var number = await db.AdvanceSettlements.AsNoTracking().Where(s => s.SettlementId == se).Select(s => s.SettlementNumber).FirstOrDefaultAsync();
            Add("SE", se, $"Settlement {number}", $"/settlements/{se}");
        }

        var result = new List<RelatedFileGroup>();
        foreach (var (kind, id, label, link) in owners)
        {
            if (!await LocationRules.CanViewAsync(db, kind, id, userId)) continue;
            var query = kind switch
            {
                "GR" => db.Attachments.Where(a => a.GRId == id),
                "PR" or "PO" => db.Attachments.Where(a => a.DocumentId == id),
                _ => Owned(db, kind, id)
            };
            var files = await query.AsNoTracking().OrderBy(a => a.AttachmentId).ToListAsync();
            result.Add(new RelatedFileGroup(label, link, files));
        }
        return result;
    }

    /// <summary>
    /// The files of many transactions at once (the CSV export): the same documents and the same access rule as
    /// <see cref="RelatedAsync"/>, read with a few queries for the whole list.
    /// </summary>
    private sealed record FileRow(int AttachmentId, string FileName, string? AttachmentType, int? DocumentId, int? PVId, int? AdvanceId,
                                  int? SettlementId, int? GRId);

    public async Task<Dictionary<RelatedDocs, List<RelatedFile>>> RelatedManyAsync(IReadOnlyCollection<RelatedDocs> rows, int userId)
    {
        var result = new Dictionary<RelatedDocs, List<RelatedFile>>();
        if (rows.Count == 0) return result;
        await using var db = await factory.CreateDbContextAsync();

        static List<int> Ids(IEnumerable<int?> ids) => ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        var docIds = Ids(rows.SelectMany(r => new[] { r.PRId, r.POId }));
        var pvIds = Ids(rows.Select(r => r.PVId));
        var adIds = Ids(rows.Select(r => r.AdvanceId));
        var seIds = Ids(rows.Select(r => r.SettlementId));

        var receiptDocIds = Ids(rows.Select(r => r.POId ?? r.PRId));
        var receipts = await db.GoodsReceipts.AsNoTracking()
            .Where(g => receiptDocIds.Contains(g.DocumentId) && g.Status != "Cancelled")
            .Select(g => new { g.GRId, g.DocumentId, g.GRNumber }).ToListAsync();
        var grIds = receipts.Select(g => g.GRId).ToList();

        var files = await db.Attachments.AsNoTracking()
            .Where(a => (a.DocumentId != null && docIds.Contains(a.DocumentId.Value)) || (a.PVId != null && pvIds.Contains(a.PVId.Value))
                        || (a.AdvanceId != null && adIds.Contains(a.AdvanceId.Value)) || (a.SettlementId != null && seIds.Contains(a.SettlementId.Value))
                        || (a.GRId != null && grIds.Contains(a.GRId.Value)))
            .OrderBy(a => a.AttachmentId)
            .Select(a => new FileRow(a.AttachmentId, a.FileName, a.AttachmentType, a.DocumentId, a.PVId, a.AdvanceId, a.SettlementId, a.GRId))
            .ToListAsync();
        if (files.Count == 0) return result;

        // document numbers for the labels
        var docNumbers = await db.PurchaseDocuments.AsNoTracking().Where(d => docIds.Contains(d.DocumentId))
            .ToDictionaryAsync(d => d.DocumentId, d => new { d.DocNumber, Kind = d.DocType.Trim() });
        var pvNumbers = await db.PaymentVouchers.AsNoTracking().Where(v => pvIds.Contains(v.PVId)).ToDictionaryAsync(v => v.PVId, v => v.PVNumber);
        var adNumbers = await db.Advances.AsNoTracking().Where(a => adIds.Contains(a.AdvanceId)).ToDictionaryAsync(a => a.AdvanceId, a => a.AdvanceNumber);
        var seNumbers = await db.AdvanceSettlements.AsNoTracking().Where(s => seIds.Contains(s.SettlementId))
            .ToDictionaryAsync(s => s.SettlementId, s => s.SettlementNumber);

        // access: a user who sees every document of these kinds is not checked one by one
        var scope = await LocationRules.ScopeAsync(db, userId);
        var seesAll = scope.Unlimited && scope.RoleName is LocationRules.AdminRole or "Finance Officer";
        var allowed = new Dictionary<(string, int), bool>();
        async Task<bool> MayAsync(string kind, int id)
        {
            if (seesAll) return true;
            if (!allowed.TryGetValue((kind, id), out var ok))
                allowed[(kind, id)] = ok = await LocationRules.CanViewAsync(db, kind, id, userId);
            return ok;
        }

        foreach (var row in rows.Distinct())
        {
            var list = new List<RelatedFile>();
            async Task AddAsync(string kind, int? id, string? number, Func<FileRow, bool> owns)
            {
                if (id is not int i || !await MayAsync(kind, i)) return;
                foreach (var f in files.Where(f => owns(f)))
                    if (list.All(x => x.AttachmentId != f.AttachmentId))
                        list.Add(new RelatedFile(number ?? kind, f.AttachmentId, f.FileName, f.AttachmentType));
            }
            if (row.PRId is int pr) await AddAsync("PR", pr, docNumbers.GetValueOrDefault(pr)?.DocNumber, f => f.DocumentId == pr);
            if (row.POId is int po) await AddAsync("PO", po, docNumbers.GetValueOrDefault(po)?.DocNumber, f => f.DocumentId == po);
            if ((row.POId ?? row.PRId) is int received)
                foreach (var gr in receipts.Where(g => g.DocumentId == received))
                    await AddAsync("GR", gr.GRId, gr.GRNumber, f => f.GRId == gr.GRId);
            if (row.PVId is int pv) await AddAsync("PV", pv, pvNumbers.GetValueOrDefault(pv), f => f.PVId == pv);
            if (row.AdvanceId is int ad) await AddAsync("AD", ad, adNumbers.GetValueOrDefault(ad), f => f.AdvanceId == ad);
            if (row.SettlementId is int se) await AddAsync("SE", se, seNumbers.GetValueOrDefault(se), f => f.SettlementId == se);
            if (list.Count > 0) result[row] = list;
        }
        return result;
    }

    public async Task<Result> AddAsync(string owner, int id, string type, IBrowserFile file, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await AllowedAsync(db, owner, id, userId)) return Result.Fail(LocationRules.Refused);
        if (await Owned(db, owner, id).CountAsync() >= MaxFilesPerOwner)
            return Result.Fail($"At most {MaxFilesPerOwner} files can be attached.");

        var (saved, path) = await files.SaveAsync($"{(owner == "PV" ? "vouchers" : owner == "AD" ? "advances" : owner == "SE" ? "settlements" : "documents")}/{id}", file);
        if (!saved.Ok) return saved;

        var fileName = Path.GetFileName(file.Name);
        var row = new Attachment
        {
            AttachmentType = Types.Contains(type) ? type : "Other",
            FileName = fileName.Length > 260 ? fileName[^260..] : fileName,
            FilePath = path!,
            UploadedById = userId
        };
        if (owner == "PV") row.PVId = id;
        else if (owner == "AD") row.AdvanceId = id;
        else if (owner == "SE") row.SettlementId = id;
        else row.DocumentId = id;
        db.Attachments.Add(row);
        var result = await db.TrySaveAsync();
        if (!result.Ok) await files.DeleteAsync(path!);
        return result;
    }

    public async Task<Result> DeleteAsync(string owner, int ownerId, int attachmentId, int userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await AllowedAsync(db, owner, ownerId, userId)) return Result.Fail(LocationRules.Refused);
        var row = await Owned(db, owner, ownerId).FirstOrDefaultAsync(a => a.AttachmentId == attachmentId);
        if (row is null) return Result.Success();
        var path = row.FilePath;
        db.Attachments.Remove(row);
        var result = await db.TrySaveAsync();
        if (result.Ok) await files.DeleteAsync(path);
        return result;
    }
}

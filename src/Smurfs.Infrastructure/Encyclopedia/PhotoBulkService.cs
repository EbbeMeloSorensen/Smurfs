using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Infrastructure.Encyclopedia;

/// <summary>
/// Revalidates preview membership and stores the receipt with the replacement versions.
/// </summary>
public sealed class PhotoBulkService(DataContext context) : IPhotoBulkService
{
    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static PhotoBatchResult Result(PhotoBulkReceipt receipt) =>
        new(Archives: receipt.Archives.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Guid.Parse).ToArray());

    /// <inheritdoc />
    public async Task<PhotoBatchResult?> FindAsync(Guid operationId, CancellationToken token) =>
        await context.Set<PhotoBulkReceipt>().FindAsync([operationId], token) is { } receipt ? Result(receipt) : null;

    internal static string Folder(PhotoVersion v) =>
        ManagedPhotoPath.Folder(v.DateTaken?.Year ?? v.CaptureDate?.ConfirmedYear, v.DesiredSubfolder);

    /// <inheritdoc />
    public async Task<PhotoBatchResult> RunAsync(PhotoBatch batch, bool apply, CancellationToken token)
    {
        if (batch.OperationId == Guid.Empty || batch.Selection is not { Count: >= 1 and <= 1000 } ||
            batch.Edits is not { Length: >= 1 and <= 9 } || batch.Edits.Any(e => e?.Field == null) ||
            (batch.SourceFolder != null && batch.Edits is not [{ Field: "desiredSubfolder", Mode: "set" or "clear" }]))
        {
            return new(Error: "Select 1–1000 photos and specify valid edits.");
        }

        var request = batch with { Selection = batch.Selection.OrderBy(x => x.Key).ToDictionary() };
        var hash = Hash(request);
        await using var tx = await context.Database.BeginTransactionAsync(token);
        if (apply && context.Database.IsNpgsql())
        {
            await context.Database.ExecuteSqlRawAsync(
                """LOCK TABLE "Photos", "PhotoVersions", "PhotoAssets", "PhotoBulkReceipts" IN SHARE ROW EXCLUSIVE MODE""", token);
        }

        var prior = await context.Set<PhotoBulkReceipt>().FindAsync([batch.OperationId], token);
        if (prior != null)
        {
            return apply && prior.RequestHash == hash ? Result(prior) :
                new(Error: "Operation ID already used.", Conflict: true);
        }

        var ids = batch.Selection.Keys.ToArray();
        var query = context.PhotoVersions.AsNoTracking().Include(v => v.PhotoAsset).Include(v => v.Photo)
            .Where(v => v.SupersededAt == DateTimeOffset.MaxValue && v.Photo.DeletedAt == null);
        var all = await (batch.SourceFolder == null ? query.Where(v => ids.Contains(v.PhotoId)) :
            query.Where(v => v.PhotoAssetId != null)).ToListAsync(token);
        var comparer = StringComparer.OrdinalIgnoreCase;
        var rows = all.Where(v => batch.SourceFolder == null || comparer.Equals(Folder(v), batch.SourceFolder))
            .OrderBy(v => v.PhotoId).ToArray();
        var now = DateTimeOffset.UtcNow;
        if (rows.Length != ids.Length || rows.Any(v => batch.Selection.GetValueOrDefault(v.PhotoId) != v.ArchiveId ||
            v.RecordedAt >= now))
        {
            return new(Error: "Selection or membership changed. Refresh and review again.", Conflict: true);
        }

        try
        {
            var plan = rows.Select(v => PhotoBulk.Prepare(v, batch.Edits, now)).ToArray();
            var reviews = plan.Select(x => x.Review).ToArray();
            var target = reviews[0].Destination;
            var members = all.Where(v => batch.SourceFolder != null && !batch.Selection.ContainsKey(v.PhotoId)
                && comparer.Equals(Folder(v), target)).Select(v => v.ArchiveId).Order().ToArray();
            var preview = Hash(new { Request = request with { Preview = null, Confirm = false, Merge = false }, reviews, members });
            if (!apply)
            {
                return new(preview, reviews, members.Length);
            }

            if (!batch.Confirm || batch.Preview != preview || (members.Length > 0 && !batch.Merge))
            {
                return new(Error: "Review and confirm this exact operation, including any merge.", Conflict: true);
            }

            var replacements = plan.Select(x => x.Replacement).OfType<PhotoVersion>().ToArray();
            var archives = replacements.Select(v => batch.Selection[v.PhotoId]).ToArray();
            if (archives.Length > 0)
            {
                var count = await context.PhotoVersions.Where(v => archives.Contains(v.ArchiveId) &&
                    v.SupersededAt == DateTimeOffset.MaxValue).ExecuteUpdateAsync(
                    setters => setters.SetProperty(v => v.SupersededAt, now), token);
                if (count != archives.Length)
                {
                    return new(Error: "Concurrent change.", Conflict: true);
                }

                foreach (var version in replacements)
                {
                    context.Entry(version).State = EntityState.Added;
                }
            }

            var receipt = new PhotoBulkReceipt(batch.OperationId, hash, string.Join(",", replacements.Select(v => v.ArchiveId)));
            context.Add(receipt);
            await context.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return Result(receipt);
        }
        catch (ArgumentException error)
        {
            return new(Error: error.Message);
        }
    }
}

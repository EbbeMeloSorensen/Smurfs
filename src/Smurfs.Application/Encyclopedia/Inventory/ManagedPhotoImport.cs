using System.Security.Cryptography;
using System.Text.Json;

namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Coordinates provenance, atomic registration and receipt lookup against the same catalog.
/// </summary>
public interface IPhotoImportCatalog : IPhotoInventoryCatalog
{
    /// <summary>
    /// Commits the photo, original and source occurrence together.
    /// </summary>
    Task<PhotoRegistration> RegisterPhotoAsync(RegisterPhoto.Command command, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves an uncertain registration by its stable operation identifier.
    /// </summary>
    Task<PhotoRegistration?> FindPhotoRegistrationAsync(Guid operationId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Identifies the verified local placement and registration outcome for a source occurrence.
/// </summary>
public sealed record PhotoImportResult(string Path, string? Destination, string Status, Guid? OperationId = null,
    Guid? PhotoAssetId = null, bool CopiedOriginal = false, bool NewPhoto = false)
{
    /// <summary>
    /// Supplies the verified plan to the reporting adapter without serializing private raw metadata.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public InventoryEntry? Entry { get; init; }
}

/// <summary>
/// Counts physical copies separately from source registrations.
/// </summary>
public sealed record PhotoImportSummary(int Copied, int Registered, int AlreadyRecorded, int Skipped, int Failures)
{
    /// <summary>
    /// Indicates an incompatible pending operation requiring manual reconciliation.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool RecoveryRequired { get; init; }
}

/// <summary>
/// Plans against both stores and records each source only after verifying the published original.
/// </summary>
public sealed class ManagedPhotoImport(PhotoInventory inventory, IPhotoPublisher storage, IPhotoImportCatalog catalog,
    IPhotoImportJournal journal, Func<long, bool>? checkCapacity = null, Action<int, int>? progress = null)
{
    /// <summary>
    /// Stops on the first failed publication or registration and keeps verified originals for reconciliation.
    /// </summary>
    public async Task<PhotoImportSummary> RunAsync(string source, Guid sourceId, Action<PhotoImportResult> emit,
        Action<string, string> report, CancellationToken cancellationToken = default)
    {
        var pending = journal.Pending;
        var entries = new List<InventoryEntry>();
        var plan = await new RepositoryInventory(inventory, catalog, storage, progress)
            .PlanAsync(source, sourceId, entries.Add, report, true, cancellationToken, pending?.Command);
        if (plan.Failures != 0)
        {
            return new(0, 0, 0, 0, plan.Failures);
        }

        if (pending != null)
        {
            var command = pending.Command;
            var index = entries.FindIndex(row => row.Path.Replace('\\', '/') == command.OriginalRelativePath);
            if (index < 0 || entries[index] is not { Sha256: { } digest, SuggestedDestination: { } path } row ||
                digest != command.FileHash || path != command.FilePath || row.SizeBytes != command.FileSize ||
                row.Metadata.Status is not ("read" or "partial") || string.IsNullOrWhiteSpace(row.Metadata.Format) ||
                Registration(sourceId, row, path).OperationId != command.OperationId)
            {
                report(command.OriginalRelativePath, $"Pending operation {command.OperationId} no longer matches the source or catalog. Reconcile before resuming.");
                return new(0, 0, 0, 0, 1) { RecoveryRequired = true };
            }

            entries.RemoveAt(index);
            entries.Insert(0, row);
        }

        cancellationToken.ThrowIfCancellationRequested();
        long required = 0;
        var planned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item.Repository?.PhotoAssetId != null || item.SuggestedDestination is not { } destination ||
                item.Sha256 is not { } digest || !planned.Add(digest))
            {
                continue;
            }

            var status = storage.Verify(destination, item.SizeBytes, digest);
            if (status == OriginalStatus.Verified)
            {
                continue;
            }

            var resuming = pending?.Command.FileHash == digest;
            if (status != OriginalStatus.Missing || resuming && pending!.Published)
            {
                report(item.Path, $"Unexpected contents or missing published original at {destination}. Inspect recovery before retrying.");
                return new(0, 0, 0, 0, 1) { RecoveryRequired = resuming };
            }

            required = checked(required + item.SizeBytes);
        }

        if (checkCapacity?.Invoke(required) == false)
        {
            report(source, $"Insufficient repository space for {required} additional bytes. Free space and retry.");
            return new(0, 0, 0, 0, 1);
        }

        cancellationToken.ThrowIfCancellationRequested();
        journal.Begin(entries.Count);
        int copied = 0, registered = 0, recorded = 0, skipped = 0;
        var completed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.SuggestedDestination is not { } target || entry.Sha256 is not { } hash ||
                entry.Metadata.Status is not ("read" or "partial") || string.IsNullOrWhiteSpace(entry.Metadata.Format))
            {
                skipped++;
                journal.Advance();
                emit(new(entry.Path, null, "skipped") { Entry = entry });
                continue;
            }

            PhotoImportResult result;
            var published = false;
            var recovery = journal.Pending;
            var command = recovery?.Command ?? Registration(sourceId, entry, target);
            try
            {
                if (command.Validate() is { } error)
                {
                    throw new ArgumentException(error);
                }

                if (recovery != null && entry.Repository?.PhotoAssetId == null &&
                    await catalog.FindPhotoAssetByPathAsync(target, cancellationToken) != null)
                {
                    throw new IOException("The pending destination is now registered to another asset.");
                }

                if (recovery == null && entry.Repository?.SourceRecorded != true)
                {
                    storage.VerifySource(source, entry);
                    journal.Save(new(command, false));
                }

                cancellationToken.ThrowIfCancellationRequested();
                var status = storage.Verify(target, entry.SizeBytes, hash);
                if (status == OriginalStatus.Missing && recovery?.Published != true &&
                    entry.Repository?.PhotoAssetId == null && !completed.Contains(hash))
                {
                    storage.Publish(source, entry, target);
                    published = true;
                    copied++;
                    status = storage.Verify(target, entry.SizeBytes, hash);
                }

                if (status != OriginalStatus.Verified)
                {
                    throw new IOException("The managed original is missing or changed. Reconcile it before importing.");
                }

                storage.VerifySource(source, entry);
                if (entry.Repository?.SourceRecorded == true && recovery == null)
                {
                    recorded++;
                    journal.Advance();
                    result = new(entry.Path, target, "alreadyRecorded", null, entry.Repository.PhotoAssetId) { Entry = entry };
                }
                else
                {
                    if (recovery?.Published != true)
                    {
                        journal.Save(new(command, true));
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    var receipt = await RegisterAsync(command, cancellationToken);
                    journal.Complete();
                    registered++;
                    journal.Advance();
                    result = new(entry.Path, target, recovery == null ? "registered" : "recovered", command.OperationId,
                        receipt.PhotoAssetId, published, entry.Repository?.PhotoAssetId == null && !completed.Contains(hash))
                    {
                        Entry = entry
                    };
                }

                completed.Add(hash);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                    or HttpRequestException or OperationCanceledException or InvalidOperationException or InvalidDataException)
            {
                var detail = exception is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized }
                    ? "Authentication expired. Run login again or replace SMURFS_API_TOKEN." : exception.Message;
                report(entry.Path, $"Import stopped for {target}. Check operation {command.OperationId} and retain any verified copy. {detail}");
                emit(new(entry.Path, target, "failed", command.OperationId, null, published) { Entry = entry });
                return new(copied, registered, recorded, skipped, 1)
                {
                    RecoveryRequired = recovery != null && exception is IOException or InvalidDataException
                };
            }

            emit(result);
        }

        journal.Finish();
        return new(copied, registered, recorded, skipped, 0);
    }

    private async Task<PhotoRegistration> RegisterAsync(RegisterPhoto.Command command, CancellationToken token)
    {
        var prior = await catalog.FindPhotoRegistrationAsync(command.OperationId, token);
        if (prior != null)
        {
            return await ConfirmAsync(command, prior, token);
        }

        try
        {
            return await catalog.RegisterPhotoAsync(command, token);
        }
        catch (Exception exception) when (!token.IsCancellationRequested &&
            exception is HttpRequestException { StatusCode: null or >= System.Net.HttpStatusCode.InternalServerError }
                or OperationCanceledException or IOException or InvalidDataException)
        {
            var receipt = await catalog.FindPhotoRegistrationAsync(command.OperationId, token);
            if (receipt == null)
            {
                throw;
            }

            return await ConfirmAsync(command, receipt, token);
        }
    }

    private async Task<PhotoRegistration> ConfirmAsync(RegisterPhoto.Command command, PhotoRegistration receipt,
        CancellationToken token)
    {
        var asset = await catalog.FindPhotoAssetByPathAsync(command.FilePath, token);
        if (asset == null || asset.Id != receipt.PhotoAssetId || asset.FileSize != command.FileSize ||
            !string.Equals(asset.FileHash, command.FileHash, StringComparison.OrdinalIgnoreCase) ||
            !await catalog.PhotoImportSourceExistsAsync(command.SourceId, command.OriginalRelativePath, asset.Id, token))
        {
            throw new InvalidDataException("The receipt does not match the current asset and source. Reconcile the catalog.");
        }

        return receipt;
    }

    private static RegisterPhoto.Command Registration(Guid sourceId, InventoryEntry entry, string target)
    {
        var metadata = entry.Metadata;
        var relative = entry.Path.Replace('\\', '/');
        var identity = JsonSerializer.SerializeToUtf8Bytes(new { sourceId, relative, entry.Sha256, target });
        var accepted = (entry.Decision ?? PhotoPlacementPolicy.Default.Decide(metadata)).Accepted;
        return new RegisterPhoto.Command
        {
            OperationId = new Guid(SHA256.HashData(identity).AsSpan(0, 16)),
            SourceId = sourceId,
            OriginalRelativePath = relative,
            FilePath = target,
            FileHash = entry.Sha256,
            FileSize = entry.SizeBytes,
            FileType = metadata.Format,
            Width = metadata.Width,
            Height = metadata.Height,
            Orientation = metadata.Orientation,
            CameraMake = metadata.CameraMake,
            CameraModel = metadata.CameraModel,
            DateTaken = accepted.DateTaken,
            CaptureDate = accepted.CaptureDate,
            DateTakenEvidence = accepted.Evidence,
            UtcOffset = accepted.UtcOffset,
            Latitude = metadata.Latitude,
            Longitude = metadata.Longitude,
            Altitude = metadata.Altitude,
            ExtractedMetadata = JsonSerializer.Serialize(metadata, JsonSerializerOptions.Web)
        };
    }
}

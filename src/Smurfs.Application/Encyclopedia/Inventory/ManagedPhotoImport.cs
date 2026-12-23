using System.Globalization;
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
    Guid? PhotoAssetId = null);

/// <summary>
/// Counts physical copies separately from source registrations.
/// </summary>
public sealed record PhotoImportSummary(int Copied, int Registered, int AlreadyRecorded, int Skipped, int Failures);

/// <summary>
/// Plans against both stores and records each source only after verifying the published original.
/// </summary>
public sealed class ManagedPhotoImport(PhotoInventory inventory, IPhotoPublisher storage, IPhotoImportCatalog catalog)
{
    /// <summary>
    /// Stops on the first failed publication or registration and keeps verified originals for reconciliation.
    /// </summary>
    public async Task<PhotoImportSummary> RunAsync(string source, Guid sourceId, Action<PhotoImportResult> emit,
        Action<string, string> report, CancellationToken cancellationToken = default)
    {
        var entries = new List<InventoryEntry>();
        var plan = await new RepositoryInventory(inventory, catalog, storage)
            .PlanAsync(source, sourceId, entries.Add, report, true, cancellationToken);
        if (plan.Failures != 0)
        {
            return new(0, 0, 0, 0, plan.Failures);
        }

        int copied = 0, registered = 0, recorded = 0, skipped = 0;
        var completed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.SuggestedDestination is not { } target || entry.Sha256 is not { } hash ||
                entry.Metadata.Status is not ("read" or "partial") || string.IsNullOrWhiteSpace(entry.Metadata.Format))
            {
                skipped++;
                emit(new(entry.Path, null, "skipped"));
                continue;
            }

            var command = Registration(sourceId, entry, target);
            try
            {
                if (command.Validate() is { } error)
                {
                    throw new ArgumentException(error);
                }

                var status = storage.Verify(target, entry.SizeBytes, hash);
                if (status == OriginalStatus.Missing && entry.Repository?.PhotoAssetId == null && !completed.Contains(hash))
                {
                    storage.Publish(source, entry, target);
                    copied++;
                    status = storage.Verify(target, entry.SizeBytes, hash);
                }

                if (status != OriginalStatus.Verified)
                {
                    throw new IOException("The managed original is missing or changed. Reconcile it before importing.");
                }

                storage.VerifySource(source, entry);
                if (entry.Repository?.SourceRecorded == true)
                {
                    recorded++;
                    emit(new(entry.Path, target, "alreadyRecorded", null, entry.Repository.PhotoAssetId));
                }
                else
                {
                    var receipt = await RegisterAsync(command, cancellationToken);
                    registered++;
                    emit(new(entry.Path, target, "registered", command.OperationId, receipt.PhotoAssetId));
                }

                completed.Add(hash);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
                exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException
                    or HttpRequestException or OperationCanceledException or InvalidOperationException or InvalidDataException)
            {
                report(entry.Path, $"Import stopped for {target}. Check operation {command.OperationId} and retain any verified copy. {exception.Message}");
                emit(new(entry.Path, target, "failed", command.OperationId));
                return new(copied, registered, recorded, skipped, 1);
            }
        }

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
        var offset = metadata.UtcOffset;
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
            DateTaken = metadata.DateTaken,
            UtcOffset = offset != null && TimeSpan.TryParse(offset.TrimStart('+'), CultureInfo.InvariantCulture, out var value)
                ? value : null,
            Latitude = metadata.Latitude,
            Longitude = metadata.Longitude,
            Altitude = metadata.Altitude,
            ExtractedMetadata = JsonSerializer.Serialize(metadata, JsonSerializerOptions.Web)
        };
    }
}

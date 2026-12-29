using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Identifies the committed operation, registration, managed original and source occurrence.
/// </summary>
public sealed record PhotoRegistration(Guid OperationId, Guid PhotoId, Guid PhotoAssetId, Guid PhotoImportSourceId);

/// <summary>
/// Registers a verified local original and its provenance without transferring image bytes.
/// </summary>
public static class RegisterPhoto
{
    /// <summary>
    /// Supplies a stable retry key, source occurrence and initial photo content. FilePath is the managed relative path.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class Command : PhotoContent, IRequest<Outcome>
    {
        /// <summary>
        /// Gets the caller-generated ID retained across attempts of this exact request.
        /// </summary>
        public required Guid OperationId { get; init; }

        /// <summary>
        /// Gets the stable source collection identity.
        /// </summary>
        public required Guid SourceId { get; init; }

        /// <summary>
        /// Gets the original path including the filename relative to the source root.
        /// </summary>
        public required string OriginalRelativePath { get; init; }

        /// <summary>
        /// Gets the optional original metadata evidence for the occurrence.
        /// </summary>
        public string? ExtractedMetadata { get; init; }
    }

    /// <summary>
    /// Resolves an uncertain result without submitting a write.
    /// </summary>
    public sealed record Lookup(Guid OperationId) : IRequest<PhotoRegistration?>;

    /// <summary>
    /// Distinguishes a new operation, matching replay, input error and registration conflict.
    /// </summary>
    public sealed record Outcome(PhotoRegistration? Registration = null, bool Replayed = false,
        string? Error = null, bool Conflict = false);

    /// <summary>
    /// Stages the entire registration and receipt for one atomic commit.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory factory) :
        IRequestHandler<Command, Outcome>, IRequestHandler<Lookup, PhotoRegistration?>
    {
        /// <inheritdoc />
        public async Task<PhotoRegistration?> Handle(Lookup request, CancellationToken cancellationToken)
        {
            await using var unit = factory.CreateUnitOfWork();
            var receipt = await unit.PhotoAssets.FindRegistrationAsync(request.OperationId, cancellationToken);
            return receipt == null ? null : Result(receipt);
        }

        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            if (request.Validate() is { } error)
            {
                return new(Error: error);
            }

            if (request.OperationId == Guid.Empty || request.SourceId == Guid.Empty ||
                !ValidPath(request.FilePath) || !ValidPath(request.OriginalRelativePath) ||
                request.FileHash == null || request.FileSize == null || string.IsNullOrWhiteSpace(request.FileType))
            {
                return new(Error: "Supply operation and source IDs, relative paths, SHA-256, file size and type.");
            }

            // Serialize the typed request so JSON whitespace and input property order do not affect a retry.
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));
            try
            {
                var outcome = await RegisterAsync(request, fingerprint, cancellationToken);
                if (!outcome.Conflict)
                {
                    return outcome;
                }

                // A competing commit may have appeared between the digest and destination reads.
                await using var verify = factory.CreateUnitOfWork();
                var receipt = await verify.PhotoAssets.FindRegistrationAsync(request.OperationId, cancellationToken);
                return receipt == null ? outcome : Replay(receipt, fingerprint);
            }
            catch (PhotoRegistrationConflictException)
            {
                // A failed session cannot establish whether a concurrent copy of this operation won.
                await using var fresh = factory.CreateUnitOfWork();
                var winner = await fresh.PhotoAssets.FindRegistrationAsync(request.OperationId, cancellationToken);
                return winner == null
                    ? new(Error: "Registration changed concurrently. Check the asset and source before retrying.", Conflict: true)
                    : Replay(winner, fingerprint);
            }
        }

        private async Task<Outcome> RegisterAsync(Command request, string fingerprint, CancellationToken cancellationToken)
        {
            await using var unit = factory.CreateUnitOfWork();
            var repo = unit.PhotoAssets;
            var prior = await repo.FindRegistrationAsync(request.OperationId, cancellationToken);
            if (prior != null)
            {
                return Replay(prior, fingerprint);
            }

            var now = DateTimeOffset.UtcNow;
            var asset = await repo.FindByHashAsync(request.FileHash!, cancellationToken);
            Guid photoId;
            PhotoImportSource? source = null;
            if (asset == null)
            {
                if (!ManagedPhotoPath.IsValid(request.FilePath) ||
                    request.FolderSpecified && request.DesiredSubfolder != ManagedPhotoPath.Subfolder(request.FilePath))
                {
                    return new(Error: "Supply a managed year, optional descriptive folder and filename under Originals.");
                }

                if (await repo.FindByRelativePathAsync(request.FilePath, cancellationToken) != null)
                {
                    return new(Error: "The managed path is already occupied.", Conflict: true);
                }

                asset = new PhotoAsset
                {
                    CreatedAt = now,
                    RelativePath = request.FilePath,
                    FileHash = request.FileHash!,
                    FileSize = request.FileSize!.Value,
                    FileType = request.FileType!,
                    Width = request.Width,
                    Height = request.Height,
                    Orientation = request.Orientation,
                    CameraMake = request.CameraMake,
                    CameraModel = request.CameraModel
                };
                await repo.AddAsync(asset, cancellationToken);
                var photo = new Photo { CreatedAt = now };
                photoId = photo.Id;
                await unit.Photos.AddAsync(request.CreateVersion(photo, now, asset: asset), cancellationToken);
            }
            else
            {
                if (asset.FileSize != request.FileSize ||
                    await repo.FindByRelativePathAsync(request.FilePath, cancellationToken) is not { } occupant ||
                    occupant.Id != asset.Id || await repo.FindActivePhotoAsync(asset.Id, cancellationToken) is not { } activeId)
                {
                    return new(Error: "Check the registered path, size and active photo for this original.", Conflict: true);
                }

                photoId = activeId;
                source = await repo.FindSourceAsync(request.SourceId, request.OriginalRelativePath, asset.Id, cancellationToken);
            }

            if (source == null)
            {
                source = new PhotoImportSource(asset)
                {
                    SourceId = request.SourceId,
                    OriginalRelativePath = request.OriginalRelativePath,
                    OriginalFileName = request.OriginalRelativePath.Replace('\\', '/').Split('/')[^1],
                    ImportedAt = now,
                    ExtractedMetadata = request.ExtractedMetadata
                };
                await repo.AddSourceAsync(source, cancellationToken);
            }

            var receipt = new PhotoRegistrationReceipt(request.OperationId, fingerprint, photoId, asset.Id, source.Id);
            repo.AddRegistration(receipt);
            await unit.CompleteAsync(cancellationToken);
            return new(Result(receipt));
        }

        private static bool ValidPath(string? value) =>
            !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Contains(':') && !value.Contains('\0') &&
            !value.Replace('\\', '/').Split('/').Any(part => string.IsNullOrWhiteSpace(part) || part is "." or "..");

        private static Outcome Replay(PhotoRegistrationReceipt receipt, string fingerprint) =>
            receipt.RequestHash == fingerprint
                ? new(Result(receipt), Replayed: true)
                : new(Error: "The operation ID has already been used with different registration data.", Conflict: true);

        private static PhotoRegistration Result(PhotoRegistrationReceipt receipt) =>
            new(receipt.OperationId, receipt.PhotoId, receipt.PhotoAssetId, receipt.PhotoImportSourceId);
    }
}

using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Records a new photo version without changing earlier knowledge snapshots.
/// </summary>
public static class UpdatePhoto
{
    /// <summary>
    /// Supplies the complete replacement content and identifies the version being edited.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class PhotoRequest : PhotoContent
    {
        /// <summary>
        /// Gets the archive ID returned by the photo read.
        /// </summary>
        public required Guid ExpectedArchiveId { get; init; }
    }

    /// <summary>
    /// Identifies the photo and its newly recorded version.
    /// </summary>
    public sealed record CreatedPhotoVersion(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Requests a new version of the specified photo.
    /// </summary>
    public sealed record Command(Guid Id, PhotoRequest Content) : IRequest<Outcome>;

    /// <summary>
    /// Reports the saved version or why no write occurred.
    /// </summary>
    public sealed record Outcome(CreatedPhotoVersion? Version = null, string? Error = null,
        bool MissingPhoto = false, bool Conflict = false);

    /// <summary>
    /// Checks the expected version and commits a changed file path or metadata.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            const string conflict = "The photo version has changed. Reload it and retry.";
            var content = request.Content;
            if (content.ExpectedArchiveId == Guid.Empty)
            {
                return new Outcome(Error: "Supply a nonempty expectedArchiveId.");
            }

            if (content.Validate() is { } error)
            {
                return new Outcome(Error: error);
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.Photos.FindLatestVersionAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return new Outcome(MissingPhoto: true);
            }

            if (current.ArchiveId != content.ExpectedArchiveId)
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            var calendar = content.ResolveCalendar(current);
            if (calendar != null && content.DateTaken != null)
            {
                return new Outcome(Error: "Set captureDate to null explicitly when replacing a calendar date with a timestamp.");
            }

            if (!content.CaptureDateSpecified && !content.EvidenceSpecified &&
                current.DateTakenEvidence != null && content.DateTaken != current.DateTaken)
            {
                return new Outcome(Error: "Include captureDate or dateTakenEvidence when correcting a documented timestamp.");
            }

            if (content.Matches(current, calendar, content.ResolveEvidence(current)))
            {
                return new Outcome(Error: "Change the file path or metadata before recording a new version.");
            }

            if (current.PhotoAsset is { } asset &&
                (content.FilePath.Trim() != current.FilePath ||
                 (content.FileSize.HasValue && content.FileSize != asset.FileSize) ||
                 (content.FileHash != null && !string.Equals(content.FileHash, asset.FileHash, StringComparison.OrdinalIgnoreCase))))
            {
                return new Outcome(Error: "Keep the managed original unchanged. Use verified relocation to change its location.");
            }

            var replacement = content.CreateVersion(current.Photo, DateTimeOffset.UtcNow, asset: current.PhotoAsset,
                previous: current);
            if (!await unit.Photos.ReplaceVersionAsync(current.ArchiveId, replacement, cancellationToken))
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            return new Outcome(new CreatedPhotoVersion(request.Id, replacement.ArchiveId));
        }
    }
}

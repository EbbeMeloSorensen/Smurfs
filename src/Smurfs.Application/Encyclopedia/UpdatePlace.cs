using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Records a new place version without changing earlier knowledge snapshots.
/// </summary>
public static class UpdatePlace
{
    /// <summary>
    /// Supplies the complete replacement content and identifies the version being edited.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class PlaceRequest
    {
        /// <summary>
        /// Gets the archive ID returned by the place read.
        /// </summary>
        public required Guid ExpectedArchiveId { get; init; }

        /// <summary>
        /// Gets the required, nonblank place name.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the replacement latitude in degrees. Omission or null clears it.
        /// </summary>
        public double? Latitude { get; init; }

        /// <summary>
        /// Gets the replacement longitude in degrees. Omission or null clears it.
        /// </summary>
        public double? Longitude { get; init; }
    }

    /// <summary>
    /// Identifies the place and its newly recorded version.
    /// </summary>
    public sealed record CreatedPlaceVersion(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Requests a new version of the specified place.
    /// </summary>
    public sealed record Command(Guid Id, PlaceRequest Content) : IRequest<Outcome>;

    /// <summary>
    /// Reports the saved version or why no write occurred.
    /// </summary>
    public sealed record Outcome(CreatedPlaceVersion? Version = null, string? Error = null,
        bool MissingPlace = false, bool Conflict = false);

    /// <summary>
    /// Checks the expected version and commits a changed name or coordinates.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            const string conflict = "The place version has changed. Reload it and retry.";
            var content = request.Content;
            if (content.ExpectedArchiveId == Guid.Empty)
            {
                return new Outcome(Error: "Supply a nonempty expectedArchiveId.");
            }

            if (PlaceValidation.Validate(content.Name, content.Latitude, content.Longitude) is { } error)
            {
                return new Outcome(Error: error);
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.Places.FindLatestVersionAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return new Outcome(MissingPlace: true);
            }

            if (current.ArchiveId != content.ExpectedArchiveId)
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            var name = content.Name.Trim();
            if (name == current.Name && content.Latitude == current.Latitude &&
                content.Longitude == current.Longitude)
            {
                return new Outcome(Error: "Change the name or coordinates before recording a new version.");
            }

            var replacement = new PlaceVersion(current.Place)
            {
                RecordedAt = DateTimeOffset.UtcNow,
                Name = name,
                Latitude = content.Latitude,
                Longitude = content.Longitude
            };
            if (!await unit.Places.ReplaceVersionAsync(current.ArchiveId, replacement, cancellationToken))
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            return new Outcome(new CreatedPlaceVersion(request.Id, replacement.ArchiveId));
        }
    }
}

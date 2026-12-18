using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates a place and its initial recorded version.
/// </summary>
public static class CreatePlace
{
    /// <summary>
    /// Supplies the place content. The server assigns identifiers and timestamps.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class Command : IRequest<Result<Guid>>
    {
        /// <summary>
        /// Gets the required, nonblank name.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the optional latitude in degrees.
        /// </summary>
        public double? Latitude { get; init; }

        /// <summary>
        /// Gets the optional longitude in degrees.
        /// </summary>
        public double? Longitude { get; init; }
    }

    /// <summary>
    /// Records a place and its first version in one persistence session.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Guid>>
    {
        /// <summary>
        /// Validates the name and coordinates and returns the place identifier after commit.
        /// </summary>
        public async Task<Result<Guid>> Handle(Command request, CancellationToken cancellationToken)
        {
            if (PlaceValidation.Validate(request.Name, request.Latitude, request.Longitude) is { } error)
            {
                return Result<Guid>.Failure(error);
            }

            var now = DateTimeOffset.UtcNow;
            var place = new Place { CreatedAt = now };
            var version = new PlaceVersion(place)
            {
                RecordedAt = now,
                Name = request.Name.Trim(),
                Latitude = request.Latitude,
                Longitude = request.Longitude
            };

            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            await unitOfWork.Places.AddAsync(version, cancellationToken);
            await unitOfWork.CompleteAsync(cancellationToken);
            return Result<Guid>.Success(place.Id);
        }
    }
}

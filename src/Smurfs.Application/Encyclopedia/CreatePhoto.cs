using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates a photo and its initial recorded version.
/// </summary>
public static class CreatePhoto
{
    /// <summary>
    /// Supplies the photo content. The server assigns identifiers and recording timestamps.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class Command : PhotoContent, IRequest<Result<Guid>>
    {
    }

    /// <summary>
    /// Records a photo and its first version in one persistence session.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Guid>>
    {
        /// <summary>
        /// Validates the file path and optional metadata and returns the photo identifier after commit.
        /// </summary>
        public async Task<Result<Guid>> Handle(Command request, CancellationToken cancellationToken)
        {
            if (request.Validate() is { } error)
            {
                return Result<Guid>.Failure(error);
            }

            var now = DateTimeOffset.UtcNow;
            var photo = new Photo { CreatedAt = now };
            var version = request.CreateVersion(photo, now);

            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            await unitOfWork.Photos.AddAsync(version, cancellationToken);
            await unitOfWork.CompleteAsync(cancellationToken);
            return Result<Guid>.Success(photo.Id);
        }
    }
}

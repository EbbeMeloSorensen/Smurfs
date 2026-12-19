using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves one Encyclopedia photo by identifier.
/// </summary>
public static class PhotoDetails
{
    /// <summary>
    /// Identifies the photo to retrieve.
    /// </summary>
    public sealed record Query(Guid Id, DateTimeOffset? KnownAt = null) : IRequest<Result<PhotoDto>>;

    /// <summary>
    /// Retrieves the selected photo version or reports that it is unavailable.
    /// </summary>
    public sealed class Handler(IPhotoReadService photos) : IRequestHandler<Query, Result<PhotoDto>>
    {
        /// <inheritdoc />
        public async Task<Result<PhotoDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            var photo = await photos.FindAsync(request.Id, cancellationToken, request.KnownAt);
            return photo is null
                ? Result<PhotoDto>.Failure("Photo not found.")
                : Result<PhotoDto>.Success(photo);
        }
    }
}

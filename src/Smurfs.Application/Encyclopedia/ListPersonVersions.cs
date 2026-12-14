using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves the recorded profile timeline for one person.
/// </summary>
public static class ListPersonVersions
{
    /// <summary>
    /// Identifies the person and optional knowledge instant for the timeline.
    /// </summary>
    public sealed record Query(Guid Id, DateTimeOffset? KnownAt = null) : IRequest<Result<IReadOnlyList<PersonDto>>>;

    /// <summary>
    /// Reads the selected timeline or reports that the person is unavailable.
    /// </summary>
    public sealed class Handler(IPersonReadService people) : IRequestHandler<Query, Result<IReadOnlyList<PersonDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<IReadOnlyList<PersonDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var versions = await people.FindVersionsAsync(request.Id, cancellationToken, request.KnownAt);
            return versions is null
                ? Result<IReadOnlyList<PersonDto>>.Failure("Person not found.")
                : Result<IReadOnlyList<PersonDto>>.Success(versions);
        }
    }
}

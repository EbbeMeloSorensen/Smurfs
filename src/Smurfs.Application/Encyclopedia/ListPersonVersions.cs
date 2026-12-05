using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves the current recorded profile timeline for one person.
/// </summary>
public static class ListPersonVersions
{
    /// <summary>
    /// Identifies the person whose non-superseded versions are requested.
    /// </summary>
    public sealed record Query(Guid Id) : IRequest<Result<IReadOnlyList<PersonDto>>>;

    /// <summary>
    /// Reads the current timeline or reports that the person is unavailable.
    /// </summary>
    public sealed class Handler(IPersonReadService people) : IRequestHandler<Query, Result<IReadOnlyList<PersonDto>>>
    {
        /// <inheritdoc />
        public async Task<Result<IReadOnlyList<PersonDto>>> Handle(Query request, CancellationToken cancellationToken)
        {
            var versions = await people.FindVersionsAsync(request.Id, cancellationToken);
            return versions is null
                ? Result<IReadOnlyList<PersonDto>>.Failure("Person not found.")
                : Result<IReadOnlyList<PersonDto>>.Success(versions);
        }
    }
}

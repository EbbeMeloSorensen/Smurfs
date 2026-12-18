using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves one Encyclopedia term by identifier.
/// </summary>
public static class TermDetails
{
    /// <summary>
    /// Identifies the term to retrieve.
    /// </summary>
    public sealed record Query(Guid Id, DateTimeOffset? KnownAt = null) : IRequest<Result<TermDto>>;

    /// <summary>
    /// Retrieves the selected term version or reports that it is unavailable.
    /// </summary>
    public sealed class Handler(ITermReadService terms) : IRequestHandler<Query, Result<TermDto>>
    {
        /// <inheritdoc />
        public async Task<Result<TermDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            var term = await terms.FindAsync(request.Id, cancellationToken, request.KnownAt);
            return term is null
                ? Result<TermDto>.Failure("Term not found.")
                : Result<TermDto>.Success(term);
        }
    }
}

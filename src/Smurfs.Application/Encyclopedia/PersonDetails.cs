using MediatR;
using Smurfs.Application.Core;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Retrieves one Encyclopedia person by identifier.
/// </summary>
public static class PersonDetails
{
    /// <summary>
    /// Identifies the person to retrieve.
    /// </summary>
    public sealed record Query(Guid Id, DateOnly? ValidOn = null, DateTimeOffset? KnownAt = null) : IRequest<Result<PersonDto>>;

    /// <summary>
    /// Retrieves the selected profile or reports that it is unavailable.
    /// </summary>
    public sealed class Handler(IPersonReadService people) : IRequestHandler<Query, Result<PersonDto>>
    {
        /// <inheritdoc />
        public async Task<Result<PersonDto>> Handle(Query request, CancellationToken cancellationToken)
        {
            var person = await people.FindAsync(request.Id, cancellationToken, request.ValidOn, request.KnownAt);
            return person is null
                ? Result<PersonDto>.Failure("Person not found.")
                : Result<PersonDto>.Success(person);
        }
    }
}

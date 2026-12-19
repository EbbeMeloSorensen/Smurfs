using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Application.Core;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Creates a glossary term and its initial recorded version.
/// </summary>
public static class CreateTerm
{
    /// <summary>
    /// Supplies the term content. The server assigns identifiers and timestamps.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class Command : IRequest<Result<Guid>>
    {
        /// <summary>
        /// Gets the required, nonblank glossary name.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the optional description of the term.
        /// </summary>
        public string? Description { get; init; }

        /// <summary>
        /// Gets the optional category of the term.
        /// </summary>
        public string? Category { get; init; }

        /// <summary>
        /// Gets the optional source of the term.
        /// </summary>
        public string? Source { get; init; }
    }

    /// <summary>
    /// Records a term and its first version in one persistence session.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Result<Guid>>
    {
        /// <summary>
        /// Validates the name and returns the term identifier after commit.
        /// </summary>
        public async Task<Result<Guid>> Handle(Command request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return Result<Guid>.Failure("Name is required.");
            }

            var now = DateTimeOffset.UtcNow;
            var term = new Term { CreatedAt = now };
            var version = new TermVersion(term)
            {
                RecordedAt = now,
                Name = request.Name.Trim(),
                Description = request.Description,
                Category = request.Category,
                Source = request.Source
            };

            await using var unitOfWork = unitOfWorkFactory.CreateUnitOfWork();
            await unitOfWork.Terms.AddAsync(version, cancellationToken);
            await unitOfWork.CompleteAsync(cancellationToken);
            return Result<Guid>.Success(term.Id);
        }
    }
}

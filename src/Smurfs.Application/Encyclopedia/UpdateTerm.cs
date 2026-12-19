using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Records a new glossary version without changing earlier knowledge snapshots.
/// </summary>
public static class UpdateTerm
{
    /// <summary>
    /// Supplies the updated term content and identifies the version being edited.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed class TermRequest
    {
        /// <summary>
        /// Gets the archive ID returned by the term read.
        /// </summary>
        public required Guid ExpectedArchiveId { get; init; }

        /// <summary>
        /// Gets the required, nonblank glossary name.
        /// </summary>
        public required string Name { get; init; }

        /// <summary>
        /// Gets the replacement description. Omission or null clears the description.
        /// </summary>
        public string? Description { get; init; }

        /// <summary>
        /// Gets the optional category of the term. Omit to keep the current value or send null to clear it.
        /// </summary>
        public string? Category
        {
            get;
            init
            {
                field = value;
                HasCategory = true;
            }
        }

        internal bool HasCategory { get; private init; }

        /// <summary>
        /// Gets the optional source of the term. Omit to keep the current value or send null to clear it.
        /// </summary>
        public string? Source
        {
            get;
            init
            {
                field = value;
                HasSource = true;
            }
        }

        internal bool HasSource { get; private init; }
    }

    /// <summary>
    /// Identifies the term and its newly recorded version.
    /// </summary>
    public sealed record CreatedTermVersion(Guid Id, Guid ArchiveId);

    /// <summary>
    /// Requests a new version of the specified term.
    /// </summary>
    public sealed record Command(Guid Id, TermRequest Content) : IRequest<Outcome>;

    /// <summary>
    /// Reports the saved version or why no write occurred.
    /// </summary>
    public sealed record Outcome(CreatedTermVersion? Version = null, string? Error = null,
        bool MissingTerm = false, bool Conflict = false);

    /// <summary>
    /// Checks the expected version and commits changes to the term content.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Outcome>
    {
        /// <inheritdoc />
        public async Task<Outcome> Handle(Command request, CancellationToken cancellationToken)
        {
            const string conflict = "The term version has changed. Reload it and retry.";
            var content = request.Content;
            if (content.ExpectedArchiveId == Guid.Empty)
            {
                return new Outcome(Error: "Supply a nonempty expectedArchiveId.");
            }

            if (string.IsNullOrWhiteSpace(content.Name))
            {
                return new Outcome(Error: "Name is required.");
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var current = await unit.Terms.FindLatestVersionAsync(request.Id, cancellationToken);
            if (current is null)
            {
                return new Outcome(MissingTerm: true);
            }

            if (current.ArchiveId != content.ExpectedArchiveId)
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            var name = content.Name.Trim();
            var category = content.HasCategory ? content.Category : current.Category;
            var source = content.HasSource ? content.Source : current.Source;
            if (name == current.Name && content.Description == current.Description &&
                category == current.Category && source == current.Source)
            {
                return new Outcome(Error: "Change the name, description, category or source before recording a new version.");
            }

            var replacement = new TermVersion(current.Term)
            {
                RecordedAt = DateTimeOffset.UtcNow,
                Name = name,
                Description = content.Description,
                Category = category,
                Source = source
            };
            if (!await unit.Terms.ReplaceVersionAsync(current.ArchiveId, replacement, cancellationToken))
            {
                return new Outcome(Error: conflict, Conflict: true);
            }

            return new Outcome(new CreatedTermVersion(request.Id, replacement.ArchiveId));
        }
    }
}

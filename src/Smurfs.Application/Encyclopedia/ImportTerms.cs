using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;
using IdConverter = Smurfs.Application.Encyclopedia.ImportPeople.LegacyIdConverter;
using TimestampConverter = Smurfs.Application.Encyclopedia.ImportPeople.LegacyTimestampConverter;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Imports legacy glossary records and their directed associations.
/// </summary>
public static class ImportTerms
{
    /// <summary>
    /// Contains the two arrays in a legacy glossary file.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Dataset(List<SourceTerm?> Records, List<Association?> RecordAssociations);

    /// <summary>
    /// Describes a glossary entry. Source is the term's citation, independent of the import source.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SourceTerm([property: JsonConverter(typeof(IdConverter))] Guid Id,
        string? Term, string? Category, string? Description, string? Source,
        [property: JsonConverter(typeof(TimestampConverter))] DateTimeOffset? Created);

    /// <summary>
    /// Identifies the subject and object by their legacy record IDs.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Association([property: JsonConverter(typeof(IdConverter))] Guid Id,
        [property: JsonConverter(typeof(IdConverter))] Guid SubjectRecordId,
        [property: JsonConverter(typeof(IdConverter))] Guid ObjectRecordId, string? Description,
        [property: JsonConverter(typeof(TimestampConverter))] DateTimeOffset? Created);

    /// <summary>
    /// Requests validation or an atomic import under a stable source name.
    /// </summary>
    public sealed record Command(string? Source, bool DryRun, IReadOnlyList<SourceTerm?> Records,
        IReadOnlyList<Association?>? Associations = null) : IRequest<ImportReport>;

    /// <summary>
    /// Reports counts and source IDs without disclosing glossary content.
    /// </summary>
    public sealed record ImportReport(bool DryRun, int Received, int NewRecords, int Imported, int Unchanged,
        IReadOnlyList<Guid> ChangedSourceIds, IReadOnlyList<Guid> DeletedSourceIds,
        IReadOnlyList<ImportPeople.Issue> Issues, ImportPeople.AssociationReport? RecordAssociations = null,
        bool Conflict = false);

    /// <summary>
    /// Compares the original versions on reruns and writes only previously unseen identities.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory factory) : IRequestHandler<Command, ImportReport>
    {
        /// <inheritdoc />
        public async Task<ImportReport> Handle(Command request, CancellationToken cancellationToken)
        {
            var source = request.Source?.Trim().ToLowerInvariant();
            var issues = new List<ImportPeople.Issue>();
            ImportReport Rejected() => new(request.DryRun, request.Records.Count, 0, 0, 0, [], [], issues);

            if (string.IsNullOrEmpty(source) || source.Length > 64 ||
                source.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')))
            {
                issues.Add(new(null, null, "Source must have 1–64 ASCII letters, digits, hyphens or underscores."));
            }

            if (request.Records.Count is < 1 or > 25_000 || request.Associations?.Count > 25_000)
            {
                issues.Add(new(null, null, "Supply 1–25000 records and at most 25000 associations."));
            }

            if (issues.Count != 0)
            {
                return Rejected();
            }

            var ids = new Dictionary<Guid, Guid>();
            for (var i = 0; i < request.Records.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = request.Records[i];
                var error = row switch
                {
                    null => "Expected a record object.",
                    _ when row.Id == Guid.Empty => "A nonempty source Id is required.",
                    _ when !ids.TryAdd(row.Id, LocalId("term", source!, row.Id)) => "Duplicate source Id.",
                    _ when string.IsNullOrWhiteSpace(row.Term) => "Term is required.",
                    _ when !ValidCreation(row.Created) => "Supply a valid Created timestamp.",
                    _ => null
                };

                if (error != null)
                {
                    issues.Add(new(i + 1, row?.Id, error, nameof(Dataset.Records)));
                }
            }

            var relations = new Dictionary<Guid, Guid>();
            var associations = request.Associations ?? [];
            for (var i = 0; i < associations.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = associations[i];
                var error = row switch
                {
                    null => "Expected an association object.",
                    _ when row.Id == Guid.Empty => "A nonempty source Id is required.",
                    _ when !relations.TryAdd(row.Id, LocalId("term-relation", source!, row.Id)) => "Duplicate source Id.",
                    _ when row.SubjectRecordId == row.ObjectRecordId || !ids.ContainsKey(row.SubjectRecordId) ||
                        !ids.ContainsKey(row.ObjectRecordId) => "Supply two distinct participant IDs from Records.",
                    _ when string.IsNullOrWhiteSpace(row.Description) => "A relationship description is required.",
                    _ when !ValidCreation(row.Created) => "Supply a valid Created timestamp.",
                    _ => null
                };

                if (error != null)
                {
                    issues.Add(new(i + 1, row?.Id, error, nameof(Dataset.RecordAssociations)));
                }
            }

            if (issues.Count != 0)
            {
                return Rejected();
            }

            await using var unit = factory.CreateUnitOfWork();
            var originals = await unit.Terms.GetInitialVersionsAsync(ids.Values, cancellationToken);
            var known = await unit.Terms.GetImportedRelationIdsAsync(relations.Values, cancellationToken);
            var terms = new List<TermVersion>();
            var links = new List<TermRelationVersion>();
            var changed = new List<Guid>();
            var deleted = new List<Guid>();
            var unchanged = 0;
            foreach (var row in request.Records.OfType<SourceTerm>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = ids[row.Id];
                var created = row.Created!.Value.ToUniversalTime();
                if (!originals.TryGetValue(id, out var first))
                {
                    terms.Add(new TermVersion(new Term(id, null) { CreatedAt = created })
                    {
                        RecordedAt = created,
                        Name = row.Term!.Trim(),
                        Description = row.Description,
                        Category = row.Category,
                        Source = row.Source
                    });
                }
                else if (first.Term.DeletedAt != null)
                {
                    deleted.Add(row.Id);
                }
                // PostgreSQL stores timestamps at microsecond precision.
                else if (first.Name == row.Term!.Trim() && first.Description == row.Description &&
                    first.Category == row.Category && first.Source == row.Source &&
                    first.RecordedAt.UtcTicks / 10 == created.UtcTicks / 10)
                {
                    unchanged++;
                }
                else
                {
                    changed.Add(row.Id);
                }
            }

            for (var i = 0; i < associations.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = associations[i]!;
                var id = relations[row.Id];
                if (known.Contains(id))
                {
                    continue;
                }

                var subject = ids[row.SubjectRecordId];
                var target = ids[row.ObjectRecordId];
                if (originals.GetValueOrDefault(subject)?.Term.DeletedAt != null ||
                    originals.GetValueOrDefault(target)?.Term.DeletedAt != null)
                {
                    issues.Add(new(i + 1, row.Id, "Both terms must be active.", nameof(Dataset.RecordAssociations)));
                    continue;
                }

                var created = row.Created!.Value.ToUniversalTime();
                links.Add(new TermRelationVersion(new TermRelation(id) { CreatedAt = created })
                {
                    RecordedAt = created,
                    SubjectTermId = subject,
                    ObjectTermId = target,
                    Description = row.Description!.Trim()
                });
            }

            if (issues.Count != 0)
            {
                return Rejected();
            }

            if (!request.DryRun && (terms.Count > 0 || links.Count > 0) &&
                !await unit.Terms.TryImportAsync(terms, links, cancellationToken))
            {
                return Rejected() with { Conflict = true };
            }

            return new(request.DryRun, ids.Count, terms.Count, request.DryRun ? 0 : terms.Count, unchanged,
                changed, deleted, issues, request.Associations == null ? null :
                    new(associations.Count, links.Count, request.DryRun ? 0 : links.Count, known.Count));
        }

        private static bool ValidCreation(DateTimeOffset? value) =>
            value > DateTimeOffset.MinValue && value < DateTimeOffset.MaxValue;

        private static Guid LocalId(string kind, string source, Guid id) =>
            new(SHA256.HashData(Encoding.UTF8.GetBytes($"legacy-{kind}:{source}:{id:D}")).AsSpan(0, 16));
    }
}

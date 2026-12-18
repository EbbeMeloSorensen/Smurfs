using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Validates and restores a native Encyclopedia export.
/// </summary>
public static class ImportEncyclopedia
{
    /// <summary>
    /// Supplies a native snapshot and specifies whether to preview the restore.
    /// </summary>
    public sealed record Command(EncyclopediaExport Snapshot, bool DryRun, DataScope Scope = DataScope.People) : IRequest<NativeImportReport>;

    /// <summary>
    /// Identifies a validation problem by collection and one-based row number, when applicable.
    /// </summary>
    public sealed record NativeImportIssue(string Collection, int? Row, string Message);

    /// <summary>
    /// Reports the number of rows in each native collection.
    /// </summary>
    public sealed record NativeImportCounts(int People, int PersonVersions, int PersonRelations, int PersonRelationVersions,
        int Terms = 0, int TermVersions = 0);

    /// <summary>
    /// Reports validation and restore outcomes without including personal data.
    /// </summary>
    public sealed record NativeImportReport(bool DryRun, NativeImportCounts Received, bool Restored, bool TargetNotEmpty, IReadOnlyList<NativeImportIssue> Issues);

    /// <summary>
    /// Checks the snapshot and delegates an atomic restore to the repository.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, NativeImportReport>
    {
        /// <inheritdoc />
        public async Task<NativeImportReport> Handle(Command request, CancellationToken cancellationToken)
        {
            var snapshot = request.Snapshot;
            var counts = new NativeImportCounts(snapshot.People?.Count ?? 0, snapshot.PersonVersions?.Count ?? 0,
                snapshot.PersonRelations?.Count ?? 0, snapshot.PersonRelationVersions?.Count ?? 0,
                snapshot.Terms?.Count ?? 0, snapshot.TermVersions?.Count ?? 0);
            var issues = new List<NativeImportIssue>();
            var glossary = request.Scope is DataScope.Glossary or DataScope.Entire;
            if (snapshot.FormatVersion != (glossary ? 2 : 1) ||
                snapshot.Scope != (glossary ? request.Scope.ToString() : null) ||
                (!glossary && (snapshot.Terms != null || snapshot.TermVersions != null)) ||
                (request.Scope == DataScope.Glossary && (counts.People != 0 || counts.PersonVersions != 0 ||
                    counts.PersonRelations != 0 || counts.PersonRelationVersions != 0)))
            {
                issues.Add(new NativeImportIssue("formatVersion", null, "The file format or scope does not match the selected scope."));
                return new NativeImportReport(request.DryRun, counts, false, false, issues);
            }

            var terms = ReadRows(glossary ? snapshot.Terms : [], "terms", row => row.Id, issues, cancellationToken);
            var termVersions = ReadRows(glossary ? snapshot.TermVersions : [], "termVersions",
                row => row.ArchiveId, issues, cancellationToken);
            ValidateTerms(terms, termVersions.Values, issues, cancellationToken);

            var people = ReadRows(snapshot.People, "people", row => row.Id, issues, cancellationToken);
            var versions = ReadRows(snapshot.PersonVersions, "personVersions", row => row.ArchiveId, issues, cancellationToken);
            var relations = ReadRows(snapshot.PersonRelations, "personRelations", row => row.Id, issues, cancellationToken);
            var relationVersions = ReadRows(snapshot.PersonRelationVersions, "personRelationVersions",
                row => row.ArchiveId, issues, cancellationToken);

            foreach (var (position, row) in versions.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!people.ContainsKey(row.PersonId))
                {
                    issues.Add(new NativeImportIssue("personVersions", position, "PersonId must reference a row in people."));
                }

                if (row.ValidFrom > row.ValidTo || row.RecordedAt > row.SupersededAt)
                {
                    issues.Add(new NativeImportIssue("personVersions", position, "Validity and recording bounds must be in chronological order."));
                }
            }

            foreach (var (position, row) in relationVersions.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!relations.ContainsKey(row.RelationId))
                {
                    issues.Add(new NativeImportIssue("personRelationVersions", position, "RelationId must reference a row in personRelations."));
                }

                if (row.SubjectPersonId == row.ObjectPersonId ||
                    !people.ContainsKey(row.SubjectPersonId) || !people.ContainsKey(row.ObjectPersonId))
                {
                    issues.Add(new NativeImportIssue("personRelationVersions", position, "The participant IDs must reference two distinct people."));
                }

                if (string.IsNullOrWhiteSpace(row.Description))
                {
                    issues.Add(new NativeImportIssue("personRelationVersions", position, "A relationship description is required."));
                }

                if ((row.ValidFrom >= row.ValidTo && row.ValidTo != DateOnly.MaxValue) || row.RecordedAt > row.SupersededAt)
                {
                    issues.Add(new NativeImportIssue("personRelationVersions", position, "Validity and recording bounds must be in chronological order."));
                }
            }

            if (issues.Count > 0)
            {
                return new NativeImportReport(request.DryRun, counts, false, false, issues);
            }

            var restoredPeople = people.Values.ToDictionary(entry => entry.Row.Id,
                entry => new Person(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredRelations = relations.Values.ToDictionary(entry => entry.Row.Id,
                entry => new PersonRelation(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredVersions = versions.Values.Select(entry => MapProfile(entry.Row, restoredPeople[entry.Row.PersonId])).ToArray();
            var restoredRelationVersions = relationVersions.Values.Select(entry => MapRelationVersion(
                entry.Row, restoredRelations[entry.Row.RelationId])).ToArray();

            var restoredTerms = terms.Values.ToDictionary(entry => entry.Row.Id,
                entry => new Term(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredTermVersions = termVersions.Values.Select(entry =>
                new TermVersion(restoredTerms[entry.Row.TermId], entry.Row.ArchiveId, entry.Row.SupersededAt)
                {
                    RecordedAt = entry.Row.RecordedAt,
                    Name = entry.Row.Name,
                    Description = entry.Row.Description
                }).ToArray();

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var empty = await unit.People.TryRestoreAsync(new EncyclopediaRestore(restoredPeople.Values,
                restoredVersions, restoredRelations.Values, restoredRelationVersions, restoredTerms.Values,
                restoredTermVersions, request.Scope), request.DryRun, cancellationToken);
            return new NativeImportReport(request.DryRun, counts, empty && !request.DryRun, !empty, []);
        }

        private static void ValidateTerms(
            Dictionary<Guid, (int Position, EncyclopediaExport.IdentityRow Row)> terms,
            IEnumerable<(int Position, EncyclopediaExport.TermVersionRow Row)> versions,
            List<NativeImportIssue> issues, CancellationToken cancellationToken)
        {
            var histories = versions.ToLookup(entry => entry.Row.TermId);
            foreach (var (position, row) in versions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!terms.ContainsKey(row.TermId))
                {
                    issues.Add(new("termVersions", position, "TermId must reference a row in terms."));
                }

                if (string.IsNullOrWhiteSpace(row.Name) || row.RecordedAt >= row.SupersededAt ||
                    row.RecordedAt.Offset != TimeSpan.Zero || row.SupersededAt.Offset != TimeSpan.Zero)
                {
                    issues.Add(new("termVersions", position, "Supply a name and a positive recording interval in UTC."));
                }
            }

            foreach (var (position, term) in terms.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expected = term.CreatedAt;
                if (expected.Offset != TimeSpan.Zero || (term.DeletedAt is { } deleted && deleted.Offset != TimeSpan.Zero))
                {
                    issues.Add(new("terms", position, "Term timestamps must be in UTC."));
                }

                foreach (var entry in histories[term.Id].OrderBy(entry => entry.Row.RecordedAt))
                {
                    if (entry.Row.RecordedAt != expected || entry.Row.RecordedAt > term.DeletedAt)
                    {
                        issues.Add(new("termVersions", entry.Position, "Term history must be contiguous from creation with no updates after deletion."));
                    }

                    expected = entry.Row.SupersededAt;
                }

                if (!histories.Contains(term.Id) || expected != DateTimeOffset.MaxValue)
                {
                    issues.Add(new("terms", position, "A term must have one current version."));
                }
            }
        }

        private static Dictionary<Guid, (int Position, T Row)> ReadRows<T>(IReadOnlyList<T>? rows,
            string collection, Func<T, Guid> key, List<NativeImportIssue> issues, CancellationToken cancellationToken) where T : class
        {
            var indexed = new Dictionary<Guid, (int, T)>();
            if (rows is null)
            {
                issues.Add(new NativeImportIssue(collection, null, "An array is required."));
                return indexed;
            }

            for (var index = 0; index < rows.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = rows[index];
                if (row is null)
                {
                    issues.Add(new NativeImportIssue(collection, index + 1, "A row object is required."));
                }
                else if (key(row) == Guid.Empty || !indexed.TryAdd(key(row), (index + 1, row)))
                {
                    issues.Add(new NativeImportIssue(collection, index + 1, "A unique nonempty row ID is required."));
                }
            }

            return indexed;
        }

        private static PersonVersion MapProfile(EncyclopediaExport.PersonVersionRow row, Person person) =>
            new(person, row.ArchiveId, row.SupersededAt)
            {
                RecordedAt = row.RecordedAt,
                ValidFrom = row.ValidFrom,
                ValidTo = row.ValidTo,
                FirstName = row.FirstName,
                Surname = row.Surname,
                Nickname = row.Nickname,
                Category = row.Category,
                Description = row.Description,
                Gender = row.Gender,
                StreetAddress = row.StreetAddress,
                PostalCode = row.PostalCode,
                City = row.City,
                Country = row.Country,
                PhoneNumber = row.PhoneNumber,
                EmailAddress = row.EmailAddress,
                LatestPossibleBirthDate = row.LatestPossibleBirthDate,
                EarliestPossibleDeathDate = row.EarliestPossibleDeathDate
            };

        private static PersonRelationVersion MapRelationVersion(EncyclopediaExport.PersonRelationVersionRow row, PersonRelation relation) =>
            new(relation, row.ArchiveId, row.SupersededAt)
            {
                SubjectPersonId = row.SubjectPersonId,
                ObjectPersonId = row.ObjectPersonId,
                Description = row.Description,
                RecordedAt = row.RecordedAt,
                ValidFrom = row.ValidFrom,
                ValidTo = row.ValidTo
            };
    }
}

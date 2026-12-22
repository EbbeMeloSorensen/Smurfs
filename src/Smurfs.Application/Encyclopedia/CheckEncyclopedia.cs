using MediatR;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Checks stored Encyclopedia data against current business rules without changing it.
/// </summary>
public static class CheckEncyclopedia
{
    /// <summary>
    /// Requests a check of the current dataset.
    /// </summary>
    public sealed record Query(DataScope Scope = DataScope.People) : IRequest<DataCheckReport>;

    /// <summary>
    /// Summarizes the active identities and versions checked.
    /// </summary>
    public sealed record DataCheckReport(int People, int PersonVersions, int Relations, int RelationVersions,
        IReadOnlyList<DataCheckFinding> Findings, int Terms = 0, int TermVersions = 0, int Places = 0, int PlaceVersions = 0,
        int Photos = 0, int PhotoVersions = 0, int TermRelations = 0, int TermRelationVersions = 0);

    /// <summary>
    /// Identifies a rule violation, its affected rows, and an available profile to open.
    /// </summary>
    public sealed record DataCheckFinding(string Rule, string RecordName, string Message, Guid? PersonId,
        Guid? RelationId, DateOnly? ProfileOn, IReadOnlyList<DataCheckInterval> Intervals, Guid? TermId = null, Guid? PlaceId = null,
        Guid? PhotoId = null);

    /// <summary>
    /// Identifies a version and its validity dates in the checked snapshot.
    /// </summary>
    public sealed record DataCheckInterval(Guid ArchiveId, DateOnly? ValidFrom, DateOnly? ValidTo);

    /// <summary>
    /// Evaluates active identities and non-superseded versions from a single snapshot.
    /// </summary>
    public sealed class Handler(IPersonReadService readService) : IRequestHandler<Query, DataCheckReport>
    {
        /// <inheritdoc />
        public async Task<DataCheckReport> Handle(Query request, CancellationToken cancellationToken)
        {
            var snapshot = await readService.ReadCurrentSnapshotAsync(cancellationToken, request.Scope);
            var people = (snapshot.People ?? []).Where(row => row.DeletedAt is null).ToDictionary(row => row.Id);
            var relations = (snapshot.PersonRelations ?? []).Where(row => row.DeletedAt is null).ToArray();
            var profiles = (snapshot.PersonVersions ?? []).Where(row => people.ContainsKey(row.PersonId))
                .OrderBy(row => row.ValidFrom).ThenByDescending(row => row.ArchiveId).ToLookup(row => row.PersonId);
            var assertions = (snapshot.PersonRelationVersions ?? []).ToLookup(row => row.RelationId);
            var findings = new List<DataCheckFinding>();

            foreach (var person in people.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CheckLifeline(person.Id, profiles[person.Id].ToArray(), findings);
            }

            var relationVersionCount = 0;
            foreach (var relation in relations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var versions = assertions[relation.Id].ToArray();
                relationVersionCount += versions.Length;
                CheckRelation(relation.Id, versions, people, profiles, findings);
            }

            var terms = (snapshot.Terms ?? []).Where(term => term.DeletedAt == null).ToArray();
            var termVersions = (snapshot.TermVersions ?? []).ToLookup(version => version.TermId);
            var termVersionCount = 0;
            foreach (var term in terms)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var versions = termVersions[term.Id].ToArray();
                termVersionCount += versions.Length;
                if (versions.Length != 1)
                {
                    findings.Add(new("term.version", term.Id.ToString(), "Expected one current term version.", null, null, null, []));
                    continue;
                }

                var version = versions[0];
                if (string.IsNullOrWhiteSpace(version.Name) || version.RecordedAt < term.CreatedAt ||
                    version.RecordedAt >= version.SupersededAt)
                {
                    findings.Add(new("term.content", string.IsNullOrWhiteSpace(version.Name) ? term.Id.ToString() : version.Name,
                        "Check the term name and recording time.", null, null, null, [], term.Id));
                }
            }

            var activeTermIds = terms.Select(term => term.Id).ToHashSet();
            var termRelations = (snapshot.TermRelations ?? []).Where(row => row.DeletedAt == null).ToArray();
            var termAssertions = (snapshot.TermRelationVersions ?? []).ToLookup(row => row.RelationId);
            var termRelationVersionCount = 0;
            foreach (var relation in termRelations)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var versions = termAssertions[relation.Id].ToArray();
                termRelationVersionCount += versions.Length;
                CheckTermRelation(relation, versions, activeTermIds, findings);
            }

            var places = (snapshot.Places ?? []).Where(place => place.DeletedAt == null).ToArray();
            var placeVersions = (snapshot.PlaceVersions ?? []).ToLookup(version => version.PlaceId);
            var placeVersionCount = 0;
            foreach (var place in places)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var versions = placeVersions[place.Id].ToArray();
                placeVersionCount += versions.Length;
                if (versions.Length != 1)
                {
                    findings.Add(new("place.version", place.Id.ToString(), "Expected one current place version.", null, null, null, []));
                    continue;
                }

                var version = versions[0];
                var error = PlaceValidation.Validate(version.Name, version.Latitude, version.Longitude);
                if (error != null || version.RecordedAt < place.CreatedAt ||
                    version.RecordedAt >= version.SupersededAt)
                {
                    findings.Add(new("place.content", string.IsNullOrWhiteSpace(version.Name) ? place.Id.ToString() : version.Name,
                        error ?? "Check the place recording time.", null, null, null, [], PlaceId: place.Id));
                }
            }

            var photos = (snapshot.Photos ?? []).Where(photo => photo.DeletedAt == null).ToArray();
            var photoVersions = (snapshot.PhotoVersions ?? []).ToLookup(version => version.PhotoId);
            var photoVersionCount = 0;
            foreach (var photo in photos)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var versions = photoVersions[photo.Id].ToArray();
                photoVersionCount += versions.Length;
                if (versions.Length != 1)
                {
                    findings.Add(new("photo.version", photo.Id.ToString(), "Expected one current photo version.", null, null, null, []));
                    continue;
                }

                var version = versions[0];
                var error = version.Validate();
                if (error != null || version.RecordedAt < photo.CreatedAt ||
                    version.RecordedAt >= version.SupersededAt)
                {
                    findings.Add(new("photo.content", string.IsNullOrWhiteSpace(version.FilePath) ? photo.Id.ToString() : version.FilePath,
                        error ?? "Check the photo recording time.", null, null, null, [], PhotoId: photo.Id));
                }
            }

            return new DataCheckReport(people.Count, profiles.Sum(group => group.Count()), relations.Length,
                relationVersionCount, findings, terms.Length, termVersionCount, places.Length, placeVersionCount,
                photos.Length, photoVersionCount, termRelations.Length, termRelationVersionCount);
        }

        private static void CheckLifeline(Guid id, EncyclopediaExport.PersonVersionRow[] versions,
            List<DataCheckFinding> findings)
        {
            var name = versions.LastOrDefault() is { } latest
                ? $"{latest.FirstName} {latest.Surname}".Trim()
                : "";
            void Report(string rule, string message, params EncyclopediaExport.PersonVersionRow[] rows) =>
                findings.Add(new DataCheckFinding(rule, string.IsNullOrEmpty(name) ? "Unnamed person" : name,
                    message, id, null, null, rows.DistinctBy(row => row.ArchiveId).Select(row => new DataCheckInterval(
                        row.ArchiveId, row.ValidFrom, row.ValidTo)).ToArray()));

            if (versions.Length == 0)
            {
                Report("person.missing-version", "The person has no current profile version.");
                return;
            }

            var first = versions[0];
            var last = versions[^1];
            var coverage = first;
            var birthBounds = new HashSet<DateOnly>();
            var deathBounds = new HashSet<DateOnly>();
            for (var index = 0; index < versions.Length; index++)
            {
                var row = versions[index];
                if (row.ValidFrom > row.ValidTo)
                {
                    Report("person.invalid-interval", "Valid from is after Valid to.", row);
                }

                if (row.LatestPossibleBirthDate != first.LatestPossibleBirthDate ||
                    row.EarliestPossibleDeathDate != first.EarliestPossibleDeathDate)
                {
                    Report("person.inconsistent-lifespan-bounds", "Lifespan bounds differ across current versions.", first, row);
                }

                if (row.LatestPossibleBirthDate is { } birth && birthBounds.Add(birth) &&
                    !PersonProfile.ContainsBirthBound(first.ValidFrom, first.ValidTo, birth))
                {
                    Report("person.birth-bound", $"The birth bound {birth:yyyy-MM-dd} is outside the first valid interval.", first, row);
                }

                if (row.EarliestPossibleDeathDate is { } death && deathBounds.Add(death) &&
                    !PersonProfile.ContainsDeathBound(last.ValidFrom, last.ValidTo, death))
                {
                    Report("person.death-bound", $"The death bound {death:yyyy-MM-dd} is outside the last valid interval.", last, row);
                }

                if (index == 0)
                {
                    continue;
                }

                if (row.ValidFrom > coverage.ValidTo)
                {
                    Report("person.gap", "There is a gap between valid intervals.", coverage, row);
                }
                else if (row.ValidFrom < coverage.ValidTo)
                {
                    Report("person.overlap", "Current valid intervals overlap.", coverage, row);
                }

                var previous = versions[index - 1];
                if (previous.ValidTo == row.ValidFrom && ProfileFields(previous) == ProfileFields(row))
                {
                    Report("person.identical-neighbors", "Consecutive valid intervals have identical profile values.", previous, row);
                }

                if (row.ValidTo > coverage.ValidTo)
                {
                    coverage = row;
                }
            }
        }

        private static EncyclopediaExport.PersonVersionRow ProfileFields(EncyclopediaExport.PersonVersionRow row) =>
            row with
            {
                ArchiveId = default,
                PersonId = default,
                ValidFrom = default,
                ValidTo = default,
                RecordedAt = default,
                SupersededAt = default,
                LatestPossibleBirthDate = null,
                EarliestPossibleDeathDate = null
            };

        private static void CheckTermRelation(EncyclopediaExport.IdentityRow relation,
            EncyclopediaExport.TermRelationVersionRow[] versions, IReadOnlySet<Guid> activeTerms,
            List<DataCheckFinding> findings)
        {
            if (versions.Length == 0)
            {
                findings.Add(new("termRelation.missing-version", "Term relation",
                    "The term relation has no current version.", null, relation.Id, null, []));
                return;
            }

            foreach (var row in versions)
            {
                var subjectActive = activeTerms.Contains(row.SubjectTermId);
                var objectActive = activeTerms.Contains(row.ObjectTermId);
                Guid? termId = subjectActive ? row.SubjectTermId : objectActive ? row.ObjectTermId : null;
                var name = string.IsNullOrWhiteSpace(row.Description) ? "Term relation" : row.Description;
                void Report(string rule, string message) =>
                    findings.Add(new("termRelation." + rule, name, message, null, relation.Id, null,
                        [new DataCheckInterval(row.ArchiveId, null, null)], TermId: termId));

                if (versions.Length > 1)
                {
                    Report("multiple-current-versions", "The term relation has more than one current version.");
                }
                if (row.SubjectTermId == row.ObjectTermId)
                {
                    Report("same-participant", "The two terms must be distinct.");
                }
                if (!subjectActive || !objectActive)
                {
                    Report("inactive-participant", "A related term is missing or soft-deleted.");
                }
                if (string.IsNullOrWhiteSpace(row.Description))
                {
                    Report("missing-description", "A description is required.");
                }
                if (row.RecordedAt < relation.CreatedAt || row.RecordedAt >= row.SupersededAt)
                {
                    Report("invalid-recording-time", "Check the term relation recording time.");
                }
            }
        }

        private static void CheckRelation(Guid id, EncyclopediaExport.PersonRelationVersionRow[] versions,
            IReadOnlyDictionary<Guid, EncyclopediaExport.IdentityRow> people,
            ILookup<Guid, EncyclopediaExport.PersonVersionRow> profiles, List<DataCheckFinding> findings)
        {
            if (versions.Length == 0)
            {
                findings.Add(new DataCheckFinding("relation.missing-version", "Relation", "The relation has no current version.",
                    null, id, null, []));
                return;
            }

            foreach (var row in versions)
            {
                var personId = new[] { row.SubjectPersonId, row.ObjectPersonId }
                    .Where(people.ContainsKey).Select(id => (Guid?) id).FirstOrDefault();
                var profileOn = personId is { } participant ? RelationProfileDate(row, profiles[participant]) : null;
                void Report(string rule, string message) =>
                    findings.Add(new DataCheckFinding(rule, string.IsNullOrWhiteSpace(row.Description) ? "Relation" : row.Description,
                        message, personId, id, profileOn, [new DataCheckInterval(row.ArchiveId, row.ValidFrom, row.ValidTo)]));

                if (versions.Length > 1)
                {
                    Report("relation.multiple-current-versions", "The relation has more than one current assertion.");
                }
                if (row.SubjectPersonId == row.ObjectPersonId)
                {
                    Report("relation.same-participant", "The two participants must be distinct.");
                }
                if (!people.ContainsKey(row.SubjectPersonId) || !people.ContainsKey(row.ObjectPersonId))
                {
                    Report("relation.inactive-participant", "A participant is missing or soft-deleted.");
                }

                if (string.IsNullOrWhiteSpace(row.Description))
                {
                    Report("relation.missing-description", "A description is required.");
                }
                if (row.ValidFrom >= row.ValidTo && row.ValidTo != DateOnly.MaxValue)
                {
                    Report("relation.invalid-interval", "Valid to must be later than Valid from.");
                }
            }
        }

        private static DateOnly? RelationProfileDate(EncyclopediaExport.PersonRelationVersionRow relation,
            IEnumerable<EncyclopediaExport.PersonVersionRow> profiles)
        {
            foreach (var profile in profiles.Reverse())
            {
                var start = relation.ValidFrom is { } from && from > profile.ValidFrom ? from : profile.ValidFrom;
                if ((profile.ValidTo == DateOnly.MaxValue || start < profile.ValidTo) &&
                    (relation.ValidTo is null || relation.ValidTo == DateOnly.MaxValue || start < relation.ValidTo))
                {
                    return start;
                }
            }

            return null;
        }
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Validates and imports a legacy Encyclopedia JSON dataset.
/// </summary>
public static class ImportPeople
{
    /// <summary>
    /// Represents one record in the legacy JSON format.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SourcePerson(
        [property: JsonConverter(typeof(LegacyIdConverter))] Guid Id, string? FirstName, string? Surname, string? Nickname, string? Address,
        string? ZipCode, string? City,
        [property: JsonConverter(typeof(LegacyTimestampConverter))] DateTimeOffset? Birthday, string? Category, bool? Dead,
        string? Description, [property: JsonConverter(typeof(LegacyTimestampConverter))] DateTimeOffset? Created);

    internal sealed class LegacyIdConverter : JsonConverter<Guid>
    {
        public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt64(out var number) && number > 0)
            {
                return Guid.ParseExact($"8b4efbbc26d883da{number:x16}", "N");
            }

            if (reader.TokenType == JsonTokenType.String && reader.TryGetGuid(out var id))
            {
                return id;
            }

            throw new JsonException("Expected a GUID or a positive integer ID.");
        }

        public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }

    internal sealed class LegacyTimestampConverter : JsonConverter<DateTimeOffset?>
    {
        public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String || !reader.TryGetDateTimeOffset(out var value))
            {
                throw new JsonException("Expected an ISO timestamp.");
            }

            var text = reader.GetString()!;
            return text.EndsWith('Z') || text.LastIndexOfAny(['+', '-']) > 9
                ? value : new DateTimeOffset(value.DateTime, TimeSpan.Zero);
        }

        public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
        {
            if (value is { } timestamp)
            {
                writer.WriteStringValue(timestamp);
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }

    /// <summary>
    /// Contains the people and directed associations in an exported dataset.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record Dataset(List<SourcePerson?> People, List<SourceAssociation?> PersonAssociations);

    /// <summary>
    /// Represents a directed association with no supplied validity dates.
    /// </summary>
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    public sealed record SourceAssociation(
        [property: JsonConverter(typeof(LegacyIdConverter))] Guid Id,
        [property: JsonConverter(typeof(LegacyIdConverter))] Guid SubjectPersonId,
        [property: JsonConverter(typeof(LegacyIdConverter))] Guid ObjectPersonId,
        string? Description, [property: JsonConverter(typeof(LegacyTimestampConverter))] DateTimeOffset? Created);

    /// <summary>
    /// Identifies the source and specifies whether to preview or commit the supplied records.
    /// </summary>
    public sealed record Command(string? Source, bool DryRun, IReadOnlyList<SourcePerson?> Records,
        IReadOnlyList<SourceAssociation?>? Associations = null) : IRequest<Report>;

    /// <summary>
    /// Identifies a rejected record by its one-based position and source ID when available.
    /// </summary>
    public sealed record Issue(int? Record, Guid? SourceId, string Message, string? Collection = null);

    /// <summary>
    /// Counts records with a supplied Dead value, including false.
    /// </summary>
    public sealed record UnmappedFields(int Dead);

    /// <summary>
    /// Summarizes the import without returning names, addresses or other source field values.
    /// </summary>
    public sealed record Report(
        bool DryRun, int Received, int NewRecords, int Imported, int Unchanged,
        IReadOnlyList<Guid> ChangedSourceIds, IReadOnlyList<Guid> DeletedSourceIds, UnmappedFields Unmapped, IReadOnlyList<Issue> Issues)
    {
        /// <summary>
        /// Summarizes the association portion of a dataset import.
        /// </summary>
        public AssociationReport? PersonAssociations { get; init; }
    }

    /// <summary>
    /// Counts received, new, imported and previously imported association identities.
    /// </summary>
    public sealed record AssociationReport(int Received, int NewRecords, int Imported, int Skipped);

    /// <summary>
    /// Maps and validates the source, classifies reruns, and commits any new records together.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Report>
    {
        /// <inheritdoc />
        public async Task<Report> Handle(Command request, CancellationToken cancellationToken)
        {
            var source = request.Source?.Trim().ToLowerInvariant();
            var issues = new List<Issue>();
            if (string.IsNullOrEmpty(source) || source.Length > 64 ||
                source.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
            {
                issues.Add(new Issue(null, null, "Source must have 1–64 ASCII letters, digits, hyphens or underscores."));
            }

            if (request.Records.Count is < 1 or > 25_000)
            {
                issues.Add(new Issue(null, null, "Supply between 1 and 25000 records."));
            }

            if (issues.Count != 0)
            {
                return new Report(request.DryRun, request.Records.Count, 0, 0, 0, [], [], new UnmappedFields(0), issues);
            }

            var ids = new HashSet<Guid>();
            var candidates = new List<SourcePerson>(request.Records.Count);
            var dead = 0;
            for (var index = 0; index < request.Records.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = request.Records[index];
                if (row is null)
                {
                    issues.Add(new Issue(index + 1, null, "Expected a person object."));
                    continue;
                }

                dead += row.Dead.HasValue ? 1 : 0;

                if (row.Id == Guid.Empty)
                {
                    issues.Add(new Issue(index + 1, null, "A nonempty source Id is required."));
                }
                else if (!ids.Add(row.Id))
                {
                    issues.Add(new Issue(index + 1, row.Id, "Duplicate source Id in this dataset."));
                }
                else if (row.Created is null)
                {
                    issues.Add(new Issue(index + 1, row.Id, "Created is required."));
                }
                else
                {
                    candidates.Add(row);
                }
            }

            var associations = new List<(int Position, Guid LocalId, SourceAssociation Row)>();
            var associationIds = new HashSet<Guid>();
            if (request.Associations is { } rows)
            {
                if (rows.Count > 25_000)
                {
                    issues.Add(new Issue(null, null, "Supply at most 25000 associations.", nameof(Dataset.PersonAssociations)));
                }
                else
                {
                    for (var index = 0; index < rows.Count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var row = rows[index];
                        var message = row switch
                        {
                            null => "Expected an association object.",
                            { Id: var id } when id == Guid.Empty => "A nonempty source Id is required.",
                            _ when !associationIds.Add(row.Id) => "Duplicate source Id in this dataset.",
                            _ when row.SubjectPersonId == row.ObjectPersonId ||
                                !ids.Contains(row.SubjectPersonId) || !ids.Contains(row.ObjectPersonId) =>
                                "Supply two distinct participant IDs from the People list.",
                            _ when string.IsNullOrWhiteSpace(row.Description) => "A relationship description is required.",
                            { Created: null } => "Created is required.",
                            _ => null
                        };

                        if (message is not null)
                        {
                            issues.Add(new Issue(index + 1, row?.Id, message, nameof(Dataset.PersonAssociations)));
                        }
                        else if (row is not null)
                        {
                            var key = System.Text.Encoding.UTF8.GetBytes($"legacy-relation:{source}:{row.Id:D}");
                            associations.Add((index + 1, new Guid(SHA256.HashData(key).AsSpan(0, 16)), row));
                        }
                    }
                }
            }

            var unmapped = new UnmappedFields(dead);
            if (issues.Count != 0)
            {
                return new Report(request.DryRun, request.Records.Count, 0, 0, 0, [], [], unmapped, issues);
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var existing = await unit.People.GetImportStatusesAsync(source!, ids, cancellationToken);
            var existingAssociations = await unit.People.GetImportedRelationIdsAsync(
                associations.Select(association => association.LocalId), cancellationToken);
            foreach (var (position, localId, row) in associations)
            {
                if (!existingAssociations.Contains(localId) &&
                    (existing.GetValueOrDefault(row.SubjectPersonId)?.IsDeleted == true ||
                     existing.GetValueOrDefault(row.ObjectPersonId)?.IsDeleted == true))
                {
                    issues.Add(new Issue(position, row.Id, "Both participants must be active people.", nameof(Dataset.PersonAssociations)));
                }
            }

            if (issues.Count != 0)
            {
                return new Report(request.DryRun, request.Records.Count, 0, 0, 0, [], [], unmapped, issues);
            }

            var people = existing.ToDictionary(entry => entry.Key, entry => entry.Value.PersonId);
            var changed = new List<Guid>();
            var deleted = new List<Guid>();
            var unchanged = 0;
            var newRecords = 0;
            var recordedAt = DateTimeOffset.UtcNow;
            foreach (var row in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row)));
                if (existing.TryGetValue(row.Id, out var stored))
                {
                    if (stored.IsDeleted)
                    {
                        deleted.Add(row.Id);
                    }
                    else if (stored.Fingerprint == fingerprint)
                    {
                        unchanged++;
                    }
                    else
                    {
                        changed.Add(row.Id);
                    }

                    continue;
                }

                newRecords++;
                if (!request.DryRun)
                {
                    var version = MapVersion(row, recordedAt);
                    people.Add(row.Id, version.PersonId);
                    await unit.People.AddImportedAsync(source!, row.Id, fingerprint, version, cancellationToken);
                }
            }

            var newAssociations = associations.Count - existingAssociations.Count;
            if (!request.DryRun)
            {
                foreach (var (_, localId, row) in associations)
                {
                    if (existingAssociations.Contains(localId))
                    {
                        continue;
                    }

                    var relation = new PersonRelation(localId) { CreatedAt = row.Created!.Value.ToUniversalTime() };
                    unit.People.AddImportedRelation(new PersonRelationVersion(relation)
                    {
                        SubjectPersonId = people[row.SubjectPersonId],
                        ObjectPersonId = people[row.ObjectPersonId],
                        Description = row.Description!.Trim(),
                        RecordedAt = recordedAt
                    });
                }
            }

            if (!request.DryRun && (newRecords > 0 || newAssociations > 0))
            {
                await unit.CompleteAsync(cancellationToken);
            }

            return new Report(
                request.DryRun, request.Records.Count, newRecords, request.DryRun ? 0 : newRecords,
                unchanged, changed, deleted, unmapped, issues)
            {
                PersonAssociations = request.Associations is null ? null :
                    new AssociationReport(associations.Count, newAssociations,
                        request.DryRun ? 0 : newAssociations, existingAssociations.Count)
            };
        }

        private static PersonVersion MapVersion(SourcePerson row, DateTimeOffset recordedAt)
        {
            DateOnly? birthday = row.Birthday is { } value ? DateOnly.FromDateTime(value.DateTime) : null;
            var createdAt = row.Created!.Value.ToUniversalTime();
            return new PersonVersion(new Person { CreatedAt = createdAt })
            {
                RecordedAt = recordedAt,
                ValidFrom = birthday ?? DateOnly.FromDateTime(createdAt.UtcDateTime),
                LatestPossibleBirthDate = birthday,
                FirstName = row.FirstName,
                Surname = row.Surname,
                Nickname = row.Nickname,
                Category = row.Category,
                Description = row.Description,
                StreetAddress = row.Address,
                PostalCode = row.ZipCode,
                City = row.City
            };
        }
    }
}

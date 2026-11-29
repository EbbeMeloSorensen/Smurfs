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
        Guid Id, string? FirstName, string? Surname, string? Nickname, string? Address,
        string? ZipCode, string? City, DateTimeOffset? Birthday, string? Category, bool? Dead,
        string? Description, DateTimeOffset? Created);

    /// <summary>
    /// Identifies the source and specifies whether to preview or commit the supplied records.
    /// </summary>
    public sealed record Command(string? Source, bool DryRun, IReadOnlyList<SourcePerson?> Records) : IRequest<Report>;

    /// <summary>
    /// Identifies a rejected record by its one-based position and source ID when available.
    /// </summary>
    public sealed record Issue(int? Record, Guid? SourceId, string Message);

    /// <summary>
    /// Counts records with a supplied Dead value, including false.
    /// </summary>
    public sealed record UnmappedFields(int Dead);

    /// <summary>
    /// Summarizes the import without returning names, addresses or other source field values.
    /// </summary>
    public sealed record Report(
        bool DryRun, int Received, int NewRecords, int Imported, int Unchanged,
        IReadOnlyList<Guid> ChangedSourceIds, IReadOnlyList<Guid> DeletedSourceIds, UnmappedFields Unmapped, IReadOnlyList<Issue> Issues);

    /// <summary>
    /// Maps and validates the source, classifies reruns, and commits any new records together.
    /// </summary>
    public sealed class Handler(IUnitOfWorkFactory unitOfWorkFactory) : IRequestHandler<Command, Report>
    {
        private static readonly DateOnly UnknownBirthdayStart = new(1900, 1, 1);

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

            var unmapped = new UnmappedFields(dead);
            if (issues.Count != 0)
            {
                return new Report(request.DryRun, request.Records.Count, 0, 0, 0, [], [], unmapped, issues);
            }

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var existing = await unit.People.GetImportStatusesAsync(source!, ids, cancellationToken);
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
                    await unit.People.AddImportedAsync(
                        source!, row.Id, fingerprint, MapVersion(row, recordedAt), cancellationToken);
                }
            }

            if (!request.DryRun && newRecords > 0)
            {
                await unit.CompleteAsync(cancellationToken);
            }

            return new Report(
                request.DryRun, request.Records.Count, newRecords, request.DryRun ? 0 : newRecords,
                unchanged, changed, deleted, unmapped, issues);
        }

        private static PersonVersion MapVersion(SourcePerson row, DateTimeOffset recordedAt)
        {
            var birthday = row.Birthday is { } value ? DateOnly.FromDateTime(value.DateTime) : (DateOnly?)null;
            return new PersonVersion(new Person { CreatedAt = row.Created!.Value.ToUniversalTime() })
            {
                RecordedAt = recordedAt,
                ValidFrom = birthday ?? UnknownBirthdayStart,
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

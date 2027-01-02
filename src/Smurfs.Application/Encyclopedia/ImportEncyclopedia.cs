using MediatR;
using Smurfs.Application.Encyclopedia.Inventory;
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
    /// Determines whether an original repository association is restored.
    /// </summary>
    public enum RestorePurpose
    {
        /// <summary>
        /// Restore the original installation including its active pairing.
        /// </summary>
        DisasterRecovery = 1,

        /// <summary>
        /// Restore history without enabling writes to the original repository.
        /// </summary>
        IndependentCopy = 2
    }

    /// <summary>
    /// Supplies a native snapshot and specifies whether to preview the restore.
    /// </summary>
    public sealed record Command(EncyclopediaExport Snapshot, bool DryRun, DataScope Scope = DataScope.People,
        RestorePurpose? Purpose = null) : IRequest<NativeImportReport>;

    /// <summary>
    /// Identifies a validation problem by collection and one-based row number, when applicable.
    /// </summary>
    public sealed record NativeImportIssue(string Collection, int? Row, string Message);

    /// <summary>
    /// Reports the number of rows in each native collection.
    /// </summary>
    public sealed record NativeImportCounts(int People, int PersonVersions, int PersonRelations, int PersonRelationVersions,
        int Terms = 0, int TermVersions = 0, int Places = 0, int PlaceVersions = 0,
        int TermRelations = 0, int TermRelationVersions = 0, int Photos = 0, int PhotoVersions = 0,
        int PhotoAssets = 0, int PhotoImportSources = 0, int PhotoRepositories = 0,
        int PhotoSourceCollections = 0, int PhotoRegistrationReceipts = 0, int UnnamedPhotoSourceIds = 0,
        int PhotoBulkReceipts = 0);

    /// <summary>
    /// Reports validation and restore outcomes without including personal data.
    /// </summary>
    public sealed record NativeImportReport(bool DryRun, NativeImportCounts Received, bool Restored, bool TargetNotEmpty, IReadOnlyList<NativeImportIssue> Issues,
        bool LegacyEntire = false, bool MissingPhotos = false, bool MissingPhotoAssets = false,
        bool MissingPhotoCatalog = false, Guid? BackupRepositoryId = null, bool RestorePairing = false,
        string? Scope = null, string? Purpose = null);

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
                snapshot.Terms?.Count ?? 0, snapshot.TermVersions?.Count ?? 0,
                snapshot.Places?.Count ?? 0, snapshot.PlaceVersions?.Count ?? 0,
                snapshot.TermRelations?.Count ?? 0, snapshot.TermRelationVersions?.Count ?? 0,
                snapshot.Photos?.Count ?? 0, snapshot.PhotoVersions?.Count ?? 0,
                snapshot.PhotoAssets?.Count ?? 0, snapshot.PhotoImportSources?.Count ?? 0,
                snapshot.PhotoRepository == null ? 0 : 1, snapshot.PhotoSourceCollections?.Count ?? 0,
                snapshot.PhotoRegistrationReceipts?.Count ?? 0, snapshot.UnnamedPhotoSourceIds?.Count ?? 0,
                snapshot.PhotoBulkReceipts?.Count ?? 0);
            var issues = new List<NativeImportIssue>();
            var version = snapshot.FormatVersion;
            var allScopesSupported = version is 6 or 7 or 8 or 9 or EncyclopediaExport.CurrentFormatVersion;
            var supported = allScopesSupported || (request.Scope switch
            {
                DataScope.People => version == 1,
                DataScope.Glossary => version is 2 or 4,
                DataScope.Places => version == 3,
                DataScope.Photos => version == 5,
                DataScope.Entire => version is 2 or 3 or 4 or 5,
                _ => false
            });
            var expectedScope = version == 1 ? null : request.Scope.ToString();
            var includePeople = request.Scope is DataScope.People or DataScope.Entire;
            var glossary = request.Scope is DataScope.Glossary or DataScope.Entire;
            var legacyEntire = request.Scope == DataScope.Entire && version == 2;
            var includePlaces = request.Scope == DataScope.Places || (request.Scope == DataScope.Entire && !legacyEntire);
            var missingPhotos = request.Scope == DataScope.Entire && version is 2 or 3 or 4;
            var includePhotos = request.Scope == DataScope.Photos || (request.Scope == DataScope.Entire && !missingPhotos);
            var withAssets = includePhotos && version >= 7;
            var withCatalog = includePhotos && version >= 9;
            var pairing = withCatalog && request.Purpose == RestorePurpose.DisasterRecovery ? snapshot.PhotoRepository : null;
            NativeImportReport Report(bool restored = false, bool occupied = false) =>
                new(request.DryRun, counts, restored, occupied, issues, legacyEntire, missingPhotos,
                    includePhotos && !withAssets, includePhotos && !withCatalog, snapshot.PhotoRepository?.Id,
                    pairing != null, request.Scope.ToString(), request.Purpose?.ToString());

            if (request.Purpose is { } purpose && !Enum.IsDefined(purpose) ||
                includePhotos && !request.DryRun && request.Purpose == null)
            {
                issues.Add(new("purpose", null, "Choose DisasterRecovery or IndependentCopy to restore photos."));
            }

            var withRelations = glossary && version >= 4;
            if (!supported || snapshot.Scope != expectedScope ||
                (!includePeople && allScopesSupported && (snapshot.People != null || snapshot.PersonVersions != null ||
                    snapshot.PersonRelations != null || snapshot.PersonRelationVersions != null)) ||
                (!withRelations && (snapshot.TermRelations != null || snapshot.TermRelationVersions != null)) ||
                (!glossary && (snapshot.Terms != null || snapshot.TermVersions != null)) ||
                (!includePlaces && (snapshot.Places != null || snapshot.PlaceVersions != null)) ||
                ((!withCatalog || version < 10) && snapshot.PhotoBulkReceipts != null) ||
                (!withCatalog && (snapshot.PhotoRepository != null || snapshot.PhotoSourceCollections != null ||
                    snapshot.PhotoRegistrationReceipts != null || snapshot.UnnamedPhotoSourceIds != null)) ||
                (!withAssets && (snapshot.PhotoAssets != null || snapshot.PhotoImportSources != null)) ||
                (!includePhotos && (snapshot.Photos != null || snapshot.PhotoVersions != null)) ||
                (!includePeople &&
                    (counts.People != 0 || counts.PersonVersions != 0 ||
                        counts.PersonRelations != 0 || counts.PersonRelationVersions != 0)))
            {
                issues.Add(new NativeImportIssue("formatVersion", null, "The file format or scope does not match the selected scope."));
                return Report();
            }

            var terms = ReadRows(glossary ? snapshot.Terms : [], "terms", row => row.Id, issues, cancellationToken);
            var termVersions = ReadRows(glossary ? snapshot.TermVersions : [], "termVersions",
                row => row.ArchiveId, issues, cancellationToken);
            ValidateHistory("term", terms, termVersions.Values.Select(entry =>
                (entry.Position, entry.Row.TermId, entry.Row.RecordedAt, entry.Row.SupersededAt,
                    string.IsNullOrWhiteSpace(entry.Row.Name) ? "Name is required." : null)), issues, cancellationToken);

            var termRelations = ReadRows(withRelations ? snapshot.TermRelations : [], "termRelations",
                row => row.Id, issues, cancellationToken);
            var assertions = ReadRows(withRelations ? snapshot.TermRelationVersions : [], "termRelationVersions",
                row => row.ArchiveId, issues, cancellationToken);
            ValidateHistory("termRelation", termRelations, assertions.Values.Select(entry =>
                (entry.Position, entry.Row.RelationId, entry.Row.RecordedAt, entry.Row.SupersededAt,
                    string.IsNullOrWhiteSpace(entry.Row.Description) ? "A relationship description is required." : null)),
                issues, cancellationToken);
            foreach (var (position, row) in assertions.Values)
            {
                if (row.SubjectTermId == row.ObjectTermId || !terms.ContainsKey(row.SubjectTermId) ||
                    !terms.ContainsKey(row.ObjectTermId))
                {
                    issues.Add(new("termRelationVersions", position, "The participant IDs must reference two distinct terms."));
                }
            }

            var places = ReadRows(includePlaces ? snapshot.Places : [], "places", row => row.Id, issues, cancellationToken);
            var placeVersions = ReadRows(includePlaces ? snapshot.PlaceVersions : [], "placeVersions",
                row => row.ArchiveId, issues, cancellationToken);
            ValidateHistory("place", places, placeVersions.Values.Select(entry =>
                (entry.Position, entry.Row.PlaceId, entry.Row.RecordedAt, entry.Row.SupersededAt,
                    PlaceValidation.Validate(entry.Row.Name, entry.Row.Latitude, entry.Row.Longitude))), issues, cancellationToken);

            var photos = ReadRows(includePhotos ? snapshot.Photos : [], "photos", row => row.Id, issues, cancellationToken);
            var photoVersions = ReadRows(includePhotos ? snapshot.PhotoVersions : [], "photoVersions",
                row => row.ArchiveId, issues, cancellationToken);
            ValidateHistory("photo", photos, photoVersions.Values.Select(entry =>
                (entry.Position, entry.Row.PhotoId, entry.Row.RecordedAt, entry.Row.SupersededAt,
                    entry.Row.ValidateVersion(version))), issues, cancellationToken);

            var assets = ReadRows(withAssets ? snapshot.PhotoAssets : [], "photoAssets", row => row.Id, issues, cancellationToken);
            var sources = ReadRows(withAssets ? snapshot.PhotoImportSources : [], "photoImportSources",
                row => row.Id, issues, cancellationToken);
            ValidateAssets(assets, sources.Values, photoVersions.Values, issues, cancellationToken);
            var collections = ReadRows(withCatalog ? snapshot.PhotoSourceCollections : [], "photoSourceCollections",
                row => row.Id, issues, cancellationToken);
            var bulk = ReadRows(withCatalog && version >= 10 ? snapshot.PhotoBulkReceipts : [], "photoBulkReceipts",
                row => row.OperationId, issues, cancellationToken);
            foreach (var (position, receipt) in bulk.Values)
            {
                var ids = receipt.Archives?.Split(',', StringSplitOptions.RemoveEmptyEntries);
                if (receipt.RequestHash is not { Length: 64 } || !receipt.RequestHash.All(Uri.IsHexDigit) ||
                    ids == null || ids.Length > 1000 || ids.Distinct().Count() != ids.Length ||
                    ids.Any(value => !Guid.TryParseExact(value, "D", out var id) || !photoVersions.ContainsKey(id)) ||
                    string.Join(",", ids) != receipt.Archives)
                {
                    issues.Add(new("photoBulkReceipts", position, "Invalid operation hash or archive references."));
                }
            }

            var receipts = ReadRows(withCatalog ? snapshot.PhotoRegistrationReceipts : [], "photoRegistrationReceipts",
                row => row.OperationId, issues, cancellationToken);
            if (withCatalog)
            {
                if (snapshot.PhotoRepository is { } repository && !PhotoPairing.Valid(repository))
                {
                    issues.Add(new("photoRepository", null, "Invalid repository identity, display name or UTC creation time."));
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (position, row) in collections.Values)
                {
                    if (!PhotoCollections.ValidName(row.Name) || row.NormalizedName != row.Name.ToUpperInvariant() ||
                        !names.Add(row.NormalizedName))
                    {
                        issues.Add(new("photoSourceCollections", position, "Supply a unique normalized collection name."));
                    }
                }

                var unnamed = sources.Values.Select(item => item.Row.SourceId).Except(collections.Keys).ToHashSet();
                if (snapshot.UnnamedPhotoSourceIds is not { } ids || ids.Count != unnamed.Count || !unnamed.SetEquals(ids))
                {
                    issues.Add(new("unnamedPhotoSourceIds", null, "List each unnamed occurrence collection ID exactly once."));
                }

                var links = photoVersions.Values.Select(item => (item.Row.PhotoId, item.Row.PhotoAssetId)).ToHashSet();
                foreach (var (position, receipt) in receipts.Values)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (receipt.RequestHash is not { Length: 64 } || !receipt.RequestHash.All(Uri.IsHexDigit) ||
                        !photos.ContainsKey(receipt.PhotoId) || !assets.ContainsKey(receipt.PhotoAssetId) ||
                        !sources.TryGetValue(receipt.PhotoImportSourceId, out var occurrence) ||
                        occurrence.Row.PhotoAssetId != receipt.PhotoAssetId ||
                        !links.Contains((receipt.PhotoId, receipt.PhotoAssetId)))
                    {
                        issues.Add(new("photoRegistrationReceipts", position,
                            "Supply a valid request fingerprint and matching photo, asset and occurrence."));
                    }
                }
            }

            var people = ReadRows(includePeople ? snapshot.People : [], "people", row => row.Id, issues, cancellationToken);
            var versions = ReadRows(includePeople ? snapshot.PersonVersions : [], "personVersions", row => row.ArchiveId, issues, cancellationToken);
            var relations = ReadRows(includePeople ? snapshot.PersonRelations : [], "personRelations", row => row.Id, issues, cancellationToken);
            var relationVersions = ReadRows(includePeople ? snapshot.PersonRelationVersions : [], "personRelationVersions",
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
                return Report();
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
                    Description = entry.Row.Description,
                    Category = entry.Row.Category,
                    Source = entry.Row.Source
                }).ToArray();

            var restoredTermRelations = termRelations.Values.ToDictionary(entry => entry.Row.Id,
                entry => new TermRelation(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredAssertions = assertions.Values.Select(entry =>
                new TermRelationVersion(restoredTermRelations[entry.Row.RelationId], entry.Row.ArchiveId, entry.Row.SupersededAt)
                {
                    SubjectTermId = entry.Row.SubjectTermId,
                    ObjectTermId = entry.Row.ObjectTermId,
                    Description = entry.Row.Description,
                    RecordedAt = entry.Row.RecordedAt
                }).ToArray();

            var restoredPlaces = places.Values.ToDictionary(entry => entry.Row.Id,
                entry => new Place(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredPlaceVersions = placeVersions.Values.Select(entry =>
                new PlaceVersion(restoredPlaces[entry.Row.PlaceId], entry.Row.ArchiveId, entry.Row.SupersededAt)
                {
                    RecordedAt = entry.Row.RecordedAt,
                    Name = entry.Row.Name,
                    Latitude = entry.Row.Latitude,
                    Longitude = entry.Row.Longitude
                }).ToArray();

            var restoredAssets = assets.Values.Select(entry => entry.Row).ToDictionary(row => row.Id,
                row => new PhotoAsset(row.Id)
                {
                    CreatedAt = row.CreatedAt,
                    RelativePath = row.RelativePath,
                    FileHash = row.FileHash,
                    FileSize = row.FileSize,
                    FileType = row.FileType,
                    Width = row.Width,
                    Height = row.Height,
                    Orientation = row.Orientation,
                    CameraMake = row.CameraMake,
                    CameraModel = row.CameraModel
                });
            var restoredSources = sources.Values.Select(entry => entry.Row).Select(row =>
                new PhotoImportSource(restoredAssets[row.PhotoAssetId], row.Id)
                {
                    SourceId = row.SourceId,
                    OriginalFileName = row.OriginalFileName,
                    OriginalRelativePath = row.OriginalRelativePath,
                    ImportedAt = row.ImportedAt,
                    ExtractedMetadata = row.ExtractedMetadata
                }).ToArray();
            var restoredPhotos = photos.Values.ToDictionary(entry => entry.Row.Id,
                entry => new Photo(entry.Row.Id, entry.Row.DeletedAt) { CreatedAt = entry.Row.CreatedAt });
            var restoredPhotoVersions = photoVersions.Values.Select(entry =>
                entry.Row.CreateVersion(restoredPhotos[entry.Row.PhotoId], entry.Row.RecordedAt,
                    entry.Row.ArchiveId, entry.Row.SupersededAt,
                    entry.Row.PhotoAssetId is { } id ? restoredAssets[id] : null)).ToArray();

            await using var unit = unitOfWorkFactory.CreateUnitOfWork();
            var empty = await unit.People.TryRestoreAsync(new EncyclopediaRestore(restoredPeople.Values,
                restoredVersions, restoredRelations.Values, restoredRelationVersions, restoredTerms.Values,
                restoredTermVersions, restoredPlaces.Values, restoredPlaceVersions, restoredTermRelations.Values,
                restoredAssertions, restoredPhotos.Values, restoredPhotoVersions,
                restoredAssets.Values, restoredSources, request.Scope, pairing,
                collections.Values.Select(item => item.Row).ToArray(), receipts.Values.Select(item => item.Row).ToArray(),
                bulk.Values.Select(item => item.Row).ToArray()),
                request.DryRun, cancellationToken);
            return Report(empty && !request.DryRun, !empty);
        }

        private static void ValidateHistory(string kind,
            Dictionary<Guid, (int Position, EncyclopediaExport.IdentityRow Row)> identities,
            IEnumerable<(int Position, Guid Id, DateTimeOffset RecordedAt, DateTimeOffset SupersededAt, string? Error)> versions,
            List<NativeImportIssue> issues, CancellationToken cancellationToken)
        {
            var collection = kind + "s";
            var versionCollection = kind + "Versions";
            var histories = versions.ToLookup(version => version.Id);
            foreach (var history in histories)
            {
                foreach (var version in history)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!identities.ContainsKey(version.Id))
                    {
                        issues.Add(new(versionCollection, version.Position, $"The {kind} ID must reference a row in {collection}."));
                    }

                    if (version.Error != null)
                    {
                        issues.Add(new(versionCollection, version.Position, version.Error));
                    }

                    if (version.RecordedAt >= version.SupersededAt || version.RecordedAt.Offset != TimeSpan.Zero ||
                        version.SupersededAt.Offset != TimeSpan.Zero)
                    {
                        issues.Add(new(versionCollection, version.Position, "Supply a positive recording interval in UTC."));
                    }
                }
            }

            foreach (var (position, identity) in identities.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expected = identity.CreatedAt;
                if (expected.Offset != TimeSpan.Zero || (identity.DeletedAt is { } deleted && deleted.Offset != TimeSpan.Zero))
                {
                    issues.Add(new(collection, position, "Timestamps must be in UTC."));
                }

                foreach (var entry in histories[identity.Id].OrderBy(entry => entry.RecordedAt))
                {
                    if (entry.RecordedAt != expected || entry.RecordedAt > identity.DeletedAt)
                    {
                        issues.Add(new(versionCollection, entry.Position,
                            "History must be contiguous from creation with no updates after deletion."));
                    }

                    expected = entry.SupersededAt;
                }

                if (!histories.Contains(identity.Id) || expected != DateTimeOffset.MaxValue)
                {
                    issues.Add(new(collection, position, $"A {kind} must have one current version."));
                }
            }
        }

        private static void ValidateAssets(
            Dictionary<Guid, (int Position, EncyclopediaExport.PhotoAssetRow Row)> assets,
            IEnumerable<(int Position, EncyclopediaExport.PhotoImportSourceRow Row)> sources,
            IEnumerable<(int Position, EncyclopediaExport.PhotoVersionRow Row)> versions,
            List<NativeImportIssue> issues, CancellationToken cancellationToken)
        {
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (position, row) in assets.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (row.FileHash is not { Length: 64 } || !row.FileHash.All(Uri.IsHexDigit) || !hashes.Add(row.FileHash))
                {
                    issues.Add(new("photoAssets", position, "Supply a unique hexadecimal SHA-256 digest."));
                }

                if (RelativePath(row.RelativePath) is not { } path ||
                    !ManagedPhotoPath.IsValid(path) || !paths.Add(path.ToUpperInvariant()))
                {
                    issues.Add(new("photoAssets", position, "Supply a unique managed Photos/year path. Legacy Originals paths are unsupported."));
                }

                if (row.FileSize < 0 || string.IsNullOrWhiteSpace(row.FileType) || row.CreatedAt.Offset != TimeSpan.Zero)
                {
                    issues.Add(new("photoAssets", position, "Supply a nonnegative size, file type and UTC creation time."));
                }
            }

            var occurrences = new HashSet<(Guid Source, string Path, Guid Asset)>();
            foreach (var (position, row) in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!assets.ContainsKey(row.PhotoAssetId))
                {
                    issues.Add(new("photoImportSources", position, "The asset ID must reference a row in photoAssets."));
                }

                if (row.SourceId == Guid.Empty || string.IsNullOrWhiteSpace(row.OriginalFileName) ||
                    row.ImportedAt.Offset != TimeSpan.Zero || RelativePath(row.OriginalRelativePath) is not { } path ||
                    !occurrences.Add((row.SourceId, path, row.PhotoAssetId)))
                {
                    issues.Add(new("photoImportSources", position, "Supply a unique source occurrence with a file name, relative path and UTC import time."));
                }
            }

            foreach (var (position, row) in versions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (row.PhotoAssetId is { } id && !assets.ContainsKey(id))
                {
                    issues.Add(new("photoVersions", position, "The asset ID must reference a row in photoAssets."));
                }
            }
        }

        private static string? RelativePath(string? value)
        {
            var path = value?.Replace('\\', '/');
            return string.IsNullOrWhiteSpace(path) || path.Contains(':') ||
                path.Split('/').Any(part => part is "" or "." or "..") ? null : path;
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

using Smurfs.Domain.Encyclopedia;

namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Holds the entities in a validated native snapshot.
/// </summary>
public sealed record EncyclopediaRestore(
    IReadOnlyCollection<Person> People,
    IReadOnlyCollection<PersonVersion> PersonVersions,
    IReadOnlyCollection<PersonRelation> PersonRelations,
    IReadOnlyCollection<PersonRelationVersion> PersonRelationVersions,
    IReadOnlyCollection<Term> Terms,
    IReadOnlyCollection<TermVersion> TermVersions,
    IReadOnlyCollection<Place> Places,
    IReadOnlyCollection<PlaceVersion> PlaceVersions,
    IReadOnlyCollection<TermRelation> TermRelations,
    IReadOnlyCollection<TermRelationVersion> TermRelationVersions,
    IReadOnlyCollection<Photo> Photos,
    IReadOnlyCollection<PhotoVersion> PhotoVersions,
    IReadOnlyCollection<PhotoAsset> PhotoAssets,
    IReadOnlyCollection<PhotoImportSource> PhotoImportSources,
    DataScope Scope,
    PhotoRepositoryIdentity? PhotoRepository,
    IReadOnlyCollection<PhotoSourceCollection> PhotoSourceCollections,
    IReadOnlyCollection<PhotoRegistrationReceipt> PhotoRegistrationReceipts,
    IReadOnlyCollection<PhotoBulkReceipt> PhotoBulkReceipts);

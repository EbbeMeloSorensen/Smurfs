namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Reports the number of Encyclopedia rows removed by a committed clear.
/// </summary>
public sealed record EncyclopediaClearResult(
    int People, int PersonVersions, int PersonImportReferences, int PersonRelations, int PersonRelationVersions,
    int Terms = 0, int TermVersions = 0, int Places = 0, int PlaceVersions = 0,
    int TermRelations = 0, int TermRelationVersions = 0, int Photos = 0, int PhotoVersions = 0,
    int PhotoAssets = 0, int PhotoImportSources = 0, int PhotoRepositories = 0,
    int PhotoSourceCollections = 0, int PhotoRegistrationReceipts = 0, int PhotoBulkReceipts = 0);

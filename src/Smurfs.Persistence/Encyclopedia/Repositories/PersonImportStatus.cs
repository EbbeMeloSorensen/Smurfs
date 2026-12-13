namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Describes the stored source fingerprint and whether its person was deleted.
/// </summary>
public sealed record PersonImportStatus(string Fingerprint, bool IsDeleted, Guid PersonId);

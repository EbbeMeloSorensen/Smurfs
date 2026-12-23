namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Binds a caller's operation to the committed result and a fingerprint of its original request.
/// </summary>
public sealed record PhotoRegistrationReceipt(Guid OperationId, string RequestHash, Guid PhotoId,
    Guid PhotoAssetId, Guid PhotoImportSourceId);

/// <summary>
/// Indicates a concurrent registration won a database uniqueness race.
/// </summary>
public sealed class PhotoRegistrationConflictException(Exception innerException)
    : Exception("Another registration claimed the operation, asset, path or source.", innerException);

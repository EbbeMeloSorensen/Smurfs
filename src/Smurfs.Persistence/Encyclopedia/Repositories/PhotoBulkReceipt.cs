namespace Smurfs.Persistence.Encyclopedia.Repositories;

/// <summary>
/// Identifies an approved operation and the immutable archives it created.
/// </summary>
public sealed record PhotoBulkReceipt(Guid OperationId, string RequestHash, string Archives);

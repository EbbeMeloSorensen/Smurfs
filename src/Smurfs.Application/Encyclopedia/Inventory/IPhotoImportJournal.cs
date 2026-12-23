namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Describes one in-flight occurrence. Published means the original was verified before registration.
/// </summary>
public sealed record PendingPhotoImport(RegisterPhoto.Command Command, bool Published);

/// <summary>
/// Persists the single outstanding registration while the caller owns the repository import lock.
/// </summary>
public interface IPhotoImportJournal : IDisposable
{
    /// <summary>
    /// Gets the last durable checkpoint, if any.
    /// </summary>
    PendingPhotoImport? Pending { get; }

    /// <summary>
    /// Flushes a checkpoint before the next external side effect.
    /// </summary>
    void Save(PendingPhotoImport checkpoint);

    /// <summary>
    /// Clears the checkpoint after the occurrence has been confirmed.
    /// </summary>
    void Complete();
}

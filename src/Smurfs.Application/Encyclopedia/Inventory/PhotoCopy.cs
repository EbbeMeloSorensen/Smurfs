namespace Smurfs.Application.Encyclopedia.Inventory;

/// <summary>
/// Publishes a single inventoried source after checking the staged bytes.
/// </summary>
public interface IPhotoPublisher : IPhotoRepositoryStorage
{
    /// <summary>
    /// Copies to a new relative destination or throws without replacing an existing original.
    /// </summary>
    void Publish(string source, InventoryEntry entry, string destination);

    /// <summary>
    /// Rejects a changed or inaccessible source occurrence before recording its provenance.
    /// </summary>
    void VerifySource(string source, InventoryEntry entry);
}

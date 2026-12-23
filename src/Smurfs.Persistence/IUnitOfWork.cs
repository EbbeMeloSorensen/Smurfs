using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.Persistence.VillageLife.Repositories;

namespace Smurfs.Persistence;

/// <summary>
/// Owns repositories and a commit boundary for one persistence session.
/// </summary>
/// <remarks>
/// Dispose asynchronously after use. Transaction guarantees depend on the implementation; disposal does not implicitly commit.
/// </remarks>
public interface IUnitOfWork : IAsyncDisposable
{
    /// <summary>
    /// Gets the Smurf repository participating in this session.
    /// </summary>
    ISmurfRepository Smurfs { get; }

    /// <summary>
    /// Gets the Encyclopedia person repository participating in this session.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The adapter does not support the Encyclopedia model.
    /// </exception>
    IPersonRepository People { get; }

    /// <summary>
    /// Gets the Encyclopedia term repository participating in this session.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The adapter does not support the Encyclopedia model.
    /// </exception>
    ITermRepository Terms { get; }

    /// <summary>
    /// Gets the Encyclopedia place repository participating in this session.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The adapter does not support the Encyclopedia model.
    /// </exception>
    IPlaceRepository Places { get; }

    /// <summary>
    /// Gets the Encyclopedia photo repository participating in this session.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The adapter does not support the Encyclopedia model.
    /// </exception>
    IPhotoRepository Photos { get; }

    /// <summary>
    /// Gets the managed photo asset and provenance repository for this session.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The adapter does not support the Encyclopedia model.
    /// </exception>
    IPhotoAssetRepository PhotoAssets { get; }

    /// <summary>
    /// Persists changes staged in this session.
    /// </summary>
    /// <param name="cancellationToken">
    /// Requests cancellation of the commit.
    /// </param>
    /// <returns>
    /// A task representing the commit operation.
    /// </returns>
    Task CompleteAsync(
        CancellationToken cancellationToken = default);
}

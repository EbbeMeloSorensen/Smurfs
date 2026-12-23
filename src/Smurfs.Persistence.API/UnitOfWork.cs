using Smurfs.Persistence.API.Repositories;
using Smurfs.Persistence.Encyclopedia.Repositories;
using Smurfs.Persistence.VillageLife.Repositories;

namespace Smurfs.Persistence.API;

/// <summary>
/// Reserved HTTP write-adapter skeleton; not implemented or registered by the login/list milestone.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    /// <inheritdoc />
    public ISmurfRepository Smurfs { get; }

    IPersonRepository IUnitOfWork.People =>
        throw new NotSupportedException("This adapter does not support the Encyclopedia model.");

    ITermRepository IUnitOfWork.Terms =>
        throw new NotSupportedException("This adapter does not support the Encyclopedia model.");

    IPlaceRepository IUnitOfWork.Places =>
        throw new NotSupportedException("This adapter does not support the Encyclopedia model.");

    IPhotoAssetRepository IUnitOfWork.PhotoAssets =>
        throw new NotSupportedException("This adapter does not support the Encyclopedia model.");

    IPhotoRepository IUnitOfWork.Photos =>
        throw new NotSupportedException("This adapter does not support the Encyclopedia model.");

    /// <summary>
    /// Creates the reserved, unimplemented write-session skeleton.
    /// </summary>
    public UnitOfWork()
    {
        Smurfs = new SmurfRepository();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => throw new NotImplementedException();

    /// <inheritdoc />
    public Task CompleteAsync(
        CancellationToken cancellationToken = default) => throw new NotImplementedException();
}

using System.Text.Json.Serialization;
using MediatR;
using Smurfs.Persistence;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Identifies a catalog source by its persistent ID and friendly name.
/// </summary>
public sealed record PhotoCollection(Guid Id, string Name);

/// <summary>
/// Returns all named sources in the authenticated catalog.
/// </summary>
public sealed record ListPhotoCollections : IRequest<IReadOnlyList<PhotoCollection>>;

/// <summary>
/// Registers a new collection, optionally naming an existing source ID without changing its occurrences.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NamePhotoCollection(string Name, Guid? SourceId = null) : IRequest<PhotoCollection?>;

/// <summary>
/// Requests a conditional catalog rename without changing provenance.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RenamePhotoCollection(Guid Id, string ExpectedName, string NewName) : IRequest<PhotoCollection?>;

/// <summary>
/// Resolves names case-insensitively and refuses to reassign an existing name or identity.
/// </summary>
public sealed class PhotoCollections(IUnitOfWorkFactory factory) :
    IRequestHandler<ListPhotoCollections, IReadOnlyList<PhotoCollection>>,
    IRequestHandler<RenamePhotoCollection, PhotoCollection?>,
    IRequestHandler<NamePhotoCollection, PhotoCollection?>
{
    /// <summary>
    /// Accepts trimmed display names that cannot be mistaken for paths.
    /// </summary>
    public static bool ValidName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 100 && name == name.Trim() &&
        name is not ("." or "..") && !name.Any(c => char.IsControl(c) || "/\\:".Contains(c));

    /// <inheritdoc />
    public async Task<IReadOnlyList<PhotoCollection>> Handle(ListPhotoCollections request, CancellationToken cancellationToken)
    {
        await using var unit = factory.CreateUnitOfWork();
        var rows = await unit.PhotoAssets.ListCollectionsAsync(cancellationToken);
        return rows.Select(row => new PhotoCollection(row.Id, row.Name)).ToArray();
    }

    /// <inheritdoc />
    public async Task<PhotoCollection?> Handle(RenamePhotoCollection request, CancellationToken cancellationToken)
    {
        if (request.Id == Guid.Empty || !ValidName(request.ExpectedName) || !ValidName(request.NewName))
        {
            throw new ArgumentException("Supply valid names and a collection ID.");
        }

        await using var unit = factory.CreateUnitOfWork();
        return await unit.PhotoAssets.RenameCollectionAsync(request.Id, request.ExpectedName, request.NewName, cancellationToken)
            ? new PhotoCollection(request.Id, request.NewName) : null;
    }

    /// <inheritdoc />
    public async Task<PhotoCollection?> Handle(NamePhotoCollection request, CancellationToken cancellationToken)
    {
        if (!ValidName(request.Name) || request.SourceId == Guid.Empty)
        {
            throw new ArgumentException("Supply a collection name and a nonempty ID if specified.");
        }

        var key = request.Name.ToUpperInvariant();
        await using var unit = factory.CreateUnitOfWork();
        var rows = await unit.PhotoAssets.ListCollectionsAsync(cancellationToken);
        var existing = rows.SingleOrDefault(row => row.NormalizedName == key);
        if (existing != null)
        {
            return request.SourceId == null || request.SourceId == existing.Id
                ? new PhotoCollection(existing.Id, existing.Name) : null;
        }

        if (rows.Any(row => row.Id == request.SourceId))
        {
            return null;
        }

        var collection = new PhotoSourceCollection(request.SourceId ?? Guid.NewGuid(), request.Name, key);
        unit.PhotoAssets.AddCollection(collection);
        try
        {
            await unit.CompleteAsync(cancellationToken);
            return new PhotoCollection(collection.Id, collection.Name);
        }
        catch (PhotoRegistrationConflictException)
        {
            var winner = (await Handle(new ListPhotoCollections(), cancellationToken))
                .SingleOrDefault(row => row.Name.ToUpperInvariant() == key);
            return request.SourceId == null || request.SourceId == winner?.Id ? winner : null;
        }
    }
}

using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Application.Encyclopedia;

/// <summary>
/// Describes the catalog's association. A null repository explicitly denotes an unpaired catalog.
/// </summary>
public sealed record PhotoPairing(PhotoRepositoryIdentity? Repository)
{
    /// <summary>
    /// Carries the identity expected by the local operator on managed requests.
    /// </summary>
    public const string Header = "X-Smurfs-Repository-Id";

    /// <summary>
    /// Checks the portable marker fields shared by the console and API.
    /// </summary>
    public static bool Valid(PhotoRepositoryIdentity identity) =>
        identity.Id != Guid.Empty && identity.CreatedAt != default && identity.CreatedAt.Offset == TimeSpan.Zero &&
        (identity.Name == null || (identity.Name.Length is > 0 and <= 100 &&
            identity.Name.Trim() == identity.Name && !identity.Name.Any(char.IsControl)));
}

/// <summary>
/// Claims an empty catalog or supplies the digest of a locally verified legacy manifest.
/// </summary>
public sealed record PairPhotoRepository(PhotoRepositoryIdentity Repository, string? ManifestDigest)
{
    /// <summary>
    /// Binds adoption to the exact asset IDs, destinations, sizes and checksums that the operator verified.
    /// </summary>
    public static string Fingerprint(IEnumerable<PhotoIntegrityAsset> assets) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(assets.OrderBy(asset => asset.Id))));
}

/// <summary>
/// Provides the single catalog association without exposing workstation directories.
/// </summary>
public interface IPhotoPairingStore
{
    /// <summary>
    /// Reads the current registration, if any.
    /// </summary>
    Task<PhotoRepositoryIdentity?> ReadAsync(CancellationToken token);

    /// <summary>
    /// Registers once after comparing the expected catalog state. Conflicts never replace a registration.
    /// </summary>
    Task<bool> TryPairAsync(PairPhotoRepository request, CancellationToken token);
}

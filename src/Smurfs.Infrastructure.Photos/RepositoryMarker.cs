using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Reads a portable identity and publishes it without replacing an existing marker.
/// </summary>
public static class RepositoryMarker
{
    internal const string FileName = ".smurfs-repository.json";

    internal const string Pending = ".smurfs-pairing.json";

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        NumberHandling = JsonNumberHandling.Strict,
        PropertyNameCaseInsensitive = false
    };

    /// <summary>
    /// Returns null for an unmarked directory. Interrupted setup requires an explicit retry.
    /// </summary>
    public static PhotoRepositoryIdentity? Read(string root)
    {
        if (Directory.Exists(Path.Combine(root, "Originals")))
        {
            throw new InvalidDataException("Legacy Originals layout is unsupported. Use a fresh Photos repository and matching catalog.");
        }

        if (LocalPhotoImportJournal.CheckFile(Path.Combine(root, Pending)))
        {
            throw new InvalidDataException("Repository setup is incomplete. Repeat the original initialization or adoption.");
        }

        return ReadMarker(root);
    }

    /// <summary>
    /// Persists an endpoint-specific intent before the first registration request. Caller holds the repository lease.
    /// </summary>
    public static async Task<PhotoRepositoryIdentity> EstablishAsync(string root, Uri address, string? name,
        PhotoRepositoryIdentity? current, string? digest, Func<PairPhotoRepository, Task<PhotoPairing>> register)
    {
        var path = Path.Combine(root, Pending);
        var scope = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri + "\n" + Path.GetFullPath(root))));
        var intent = Load<Intent>(path);
        var marker = ReadMarker(root);
        if (digest == null && Directory.EnumerateFileSystemEntries(root).Any(entry =>
            Path.GetFileName(entry) is not (Pending or FileName or ".smurfs-import.lock")))
        {
            throw new InvalidDataException("Initialization requires an empty repository directory.");
        }

        if (intent == null)
        {
            if (marker != null || current != null)
            {
                throw new InvalidDataException("Already associated. Use configure-repository with the matching repository.");
            }

            var identity = new PhotoRepositoryIdentity(Guid.NewGuid(), name,
                DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            if (!PhotoPairing.Valid(identity))
            {
                throw new ArgumentException("Supply a trimmed repository name of 1 to 100 printable characters.");
            }

            intent = new Intent(scope, new PairPhotoRepository(identity, digest));
            Publish(path, intent);
        }

        if (intent.Scope != scope || intent.Request?.Repository is not { } expected || !PhotoPairing.Valid(expected) ||
            expected.Name != name || intent.Request.ManifestDigest != digest ||
            (current != null && current != expected) || (marker != null && (marker != expected || current != expected)))
        {
            throw new InvalidDataException("Pending setup does not match this repository, command or catalog.");
        }

        try
        {
            if (current == null && (await register(intent.Request)).Repository != expected)
            {
                throw new InvalidDataException("The API did not confirm the requested identity.");
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new IOException("Repository setup incomplete. Retry the same command to reconcile with the API.", exception);
        }

        if (marker == null)
        {
            Publish(Path.Combine(root, FileName), new Marker(1, expected.Id, expected.Name, expected.CreatedAt));
        }

        File.Delete(path);
        return expected;
    }

    /// <summary>
    /// Excludes validated repository metadata and the adoption process's own lock from integrity results.
    /// </summary>
    public static IPhotoIntegritySource Originals(string root, IPhotoChecksumCalculator checksums, bool adopting) =>
        new OriginalFiles(root, new LocalPhotoRepository(root, checksums), adopting);

    private sealed class OriginalFiles(string root, IPhotoIntegritySource storage, bool adopting) : IPhotoIntegritySource
    {
        public void ValidateLayout(string relativePath) => storage.ValidateLayout(relativePath);

        public void VisitOriginals(Action<InventoryFile> visit, Action<string, string> report)
        {
            string? administrativeMessage = null;
            if (RepositoryOperations.Folder(root) is { } admin)
            {
                foreach (var child in Directory.EnumerateDirectories(admin))
                {
                    report(Path.GetRelativePath(root, child), "Unexpected administrative directory. Review before continuing.");
                }
            }

            storage.VisitOriginals(file =>
            {
                if ((file.Path == FileName && ReadMarker(root) != null) || (adopting && file.Path == Pending))
                {
                    return;
                }

                if (file.Path.StartsWith(RepositoryOperations.Admin + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    if (adopting && file.Path == Path.Combine(RepositoryOperations.Admin, RepositoryOperations.Gate))
                    {
                        return;
                    }

                    if (administrativeMessage == null)
                    {
                        try
                        {
                            var state = PhotoRecovery.Inspect(root);
                            administrativeMessage = state.Blocked ?? (state.Active ? "Active writer. Repeat checks after completion."
                                : "Pending batch. Use inspect-recovery before continuing.");
                        }
                        catch (Exception exception) when (exception is InvalidDataException or IOException or
                            UnauthorizedAccessException or ArgumentException)
                        {
                            administrativeMessage = "Invalid or unexpected administrative state. Run inspect-recovery.";
                        }
                    }

                    report(file.Path, administrativeMessage);
                    return;
                }

                visit(file);
            }, (path, message) =>
            {
                if (!adopting || path != ".smurfs-import.lock")
                {
                    report(path, message);
                }
            });
        }
    }

    private static PhotoRepositoryIdentity? ReadMarker(string root)
    {
        var marker = Load<Marker>(Path.Combine(root, FileName));
        if (marker == null)
        {
            return null;
        }

        var identity = new PhotoRepositoryIdentity(marker.RepositoryId, marker.Name, marker.CreatedAt);
        return marker.FormatVersion == 1 && PhotoPairing.Valid(identity)
            ? identity : throw new InvalidDataException("Invalid or unsupported repository marker.");
    }

    private static T? Load<T>(string path) where T : class
    {
        if (!LocalPhotoImportJournal.CheckFile(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException("Empty repository metadata.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Invalid repository metadata.", exception);
        }
    }

    private static void Publish<T>(string path, T value)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, Options);
            stream.Flush(true);
        }

        File.Move(temp, path);
    }

    private sealed record Marker(int FormatVersion, Guid RepositoryId, string? Name, DateTimeOffset CreatedAt);

    private sealed record Intent(string Scope, PairPhotoRepository Request);
}

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Smurfs.Application.Encyclopedia;

namespace Smurfs.UI.Console.API;

internal sealed record SourceFolder(string Name, Guid Id, string Folder);

internal sealed class PhotoProfile
{
    public string? Root { get; set; }

    public bool DefaultCleared { get; set; }

    public string? DefaultSource { get; set; }

    public List<SourceFolder> Sources { get; init; } = [];

    private string? _revision;

    internal static PhotoProfile Load(Uri address)
    {
        var path = ProfilePath(address);
        try
        {
            var bytes = File.ReadAllBytes(path);
            var profile = JsonSerializer.Deserialize<PhotoProfile>(bytes);
            if (profile?.Sources == null || profile.Sources.Any(s => s == null || !PhotoCollections.ValidName(s.Name) ||
                s.Id == Guid.Empty || string.IsNullOrWhiteSpace(s.Folder) || !Path.IsPathFullyQualified(s.Folder)) ||
                profile.Sources.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != profile.Sources.Count ||
                profile.Sources.Select(s => s.Id).Distinct().Count() != profile.Sources.Count ||
                (profile.DefaultSource != null && profile.Find(profile.DefaultSource) == null))
            {
                throw new InvalidDataException($"Invalid photo configuration in {path}.");
            }

            profile._revision = Convert.ToHexString(SHA256.HashData(bytes));
            return profile;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new PhotoProfile();
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Cannot read photo configuration in {path}.", exception);
        }
    }

    internal SourceFolder? Find(string? name) =>
        Sources.SingleOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    internal SourceFolder? Resolve(string source) =>
        Find(string.IsNullOrEmpty(source) ? DefaultSource : source);

    internal void Save(Uri address, bool reset = false)
    {
        var path = ProfilePath(address);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (Load(address)._revision != _revision)
        {
            throw new IOException("The local photo configuration changed. Retry the command.");
        }

        if (reset)
        {
            File.Delete(path);
            return;
        }

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, this, new JsonSerializerOptions { WriteIndented = true });
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }

    internal static bool Overlaps(string left, string right)
    {
        static bool Contains(string parent, string child)
        {
            var relative = Path.GetRelativePath(parent, child);
            return !Path.IsPathRooted(relative) && relative != ".." &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        return Contains(left, right) || Contains(right, left);
    }

    internal IEnumerable<SourceFolder> Conflicts(string folder, Guid? except = null) =>
        Sources.Where(other => other.Id != except && Overlaps(folder, other.Folder));

    internal static string ProfilePath(Uri address)
    {
        var directory = Environment.GetEnvironmentVariable("SMURFS_PHOTO_CONFIG_DIR");
        if (string.IsNullOrWhiteSpace(directory))
        {
            directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Smurfs", "Photos");
        }

        if (!Path.IsPathFullyQualified(directory))
        {
            throw new ArgumentException("Photo configuration requires an absolute local configuration directory.");
        }

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address.AbsoluteUri)));
        return Path.Combine(directory, key + ".json");
    }
}

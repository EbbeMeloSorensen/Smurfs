using System.Globalization;

namespace Smurfs.Application.Encyclopedia.Inventory;

internal sealed class InventoryPreview
{
    private readonly Dictionary<string, (string Path, string? Destination)> originals = new(StringComparer.Ordinal);

    private readonly HashSet<string> repeated = new(StringComparer.Ordinal);

    private readonly HashSet<string> destinations = new(StringComparer.OrdinalIgnoreCase);

    internal int UniqueFiles => originals.Count;

    internal int DuplicateGroups => repeated.Count;

    internal long DuplicateFiles { get; private set; }

    internal long DuplicateBytes { get; private set; }

    internal InventoryEntry Add(InventoryFile file, PhotoMetadata metadata, string? sha256)
    {
        string? duplicateOf = null;
        string? destination = null;
        if (sha256 != null)
        {
            if (originals.TryGetValue(sha256, out var first))
            {
                repeated.Add(sha256);
                DuplicateFiles++;
                DuplicateBytes += file.SizeBytes;
                duplicateOf = first.Path;
                destination = first.Destination;
            }
            else
            {
                if (metadata.Status is "read" or "partial")
                {
                    destination = Reserve(file.FileName, metadata.CaptureYear, sha256);
                }

                originals.Add(sha256, (file.Path, destination));
            }
        }

        return new InventoryEntry(file.Path, file.FileName, file.SizeBytes, metadata, sha256, duplicateOf, destination);
    }

    private string Reserve(string name, int? year, string hash)
    {
        var folder = "Originals/" + (year?.ToString("D4", CultureInfo.InvariantCulture) ?? "UnknownYear") + "/";
        var path = folder + name;
        if (destinations.Add(path))
        {
            return path;
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        for (var length = 8; length <= hash.Length; length += 4)
        {
            path = $"{folder}{stem}_{hash[..length]}{extension}";
            if (destinations.Add(path))
            {
                return path;
            }
        }

        // Even a full digest suffix can already be an original filename.
        for (var index = 2; ; index++)
        {
            path = $"{folder}{stem}_{hash}_{index}{extension}";
            if (destinations.Add(path))
            {
                return path;
            }
        }
    }
}

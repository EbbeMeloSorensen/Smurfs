using System.Globalization;

namespace Smurfs.Application.Encyclopedia.Inventory;

internal sealed class InventoryPreview(bool planDestinations)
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
                if (planDestinations && metadata.Status is "read" or "partial")
                {
                    destination = Candidates(file.FileName, metadata.CaptureYear, sha256).First(destinations.Add);
                }

                originals.Add(sha256, (file.Path, destination));
            }
        }

        return new InventoryEntry(file.Path, file.FileName, file.SizeBytes, metadata, sha256, duplicateOf, destination);
    }

    internal static string Folder(int? year) =>
        "Originals/" + (year?.ToString("D4", CultureInfo.InvariantCulture) ?? "UnknownYear");

    internal static IEnumerable<string> Candidates(string name, int? year, string hash, bool numericFallback = true)
    {
        var folder = Folder(year) + "/";
        yield return folder + name;

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        for (var length = 8; length <= hash.Length; length += 4)
        {
            yield return $"{folder}{stem}_{hash[..length]}{extension}";
        }

        if (!numericFallback)
        {
            yield break;
        }

        // Even a full digest suffix can already be an original filename.
        for (var index = 2; ; index++)
        {
            yield return $"{folder}{stem}_{hash}_{index}{extension}";
        }
    }
}

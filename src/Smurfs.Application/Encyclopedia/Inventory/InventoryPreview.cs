namespace Smurfs.Application.Encyclopedia.Inventory;

internal sealed class InventoryPreview(bool planDestinations, PhotoPlacementPolicy policy)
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
        var decision = policy.Decide(metadata);
        var collision = false;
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
                    var candidates = decision.Candidates(file.FileName, sha256);
                    destination = candidates.First(destinations.Add);
                    collision = destination != candidates.First();
                }

                originals.Add(sha256, (file.Path, destination));
            }
        }

        return new InventoryEntry(file.Path, file.FileName, file.SizeBytes, metadata, sha256, duplicateOf, destination)
        {
            Decision = decision,
            Collision = collision
        };
    }
}

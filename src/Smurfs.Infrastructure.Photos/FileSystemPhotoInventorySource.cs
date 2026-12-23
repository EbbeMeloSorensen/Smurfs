using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Enumerates a local directory tree without following symbolic links or junctions.
/// </summary>
public sealed class FileSystemPhotoInventorySource : IPhotoInventorySource
{
    /// <inheritdoc />
    public void Visit(string source, Action<InventoryFile> visit, Action<string, string> report) =>
        VisitTree(source, visit, report, false);

    internal static void VisitTree(string source, Action<InventoryFile> visit, Action<string, string> report,
        bool rejectAllReparsePoints)
    {
        var root = new DirectoryInfo(source);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);

        while (pending.TryPop(out var directory))
        {
            var folder = Path.GetRelativePath(root.FullName, directory.FullName);
            try
            {
                if (directory.LinkTarget != null ||
                    (rejectAllReparsePoints && directory.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                {
                    report(folder, "Skipped directory link.");
                    continue;
                }

                // Visit files first, then pop child folders in ordinal name order.
                var entries = directory.GetFileSystemInfos().OrderBy(entry => entry.Name, StringComparer.Ordinal).ToArray();
                foreach (var child in entries.OfType<DirectoryInfo>().Reverse())
                {
                    pending.Push(child);
                }

                foreach (var entry in entries.OfType<FileInfo>())
                {
                    var path = Path.GetRelativePath(root.FullName, entry.FullName);
                    try
                    {
                        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                            (rejectAllReparsePoints || entry.LinkTarget != null))
                        {
                            report(path, "Skipped file link.");
                            continue;
                        }

                        var size = entry.Length;
                        visit(new InventoryFile(path, entry.Name, size, () => File.OpenRead(entry.FullName)));
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        report(path, exception.Message);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                report(folder, exception.Message);
            }
        }
    }
}

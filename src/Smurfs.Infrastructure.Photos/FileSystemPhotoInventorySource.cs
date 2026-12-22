using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Enumerates a local directory tree without following symbolic links or junctions.
/// </summary>
public sealed class FileSystemPhotoInventorySource : IPhotoInventorySource
{
    /// <inheritdoc />
    public void Visit(string source, Action<InventoryFile> visit, Action<string, string> report)
    {
        var root = new DirectoryInfo(source);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);

        while (pending.TryPop(out var directory))
        {
            var folder = Path.GetRelativePath(root.FullName, directory.FullName);
            try
            {
                if (directory.LinkTarget != null)
                {
                    report(folder, "Skipped directory link.");
                    continue;
                }

                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    if (entry is DirectoryInfo child)
                    {
                        pending.Push(child);
                        continue;
                    }

                    var path = Path.GetRelativePath(root.FullName, entry.FullName);
                    try
                    {
                        if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry.LinkTarget != null)
                        {
                            report(path, "Skipped file link.");
                            continue;
                        }

                        var size = ((FileInfo) entry).Length;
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

using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Enumerates a local directory tree without following symbolic links or junctions.
/// </summary>
public sealed class FileSystemPhotoInventorySource(PhotoSourceSelection? selection = null) : IPhotoInventorySource
{
    /// <summary>
    /// Gets the number of directories enumerated, including the selected directory.
    /// </summary>
    public int ScannedDirectories { get; private set; }

    /// <summary>
    /// Gets the number of immediate child directories excluded by nonrecursive selection.
    /// </summary>
    public int SkippedDirectories { get; private set; }

    /// <inheritdoc />
    public void Visit(string source, Action<InventoryFile> visit, Action<string, string> report) =>
        VisitTree(source, visit, report, true, selection ?? new PhotoSourceSelection(), skipped =>
        {
            ScannedDirectories++;
            SkippedDirectories += skipped;
        });

    internal static void VisitTree(string source, Action<InventoryFile> visit, Action<string, string> report,
        bool rejectAllReparsePoints, PhotoSourceSelection? selection = null, Action<int>? directoryVisited = null,
        Action<string, DirectoryInfo, FileSystemInfo[]>? inspectDirectory = null)
    {
        var root = new DirectoryInfo(source);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(selection == null ? root : new DirectoryInfo(selection.Resolve(source)));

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

                if (selection != null)
                {
                    LocalPhotoRepository.CheckDirectory(directory.FullName);
                }

                // Visit files first, then pop child folders in ordinal name order.
                var entries = directory.GetFileSystemInfos().OrderBy(entry => entry.Name, StringComparer.Ordinal).ToArray();
                inspectDirectory?.Invoke(folder, directory, entries);
                directoryVisited?.Invoke(selection?.Recursive == false ? entries.OfType<DirectoryInfo>().Count() : 0);
                if (selection?.Recursive != false)
                {
                    foreach (var child in entries.OfType<DirectoryInfo>().Reverse())
                    {
                        pending.Push(child);
                    }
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
                        visit(new InventoryFile(path, entry.Name, size, () =>
                        {
                            if (selection != null)
                            {
                                LocalPhotoRepository.CheckDirectory(directory.FullName);
                                if (File.GetAttributes(entry.FullName).HasFlag(FileAttributes.ReparsePoint))
                                {
                                    throw new IOException("Skipped file link.");
                                }
                            }

                            return File.OpenRead(entry.FullName);
                        }));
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

using System.Text.Json;

namespace Smurfs.UI.Console.API;

internal static class PhotoInventory
{
    internal static int Run(string source, TextWriter output, TextWriter error)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            error.WriteLine("Specify a directory with --source.");
            return 2;
        }

        DirectoryInfo root;
        try
        {
            root = new DirectoryInfo(source);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            error.WriteLine(exception.Message);
            return 1;
        }

        long files = 0;
        long bytes = 0;
        var failures = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(root);

        void Report(string path, string message)
        {
            failures++;
            error.WriteLine($"{JsonSerializer.Serialize(path)}: {message}");
        }

        while (pending.TryPop(out var directory))
        {
            var folder = Path.GetRelativePath(root.FullName, directory.FullName);
            try
            {
                if (directory.LinkTarget != null)
                {
                    Report(folder, "Skipped directory link.");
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
                            Report(path, "Skipped file link.");
                            continue;
                        }

                        var size = ((FileInfo) entry).Length;
                        output.WriteLine(JsonSerializer.Serialize(new { path, sizeBytes = size }));
                        files++;
                        bytes += size;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        Report(path, exception.Message);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Report(folder, exception.Message);
            }
        }

        output.WriteLine(JsonSerializer.Serialize(new { files, totalBytes = bytes, failures }));
        return failures == 0 ? 0 : 1;
    }
}

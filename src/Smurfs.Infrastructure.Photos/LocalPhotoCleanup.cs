using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Scans regular local files without acquiring a writer lock or creating recovery state.
/// </summary>
public static class LocalPhotoCleanup
{
    /// <summary>
    /// Buffers results until the repository is checked again for concurrent work.
    /// </summary>
    public static CleanupAssessment Scan(string source, string root, IReadOnlyList<CleanupOriginal> manifest,
        Action<string, string> report, PhotoSourceSelection? selection = null, Action? progress = null)
    {
        selection ??= new PhotoSourceSelection();
        var checksums = new Sha256PhotoChecksumCalculator();
        var storage = new LocalPhotoRepository(root, checksums);
        storage.ValidateSource(source);
        EnsureIdle(root);
        var assessment = new PhotoCleanup(manifest, storage, checksums);
        var findings = new List<CleanupFinding>();
        var directories = new Dictionary<string, Folder>(StringComparer.Ordinal);
        var order = new List<Folder>();
        var start = Path.GetRelativePath(source, selection.Resolve(source));
        directories.Add(start, new Folder(start));
        var directoryFailures = 0;

        void Inspect(string path, DirectoryInfo directory, FileSystemInfo[] contents)
        {
            var current = directories[path];
            order.Add(current);
            current.Empty = contents.Length == 0;
            if (Hidden(directory))
            {
                current.Reason = "hiddenDirectory";
            }

            foreach (var child in contents.OfType<DirectoryInfo>())
            {
                if (selection.Recursive)
                {
                    var relative = Path.GetRelativePath(source, child.FullName);
                    directories.Add(relative, new Folder(relative));
                }
                else
                {
                    current.Skipped++;
                    current.Reason = "unexaminedChildren";
                }
            }
        }

        FileSystemPhotoInventorySource.VisitTree(source, file =>
        {
            progress?.Invoke();
            using var stream = file.OpenRead();
            if (stream is not FileStream local || !HasSingleLink(local.SafeFileHandle))
            {
                findings.Add(new(file.Path, file.SizeBytes, "unsafeLink"));
                return;
            }

            findings.Add(Hidden(new FileInfo(local.Name)) ? new(file.Path, file.SizeBytes, "hidden") : assessment.Assess(file, stream));
        }, (path, message) =>
        {
            report(path, message);
            var reason = message.StartsWith("Skipped ", StringComparison.Ordinal) ? "unsafeLink" : "unreadable";
            if (directories.TryGetValue(path, out var failed))
            {
                if (!order.Contains(failed))
                {
                    order.Add(failed);
                }

                failed.Reason = reason;
                directoryFailures++;
                return;
            }

            findings.Add(new(path, 0, reason, Error: message));
        }, true, selection, inspectDirectory: Inspect);
        foreach (var finding in findings)
        {
            var folder = directories[Parent(finding.Path)];
            folder.Files++;
            if (finding.Status == "eligible")
            {
                folder.Eligible++;
                folder.Bytes += finding.SizeBytes;
            }
            else
            {
                folder.Reason ??= finding.Status;
            }
        }

        var summary = PhotoCleanup.Summarize(findings);
        summary = summary with { Failures = summary.Failures + directoryFailures };
        var results = new List<CleanupDirectory>();
        foreach (var current in order.AsEnumerable().Reverse())
        {
            if (current.Path != start)
            {
                var parent = directories[Parent(current.Path)];
                parent.Files += current.Files;
                parent.Eligible += current.Eligible;
                parent.Bytes += current.Bytes;
                parent.Skipped += current.Skipped;
                if (current.Reason != null)
                {
                    parent.Reason ??= "retainedDescendant";
                }
            }

            var reason = current.Reason ?? (summary.Failures > 0 ? "incompleteAssessment" : null);
            var status = current.Empty && current.Reason == null ? "empty" :
                reason == null && current.Files > 0 ? "eligible" : "retained";
            results.Add(new(current.Path, current.Files, current.Eligible, current.Files - current.Eligible,
                current.Bytes, current.Skipped, status, reason ?? (status == "retained" ? "noFiles" : null)));
        }

        results.Reverse();
        EnsureIdle(root);
        return new(findings, results, summary);
    }

    private static string Parent(string path) => Path.GetDirectoryName(path) is { Length: > 0 } parent ? parent : ".";

    private static bool Hidden(FileSystemInfo item) => item.Name.StartsWith('.') || item.Attributes.HasFlag(FileAttributes.Hidden);

    private sealed class Folder(string path)
    {
        internal readonly string Path = path;

        internal bool Empty;

        internal int Skipped;

        internal int Files;

        internal int Eligible;

        internal long Bytes;

        internal string? Reason;
    }

    private static void EnsureIdle(string root)
    {
        if (LocalPhotoImportJournal.CheckFile(Path.Combine(root, ".smurfs-import.lock")) ||
            RepositoryOperations.HasState(root) ||
            (RepositoryOperations.Folder(root) is { } folder && LocalPhotoImportJournal.CheckFile(Path.Combine(folder, RepositoryOperations.Gate))))
        {
            throw new IOException("Resolve pending imports or wait for repository operations before assessing source removal.");
        }
    }

    private static bool HasSingleLink(SafeFileHandle handle)
    {
        if (OperatingSystem.IsWindows())
        {
            return GetFileInformationByHandle(handle, out var info) && info.Links == 1;
        }

        // Linux statx with AT_EMPTY_PATH reads the already open file descriptor.
        return OperatingSystem.IsLinux() && statx(handle, "", 0x1000, 0x04, out var stat) == 0 &&
            (stat.Mask & 0x04) != 0 && stat.Links == 1;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out WindowsFileInfo info);

    [DllImport("libc")]
    private static extern int statx(SafeFileHandle descriptor, string path, int flags, uint mask, out LinuxFileInfo info);

    [StructLayout(LayoutKind.Explicit, Size = 52)]
    private struct WindowsFileInfo
    {
        [FieldOffset(40)]
        public uint Links;
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    private struct LinuxFileInfo
    {
        [FieldOffset(0)]
        public uint Mask;

        [FieldOffset(16)]
        public uint Links;
    }
}

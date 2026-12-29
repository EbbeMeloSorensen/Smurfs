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
    public static IReadOnlyList<CleanupFinding> Scan(string source, string root, IReadOnlyList<CleanupOriginal> manifest,
        Action<string, string> report, PhotoSourceSelection? selection = null)
    {
        var checksums = new Sha256PhotoChecksumCalculator();
        var storage = new LocalPhotoRepository(root, checksums);
        storage.ValidateSource(source);
        EnsureIdle(root);
        var assessment = new PhotoCleanup(manifest, storage, checksums);
        var findings = new List<CleanupFinding>();
        FileSystemPhotoInventorySource.VisitTree(source, file =>
        {
            using var stream = file.OpenRead();
            if (stream is not FileStream local || !HasSingleLink(local.SafeFileHandle))
            {
                findings.Add(new(file.Path, file.SizeBytes, "unsafeLink"));
                return;
            }

            findings.Add(assessment.Assess(file, stream));
        }, (path, message) =>
        {
            report(path, message);
            findings.Add(new(path, 0, "unreadable"));
        }, true, selection ?? new PhotoSourceSelection());
        EnsureIdle(root);
        return findings;
    }

    private static void EnsureIdle(string root)
    {
        if (LocalPhotoImportJournal.CheckFile(Path.Combine(root, ".smurfs-import.lock")) ||
            RepositoryOperations.HasState(root) ||
            (RepositoryOperations.Folder(root) is { } folder && LocalPhotoImportJournal.CheckFile(Path.Combine(folder, RepositoryOperations.Gate))))
        {
            throw new IOException("Resolve pending imports or wait for repository operations before assessing cleanup.");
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

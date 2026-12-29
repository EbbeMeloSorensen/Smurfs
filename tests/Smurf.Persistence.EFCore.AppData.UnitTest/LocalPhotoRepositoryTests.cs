using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Infrastructure.Photos;
using Smurfs.UI.Console.API;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises physical destination validation with a disposable source and local repository.
/// </summary>
public sealed class LocalPhotoRepositoryTests : IDisposable
{
    private readonly DirectoryInfo _lab = Directory.CreateTempSubdirectory();

    private readonly DirectoryInfo _source;

    private readonly DirectoryInfo _repository;

    /// <summary>
    /// Creates sibling directories with a shared name prefix.
    /// </summary>
    public LocalPhotoRepositoryTests()
    {
        _source = _lab.CreateSubdirectory("Photos-Inbox");
        _repository = _lab.CreateSubdirectory("Photos");
    }

    /// <inheritdoc />
    public void Dispose() => _lab.Delete(true);

    /// <summary>
    /// Checks configuration precedence and suffix selection through the real offline console process.
    /// </summary>
    [Fact]
    public async Task LocalInventoryAvoidsExistingFiles()
    {
        var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        File.WriteAllBytes(Path.Combine(_source.FullName, "Scan.tif"), bytes);
        File.WriteAllBytes(Path.Combine(_source.FullName, "copy.tif"), bytes);
        var empty = await RunConsoleAsync(_repository.FullName);
        Assert.True(empty.Exit == 0, empty.Error);
        Assert.Contains("Originals/2020/Scan.tif", empty.Output);
        Assert.Empty(_repository.GetFileSystemInfos());

        var folder = _repository.CreateSubdirectory("Originals/2020");
        var first = Path.Combine(folder.FullName, "SCAN.TIF");
        var second = Path.Combine(folder.FullName, $"Scan_{hash[..8]}.tif");
        File.WriteAllText(first, "occupied");
        File.WriteAllText(second, "also occupied");
        var preview = await RunConsoleAsync(_source.FullName, "--repository-root", _repository.FullName);
        Assert.Equal(0, preview.Exit);
        var lines = preview.Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        foreach (var line in lines.Take(2))
        {
            var entry = JsonSerializer.Deserialize<InventoryEntry>(line, JsonSerializerOptions.Web)!;
            Assert.Equal($"Originals/2020/Scan_{hash[..12]}.tif", entry.SuggestedDestination);
            Assert.Equal("available", entry.LocalStatus);
            Assert.Null(entry.Repository);
            Assert.DoesNotContain(_repository.FullName, line);
        }

        Assert.Equal("occupied", File.ReadAllText(first));
        Assert.Equal("also occupied", File.ReadAllText(second));
        Assert.Equal(2, folder.GetFiles().Length);
        Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(_source.FullName, "Scan.tif")));
    }

    /// <summary>
    /// Rejects missing or relative roots and source overlap before emitting any rows.
    /// </summary>
    [Fact]
    public async Task InvalidRootsStopBeforeInventory()
    {
        var missing = Path.Combine(_lab.FullName, "missing");
        var file = Path.Combine(_lab.FullName, "file");
        File.WriteAllText(file, "file");
        var nested = _source.CreateSubdirectory("managed");
        foreach (var root in new[] { "relative", missing, file, _source.FullName, _lab.FullName, nested.FullName })
        {
            var run = await RunConsoleAsync(root);
            Assert.Equal(root == missing || root == file ? 1 : 2, run.Exit);
            Assert.Empty(run.Output);
            Assert.NotEmpty(run.Error);
        }

        Assert.False(Directory.Exists(missing));
    }

    /// <summary>
    /// Rejects unsafe destinations even when no destination directories exist.
    /// </summary>
    [Theory]
    [InlineData("../out.jpg")]
    [InlineData("/Originals/2020/file.jpg")]
    [InlineData(@"C:\Originals\2020\file.jpg")]
    [InlineData(@"\\server\share\file.jpg")]
    [InlineData("Originals/../file.jpg")]
    [InlineData("Originals/2020/..")]
    [InlineData("Originals/2020/file.jpg:stream")]
    [InlineData(@"Originals\2020\NUL.jpg")]
    [InlineData("Originals/2020/name.")]
    [InlineData("Originals/2020/dir/nested/file.jpg")]
    [InlineData("Other/2020/file.jpg")]
    public void RefusesUnsafeDestinations(string path)
    {
        var storage = new LocalPhotoRepository(_repository.FullName, new Sha256PhotoChecksumCalculator());
        Assert.Throws<ArgumentException>(() => storage.IsOccupied(path));
        Assert.Empty(_repository.GetFileSystemInfos());
    }

    /// <summary>
    /// Rejects a regular file in place of a directory and a directory in place of a file.
    /// </summary>
    [Fact]
    public void RejectsBlockedLayout()
    {
        var storage = new LocalPhotoRepository(_repository.FullName, new Sha256PhotoChecksumCalculator());
        var folder = _repository.CreateSubdirectory("Originals");
        File.WriteAllText(Path.Combine(folder.FullName, "2020"), "file");
        folder.CreateSubdirectory("UnknownYear/Scan.jpg");
        Assert.Throws<IOException>(() => storage.IsOccupied("Originals/2020/Scan.jpg"));
        Assert.Throws<IOException>(() => storage.IsOccupied("Originals/UnknownYear/Scan.jpg"));
    }

    /// <summary>
    /// Ensures a linked Originals directory cannot redirect validation outside the repository.
    /// </summary>
    [Fact]
    public async Task RejectsLinkedDirectories()
    {
        var link = Path.Combine(_repository.FullName, "Originals");
        if (OperatingSystem.IsWindows())
        {
            var info = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { "-NoProfile", "-NonInteractive", "-Command", "New-Item -ItemType Junction -Path $env:LinkPath -Target $env:LinkTarget -ErrorAction Stop | Out-Null" }
            };
            info.Environment["LinkPath"] = link;
            info.Environment["LinkTarget"] = _source.FullName;
            using var process = Process.Start(info)!;
            await process.WaitForExitAsync();
            Assert.Equal(0, process.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(link, _source.FullName);
        }

        var storage = new LocalPhotoRepository(_repository.FullName, new Sha256PhotoChecksumCalculator());
        try
        {
            Assert.Throws<IOException>(() => storage.IsOccupied("Originals/2020/Scan.jpg"));
            var input = Path.Combine(_source.FullName, "Scan.tif");
            File.WriteAllBytes(input, Convert.FromBase64String(PhotoInventoryTests.CameraFixture));
            var findings = new List<PhotoIntegrityFinding>();
            var summary = new PhotoIntegrityCheck(storage, new Sha256PhotoChecksumCalculator()).Run([], findings.Add);
            Assert.Equal(1, summary.Failures);
            Assert.Equal("error", Assert.Single(findings).Status);
            var copy = await RunVerbAsync("copy-photos", _repository.FullName);
            Assert.Equal(1, copy.Exit);
            Assert.Single(_source.GetFileSystemInfos());
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    /// <summary>
    /// Exercises the copy verb, collisions, exact duplicates, sidecars and retry through the console.
    /// </summary>
    [Fact]
    public async Task CopiesOriginalsOnce()
    {
        var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var input = Path.Combine(_source.CreateSubdirectory("A").FullName, "Scan.tif");
        File.WriteAllBytes(input, bytes);
        File.WriteAllBytes(Path.Combine(_source.CreateSubdirectory("B").FullName, "Other.tif"), bytes);
        File.WriteAllText(Path.Combine(_source.FullName, "notes.txt"), "sidecar");
        var folder = _repository.CreateSubdirectory("Originals/2020");
        var existing = Path.Combine(folder.FullName, "Scan.tif");
        File.WriteAllText(existing, "keep");
        var target = Path.Combine(folder.FullName, $"Scan_{hash[..8]}.tif");

        var first = await RunVerbAsync("copy-photos", _repository.FullName);
        Assert.True(first.Exit == 0, first.Error);
        Assert.Contains("\"copied\":1", first.Output);
        Assert.Contains("\"duplicates\":1", first.Output);
        Assert.Contains("\"skipped\":1", first.Output);
        Assert.Equal(bytes, File.ReadAllBytes(target));
        var again = await RunVerbAsync("copy-photos", _repository.FullName);
        Assert.True(again.Exit == 0, again.Error);
        Assert.Contains("\"reused\":1", again.Output);
        Assert.Contains("\"copied\":0", again.Output);
        Assert.Equal(bytes, File.ReadAllBytes(input));
        Assert.Equal("keep", File.ReadAllText(existing));
        Assert.Equal(2, _repository.GetFiles("*", SearchOption.AllDirectories).Length);
    }

    /// <summary>
    /// Checks the write command rejects overlapping trees and a directory occupying a target.
    /// </summary>
    [Fact]
    public async Task CopyRejectsUnsafeLayout()
    {
        var input = Path.Combine(_source.FullName, "Scan.tif");
        var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
        File.WriteAllBytes(input, bytes);
        var overlap = await RunVerbAsync("copy-photos", _source.FullName);
        Assert.Equal(1, overlap.Exit);
        Assert.Single(_source.GetFileSystemInfos());
        var blocker = _repository.CreateSubdirectory("Originals/2020/Scan.tif");
        var blocked = await RunVerbAsync("copy-photos", _repository.FullName);
        Assert.Equal(1, blocked.Exit);
        Assert.Contains("\"failures\":1", blocked.Output);
        Assert.Empty(blocker.GetFileSystemInfos());
        Assert.Empty(_repository.GetFiles("*", SearchOption.AllDirectories));
        Assert.Equal(bytes, File.ReadAllBytes(input));
    }

    /// <summary>
    /// Rejects changed bytes, a corrupt stage or a competing publisher without leaking a temporary file.
    /// </summary>
    [Theory]
    [InlineData("changed")]
    [InlineData("corrupt")]
    [InlineData("race")]
    [InlineData("interrupted")]
    public void ProtectsPublication(string scenario)
    {
        var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var input = Path.Combine(_source.FullName, "Scan.tif");
        var target = Path.Combine(_repository.FullName, "Originals/2020/Scan.tif");
        var entry = new InventoryEntry("Scan.tif", "Scan.tif", bytes.Length, new("read"), hash, null, null);
        if (scenario == "changed")
        {
            bytes[0] ^= 1;
        }

        File.WriteAllBytes(input, bytes);
        var storage = new LocalPhotoRepository(_repository.FullName, new PublicationChecksums(scenario, target));
        Assert.Throws<IOException>(() => storage.Publish(_source.FullName, entry, "Originals/2020/Scan.tif"));
        Assert.Equal(bytes, File.ReadAllBytes(input));
        Assert.Empty(_repository.GetFiles("*.tmp", SearchOption.AllDirectories));
        if (scenario == "race")
        {
            Assert.Equal("winner", File.ReadAllText(target));
        }
        else
        {
            Assert.False(File.Exists(target));
        }
    }

    private sealed class PublicationChecksums(string scenario, string target) : IPhotoChecksumCalculator
    {
        /// <inheritdoc />
        public string ComputeSha256(Stream stream)
        {
            if (stream is FileStream file && file.Name.EndsWith(".tmp", StringComparison.Ordinal))
            {
                if (scenario == "race")
                {
                    File.WriteAllText(target, "winner");
                }
                else if (scenario == "corrupt")
                {
                    file.Position = 0;
                    file.WriteByte(0);
                }
                else if (scenario == "interrupted")
                {
                    throw new IOException("Simulated verification failure.");
                }
            }

            return new Sha256PhotoChecksumCalculator().ComputeSha256(stream);
        }
    }

    private Task<(int Exit, string Output, string Error)> RunConsoleAsync(string root, params string[] arguments) =>
        RunVerbAsync("inventory-photos", root, ["--format", "json", .. arguments]);

    private async Task<(int Exit, string Output, string Error)> RunVerbAsync(string verb, string root, params string[] arguments)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = _lab.FullName
        };
        info.Environment["PhotoRepository__Root"] = root;
        info.Environment["Api__BaseUrl"] = "unused-offline";
        info.ArgumentList.Add("exec");
        info.ArgumentList.Add("--runtimeconfig");
        info.ArgumentList.Add(Path.ChangeExtension(typeof(LocalPhotoRepositoryTests).Assembly.Location, ".runtimeconfig.json"));
        info.ArgumentList.Add(typeof(PhotoInventoryCommand).Assembly.Location);
        info.ArgumentList.Add(verb);
        info.ArgumentList.Add("--source");
        info.ArgumentList.Add(_source.FullName);
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output, await error);
    }
}

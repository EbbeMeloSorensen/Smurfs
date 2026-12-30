using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Smurfs.Application.Encyclopedia;
using Smurfs.Infrastructure.Photos;
using Smurfs.Persistence.EFCore.AppData;
using Smurfs.Persistence.Encyclopedia.Repositories;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Replays the three-GIF console exercise through a legacy endpoint profile and a clean catalog.
    /// </summary>
    [Fact]
    public async Task BaselinePhotoConsoleReplaysThreeFiles()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            await using var scope = _host.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
            await db.PhotoImportSources.ExecuteDeleteAsync();
            await db.PhotoAssets.ExecuteDeleteAsync();
            var root = lab.CreateSubdirectory("Repository").FullName;
            MarkRepository(root);
            var source = lab.CreateSubdirectory("Source");
            var a = source.CreateSubdirectory("A");
            var b = source.CreateSubdirectory("B");
            var gif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw==");
            File.WriteAllBytes(Path.Combine(a.FullName, "Photo.gif"), gif);
            File.WriteAllBytes(Path.Combine(a.FullName, "Renamed.gif"), gif);
            gif[16] = 0;
            File.WriteAllBytes(Path.Combine(b.FullName, "Photo.gif"), gif);

            var id = Guid.Parse("c31c6893-5d60-445e-bd41-419bfe05d38e");
            await _client.NamePhotoSourceAsync(new("FamilyArchive", id));
            var profile = Fixture("profile.json")
                .Replace("\"$REPOSITORY\"", JsonSerializer.Serialize(root))
                .Replace("\"$SOURCE\"", JsonSerializer.Serialize(source.FullName));
            var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_http.BaseAddress!.AbsoluteUri)));
            var path = Path.Combine(lab.FullName, key + ".json");
            File.WriteAllText(path, profile);

            async Task<JsonElement> Summary(params string[] args)
            {
                var result = await RunConfiguredAsync(lab, args);
                Assert.True(result.Exit == 0, result.Error);
                return JsonSerializer.Deserialize<JsonElement>(result.Output.Trim().Split('\n')[^1]);
            }

            var offline = await Summary("inventory-photos", "--format", "json", "--recursive", "--source", source.FullName);
            Assert.Equal(3, offline.GetProperty("files").GetInt32());
            Assert.Equal(102, offline.GetProperty("totalBytes").GetInt32());
            Assert.Equal(2, offline.GetProperty("uniqueFiles").GetInt32());
            Assert.Equal(1, offline.GetProperty("duplicateGroups").GetInt32());
            Assert.Equal(34, offline.GetProperty("duplicateBytes").GetInt32());
            Assert.False(offline.TryGetProperty("repository", out _));
            var preview = (await Summary("inventory-photos", "--format", "json", "--recursive")).GetProperty("repository");
            Assert.Equal(id, preview.GetProperty("sourceId").GetGuid());
            Assert.Equal(2, preview.GetProperty("proposedAssets").GetInt32());
            Assert.Equal(1, preview.GetProperty("destinationCollisions").GetInt32());
            Assert.Equal(Path.Combine(root, Marker), Assert.Single(Directory.GetFileSystemEntries(root)));
            Assert.False(await db.PhotoAssets.AnyAsync());

            var first = await Summary("import-photos", "--format", "json", "--recursive");
            Assert.Equal(2, first.GetProperty("copied").GetInt32());
            Assert.Equal(3, first.GetProperty("registered").GetInt32());
            var retry = await Summary("import-photos", "--format", "json", "--recursive", "--source", "familyarchive");
            Assert.Equal(0, retry.GetProperty("copied").GetInt32());
            Assert.Equal(0, retry.GetProperty("registered").GetInt32());
            Assert.Equal(3, retry.GetProperty("alreadyRecorded").GetInt32());
            Assert.Equal(2, await db.Photos.CountAsync());
            Assert.Equal(2, await db.PhotoVersions.CountAsync());
            Assert.Equal(3, await db.PhotoImportSources.CountAsync());
            Assert.Equal(3, await db.Set<PhotoRegistrationReceipt>().CountAsync());
            Assert.Equal(2, (await Summary("check-photos", "--format", "json")).GetProperty("verified").GetInt32());
            var cleanup = await Summary("list-removable-photos", "--format", "json", "--recursive");
            Assert.Equal(3, cleanup.GetProperty("eligible").GetInt32());
            Assert.Equal(1, cleanup.GetProperty("eligibleDuplicates").GetInt32());
            Assert.Equal(102, cleanup.GetProperty("potentialSavingsBytes").GetInt32());
            Assert.Equal(3, source.GetFiles("*", SearchOption.AllDirectories).Length);
            Assert.Equal(gif, File.ReadAllBytes(Path.Combine(root, "Originals", "UnknownYear", "Photo_3206cfbc.gif")));
            Assert.Equal(profile, File.ReadAllText(path));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Validates and restores a frozen Photos snapshot without using the current writer to generate input.
    /// </summary>
    [Fact]
    public async Task BaselinePhotoConsoleRestoresFormatEight()
    {
        await using var scope = _host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SqliteDataContext>();
        var factory = new UnitOfWorkFactory(scope.ServiceProvider.GetRequiredService<IDbContextFactory<DataContext>>());
        await new ClearEncyclopedia.Handler(factory).Handle(new(DataScope.Photos), CancellationToken.None);
        var snapshot = JsonSerializer.Deserialize<EncyclopediaExport>(Fixture("photos-v8.json"), JsonSerializerOptions.Web)!;
        Assert.Equal(8, snapshot.FormatVersion);
        var restore = new ImportEncyclopedia.Handler(factory);
        var preview = await restore.Handle(new(snapshot, true, DataScope.Photos), CancellationToken.None);
        Assert.Empty(preview.Issues);
        Assert.True(preview.MissingPhotoCatalog);
        Assert.False(await db.PhotoAssets.AnyAsync());
        var result = await restore.Handle(new(snapshot, false, DataScope.Photos, ImportEncyclopedia.RestorePurpose.DisasterRecovery), CancellationToken.None);
        Assert.True(result.Restored);
        var version = await db.PhotoVersions.AsNoTracking().SingleAsync();
        Assert.Equal(Assert.Single(snapshot.PhotoVersions!).ArchiveId, version.ArchiveId);
        Assert.Equal(2020, version.DateTaken!.Value.Year);
        Assert.Equal(TimeSpan.FromHours(-3), version.UtcOffset);
        Assert.Equal(2, await db.PhotoAssets.CountAsync());
        var occurrence = await db.PhotoImportSources.AsNoTracking().SingleAsync(row => row.OriginalRelativePath == "Scan.tif");
        Assert.Equal(Guid.Parse("c31c6893-5d60-445e-bd41-419bfe05d38e"), occurrence.SourceId);
        Assert.Equal("Originals/2020/Scan.tif", (await db.PhotoAssets.SingleAsync(row => row.Id == occurrence.PhotoAssetId)).RelativePath);
        Assert.Null(version.DesiredSubfolder);
        _http.DefaultRequestHeaders.Remove(PhotoPairing.Header);
        Assert.Empty(await _client.ListPhotoSourcesAsync());
        Assert.False(await db.Set<PhotoRegistrationReceipt>().AnyAsync());
    }

    /// <summary>
    /// A valid version-one checkpoint belongs to its original scope. Reject a different lab without losing evidence.
    /// </summary>
    [Fact]
    public void BaselinePhotoConsoleProtectsLegacyJournal()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var file = Path.Combine(options.RepositoryRoot!, ".smurfs-import.json");
            var json = Fixture("journal-v1.json");
            File.WriteAllText(file, json);
            var storage = new LocalPhotoRepository(options.RepositoryRoot!, new Sha256PhotoChecksumCalculator());
            var error = Assert.Throws<InvalidDataException>(() =>
                storage.OpenJournal(options.Source, Guid.Parse("c31c6893-5d60-445e-bd41-419bfe05d38e"), _http.BaseAddress!));
            Assert.Contains("another source, repository or API", error.Message);
            Assert.Equal(json, File.ReadAllText(file));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Pins the pre-transition verbs and exit codes so changes to existing scripts are deliberate.
    /// </summary>
    [Fact]
    public async Task BaselinePhotoConsoleCommandSurface()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            string[] verbs =
            [
                "login", "logout", "createsmurf", "listsmurfs", "inspect-recovery", "inventory-photos",
                "import-photos", "list-removable-photos", "check-photos", "relocate-photos", "initialize-repository", "configure-repository",
                "add-source", "inspect-configuration", "reset-configuration", "update-source", "remove-source", "set-default-source"
            ];
            var help = await RunConfiguredAsync(lab, "--help");
            Assert.Equal(0, help.Exit);
            var names = (help.Output + help.Error).Split('\n')
                .Where(line => line.StartsWith("  ", StringComparison.Ordinal) && line.Length > 2 && char.IsAsciiLetterLower(line[2]))
                .Select(line => line.Trim().Split(' ')[0])
                .Except(["help", "version"]);
            Assert.Equal(verbs.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));
            foreach (var verb in verbs)
            {
                var details = await RunConfiguredAsync(lab, verb, "--help");
                Assert.True(details.Exit == 0, verb + details.Error);
                Assert.Contains("--help", details.Output + details.Error);
                if (verb is "inventory-photos" or "import-photos" or "list-removable-photos" or "check-photos" or "relocate-photos")
                {
                    Assert.Contains("--format", details.Output + details.Error);
                    Assert.Contains("--output", details.Output + details.Error);
                    Assert.Contains("--show", details.Output + details.Error);
                }
            }

            foreach (var (old, replacement) in new[] { ("list-sources", "inspect-configuration"), ("copy-photos", "import-photos"),
                ("cleanup-photos", "list-removable-photos"), ("relocate-photo", "relocate-photos") })
            {
                var retired = await RunConfiguredAsync(lab, old, "--apply");
                Assert.Equal(2, retired.Exit);
                Assert.Empty(retired.Output);
                Assert.Contains(replacement, retired.Error);
            }

            var missing = await RunConfiguredAsync(lab, "inventory-photos");
            Assert.Equal(2, missing.Exit);
            var invalid = await RunConfiguredAsync(lab, "list-removable-photos", "--apply");
            Assert.Equal(2, invalid.Exit);
            var unavailable = await RunConfiguredAsync(lab, "inventory-photos", "--source", Path.Combine(lab.FullName, "Absent"));
            Assert.Equal(1, unavailable.Exit);
            Assert.Empty(lab.GetFileSystemInfos());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "P01", name));
}

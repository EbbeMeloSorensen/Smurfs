using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.UI.Console.API;
using CalendarRow = Smurfs.Application.Encyclopedia.EncyclopediaExport.CaptureDateRow;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Compares the offline and repository previews, import, placement and relocation for incomplete EXIF dates.
    /// </summary>
    [Theory]
    [InlineData("1975:  :     :  :  ", "Year", 1975)]
    [InlineData("1975:00:00 00:00:00", "Year", 1975)]
    [InlineData("1975:06:00   :  :  ", "Month", 1975)]
    [InlineData("1975:06:01 15:  :  ", "Day", 1975)]
    [InlineData("1976:02:29   :  :  ", "Day", 1976)]
    [InlineData("1975:02:29   :  :  ", null, null)]
    [InlineData("1975:13:00   :  :  ", null, null)]
    [InlineData("0000:00:00 00:00:00", null, null)]
    [InlineData("2020:12:31 23:59:58", null, 2020)]
    public async Task ConfirmedYearSurvivesImport(string text, string? precision, int? year)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            Encoding.ASCII.GetBytes(text).CopyTo(bytes, 160);
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            File.WriteAllBytes(Path.Combine(options.Source, "Scan.tif"), bytes);
            var expected = $"Originals/{year?.ToString() ?? "UnknownYear"}/Scan.tif";
            var output = new StringWriter();
            var error = new StringWriter();
            Assert.Equal(0, PhotoInventoryCommand.Run(options.Source, output, error));
            var offline = ReadYearEntry(output);
            Assert.Equal(year, offline.Metadata.CaptureYear);
            Assert.Equal(expected, offline.SuggestedDestination);
            Assert.Equal(precision, offline.Metadata.CaptureDate?.Precision);
            Assert.Equal(new DateTime(2024, 2, 1, 11, 0, 0), offline.Metadata.DateDigitized);
            output.GetStringBuilder().Clear();
            Assert.Equal(0, await PhotoInventoryCommand.RunRepositoryAsync(options.Source, _sourceId, _client,
                output, error, options.RepositoryRoot));
            Assert.Equal(expected, ReadYearEntry(output).SuggestedDestination);
            var imported = await ImportAsync(options, _client);
            Assert.True(imported.Exit == 0, imported.Error);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(options.RepositoryRoot!, expected)));
            var asset = (await _client.FindPhotoAssetByHashAsync(hash))!;
            var placement = await _client.GetPlacementAsync(asset.Id);
            Assert.Equal(year, placement.CaptureYear);
            Assert.Equal(expected, placement.RelativePath);
            _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
            var photo = (await _http.GetFromJsonAsync<PhotoDto>($"api/photos/{placement.PhotoId}"))!;
            Assert.Equal(year, photo.ConfirmedCaptureYear);
            Assert.Equal(offline.Metadata.CaptureDate, photo.CaptureDate);
            Assert.Equal(offline.Metadata.DateTaken, photo.DateTaken);
            Assert.Equal(precision == null ? null : "EXIF DateTimeOriginal: " + text.Trim(), photo.DateTakenEvidence);
            var occurrence = Assert.Single(await _client.GetPhotoImportSourcesAsync(asset.Id));
            Assert.Contains(text.Trim(), occurrence.ExtractedMetadata);
            Assert.Equal("current", (await RunRelocationAsync(new DirectoryInfo(options.RepositoryRoot!), asset.Id, false)).Status);
            Assert.Contains("\"alreadyRecorded\":1", (await ImportAsync(options, _client)).Output);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Re-import never moves a known original. A bounded correction changes only the expected folder until verified relocation.
    /// </summary>
    [Fact]
    public async Task ConfirmedYearReconcilesCatalogAndSource()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var root = new DirectoryInfo(options.RepositoryRoot!);
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            Assert.Equal(0, (await ImportAsync(options, _client)).Exit);
            var asset = (await _client.FindPhotoAssetByHashAsync(hash))!;
            var original = await _client.GetPlacementAsync(asset.Id);
            Assert.Equal(2020, original.CaptureYear);
            _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
            var url = $"api/photos/{original.PhotoId}";
            var old = (await _http.GetFromJsonAsync<PhotoDto>(url))!;
            var within = new CalendarRow("Day", new(1965, 7, 1), new(1965, 7, 31), 1965, 7, 14);
            var revised = await CorrectCalendarAsync(original, within);
            Assert.Equal(1965, revised.CaptureYear);
            var preview = await RegisteredYearEntry(options.Source, root.FullName);
            Assert.Equal(2020, preview.Metadata.CaptureYear);
            Assert.Equal(original.RelativePath, preview.SuggestedDestination);
            Assert.Equal("Originals/1965", preview.Repository!.ExpectedFolder);
            Assert.True(preview.Repository.RelocationPending);
            Assert.Contains("\"copied\":0", (await ImportAsync(options, _client)).Output);
            Assert.False(Directory.Exists(Path.Combine(root.FullName, "Originals/1965")));
            var pending = await RunRelocationAsync(root, asset.Id, false);
            Assert.Equal("Originals/1965/Scan.tif", pending.Destination);
            Assert.Equal("pending", pending.Status);
            var moved = await RunRelocationAsync(root, asset.Id, true);
            Assert.Equal(pending.Destination, moved.CurrentPath);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root.FullName, moved.CurrentPath)));
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root.FullName, original.RelativePath)));
            var after = await RegisteredYearEntry(options.Source, root.FullName);
            Assert.False(after.Repository!.RelocationPending);
            Assert.Equal(moved.CurrentPath, after.SuggestedDestination);
            var snapshot = await _http.GetFromJsonAsync<PhotoDto>(url + "?knownAt=" + Uri.EscapeDataString(old.RecordedAt.ToString("O")));
            Assert.Equal(2020, snapshot!.ConfirmedCaptureYear);
            Assert.Equal(moved.CurrentPath, snapshot.ManagedRelativePath);

            var latest = await _client.GetPlacementAsync(asset.Id);
            var spanning = new CalendarRow("Year", new(1964, 1, 1), new(1966, 12, 31), 1965);
            var uncertain = await CorrectCalendarAsync(latest, spanning);
            Assert.Null(uncertain.CaptureYear);
            var check = await RegisteredYearEntry(options.Source, root.FullName);
            Assert.Equal("Originals/UnknownYear", check.Repository!.ExpectedFolder);
            Assert.True(check.Repository.RelocationPending);
            var unknown = await RunRelocationAsync(root, asset.Id, true);
            Assert.Equal("Originals/UnknownYear/Scan.tif", unknown.CurrentPath);
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root.FullName, unknown.CurrentPath)));
            Assert.Single(await _client.GetPhotoImportSourcesAsync(asset.Id));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Exercises interval boundaries and rejects a proposed switch to a nominal year without confirmed bounds.
    /// </summary>
    [Fact]
    public async Task ConfirmedYearRequiresBothBounds()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var current = await SeedRelocationAsync(root);
            var cases = new (CalendarRow Date, int? Year)[]
            {
                (new("Range", new(1973, 1, 1), new(1973, 12, 31)), 1973),
                (new("Range", new(1973, 12, 31), new(1974, 1, 1)), null),
                (new("Range", null, new(1973, 12, 31)), null),
                (new("Range", new(1973, 1, 1), null), null),
                (new("Year", null, null, 1973), null)
            };
            foreach (var item in cases)
            {
                current = await CorrectCalendarAsync(current, item.Date);
                Assert.Equal(item.Year, current.CaptureYear);
            }

            var request = new SwitchPhotoPath(current.AssetId, current.ArchiveId, current.RelativePath,
                "Originals/1973/Scan.tif", current.FileHash, current.FileSize);
            using var invalid = await _http.PostAsJsonAsync("api/photoassets/relocate", request);
            Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
            Assert.Equal(current.RelativePath, (await _client.GetPlacementAsync(current.AssetId)).RelativePath);
        }
        finally
        {
            root.Delete(true);
        }
    }

    private async Task<PhotoPlacement> CorrectCalendarAsync(PhotoPlacement previous, CalendarRow date)
    {
        var photo = (await _http.GetFromJsonAsync<PhotoDto>($"api/photos/{previous.PhotoId}"))!;
        using var response = await _http.PostAsJsonAsync($"api/photos/{previous.PhotoId}/versions", new
        {
            expectedArchiveId = previous.ArchiveId,
            photo.FilePath,
            previous.FileHash,
            previous.FileSize,
            captureDate = date,
            dateTakenEvidence = "Family diary"
        });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await _client.GetPlacementAsync(previous.AssetId);
    }

    private async Task<InventoryEntry> RegisteredYearEntry(string source, string root)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await PhotoInventoryCommand.RunRepositoryAsync(source, _sourceId, _client, output, error, root);
        Assert.True(code == 0, error.ToString());
        return ReadYearEntry(output);
    }

    private static InventoryEntry ReadYearEntry(StringWriter output) =>
        JsonSerializer.Deserialize<InventoryEntry>(output.ToString().Split('\n')[0], JsonSerializerOptions.Web)!;
}

using System.Net;
using System.Net.Http.Json;
using Smurfs.Application.Encyclopedia;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Checks current placement selection before paging and version conflicts across folder and date edits.
    /// </summary>
    [Fact]
    public async Task FiltersPendingRelocationsBeforePaging()
    {
        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        var first = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid()));
        var second = await _client.RegisterPhotoAsync(Registration(Guid.NewGuid(), "Other.jpg", "Originals/1980/Other.jpg", 'c'));
        var route = $"api/photos/{first.PhotoId}";
        const string pending = "api/photos?pendingRelocation=true&pageSize=1";

        async Task<PhotoDto> Read() => (await _http.GetFromJsonAsync<PhotoDto>(route))!;

        async Task<HttpResponseMessage> Edit(PhotoDto photo, string? folder, int year, int month = 1) =>
            await _http.PostAsJsonAsync(route + "/versions", new
            {
                expectedArchiveId = photo.ArchiveId,
                photo.FilePath,
                photo.FileHash,
                photo.FileSize,
                photo.FileType,
                dateTaken = new DateTime(year, month, 1),
                captureDate = (EncyclopediaExport.CaptureDateRow?) null,
                desiredSubfolder = folder
            });

        Assert.Equal(second.PhotoId, Assert.Single((await _http.GetFromJsonAsync<PhotoDto[]>(pending + "&pageNumber=2"))!).Id);
        var original = await Read();
        Assert.Equal("Originals/UnknownYear", original.ExpectedFolder);

        async Task AcceptDate(EncyclopediaExport.CaptureDateRow calendar)
        {
            var photo = await Read();
            using var response = await _http.PostAsJsonAsync(route + "/versions", new
            {
                expectedArchiveId = photo.ArchiveId,
                photo.FilePath,
                photo.FileHash,
                photo.FileSize,
                photo.FileType,
                captureDate = calendar
            });
            response.EnsureSuccessStatusCode();
        }

        await AcceptDate(new("Range", new(1972, 1, 1), new(1974, 12, 31)));
        Assert.Equal("Originals/UnknownYear", (await Read()).ExpectedFolder);
        await AcceptDate(new("Year", new(1973, 1, 1), new(1973, 12, 31)));
        Assert.False((await Read()).DiffersFromExpectedFolder);
        await AcceptDate(new("Month", new(1973, 5, 1), new(1973, 5, 31)));
        Assert.False((await Read()).DiffersFromExpectedFolder);
        (await Edit(await Read(), null, 1973, 5)).EnsureSuccessStatusCode();
        Assert.False((await Read()).DiffersFromExpectedFolder);
        Assert.Equal(second.PhotoId, Assert.Single((await _http.GetFromJsonAsync<PhotoDto[]>(pending))!).Id);
        (await Edit(await Read(), "Italy", 1973)).EnsureSuccessStatusCode();
        var italy = await Read();
        Assert.Equal("Originals/1973/Italy", italy.ExpectedFolder);
        (await Edit(italy, "Rome", 1973)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await Edit(italy, "Stale", 1974)).StatusCode);
        await CorrectYearAsync(await _client.GetPlacementAsync(first.PhotoAssetId), 1974);
        var row = Assert.Single((await _http.GetFromJsonAsync<PhotoDto[]>(pending + "&filePath=Scan"))!);
        Assert.Equal("Originals/1974/Rome", row.ExpectedFolder);
        Assert.Equal(original.ManagedRelativePath, row.ManagedRelativePath);
        var instant = Uri.EscapeDataString(italy.RecordedAt.ToString("O"));
        Assert.Equal("Italy", (await _http.GetFromJsonAsync<PhotoDto>($"{route}?knownAt={instant}"))!.DesiredSubfolder);
        Assert.Equal(HttpStatusCode.BadRequest, (await _http.GetAsync($"{pending}&knownAt={instant}")).StatusCode);
        (await Edit(row, null, 1973)).EnsureSuccessStatusCode();
        Assert.Empty((await _http.GetFromJsonAsync<PhotoDto[]>(pending + "&filePath=Scan"))!);
    }
}

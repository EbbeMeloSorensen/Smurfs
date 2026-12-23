using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Smurfs.API;
using Smurfs.API.Services;
using Smurfs.Domain.Encyclopedia;
using Smurfs.Persistence.API;
using Smurfs.Persistence.EFCore.Identity;
using SqliteContext = Smurfs.Persistence.EFCore.AppData.SqliteDataContext;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Runs the authenticated client against the API pipeline with isolated, migrated SQLite storage.
/// </summary>
public sealed class PhotoAssetApiTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    private readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });

    private readonly PhotoAsset _asset = new()
    {
        CreatedAt = DateTimeOffset.UtcNow,
        RelativePath = "Originals/1973/Family #1.jpg",
        FileHash = new string('a', 64),
        FileType = "JPEG",
        FileSize = 5000000000L,
        Width = 800,
        CameraModel = "Example"
    };

    private readonly Guid _sourceId = Guid.NewGuid();

    private IHost _host = null!;

    private SmurfsApiClient _client = null!;

    /// <inheritdoc />
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();
        _host = new HostBuilder().ConfigureWebHostDefaults(web => web
            .UseUrls("http://127.0.0.1:0")
            .UseEnvironment(Environments.Development)
            .ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Sqlite",
                ["ConnectionStrings:Sqlite"] = _connection.ConnectionString,
                ["TokenKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64))
            }))
            .UseStartup<Startup>()).Build();
        await _host.StartAsync();
        var addresses = _host.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
        _http.BaseAddress = new Uri(Assert.Single(addresses.Addresses));
        _client = new SmurfsApiClient(_http);
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        await context.Database.MigrateAsync();
        context.PhotoImportSources.Add(new PhotoImportSource(_asset)
        {
            SourceId = _sourceId,
            OriginalFileName = "Family.jpg",
            OriginalRelativePath = "Album/Family.jpg",
            ImportedAt = DateTimeOffset.UtcNow,
            ExtractedMetadata = "{\"year\":1973}"
        });
        await context.SaveChangesAsync();
        var tokens = scope.ServiceProvider.GetRequiredService<TokenService>();
        _client.UseAccessToken(tokens.CreateToken(new AppUser { UserName = "test", Email = "test@example.invalid" }));
    }

    /// <inheritdoc />
    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _host.StopAsync();
        _host.Dispose();
        await _connection.DisposeAsync();
    }

    /// <summary>
    /// Checks all six operations, including client batching and the distinct path comparison rules.
    /// </summary>
    [Fact]
    public async Task ReadsManagedOriginalsAndProvenance()
    {
        var specification = await _http.GetStringAsync("swagger/v1/swagger.json");
        Assert.Contains("/api/PhotoAssets/by-hashes", specification, StringComparison.OrdinalIgnoreCase);
        var asset = await _client.FindPhotoAssetAsync(_asset.Id);
        Assert.NotNull(asset);
        Assert.Equal(_asset.RelativePath, asset.RelativePath);
        Assert.Equal(_asset.FileSize, asset.FileSize);
        Assert.Equal(_asset.CameraModel, asset.CameraModel);
        Assert.Equal(_asset.FileHash, asset.FileHash);
        Assert.Equal(asset, await _client.FindPhotoAssetByHashAsync(_asset.FileHash.ToUpperInvariant()));
        Assert.Equal(asset, await _client.FindPhotoAssetByPathAsync(@"originals\1973\FAMILY #1.jpg"));
        var hashes = Enumerable.Range(0, 500).Select(i => i.ToString("x64")).Append(_asset.FileHash).Append(_asset.FileHash.ToUpperInvariant());
        var matches = await _client.FindPhotoAssetsByHashesAsync(hashes);
        Assert.Single(matches);
        Assert.Equal(asset, matches[_asset.FileHash.ToUpperInvariant()]);
        var source = Assert.Single(await _client.GetPhotoImportSourcesAsync(_asset.Id));
        Assert.Equal(_sourceId, source.SourceId);
        Assert.Equal(_asset.Id, source.PhotoAssetId);
        Assert.Equal("{\"year\":1973}", source.ExtractedMetadata);
        Assert.True(await _client.PhotoImportSourceExistsAsync(_sourceId, @"Album\Family.jpg", _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(_sourceId, "album/Family.jpg", _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(Guid.NewGuid(), source.OriginalRelativePath, _asset.Id));
        Assert.False(await _client.PhotoImportSourceExistsAsync(_sourceId, source.OriginalRelativePath, Guid.NewGuid()));
        Assert.Null(await _client.FindPhotoAssetAsync(Guid.NewGuid()));
        Assert.Null(await _client.FindPhotoAssetByHashAsync(new string('f', 64)));
        Assert.Null(await _client.FindPhotoAssetByPathAsync("unused.jpg"));
        Assert.Empty(await _client.GetPhotoImportSourcesAsync(Guid.NewGuid()));
        await using var scope = _host.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<SqliteContext>();
        Assert.Single(await context.PhotoAssets.ToListAsync());
        Assert.Single(await context.PhotoImportSources.ToListAsync());
        Assert.Empty(await context.Photos.ToListAsync());
    }

    /// <summary>
    /// Ensures anonymous calls are challenged before validation and rejected tokens are discarded.
    /// </summary>
    [Fact]
    public async Task RequiresAuthentication()
    {
        foreach (var route in new[] { $"{_asset.Id}", $"{_asset.Id}/sources", "by-hash", "by-hashes", "by-path", "sources/exists" })
        {
            using var response = route.StartsWith(_asset.Id.ToString(), StringComparison.Ordinal)
                ? await _http.GetAsync($"api/photoassets/{route}")
                : await _http.PostAsJsonAsync($"api/photoassets/{route}", new { });
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        _client.UseAccessToken("invalid");
        var error = await Assert.ThrowsAsync<ApiException>(() => _client.FindPhotoAssetAsync(_asset.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.Throws<InvalidOperationException>(() => _client.GetAccessToken());
    }

    /// <summary>
    /// Distinguishes malformed requests from legitimate misses.
    /// </summary>
    [Fact]
    public async Task RejectsInvalidLookups()
    {
        foreach (var lookup in new Func<Task>[]
        {
            () => _client.FindPhotoAssetAsync(Guid.Empty),
            () => _client.FindPhotoAssetByHashAsync("short"),
            () => _client.FindPhotoAssetsByHashesAsync([_asset.FileHash, new string('z', 64)]),
            () => _client.FindPhotoAssetByPathAsync("../outside"),
            () => _client.PhotoImportSourceExistsAsync(_sourceId, @"C:\local.jpg", _asset.Id)
        })
        {
            var error = await Assert.ThrowsAsync<ApiException>(lookup);
            Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
        }

        _http.DefaultRequestHeaders.Authorization = new("Bearer", _client.GetAccessToken());
        using var response = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = Enumerable.Repeat(_asset.FileHash, 501) });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var malformed = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = new string?[] { null } });
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        using var valid = await _http.PostAsJsonAsync("api/photoassets/by-hashes",
            new { fileHashes = new[] { _asset.FileHash, _asset.FileHash.ToUpperInvariant(), new string('b', 64) } });
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.True(valid.Headers.CacheControl?.NoStore);
        Assert.Single((await valid.Content.ReadFromJsonAsync<Smurfs.Application.Encyclopedia.PhotoAssetDto[]>())!);
    }
}

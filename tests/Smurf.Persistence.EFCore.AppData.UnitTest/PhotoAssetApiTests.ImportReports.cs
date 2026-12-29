using System.Security.Cryptography;
using Smurfs.Persistence.API;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Verbs;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

public sealed partial class PhotoAssetApiTests
{
    /// <summary>
    /// Checks low space before publication, unknown capacity and reuse across paths and collections.
    /// </summary>
    [Fact]
    public async Task ImportCapacityCountsDistinctMissingOriginals()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var file = Path.Combine(options.Source, "Scan.tif");
            File.Copy(file, Path.Combine(options.Source, "Second.tif"));
            var size = new FileInfo(file).Length;
            var root = options.RepositoryRoot!;
            options.Format = "json";
            using var output = new StringWriter();
            using var error = new StringWriter();
            Task<int> Run(long? space) => PhotoInventoryCommand.ImportAsync(options.Source, options.SourceId!.Value,
                root, _http.BaseAddress!, _client, output, error, options, _ => space);

            var before = await _client.GetCleanupManifestAsync(_sourceId);
            Assert.Equal(1, await Run(size - 1));
            Assert.Contains($"\"requiredBytes\":{size}", output.ToString());
            Assert.Contains("\"completed\":false", output.ToString());
            Assert.False(Directory.Exists(Path.Combine(root, "Originals")));
            Assert.False(File.Exists(Path.Combine(root, ".smurfs", "batch.json")));
            Assert.Equal(before, await _client.GetCleanupManifestAsync(_sourceId));

            output.GetStringBuilder().Clear();
            Assert.Equal(0, await Run(null));
            Assert.Contains("space unknown", error.ToString());
            Assert.Contains("\"newPhotos\":1", output.ToString());
            Assert.Contains("\"newProvenance\":2", output.ToString());
            Assert.Contains("\"reused\":1", output.ToString());

            output.GetStringBuilder().Clear();
            options.SourceId = Guid.NewGuid();
            Assert.Equal(0, await Run(0));
            Assert.Contains("\"requiredBytes\":0", output.ToString());
            Assert.Contains("\"newPhotos\":0", output.ToString());
            Assert.Contains("\"newProvenance\":2", output.ToString());
            Assert.Contains("\"copied\":0", output.ToString());
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Expires authentication on the second registration and verifies that the retry preserves the first.
    /// </summary>
    [Fact]
    public async Task ImportReportsExpiredSession()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            File.Copy(Path.Combine(options.Source, "Scan.tif"), Path.Combine(options.Source, "Second.tif"));
            using var http = new HttpClient(new ExpireSecondRegistration()) { BaseAddress = _http.BaseAddress };
            var interrupted = await ImportAsync(options, new SmurfsApiClient(http));
            Assert.Equal(1, interrupted.Exit);
            Assert.Contains("login", interrupted.Error);
            Assert.Contains("\"registered\":1", interrupted.Output);
            Assert.Contains("\"pending\":true", interrupted.Output);
            Assert.Contains("\"completed\":false", interrupted.Output);
            var retry = await ImportAsync(options, _client);
            Assert.True(retry.Exit == 0, retry.Error);
            Assert.Contains("\"recovered\":1", retry.Output);
            Assert.Contains("\"newProvenance\":1", retry.Output);
            Assert.Contains("\"alreadyRecorded\":1", retry.Output);
            Assert.Contains("\"copied\":0", retry.Output);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Compares preview and import evidence against the persisted capture and checks safe report publication.
    /// </summary>
    [Theory]
    [InlineData("1973", null, false)]
    [InlineData(null, "Family album", false)]
    [InlineData("2020", "Camera clock", false)]
    [InlineData("1973", "Album label", false)]
    [InlineData("1973", "Invalid clock", true)]
    public async Task ImportReportsPreservePlacement(string? year, string? evidence, bool invalid)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var options = CreateImport(lab);
            var file = Path.Combine(options.Source, "Scan.tif");
            var bytes = File.ReadAllBytes(file);
            if (invalid)
            {
                "2020:99:99 25:61:99"u8.CopyTo(bytes.AsSpan(160, 19));
                File.WriteAllBytes(file, bytes);
            }

            var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
            var preview = new InventoryPhotos
            {
                Source = options.Source,
                Year = year,
                DateEvidence = evidence,
                Subfolder = "Family",
                Format = "csv"
            };
            using var output = new StringWriter();
            using var error = new StringWriter();
            Assert.Equal(0, await PhotoInventoryCommand.PreviewAsync(preview, null, output, error));
            var csv = output.ToString();
            options.Year = year;
            options.Subfolder = preview.Subfolder;
            options.DateEvidence = evidence;
            options.Format = "csv";
            options.Output = Path.Combine(options.Source, "unsafe.csv");
            Task<int> Run() => PhotoInventoryCommand.ImportAsync(options.Source, _sourceId, options.RepositoryRoot!,
                _http.BaseAddress!, _client, output, error, options);

            Assert.Equal(2, await Run());
            Assert.False(File.Exists(options.Output));
            options.Output = Path.Combine(lab.FullName, "import.csv");
            Assert.True(await Run() == 0, error.ToString());
            var report = File.ReadAllText(options.Output);
            Assert.Contains("summary", report);
            var original = (await _client.FindPhotoAssetsByHashesAsync([hash]))[hash];
            Assert.Equal($"Originals/{year ?? "2020"}/Family/Scan.tif", original.RelativePath);
            var accepted = original.Placement!.Capture;
            Assert.Equal(year == "1973", accepted.DateTaken == null);
            Assert.NotNull(accepted.Evidence);
            Assert.Contains(accepted.Evidence, csv);
            Assert.Contains(accepted.Evidence, report);
            if (invalid)
            {
                Assert.Contains("Invalid EXIF", accepted.Evidence);
            }

            Assert.Equal(2, await Run());
            Assert.Equal(report, File.ReadAllText(options.Output));
            options.Output = null;
            options.Format = "text";
            options.DateEvidence = "Another opinion";
            options.Year = "1999";
            output.GetStringBuilder().Clear();
            Assert.Equal(0, await Run());
            Assert.Contains("already recorded 1", output.ToString());
            Assert.Contains("retained catalog placement", output.ToString());
            Assert.Equal(accepted.Evidence, (await _client.FindPhotoAssetsByHashesAsync([hash]))[hash].Placement!.Capture.Evidence);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private sealed class ExpireSecondRegistration() : DelegatingHandler(new HttpClientHandler { UseProxy = false })
    {
        private int _posts;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/api/photoregistrations" && ++_posts == 2)
            {
                return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));
            }

            return base.SendAsync(request, token);
        }
    }
}

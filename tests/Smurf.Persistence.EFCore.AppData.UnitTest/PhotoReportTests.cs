using System.Text;
using System.Text.Json;
using Microsoft.VisualBasic.FileIO;
using Smurfs.UI.Console.API;
using Smurfs.UI.Console.API.Verbs;

namespace Smurf.Persistence.EFCore.AppData.UnitTest;

/// <summary>
/// Exercises all inventory encodings against real temporary source files.
/// </summary>
public sealed class PhotoReportTests
{
    /// <summary>
    /// Compares occurrence and asset counts, Unicode, formula safety, evidence and progress across encodings.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(1001)]
    public async Task ComparesInventoryReports(int count)
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var source = lab.CreateSubdirectory("Source");
            source.CreateSubdirectory("Skipped");
            var bytes = Convert.FromBase64String(PhotoInventoryTests.CameraFixture);
            for (var index = 0; index < count; index++)
            {
                var name = index == 0 ? "=1+2,Åland.tif" : $"Photo{index}.tif";
                File.WriteAllBytes(Path.Combine(source.FullName, name), index == 1 ? "notes"u8.ToArray() : bytes);
            }

            var options = new InventoryPhotos
            {
                Source = source.FullName,
                Year = "1973",
                Subfolder = "Åland, summer",
                DateEvidence = "@Album, \"page 4\""
            };
            var output = new StringWriter();
            var error = new StringWriter();
            Assert.Equal(0, await PhotoInventoryCommand.PreviewAsync(options, null, output, error));
            Assert.Contains($"Files {count} ", output.ToString());
            Assert.Contains("Catalog unchecked", output.ToString());
            Assert.Contains("skipped 1", output.ToString());
            Assert.Equal(count >= 100, error.ToString().Contains("100 files scanned"));
            if (count > 0)
            {
                Assert.Contains("embedded year conflict", output.ToString());
            }

            output.GetStringBuilder().Clear();
            options.Format = "json";
            options.Show = "errors";
            Assert.Equal(0, await PhotoInventoryCommand.PreviewAsync(options, null, output, error));
            var rows = output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
            Assert.Equal(count + 1, rows.Length);
            var summary = rows[^1];
            Assert.True(summary.GetProperty("completed").GetBoolean());
            Assert.False(summary.GetProperty("catalogChecked").GetBoolean());
            Assert.Equal(count, summary.GetProperty("files").GetInt32());
            Assert.Equal(count == 0 ? 0 : count - 1, summary.GetProperty("embeddedConflicts").GetInt32());
            Assert.Equal(count == 0 ? 0 : bytes.Length, summary.GetProperty("additionalBytes").GetInt32());
            if (count > 0)
            {
                Assert.Equal("Originals/1973/Åland, summer/=1+2,Åland.tif", rows[0].GetProperty("suggestedDestination").GetString());
                Assert.Equal(1973, rows[0].GetProperty("accepted").GetProperty("year").GetInt32());
            }

            options.Format = "csv";
            options.Output = Path.Combine(lab.FullName, "private.csv");
            output.GetStringBuilder().Clear();
            Assert.Equal(0, await PhotoInventoryCommand.PreviewAsync(options, null, output, error));
            Assert.Empty(output.ToString());
            Assert.True(File.ReadAllBytes(options.Output).AsSpan().StartsWith(Encoding.UTF8.Preamble));
            using var parser = new TextFieldParser(options.Output, Encoding.UTF8);
            parser.SetDelimiters(",");
            var headers = parser.ReadFields()!;
            var seen = 0;
            while (!parser.EndOfData)
            {
                var fields = parser.ReadFields()!;
                Assert.Equal(headers.Length, fields.Length);
                string Get(string key) => fields[Array.IndexOf(headers, key)];
                Assert.Equal("'@Album, \"page 4\"", Get("dateEvidence"));
                if (Get("recordType") == "summary")
                {
                    Assert.Equal(count.ToString(), Get("files"));
                    Assert.Equal(summary.GetProperty("duplicateFiles").ToString(), Get("duplicateFiles"));
                    Assert.Equal("true", Get("completed"));
                    Assert.True(parser.EndOfData);
                    break;
                }

                if (seen++ == 0)
                {
                    Assert.Equal("'=1+2,Åland.tif", Get("path"));
                }
            }

            Assert.Equal(count, seen);
            Assert.Equal(count, source.GetFiles().Length);
        }
        finally
        {
            lab.Delete(true);
        }
    }

    /// <summary>
    /// Rejects unsafe destinations and invalid options and discards a cancelled export.
    /// </summary>
    [Fact]
    public async Task ProtectsInventoryOutput()
    {
        var lab = Directory.CreateTempSubdirectory();
        try
        {
            var source = lab.CreateSubdirectory("Source");
            var options = new InventoryPhotos { Source = source.FullName, Format = "json" };
            Task<int> Run(CancellationToken token = default) =>
                PhotoInventoryCommand.PreviewAsync(options, null, TextWriter.Null, TextWriter.Null, token);
            options.Output = Path.Combine(source.FullName, "inside.json");
            Assert.Equal(2, await Run());
            Assert.Empty(source.GetFileSystemInfos());
            options.Output = Path.Combine(lab.FullName, "report.json");
            options.Year = "0000";
            Assert.Equal(2, await Run());
            options.Year = null;
            options.Subfolder = "../escape";
            Assert.Equal(2, await Run());
            options.Subfolder = null;
            Assert.Equal(3, await Run(new CancellationToken(true)));
            Assert.Empty(lab.GetFiles());
            using var interrupted = new CancellationTokenSource();
            using var progress = new CancelOnProgress(interrupted);
            for (var index = 0; index < 101; index++)
            {
                File.WriteAllText(Path.Combine(source.FullName, $"{index}.txt"), "notes");
            }

            Assert.Equal(3, await PhotoInventoryCommand.PreviewAsync(options, null, TextWriter.Null, progress, interrupted.Token));
            Assert.Contains("cancelled after 100 files", progress.ToString());
            Assert.Empty(lab.GetFiles());
            File.WriteAllText(options.Output, "preserve");
            Assert.Equal(2, await Run());
            Assert.Equal("preserve", File.ReadAllText(options.Output));
        }
        finally
        {
            lab.Delete(true);
        }
    }

    private sealed class CancelOnProgress(CancellationTokenSource cancellation) : StringWriter
    {
        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            cancellation.Cancel();
        }
    }
}

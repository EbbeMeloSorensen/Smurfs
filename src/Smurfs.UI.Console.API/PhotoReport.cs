using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.UI.Console.API;

internal enum PhotoExit
{
    Completed = 0,
    Failure = 1,
    Usage = 2,
    Cancelled = 3,
    RecoveryRequired = 4
}

/// <summary>
/// Streams reports to stdout or publishes a new file only after the final record has been written.
/// </summary>
internal sealed class PhotoReport : IDisposable
{
    private readonly string _format;

    private readonly string[] _columns;

    private readonly string? _destination;

    private readonly string? _temporary;

    private readonly TextWriter _writer;

    private bool _published;

    internal PhotoReport(string format, string? output, TextWriter stdout, string[] columns, params string?[] protectedTrees)
    {
        _format = format;
        _columns = columns;
        _writer = stdout;
        if (output != null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(output);
            var path = Path.GetFullPath(output);
            if (!ManagedPhotoPath.ValidSubfolder(Path.GetFileName(path)))
            {
                throw new ArgumentException("Supply a portable report filename.");
            }

            var parent = Path.GetDirectoryName(path) ?? throw new ArgumentException("Supply an output filename.");
            if (protectedTrees.OfType<string>().Any(tree => PhotoProfile.Overlaps(tree, path)) ||
                Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                path.StartsWith(@"\\", StringComparison.Ordinal))
            {
                throw new ArgumentException("Choose a local report file outside the source and repository.");
            }

            for (var directory = new DirectoryInfo(parent); directory != null; directory = directory.Parent)
            {
                if (!directory.Exists)
                {
                    throw new DirectoryNotFoundException("Choose an existing report directory.");
                }

                if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new ArgumentException("Report directories cannot cross links or junctions.");
                }
            }

            if (File.Exists(path) || Directory.Exists(path))
            {
                throw new ArgumentException("The output already exists. Choose a new report filename.");
            }

            _destination = path;
            _temporary = Path.Combine(parent, $".{Guid.NewGuid():N}.partial");
            _writer = new StreamWriter(new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None),
                new UTF8Encoding(format == "csv"));
        }
    }

    internal static string Size(long? bytes)
    {
        if (bytes == null)
        {
            return "unknown";
        }

        string[] units = ["B", "kB", "MB", "GB", "TB", "PB", "EB"];
        var value = (decimal) bytes.Value;
        var index = 0;
        while (value >= 1000)
        {
            value /= 1000;
            index++;
        }

        return index == 0 ? $"{bytes} B" : $"{value:F2} {units[index]}";
    }

    internal bool Text => _format == "text";

    internal void Begin()
    {
        if (_format == "csv")
        {
            _writer.WriteLine(string.Join(',', _columns));
        }
    }

    internal void Line(string message) => _writer.WriteLine(message);

    internal void Record(string kind, object data, object? extra = null)
    {
        var row = JsonSerializer.SerializeToNode(data, JsonSerializerOptions.Web)!.AsObject();
        row["recordType"] = kind;
        if (extra != null)
        {
            foreach (var pair in JsonSerializer.SerializeToNode(extra, JsonSerializerOptions.Web)!.AsObject())
            {
                row.Add(pair.Key, pair.Value?.DeepClone());
            }
        }

        if (_format == "json")
        {
            _writer.WriteLine(row.ToJsonString());
        }
        else
        {
            _writer.WriteLine(string.Join(',', _columns.Select(column => Cell(row, column))));
        }
    }

    internal void Publish()
    {
        _writer.Flush();
        if (_temporary != null)
        {
            _writer.Dispose();
            File.Move(_temporary, _destination!);
            _published = true;
        }
    }

    public void Dispose()
    {
        if (_temporary != null && !_published)
        {
            try
            {
                _writer.Dispose();
            }
            finally
            {
                File.Delete(_temporary);
            }
        }
    }

    private static string Cell(JsonObject row, string column)
    {
        JsonNode? value = row;
        foreach (var key in column.Split('.'))
        {
            value = value?[key];
        }

        if (value == null)
        {
            return "";
        }

        if (value.GetValueKind() != JsonValueKind.String)
        {
            return Quote(value.ToJsonString());
        }

        var text = value.GetValue<string>();
        var trimmed = text.TrimStart();
        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]) || text.Length > 0 && text[0] is '\t' or '\r' or '\n')
        {
            text = "'" + text;
        }

        return Quote(text);
    }

    private static string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
}

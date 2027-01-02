using System.Globalization;
using MetadataExtractor;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Gif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.WebP;
using MetadataExtractor.Util;
using Smurfs.Application.Encyclopedia;
using Smurfs.Application.Encyclopedia.Inventory;
using Smurfs.Domain.Encyclopedia;
using MetadataDirectory = MetadataExtractor.Directory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Extracts technical and capture evidence using MetadataExtractor.
/// </summary>
public sealed class PhotoMetadataReader : IPhotoMetadataReader
{
    /// <inheritdoc />
    public PhotoMetadata Read(Stream stream)
    {
        string? format = null;
        try
        {
            var type = FileTypeDetector.DetectFileType(stream);
            if (type is FileType.Unknown or FileType.Wav or FileType.Avi or FileType.Mp3 or FileType.Mp4
                or FileType.QuickTime or FileType.Pdf or FileType.Ebml or FileType.Mkv or FileType.WebM or FileType.Riff)
            {
                return new("unsupported");
            }

            format = type.GetName();
            stream.Position = 0;
            var directories = ImageMetadataReader.ReadMetadata(stream);
            var camera = directories.OfType<ExifIfd0Directory>().FirstOrDefault();
            var exif = directories.OfType<ExifSubIfdDirectory>().FirstOrDefault();
            var gps = directories.OfType<GpsDirectory>().FirstOrDefault();
            var location = gps?.GetGeoLocation();
            var original = exif?.GetString(ExifDirectoryBase.TagDateTimeOriginal)?.Trim();
            var (width, height) = Dimensions(directories, camera, exif);
            var taken = LocalTime(original);
            var calendar = taken == null ? PartialDate(original) : null;
            var findings = directories.SelectMany(directory => directory.Errors.Select(message =>
                MetadataFinding.Classify(directory.Name, message))).ToList();
            if (taken == null)
            {
                findings.Add(original == null
                    ? new("missingDate", "information", "EXIF", "No capture date")
                    : calendar != null
                        ? new("partialDate", "information", "EXIF", "Calendar evidence only")
                        : new("invalidDate", "warning", "EXIF", "Invalid capture date"));
            }

            var incomplete = directories.Any(directory => directory.HasError) || (original != null && taken == null);
            return new PhotoMetadata(incomplete ? "partial" : "read", format)
            {
                Diagnostics = findings,
                Width = width,
                Height = height,
                CameraMake = camera?.GetString(ExifDirectoryBase.TagMake)?.Trim(),
                CameraModel = camera?.GetString(ExifDirectoryBase.TagModel)?.Trim(),
                Orientation = Number(camera, ExifDirectoryBase.TagOrientation),
                DateTaken = taken,
                OriginalDateText = original,
                CaptureDate = calendar == null ? null : EncyclopediaExport.CaptureDateRow.FromDate(calendar),
                UtcOffset = exif?.GetString(ExifDirectoryBase.TagTimeZoneOriginal)?.Trim(),
                DateDigitized = LocalTime(exif?.GetString(ExifDirectoryBase.TagDateTimeDigitized)?.Trim()),
                Latitude = location?.Latitude is >= -90 and <= 90 ? location.Value.Latitude : null,
                Longitude = location?.Longitude is >= -180 and <= 180 ? location.Value.Longitude : null,
                Altitude = Altitude(gps)
            };
        }
        catch (Exception exception) when (exception is ImageProcessingException or MetadataException or
            IOException or ArgumentException or FormatException or OverflowException or InvalidDataException
            or IndexOutOfRangeException or NotSupportedException)
        {
            return new("unreadable", format)
            {
                Diagnostics = [new("extraction", "error", "Reader", "Unable to extract image metadata")]
            };
        }
    }

    private static UncertainDate? PartialDate(string? text)
    {
        if (text == null)
        {
            return null;
        }

        // EXIF permits spaces for missing components. A zero month or day also occurs in scans.
        var date = text.Length > 10 ? text[..10] : text;
        if (text.Length > 10)
        {
            var clock = text[11..].Split(':');
            if (text[10] != ' ' || clock.Length > 3 || Component(clock, 0) is < 0 or > 23 ||
                Component(clock, 1) is < 0 or > 59 || Component(clock, 2) is < 0 or > 59)
            {
                return null;
            }
        }

        var parts = date.Split(':');
        if (parts.Length > 3 || parts[0].Length != 4 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) || year == 0)
        {
            return null;
        }

        var month = Component(parts, 1);
        var day = Component(parts, 2);
        if (month == 0 && day == 0)
        {
            return UncertainDate.FromYear(year);
        }

        if (month is < 1 or > 12 || day < 0 || day > DateTime.DaysInMonth(year, month))
        {
            return null;
        }

        return day == 0 ? UncertainDate.FromMonth(year, month) : UncertainDate.FromDate(new DateOnly(year, month, day));
    }

    private static int Component(string[] parts, int index)
    {
        if (index >= parts.Length || string.IsNullOrWhiteSpace(parts[index]))
        {
            return 0;
        }

        var value = parts[index];
        return value.Length == 2 && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number : -1;
    }

    private static DateTime? LocalTime(string? text) =>
        DateTime.TryParseExact(text, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None,
            out var date) ? date : null;

    private static int? Number(MetadataDirectory? directory, int tag) =>
        directory != null && directory.TryGetInt32(tag, out var value) ? value : null;

    private static double? Altitude(GpsDirectory? gps)
    {
        if (gps == null || !gps.TryGetDouble(GpsDirectory.TagAltitude, out var altitude) || !double.IsFinite(altitude))
        {
            return null;
        }

        return Number(gps, GpsDirectory.TagAltitudeRef) == 1 ? -altitude : altitude;
    }

    private static (int? Width, int? Height) Dimensions(IReadOnlyList<MetadataDirectory> directories,
        ExifIfd0Directory? camera, ExifSubIfdDirectory? exif)
    {
        foreach (var directory in directories)
        {
            var tags = directory switch
            {
                JpegDirectory => (JpegDirectory.TagImageWidth, JpegDirectory.TagImageHeight),
                PngDirectory => (PngDirectory.TagImageWidth, PngDirectory.TagImageHeight),
                GifHeaderDirectory => (GifHeaderDirectory.TagImageWidth, GifHeaderDirectory.TagImageHeight),
                BmpHeaderDirectory => (BmpHeaderDirectory.TagImageWidth, BmpHeaderDirectory.TagImageHeight),
                WebPDirectory => (WebPDirectory.TagImageWidth, WebPDirectory.TagImageHeight),
                HeicImagePropertiesDirectory => (HeicImagePropertiesDirectory.TagImageWidth, HeicImagePropertiesDirectory.TagImageHeight),
                _ => (-1, -1)
            };
            if (tags.Item1 >= 0 && Number(directory, tags.Item1) is > 0 and int width &&
                Number(directory, tags.Item2) is > 0 and int height)
            {
                return (width, height);
            }
        }

        return (Number(camera, ExifDirectoryBase.TagImageWidth) ?? Number(exif, ExifDirectoryBase.TagExifImageWidth),
            Number(camera, ExifDirectoryBase.TagImageHeight) ?? Number(exif, ExifDirectoryBase.TagExifImageHeight));
    }
}

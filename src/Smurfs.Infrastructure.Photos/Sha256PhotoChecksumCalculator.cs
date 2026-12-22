using System.Security.Cryptography;
using Smurfs.Application.Encyclopedia.Inventory;

namespace Smurfs.Infrastructure.Photos;

/// <summary>
/// Computes the original file checksum without buffering the whole file in memory.
/// </summary>
public sealed class Sha256PhotoChecksumCalculator : IPhotoChecksumCalculator
{
    /// <inheritdoc />
    public string ComputeSha256(Stream stream)
    {
        stream.Position = 0;
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}

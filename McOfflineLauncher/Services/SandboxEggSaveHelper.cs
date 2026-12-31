using System.IO.Compression;
using System.Text;

namespace McOfflineLauncher.Services;

/// <summary>
/// Compresses and decompresses PixelSandbox2D JSON saves into a compact GZip + Base64 string
/// so the Easter egg world lives cleanly inside launcher_config.json with zero extra files beside the exe.
/// </summary>
public static class SandboxEggSaveHelper
{
    public static string CompressJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return string.Empty;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(json);
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gz.Write(utf8, 0, utf8.Length);
        }

        return Convert.ToBase64String(output.ToArray());
    }

    public static string? DecompressJson(string? compressedBase64)
    {
        if (string.IsNullOrWhiteSpace(compressedBase64))
        {
            return null;
        }

        try
        {
            byte[] raw = Convert.FromBase64String(compressedBase64.Trim());
            using var input = new MemoryStream(raw);
            using var gz = new GZipStream(input, CompressionMode.Decompress);
            using var reader = new StreamReader(gz, Encoding.UTF8);
            string json = reader.ReadToEnd();
            return string.IsNullOrWhiteSpace(json) ? null : json;
        }
        catch
        {
            return null;
        }
    }
}

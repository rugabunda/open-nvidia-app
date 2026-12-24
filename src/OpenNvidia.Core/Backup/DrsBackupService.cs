using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenNvidia.Core.Backup;

public sealed record BackupFile(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("file")] string File,
    [property: JsonPropertyName("length")] long Length,
    [property: JsonPropertyName("sha256")] string Sha256);

public sealed record BackupManifest(
    [property: JsonPropertyName("createdUtc")] DateTimeOffset CreatedUtc,
    [property: JsonPropertyName("storeDirectory")] string StoreDirectory,
    [property: JsonPropertyName("verification")] string Verification,
    [property: JsonPropertyName("files")] IReadOnlyList<BackupFile> Files);

public sealed record BackupResult(string Directory, BackupManifest Manifest);

/// <summary>
/// Copies the driver's DRS profile store before any write. The copy is verified
/// byte-identical by SHA-256; the driver remains the only writer of the live store.
/// </summary>
public static class DrsBackupService
{
    public static readonly string[] StoreFileNames =
    {
        "nvdrsdb0.bin",
        "nvdrsdb1.bin",
        "nvdrssel.bin",
    };

    public static string StoreDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "NVIDIA Corporation",
        "Drs");

    public static string BackupRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OpenNvidia",
        "backups");

    public static bool StoreExists => Directory.Exists(StoreDirectory);

    public static BackupResult CreateBackup(string? label = null)
    {
        if (!StoreExists)
            throw new DirectoryNotFoundException($"DRS store not found: {StoreDirectory}");

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
        var suffix = string.IsNullOrWhiteSpace(label) ? "" : "-" + Sanitize(label);
        var targetDirectory = Path.Combine(BackupRoot, $"{stamp}-{Guid.NewGuid().ToString("N")[..8]}{suffix}");
        Directory.CreateDirectory(targetDirectory);

        var files = new List<BackupFile>();
        foreach (var fileName in StoreFileNames)
        {
            var source = Path.Combine(StoreDirectory, fileName);
            if (!File.Exists(source))
                continue;

            var destination = Path.Combine(targetDirectory, fileName);
            string sourceHashBefore = HashFile(source);
            File.Copy(source, destination, overwrite: false);
            string destinationHash = HashFile(destination);
            string sourceHashAfter = HashFile(source);
            if (!string.Equals(sourceHashBefore, destinationHash, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(sourceHashBefore, sourceHashAfter, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException(
                    $"Backup verification failed for {fileName}: source changed during copy or copies differ.");
            }

            var info = new FileInfo(destination);
            files.Add(new BackupFile(source, fileName, info.Length, destinationHash));
        }

        if (files.Count == 0)
            throw new InvalidOperationException($"No DRS store files found in {StoreDirectory}.");

        var manifest = new BackupManifest(
            DateTimeOffset.UtcNow,
            StoreDirectory,
            "sha256-byte-identical",
            files);

        var manifestPath = Path.Combine(targetDirectory, "manifest.json");
        string manifestTemp = manifestPath + ".tmp";
        File.WriteAllText(manifestTemp, JsonSerializer.Serialize(manifest, JsonOptions));
        File.Move(manifestTemp, manifestPath, overwrite: true);

        return new BackupResult(targetDirectory, manifest);
    }

    public static IReadOnlyList<BackupResult> ListBackups()
    {
        if (!Directory.Exists(BackupRoot))
            return Array.Empty<BackupResult>();

        var results = new List<BackupResult>();
        foreach (var directory in Directory.EnumerateDirectories(BackupRoot).OrderByDescending(d => d))
        {
            var manifestPath = Path.Combine(directory, "manifest.json");
            if (!File.Exists(manifestPath))
                continue;

            try
            {
                var manifest = JsonSerializer.Deserialize<BackupManifest>(File.ReadAllText(manifestPath), JsonOptions);
                if (manifest is not null)
                    results.Add(new BackupResult(directory, manifest));
            }
            catch (JsonException)
            {
                // A corrupt manifest does not invalidate the copied files; skip it in listings.
            }
        }

        return results;
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static string Sanitize(string label)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(label.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '-' : c).ToArray()).Trim('-');
        return string.IsNullOrEmpty(cleaned) ? "backup" : cleaned;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };
}

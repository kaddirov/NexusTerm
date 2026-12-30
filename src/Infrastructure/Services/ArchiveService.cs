using System.IO.Compression;
using System.IO;
using NexusTerm.Application.Interfaces;
using System.Collections.Generic;

namespace NexusTerm.Infrastructure.Services;

/// <summary>
/// Implements IArchiveService using System.IO.Compression.
/// </summary>
public sealed class ArchiveService : IArchiveService
{
    private const string ConfigFileName = "config.json";
    private const string KeysDirectory = "Keys/";

    /// <inheritdoc/>
    public byte[] CreateBundle(byte[] configJson, Dictionary<string, byte[]> binaryFiles)
    {
        using var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
        {
            // Add config.json
            var configEntry = archive.CreateEntry(ConfigFileName);
            using (var configStream = configEntry.Open())
            {
                configStream.Write(configJson, 0, configJson.Length);
            }

            // Add keys to Keys/ folder
            foreach (var keyPair in binaryFiles)
            {
                var keyEntry = archive.CreateEntry(KeysDirectory + keyPair.Key);
                using (var keyStream = keyEntry.Open())
                {
                    keyStream.Write(keyPair.Value, 0, keyPair.Value.Length);
                }
            }
        }

        return memoryStream.ToArray();
    }

    /// <inheritdoc/>
    public (byte[] configJson, Dictionary<string, byte[]> binaryFiles) ExtractBundle(byte[] bundleData)
    {
        byte[] configJson = Array.Empty<byte>();
        var binaryFiles = new Dictionary<string, byte[]>();

        using var memoryStream = new MemoryStream(bundleData);
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Read))
        {
            foreach (var entry in archive.Entries)
            {
                if (entry.FullName == ConfigFileName)
                {
                    using var stream = entry.Open();
                    using var configMemoryStream = new MemoryStream();
                    stream.CopyTo(configMemoryStream);
                    configJson = configMemoryStream.ToArray();
                }
                else if (entry.FullName.StartsWith(KeysDirectory))
                {
                    string fileName = entry.FullName.Substring(KeysDirectory.Length);
                    if (string.IsNullOrEmpty(fileName))
                    {
                        continue;
                    }

                    using var stream = entry.Open();
                    using var keyMemoryStream = new MemoryStream();
                    stream.CopyTo(keyMemoryStream);
                    binaryFiles.Add(fileName, keyMemoryStream.ToArray());
                }
            }
        }

        return (configJson, binaryFiles);
    }
}

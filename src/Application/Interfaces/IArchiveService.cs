namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines methods for creating and extracting secure configuration bundles.
/// </summary>
public interface IArchiveService
{
    /// <summary>
    /// Creates a zip bundle containing the configuration and binary files.
    /// </summary>
    /// <param name="configJson">The serialized configuration JSON bytes.</param>
    /// <param name="binaryFiles">A dictionary of external files (like SSH keys) to include.</param>
    /// <returns>The raw bytes of the zip archive.</returns>
    byte[] CreateBundle(byte[] configJson, Dictionary<string, byte[]> binaryFiles);

    /// <summary>
    /// Extracts the configuration and binary files from a zip bundle.
    /// </summary>
    /// <param name="bundleData">The raw bytes of the zip bundle.</param>
    /// <returns>A tuple containing the configuration JSON and binary files.</returns>
    (byte[] configJson, Dictionary<string, byte[]> binaryFiles) ExtractBundle(byte[] bundleData);
}

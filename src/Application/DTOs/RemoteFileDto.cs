namespace NexusTerm.Application.DTOs;

/// <summary>
/// Represents a file or directory on a remote server.
/// </summary>
public sealed record RemoteFileDto
{
    /// <summary>Gets or sets the name of the file.</summary>
    public string Name { get; init; } = string.Empty;
    
    /// <summary>Gets or sets the full path to the file.</summary>
    public string FullPath { get; init; } = string.Empty;
    
    /// <summary>Gets or sets a value indicating whether the item is a directory.</summary>
    public bool IsDirectory { get; init; }
    
    /// <summary>Gets or sets the length of the file in bytes.</summary>
    public long Length { get; init; }
    
    /// <summary>Gets or sets the last write time.</summary>
    public DateTime LastWriteTime { get; init; }

    /// <summary>Gets an icon string representing the file type.</summary>
    public string Icon => IsDirectory ? "📁" : "📄";
}

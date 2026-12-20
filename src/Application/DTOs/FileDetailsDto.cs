using System;

namespace NexusTerm.Application.DTOs;

/// <summary>
/// Represents detailed information for a remote file or directory, including permissions.
/// </summary>
public sealed record FileDetailsDto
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
    
    /// <summary>Gets or sets the Unix permissions representation.</summary>
    public string Permissions { get; init; } = string.Empty;
    
    /// <summary>Gets or sets the file owner.</summary>
    public string Owner { get; init; } = string.Empty;
    
    /// <summary>Gets or sets the file group.</summary>
    public string Group { get; init; } = string.Empty;
}

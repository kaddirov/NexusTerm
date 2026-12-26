namespace NexusTerm.Domain.Models;

/// <summary>
/// A customizable regex-based keyword highlighting rule applied to terminal output.
/// </summary>
public class KeywordHighlightRule
{
    public bool IsEnabled { get; set; } = true;
    public string Name { get; set; } = string.Empty;
    public string Pattern { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#22d3ee";
    public bool IgnoreCase { get; set; } = true;
}

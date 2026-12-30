using System.Text.RegularExpressions;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Represents a predefined or user-created command snippet with optional template variables.
/// Variables format: {{ParamName}} or {{ParamName:DefaultValue}}.
/// </summary>
public class CommandSnippet
{
    private static readonly Regex VariableRegex = new(@"\{\{([^}]+)\}\}", RegexOptions.Compiled);

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = string.Empty;
    public string CommandText { get; set; } = string.Empty;
    public string Category { get; set; } = "Général";
    public string Description { get; set; } = string.Empty;
    public bool IsSystem { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Parses template variables inside CommandText.
    /// </summary>
    public List<CommandParameter> ExtractParameters()
    {
        var parameters = new List<CommandParameter>();
        if (string.IsNullOrWhiteSpace(CommandText))
        {
            return parameters;
        }

        var matches = VariableRegex.Matches(CommandText);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in matches)
        {
            string rawContent = match.Groups[1].Value.Trim();
            string name = rawContent;
            string defaultValue = string.Empty;

            int colonIdx = rawContent.IndexOf(':');
            if (colonIdx >= 0)
            {
                name = rawContent.Substring(0, colonIdx).Trim();
                defaultValue = rawContent.Substring(colonIdx + 1).Trim();
            }

            if (!seenNames.Contains(name))
            {
                seenNames.Add(name);
                parameters.Add(new CommandParameter
                {
                    Name = name,
                    DefaultValue = defaultValue,
                    Placeholder = match.Value
                });
            }
        }

        return parameters;
    }
}

/// <summary>
/// Represents a parameter parsed from a command template.
/// </summary>
public class CommandParameter
{
    public string Name { get; set; } = string.Empty;
    public string DefaultValue { get; set; } = string.Empty;
    public string Placeholder { get; set; } = string.Empty;
    public string CurrentValue { get; set; } = string.Empty;
}

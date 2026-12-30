using System.IO;
using System.Reflection;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using Serilog;

namespace NexusTerm.Presentation.Editor;

/// <summary>
/// Resolves AvalonEdit syntax highlighting definitions for remote files using embedded grammars,
/// built-in definitions, and optional shebang inspection.
/// </summary>
public static class SyntaxHighlightingResolver
{
    private const string ResourcePrefix = "NexusTerm.Presentation.Resources.Syntax.";

    private static readonly HashSet<string> _configFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "dockerfile",
        "containerfile",
        "makefile",
        "vagrantfile",
        "nginx.conf",
        "sshd_config",
        "ssh_config",
    };

    private static readonly HashSet<string> _bashFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bashrc",
        ".bash_profile",
        ".zshrc",
        ".profile",
        ".env",
        ".env.local",
    };

    private static readonly HashSet<string> _bashExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".sh",
        ".bash",
        ".zsh",
        ".env",
    };

    private static readonly HashSet<string> _yamlExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".yaml",
        ".yml",
    };

    private static readonly HashSet<string> _jsonExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json",
        ".jsonc",
    };

    private static readonly HashSet<string> _configExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".conf",
        ".cfg",
        ".ini",
        ".service",
        ".timer",
        ".socket",
        ".target",
        ".mount",
        ".path",
    };

    private static readonly Lazy<IHighlightingDefinition?> _bashDefinition = new(() => LoadEmbedded("Bash.xshd"));
    private static readonly Lazy<IHighlightingDefinition?> _yamlDefinition = new(() => LoadEmbedded("Yaml.xshd"));
    private static readonly Lazy<IHighlightingDefinition?> _jsonDefinition = new(() => LoadEmbedded("Json.xshd"));
    private static readonly Lazy<IHighlightingDefinition?> _configDefinition = new(() => LoadEmbedded("Config.xshd"));

    /// <summary>
    /// Resolves the syntax highlighting definition for the specified remote path and optional first line.
    /// </summary>
    /// <param name="remotePath">The remote file path.</param>
    /// <param name="firstLine">The optional first line of the file for shebang detection.</param>
    /// <returns>The matching <see cref="IHighlightingDefinition"/>, or <see langword="null"/> if none matches.</returns>
    public static IHighlightingDefinition? Resolve(string remotePath, string? firstLine = null)
    {
        if (!string.IsNullOrWhiteSpace(remotePath))
        {
            string fileName = Path.GetFileName(remotePath);
            if (!string.IsNullOrEmpty(fileName))
            {
                if (_configFileNames.Contains(fileName))
                {
                    return _configDefinition.Value;
                }

                if (_bashFileNames.Contains(fileName))
                {
                    return _bashDefinition.Value;
                }
            }

            string ext = Path.GetExtension(remotePath);
            if (!string.IsNullOrEmpty(ext))
            {
                IHighlightingDefinition? byExtension = ResolveByExtension(ext);
                if (byExtension is not null)
                {
                    return byExtension;
                }
            }
        }

        return ResolveByShebang(firstLine);
    }

    private static IHighlightingDefinition? ResolveByExtension(string extension)
    {
        if (_bashExtensions.Contains(extension))
        {
            return _bashDefinition.Value;
        }

        if (_yamlExtensions.Contains(extension))
        {
            return _yamlDefinition.Value;
        }

        if (_jsonExtensions.Contains(extension))
        {
            return _jsonDefinition.Value;
        }

        if (_configExtensions.Contains(extension))
        {
            return _configDefinition.Value;
        }

        return HighlightingManager.Instance.GetDefinitionByExtension(extension);
    }

    private static IHighlightingDefinition? ResolveByShebang(string? firstLine)
    {
        if (string.IsNullOrWhiteSpace(firstLine))
        {
            return null;
        }

        string trimmed = firstLine.Trim();
        if (!trimmed.StartsWith("#!", StringComparison.Ordinal))
        {
            return null;
        }

        if (trimmed.Contains("bash", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("zsh", StringComparison.OrdinalIgnoreCase)
            || trimmed.Contains("sh", StringComparison.OrdinalIgnoreCase))
        {
            return _bashDefinition.Value;
        }

        if (trimmed.Contains("python", StringComparison.OrdinalIgnoreCase))
        {
            return HighlightingManager.Instance.GetDefinition("Python");
        }

        if (trimmed.Contains("node", StringComparison.OrdinalIgnoreCase))
        {
            return HighlightingManager.Instance.GetDefinition("JavaScript");
        }

        return null;
    }

    private static IHighlightingDefinition? LoadEmbedded(string fileName)
    {
        string resourceName = ResourcePrefix + fileName;
        try
        {
            Assembly assembly = typeof(SyntaxHighlightingResolver).Assembly;
            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                Log.Warning("Embedded syntax definition not found: {ResourceName}", resourceName);
                return null;
            }

            XmlReaderSettings settings = new()
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
            };

            using XmlReader reader = XmlReader.Create(stream, settings);
            return HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch (Exception ex) when (ex is XmlException or HighlightingDefinitionInvalidException or IOException)
        {
            Log.Warning(ex, "Failed to load embedded syntax definition: {ResourceName}", resourceName);
            return null;
        }
    }
}

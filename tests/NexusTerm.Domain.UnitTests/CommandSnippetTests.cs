using NexusTerm.Domain.Models;
using Xunit;

namespace NexusTerm.Domain.UnitTests;

public sealed class CommandSnippetTests
{
    [Fact]
    public void ExtractParameters_WithoutVariables_ReturnsEmptyList()
    {
        var snippet = new CommandSnippet
        {
            CommandText = "htop || top"
        };

        var parameters = snippet.ExtractParameters();

        Assert.Empty(parameters);
    }

    [Fact]
    public void ExtractParameters_WithSingleVariableWithoutDefault_ReturnsParameter()
    {
        var snippet = new CommandSnippet
        {
            CommandText = "docker restart {{Container}}"
        };

        var parameters = snippet.ExtractParameters();

        Assert.Single(parameters);
        Assert.Equal("Container", parameters[0].Name);
        Assert.Equal(string.Empty, parameters[0].DefaultValue);
        Assert.Equal("{{Container}}", parameters[0].Placeholder);
    }

    [Fact]
    public void ExtractParameters_WithMultipleVariablesAndDefaults_ReturnsAllParameters()
    {
        var snippet = new CommandSnippet
        {
            CommandText = "tar -czvf {{Archive:backup.tar.gz}} {{Target:/var/www}} {{Extra_Flags:-v}}"
        };

        var parameters = snippet.ExtractParameters();

        Assert.Equal(3, parameters.Count);
        Assert.Equal("Archive", parameters[0].Name);
        Assert.Equal("backup.tar.gz", parameters[0].DefaultValue);
        Assert.Equal("{{Archive:backup.tar.gz}}", parameters[0].Placeholder);

        Assert.Equal("Target", parameters[1].Name);
        Assert.Equal("/var/www", parameters[1].DefaultValue);

        Assert.Equal("Extra_Flags", parameters[2].Name);
        Assert.Equal("-v", parameters[2].DefaultValue);
    }

    [Fact]
    public void ExtractParameters_WithDuplicateVariables_ReturnsUniqueNames()
    {
        var snippet = new CommandSnippet
        {
            CommandText = "echo {{User}} && chown {{User}} /home/{{User}}"
        };

        var parameters = snippet.ExtractParameters();

        Assert.Single(parameters);
        Assert.Equal("User", parameters[0].Name);
    }
}

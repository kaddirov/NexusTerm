namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Represents a public key identity exposed by an SSH agent.
/// </summary>
public sealed record SshAgentIdentity(string KeyType, byte[] PublicKeyBlob, string Comment);

/// <summary>
/// Provides access to a local SSH authentication agent (e.g., Windows OpenSSH Agent).
/// </summary>
public interface ISshAgentService
{
    /// <summary>
    /// Returns true if the local SSH agent pipe is reachable.
    /// </summary>
    bool IsAgentAvailable();

    /// <summary>
    /// Lists the public key identities currently loaded in the SSH agent.
    /// </summary>
    IReadOnlyList<SshAgentIdentity> ListIdentities();
}

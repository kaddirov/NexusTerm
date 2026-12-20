using System.Threading.Tasks;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Service to verify and manage SSH host keys.
/// </summary>
public interface IHostKeyVerifier
{
    /// <summary>
    /// Verifies the host key for a given host.
    /// Returns true if trusted, false otherwise.
    /// May prompt the user if the key is unknown or changed.
    /// </summary>
    /// <param name="host">Host address.</param>
    /// <param name="port">Port number.</param>
    /// <param name="algorithm">Key algorithm name.</param>
    /// <param name="fingerprint">Key fingerprint.</param>
    /// <param name="keyData">Raw key data.</param>
    /// <returns>True if verification succeeded.</returns>
    Task<bool> VerifyAsync(string host, int port, string algorithm, string fingerprint, byte[] keyData);

    /// <summary>
    /// Synchronous verification path for use inside SSH.NET's synchronous
    /// <c>HostKeyReceived</c> event — avoids sync-over-async blocking
    /// (<c>.GetAwaiter().GetResult()</c>) which risks deadlocks.
    /// </summary>
    /// <param name="host">Host address.</param>
    /// <param name="port">Port number.</param>
    /// <param name="algorithm">Key algorithm name.</param>
    /// <param name="fingerprint">Key fingerprint.</param>
    /// <param name="keyData">Raw key data.</param>
    /// <returns>True if verification succeeded.</returns>
    bool Verify(string host, int port, string algorithm, string fingerprint, byte[] keyData);
}

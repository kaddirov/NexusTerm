using System.Threading.Tasks;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Interface for SSH host key UI confirmation.
/// </summary>
public interface IHostKeyUiService
{
    /// <summary>
    /// Confirms a new host key with the user.
    /// </summary>
    /// <param name="host">Host address.</param>
    /// <param name="port">Port number.</param>
    /// <param name="algorithm">Key algorithm name.</param>
    /// <param name="fingerprint">Key fingerprint.</param>
    /// <returns>True if accepted.</returns>
    Task<bool> ConfirmNewKeyAsync(string host, int port, string algorithm, string fingerprint);

    /// <summary>
    /// Confirms a changed host key with the user.
    /// </summary>
    /// <param name="host">Host address.</param>
    /// <param name="port">Port number.</param>
    /// <param name="algorithm">Key algorithm name.</param>
    /// <param name="oldFingerprint">Previous key fingerprint.</param>
    /// <param name="newFingerprint">New key fingerprint.</param>
    /// <returns>True if accepted.</returns>
    Task<bool> ConfirmChangedKeyAsync(string host, int port, string algorithm, string oldFingerprint, string newFingerprint);

    /// <summary>
    /// Synchronous variant of <see cref="ConfirmNewKeyAsync"/>.
    /// Required because SSH.NET raises the host-key event synchronously;
    /// implementations must marshal to the UI thread internally.
    /// </summary>
    bool ConfirmNewKey(string host, int port, string algorithm, string fingerprint);

    /// <summary>
    /// Synchronous variant of <see cref="ConfirmChangedKeyAsync"/>. See
    /// <see cref="ConfirmNewKey(string, int, string, string)"/> for rationale.
    /// </summary>
    bool ConfirmChangedKey(string host, int port, string algorithm, string oldFingerprint, string newFingerprint);
}

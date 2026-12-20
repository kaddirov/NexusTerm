// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: IDpapiVault.cs
// Layer: Application
// Responsibility: Interface for DPAPI encryption/decryption operations
// Immutability: Stateless (interface)
// Thread Safety: Implementation must be thread-safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Security;
using System.Security.Cryptography;

namespace NexusTerm.Application.Interfaces;

/// <summary>
/// Defines the contract for Windows Data Protection API (DPAPI) vault operations.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Application (interface), Infrastructure (implementation)
/// </para>
/// <para>
/// <strong>Security Contract:</strong>
/// </para>
/// <list type="bullet">
///   <item>Plaintext passwords NEVER stored longer than 500ms in memory</item>
///   <item>Uses <see cref="SecureString"/> for plaintext to minimize exposure</item>
///   <item>Encrypted bytes are user-scoped (cannot be decrypted by other users)</item>
///   <item>Entropy salt stored securely in registry with ACL restrictions</item>
/// </list>
/// </remarks>
public interface IDpapiVault
{
    /// <summary>
    /// Encrypts a plaintext password using Windows DPAPI.
    /// </summary>
    /// <param name="plaintext">The plaintext password to encrypt (will be zeroed after use).</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// the DPAPI-encrypted password bytes (minimum 32 bytes due to DPAPI overhead).
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="plaintext"/> is null.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when DPAPI encryption fails (e.g., user profile not loaded).
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>⚠️ Security Critical:</strong> The <paramref name="plaintext"/> SecureString
    /// will be decrypted to unmanaged memory for the duration of the DPAPI call only.
    /// Memory is zeroed immediately after encryption via <c>Marshal.ZeroFreeBSTR</c>.
    /// </para>
    /// <para>
    /// <strong>Implementation Notes:</strong>
    /// </para>
    /// <list type="number">
    ///   <item>Convert SecureString to unmanaged BSTR</item>
    ///   <item>Call CryptProtectData with user-scope flag</item>
    ///   <item>Zero unmanaged memory immediately</item>
    ///   <item>Return encrypted byte array</item>
    /// </list>
    /// </remarks>
    /// <example>
    /// <code>
    /// var securePassword = new SecureString();
    /// foreach (char c in "myPassword123")
    /// {
    ///     securePassword.AppendChar(c);
    /// }
    /// securePassword.MakeReadOnly();
    /// 
    /// byte[] encrypted = await vault.EncryptAsync(securePassword);
    /// // encrypted is now safe to store on disk
    /// </code>
    /// </example>
    Task<byte[]> EncryptAsync(SecureString plaintext);
    
    /// <summary>
    /// Decrypts DPAPI-encrypted password bytes back to plaintext.
    /// </summary>
    /// <param name="encryptedData">The DPAPI-encrypted password bytes.</param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result contains
    /// the plaintext password as a <see cref="SecureString"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="encryptedData"/> is null or empty.
    /// </exception>
    /// <exception cref="CryptographicException">
    /// Thrown when DPAPI decryption fails (e.g., encrypted by different user, corrupted data).
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>⚠️ Security Critical:</strong> The returned <see cref="SecureString"/> must
    /// be disposed by the caller after use. Plaintext exists in unmanaged memory during
    /// the DPAPI call only.
    /// </para>
    /// <para>
    /// <strong>Usage Pattern:</strong>
    /// </para>
    /// <code>
    /// using (var plaintext = await vault.DecryptAsync(encryptedBytes))
    /// {
    ///     // Use plaintext for connection (e.g., pass to SSH client)
    ///     // plaintext is automatically zeroed when disposed
    /// }
    /// </code>
    /// </remarks>
    Task<SecureString> DecryptAsync(byte[] encryptedData);
}

// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: Credential.cs
// Layer: Domain
// Responsibility: Immutable aggregate root for stored connection credentials
// Immutability: Mutable-Controlled (via methods with validation)
// Thread Safety: Thread-Safe (immutable after construction)
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================
// Dependencies:
//   - ProtocolType enum for supported protocols
//   - InvalidCredentialException for validation failures
// =====================================================================

using NexusTerm.Domain.Enums;
using NexusTerm.Domain.Exceptions;

namespace NexusTerm.Domain.Models;

/// <summary>
/// Represents an immutable credential entity for secure connection storage.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Domain
/// </para>
/// <para>
/// <strong>Immutability Contract:</strong> 
/// All properties are read-only. State changes occur by creating new instances
/// via methods like <see cref="SetName"/> or <see cref="ChangePassword"/>.
/// </para>
/// <para>
/// <strong>Security Considerations:</strong>
/// </para>
/// <list type="bullet">
///   <item>Password is ALWAYS stored encrypted (DPAPI-protected byte array)</item>
///   <item>Plaintext password never persisted in memory beyond encryption operation</item>
///   <item>Audit logging required when credential is accessed (handled by Application layer)</item>
/// </list>
/// <para>
/// <strong>Domain Validation Rules:</strong>
/// </para>
/// <list type="number">
///   <item>Name: 1-256 characters, alphanumeric + spaces/dashes/underscores</item>
///   <item>Username: 1-128 characters, alphanumeric + @ . - _</item>
///   <item>EncryptedPassword: Non-null, minimum 32 bytes (DPAPI overhead)</item>
///   <item>SupportedProtocols: At least one protocol must be specified</item>
/// </list>
/// </remarks>
/// <example>
/// <code>
/// // Create new credential (password already encrypted by Infrastructure layer)
/// var credential = new Credential(
///     name: "Production SSH Server",
///     username: "admin",
///     encryptedPassword: dpapiEncryptedBytes,
///     supportedProtocols: ProtocolType.SSH | ProtocolType.SFTP
/// );
/// 
/// // Immutable update pattern
/// var renamedCredential = credential.SetName("Production Server - Updated");
/// 
/// // Mark usage for audit tracking
/// var usedCredential = credential.MarkAsUsed();
/// </code>
/// </example>
public sealed class Credential
{
    // ─────────────────────────────────────────────────────────────────
    // Constants for validation
    // ─────────────────────────────────────────────────────────────────
    
    private const int MaxNameLength = 256;
    private const int MaxUsernameLength = 128;
    private const int MinEncryptedPasswordLength = 32; // DPAPI adds overhead
    
    // Regex pattern for credential name (alphanumeric, spaces, dashes, underscores)
    private const string NamePattern = @"^[a-zA-Z0-9\s\-_]+$";
    
    // Regex pattern for username (alphanumeric, @, ., -, _, \)
    private const string UsernamePattern = @"^[a-zA-Z0-9@.\\\-_]+$";
    
    // ─────────────────────────────────────────────────────────────────
    // Properties (immutable)
    // ─────────────────────────────────────────────────────────────────
    
    /// <summary>
    /// Gets the unique identifier for this credential.
    /// </summary>
    public Guid Id { get; }
    
    /// <summary>
    /// Gets the human-readable name for this credential.
    /// </summary>
    /// <value>
    /// A string between 1-256 characters containing alphanumeric characters,
    /// spaces, dashes, and underscores.
    /// </value>
    public string Name { get; }
    
    /// <summary>
    /// Gets the username associated with this credential.
    /// </summary>
    /// <value>
    /// A string between 1-128 characters containing alphanumeric characters
    /// and common username symbols (@, ., -, _).
    /// </value>
    public string Username { get; }
    
    private readonly byte[] _encryptedPassword;

    /// <summary>
    /// Gets a defensive copy of the DPAPI-encrypted password bytes.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S2365:Properties should not copy collections", Justification = "Defensive copy is required for security and immutability of sensitive byte arrays.")]
    public byte[] EncryptedPassword => (byte[])_encryptedPassword.Clone();
    
    /// <summary>
    /// Gets the protocols supported by this credential.
    /// </summary>
    /// <value>
    /// A bitwise combination of <see cref="ProtocolType"/> flags.
    /// </value>
    public ProtocolType SupportedProtocols { get; }
    
    /// <summary>
    /// Gets the timestamp when this credential was created.
    /// </summary>
    public DateTime CreatedAt { get; }
    
    /// <summary>
    /// Gets the timestamp when this credential was last used for a connection.
    /// </summary>
    /// <value>
    /// <see langword="null"/> if the credential has never been used.
    /// </value>
    public DateTime? LastUsedAt { get; }

    /// <summary>
    /// Gets the identifier/key for the icon associated with this credential.
    /// </summary>
    /// <value>
    /// A string identifying the icon (e.g., "internal:linux", "user:custom-icon-1").
    /// Defaults to "internal:connection" if not specified.
    /// </value>
    public string IconKey { get; }

    /// <summary>
    /// Gets the path to the SSH private key file.
    /// </summary>
    public string? PrivateKeyPath { get; }
    
    // ─────────────────────────────────────────────────────────────────
    // Constructors
    // ─────────────────────────────────────────────────────────────────
    
    /// <summary>
    /// Initializes a new instance of the <see cref="Credential"/> class.
    /// </summary>
    /// <param name="name">The human-readable name for the credential.</param>
    /// <param name="username">The username for authentication.</param>
    /// <param name="encryptedPassword">The DPAPI-encrypted password bytes.</param>
    /// <param name="supportedProtocols">The protocols this credential can be used with.</param>
    /// <param name="iconKey">The icon identifier/key.</param>
    /// <param name="privateKeyPath">The path to the SSH private key file.</param>
    /// <param name="id">Optional. The unique identifier (generated if not provided).</param>
    /// <param name="createdAt">Optional. The creation timestamp (defaults to UTC now).</param>
    /// <param name="lastUsedAt">Optional. The last usage timestamp.</param>
    /// <exception cref="InvalidCredentialException">
    /// Thrown when any validation rule is violated.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>Domain Validation:</strong> Constructor enforces all invariants immediately.
    /// Invalid states are prevented by throwing exceptions rather than creating invalid objects.
    /// </para>
    /// </remarks>
    public Credential(
        string name,
        string username,
        byte[] encryptedPassword,
        ProtocolType supportedProtocols,
        string iconKey = "internal:connection",
        string? privateKeyPath = null,
        Guid? id = null,
        DateTime? createdAt = null,
        DateTime? lastUsedAt = null)
    {
        // Validate name
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidCredentialException("Credential name cannot be empty or whitespace.", nameof(name));
        }
        
        if (name.Length > MaxNameLength)
        {
            throw new InvalidCredentialException(
                $"Credential name cannot exceed {MaxNameLength} characters.", 
                nameof(name));
        }
        
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, NamePattern))
        {
            throw new InvalidCredentialException(
                "Credential name can only contain alphanumeric characters, spaces, dashes, and underscores.", 
                nameof(name));
        }
        
        // Validate username
        if (string.IsNullOrWhiteSpace(username))
        {
            throw new InvalidCredentialException("Username cannot be empty or whitespace.", nameof(username));
        }
        
        if (username.Length > MaxUsernameLength)
        {
            throw new InvalidCredentialException(
                $"Username cannot exceed {MaxUsernameLength} characters.", 
                nameof(username));
        }
        
        if (!System.Text.RegularExpressions.Regex.IsMatch(username, UsernamePattern))
        {
            throw new InvalidCredentialException(
                "Username can only contain alphanumeric characters and symbols: @ . - _ \\", 
                nameof(username));
        }
        
        // Validate encrypted password
        if (encryptedPassword == null || encryptedPassword.Length == 0)
        {
            throw new InvalidCredentialException("Encrypted password cannot be null or empty.", nameof(encryptedPassword));
        }
        
        if (encryptedPassword.Length < MinEncryptedPasswordLength)
        {
            throw new InvalidCredentialException(
                $"Encrypted password appears invalid (minimum {MinEncryptedPasswordLength} bytes for DPAPI).", 
                nameof(encryptedPassword));
        }
        
        // Validate protocols
        if (supportedProtocols == ProtocolType.None)
        {
            throw new InvalidCredentialException(
                "At least one protocol must be specified.", 
                nameof(supportedProtocols));
        }
        
        // Validate and sanitize PrivateKeyPath
        string? trimmedKeyPath = string.IsNullOrWhiteSpace(privateKeyPath) ? null : privateKeyPath.Trim();
        if (trimmedKeyPath != null)
        {
            if (trimmedKeyPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                throw new InvalidCredentialException("Private key path contains invalid path characters.", nameof(privateKeyPath));
            }

            try
            {
                // Normalize full path to resolve relative segments and detect traversal
                string fullPath = Path.GetFullPath(trimmedKeyPath);
                
                // Disallow traversal attempts like ..\
                if (trimmedKeyPath.Contains("..", StringComparison.Ordinal))
                {
                    throw new InvalidCredentialException("Path traversal sequence '..' is not allowed in private key path.", nameof(privateKeyPath));
                }

                trimmedKeyPath = fullPath;
            }
            catch (Exception ex) when (ex is not InvalidCredentialException)
            {
                throw new InvalidCredentialException($"Invalid private key path: {ex.Message}", nameof(privateKeyPath));
            }
        }

        Id = id ?? Guid.NewGuid();
        Name = name.Trim();
        Username = username.Trim();
        _encryptedPassword = (byte[])encryptedPassword.Clone();
        SupportedProtocols = supportedProtocols;
        IconKey = string.IsNullOrWhiteSpace(iconKey) ? "internal:connection" : iconKey.Trim();
        PrivateKeyPath = trimmedKeyPath;
        CreatedAt = createdAt ?? DateTime.UtcNow;
        LastUsedAt = lastUsedAt;
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Business Logic Methods (immutable update pattern)
    // ─────────────────────────────────────────────────────────────────
    
    /// <summary>
    /// Creates a new <see cref="Credential"/> instance with an updated name.
    /// </summary>
    /// <param name="newName">The new name to assign.</param>
    /// <returns>
    /// A new <see cref="Credential"/> instance with the updated name.
    /// </returns>
    /// <exception cref="InvalidCredentialException">
    /// Thrown when <paramref name="newName"/> violates validation rules.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>Immutability Pattern:</strong> This method does not modify the current
    /// instance. It returns a new instance with the updated property.
    /// </para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var original = new Credential("Old Name", "user", encryptedPwd, ProtocolType.SSH);
    /// var updated = original.SetName("New Name");
    /// 
    /// Console.WriteLine(original.Name); // "Old Name" (unchanged)
    /// Console.WriteLine(updated.Name);  // "New Name"
    /// </code>
    /// </example>
    public Credential SetName(string newName)
    {
        return new Credential(
            name: newName,
            username: Username,
            encryptedPassword: EncryptedPassword,
            supportedProtocols: SupportedProtocols,
            iconKey: IconKey,
            privateKeyPath: PrivateKeyPath,
            id: Id,
            createdAt: CreatedAt,
            lastUsedAt: LastUsedAt
        );
    }
    
    /// <summary>
    /// Creates a new <see cref="Credential"/> instance with an updated encrypted password.
    /// </summary>
    /// <param name="newEncryptedPassword">The new DPAPI-encrypted password bytes.</param>
    /// <returns>
    /// A new <see cref="Credential"/> instance with the updated password.
    /// </returns>
    /// <exception cref="InvalidCredentialException">
    /// Thrown when <paramref name="newEncryptedPassword"/> is invalid.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <strong>Security:</strong> This method expects the password to already be encrypted
    /// by the Infrastructure layer's DPAPI vault. Never pass plaintext passwords.
    /// </para>
    /// </remarks>
    public Credential ChangePassword(byte[] newEncryptedPassword)
    {
        return new Credential(
            name: Name,
            username: Username,
            encryptedPassword: newEncryptedPassword,
            supportedProtocols: SupportedProtocols,
            iconKey: IconKey,
            privateKeyPath: PrivateKeyPath,
            id: Id,
            createdAt: CreatedAt,
            lastUsedAt: LastUsedAt
        );
    }
    
    /// <summary>
    /// Creates a new <see cref="Credential"/> instance with the <see cref="LastUsedAt"/>
    /// property set to the current UTC time.
    /// </summary>
    /// <returns>
    /// A new <see cref="Credential"/> instance with updated last usage timestamp.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <strong>Usage:</strong> Call this method from the Application layer after
    /// successfully establishing a connection using this credential.
    /// </para>
    /// </remarks>
    public Credential MarkAsUsed()
    {
        return new Credential(
            name: Name,
            username: Username,
            encryptedPassword: EncryptedPassword,
            supportedProtocols: SupportedProtocols,
            iconKey: IconKey,
            privateKeyPath: PrivateKeyPath,
            id: Id,
            createdAt: CreatedAt,
            lastUsedAt: DateTime.UtcNow
        );
    }
    
    /// <summary>
    /// Determines whether this credential supports the specified protocol.
    /// </summary>
    /// <param name="protocol">The protocol to check.</param>
    /// <returns>
    /// <see langword="true"/> if the protocol is supported; otherwise, <see langword="false"/>.
    /// </returns>
    /// <example>
    /// <code>
    /// var credential = new Credential(
    ///     "Server", "user", pwd, 
    ///     ProtocolType.SSH | ProtocolType.SFTP);
    /// 
    /// bool canSsh = credential.SupportsProtocol(ProtocolType.SSH);    // true
    /// bool canRdp = credential.SupportsProtocol(ProtocolType.RDP);    // false
    /// </code>
    /// </example>
    public bool SupportsProtocol(ProtocolType protocol)
    {
        return (SupportedProtocols & protocol) == protocol;
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Equality overrides (value-based equality)
    // ─────────────────────────────────────────────────────────────────
    
    /// <summary>
    /// Determines whether the specified object is equal to the current credential.
    /// </summary>
    /// <param name="obj">The object to compare.</param>
    /// <returns>
    /// <see langword="true"/> if the objects have the same <see cref="Id"/>; otherwise, <see langword="false"/>.
    /// </returns>
    public override bool Equals(object? obj)
    {
        return obj is Credential other && Id == other.Id;
    }
    
    /// <summary>
    /// Returns a hash code for this credential based on its <see cref="Id"/>.
    /// </summary>
    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }
    
    /// <summary>
    /// Returns a string representation of this credential.
    /// </summary>
    /// <returns>
    /// A string in the format: "Credential [Id]: Name (Username) - Protocols"
    /// </returns>
    /// <remarks>
    /// ⚠️ <strong>Security:</strong> This method does NOT include password information.
    /// </remarks>
    public override string ToString()
    {
        return $"Credential [{Id}]: {Name} ({Username}) - {SupportedProtocols} (Icon: {IconKey})";
    }
}

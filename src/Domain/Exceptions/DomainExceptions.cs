// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: DomainExceptions.cs
// Layer: Domain
// Responsibility: Custom exceptions for domain validation failures
// Immutability: Immutable (exception instances)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

namespace NexusTerm.Domain.Exceptions;

/// <summary>
/// Base exception for domain layer violations.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Domain
/// </para>
/// <para>
/// All domain-specific exceptions inherit from this base class to enable
/// centralized exception handling in the Application layer.
/// </para>
/// </remarks>
public abstract class DomainException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DomainException"/> class.
    /// </summary>
    /// <param name="message">The error message describing the domain violation.</param>
    protected DomainException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DomainException"/> class with inner exception.
    /// </summary>
    /// <param name="message">The error message describing the domain violation.</param>
    /// <param name="innerException">The exception that caused this domain exception.</param>
    protected DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

/// <summary>
/// Exception thrown when credential validation fails due to invalid data.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Typical Scenarios:</strong>
/// </para>
/// <list type="bullet">
///   <item>Credential name exceeds maximum length (256 characters)</item>
///   <item>Username contains invalid characters</item>
///   <item>Encrypted password is empty or null</item>
///   <item>No protocols specified for credential</item>
/// </list>
/// </remarks>
/// <example>
/// <code>
/// try
/// {
///     var credential = new Credential(name: "", username: "user", encryptedPassword: new byte[32]);
/// }
/// catch (InvalidCredentialException ex)
/// {
///     Console.WriteLine($"Validation failed: {ex.Message}");
/// }
/// </code>
/// </example>
public sealed class InvalidCredentialException : DomainException
{
    /// <summary>
    /// Gets the name of the property that failed validation.
    /// </summary>
    public string? PropertyName { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="InvalidCredentialException"/> class.
    /// </summary>
    /// <param name="message">The error message.</param>
    public InvalidCredentialException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InvalidCredentialException"/> class with property name.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="propertyName">The name of the property that failed validation.</param>
    public InvalidCredentialException(string message, string propertyName) : base(message)
    {
        PropertyName = propertyName;
    }
}

/// <summary>
/// Exception thrown when attempting to retrieve a credential that does not exist.
/// </summary>
/// <remarks>
/// <para>
/// This exception indicates a business rule violation where a required credential
/// reference is invalid or has been deleted.
/// </para>
/// </remarks>
public sealed class CredentialNotFoundException : DomainException
{
    /// <summary>
    /// Gets the identifier of the credential that was not found.
    /// </summary>
    public Guid CredentialId { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="CredentialNotFoundException"/> class.
    /// </summary>
    /// <param name="credentialId">The identifier of the missing credential.</param>
    public CredentialNotFoundException(Guid credentialId)
        : base($"Credential with ID '{credentialId}' was not found.")
    {
        CredentialId = credentialId;
    }
}

/// <summary>
/// Exception thrown when general domain validation logic fails.
/// </summary>
public sealed class DomainValidationException : DomainException
{
    public DomainValidationException(string message) : base(message)
    {
    }
}

/// <summary>
/// Exception thrown when a remote filesystem operation is denied due to insufficient permissions.
/// </summary>
public sealed class RemotePermissionDeniedException : DomainException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RemotePermissionDeniedException"/> class.
    /// </summary>
    /// <param name="message">The error message.</param>
    public RemotePermissionDeniedException(string message) : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="RemotePermissionDeniedException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused this exception.</param>
    public RemotePermissionDeniedException(string message, Exception innerException) : base(message, innerException)
    {
    }
}

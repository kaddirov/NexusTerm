// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: SaltStorage.cs
// Layer: Infrastructure
// Responsibility: Manages cryptographic salt in DPAPI protected file with ACL
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe (atomic file operations and DPAPI)
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================

using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.IO;

namespace NexusTerm.Infrastructure.Security;

/// <summary>
/// Manages cryptographic salt storage in a secure file with ACL restrictions.
/// </summary>
public sealed class SaltStorage
{
    private static string StorageDirectory => NexusTerm.Domain.Common.AppDataPaths.SecurityDirectory;
    private static string SaltFilePath => Path.Combine(StorageDirectory, "entropy.bin");
    private static readonly object _lock = new();
    private const int SaltSizeBytes = 32;

    /// <summary>
    /// Gets the salt from file, or creates a new one if it doesn't exist.
    /// </summary>
    public byte[] GetOrCreateSalt()
    {
        lock (_lock)
        {
            // Ensure directory exists
            if (!Directory.Exists(StorageDirectory))
            {
                Directory.CreateDirectory(StorageDirectory);
                ApplyDirectoryAcl(StorageDirectory);
            }

            // If salt file exists, attempt to read and unprotect it
            if (File.Exists(SaltFilePath))
            {
                try
                {
                    byte[] rawFileBytes = File.ReadAllBytes(SaltFilePath);

                    // Backward-compatibility: if existing salt was saved in raw 32 bytes format,
                    // read it and immediately upgrade to DPAPI-protected format.
                    if (rawFileBytes.Length == SaltSizeBytes)
                    {
                        try
                        {
                            byte[] protectedBytes = ProtectedData.Protect(rawFileBytes, null, DataProtectionScope.CurrentUser);
                            File.WriteAllBytes(SaltFilePath, protectedBytes);
                            ApplyFileAcl(SaltFilePath);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Warning: Failed to upgrade raw salt to DPAPI: {ex.Message}");
                        }
                        return rawFileBytes;
                    }

                    // DPAPI unprotect
                    byte[] unprotectedSalt = ProtectedData.Unprotect(rawFileBytes, null, DataProtectionScope.CurrentUser);
                    if (unprotectedSalt.Length == SaltSizeBytes)
                    {
                        return unprotectedSalt;
                    }

                    throw new CryptographicException(
                        $"Salt file '{SaltFilePath}' decrypted to invalid size ({unprotectedSalt.Length} bytes, expected {SaltSizeBytes} bytes). Refusing to overwrite to prevent irreversible credential loss.");
                }
                catch (Exception ex) when (ex is not CryptographicException)
                {
                    throw new CryptographicException(
                        $"Failed to read or decrypt salt file '{SaltFilePath}'. Refusing to overwrite to prevent irreversible credential loss.", ex);
                }
            }

            // Generate new salt only when file does not exist
            byte[] newSalt = GenerateSalt();

            // Store DPAPI-protected salt in file atomically via unique temp file
            byte[] encryptedSalt = ProtectedData.Protect(newSalt, null, DataProtectionScope.CurrentUser);
            string tempPath = $"{SaltFilePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(tempPath, encryptedSalt);
                ApplyFileAcl(tempPath);
                File.Move(tempPath, SaltFilePath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
                throw;
            }

            // Apply ACL restrictions to the file
            ApplyFileAcl(SaltFilePath);

            return newSalt;
        }
    }

    /// <summary>
    /// Deletes the salt file from disk (makes all credentials unrecoverable).
    /// </summary>
    public void DeleteSalt()
    {
        if (File.Exists(SaltFilePath))
        {
            File.Delete(SaltFilePath);
        }
    }

    // ─────────────────────────────────────────────────────────────────
    // Private Helpers
    // ─────────────────────────────────────────────────────────────────

    private static byte[] GenerateSalt()
    {
        byte[] salt = new byte[SaltSizeBytes];
        using (var rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(salt);
        }
        return salt;
    }

    private static void ApplyDirectoryAcl(string directoryPath)
    {
        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            var security = new DirectorySecurity();
            var currentUser = WindowsIdentity.GetCurrent();

            if (currentUser.User != null)
            {
                // Grant full control to current user only, with inheritance
                var userRule = new FileSystemAccessRule(
                    currentUser.User,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                );

                security.AddAccessRule(userRule);

                // Protect rules (disable inheritance from parent) so only the user has access
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

                dirInfo.SetAccessControl(security);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Warning: Failed to apply directory ACL: {ex.Message}");
        }
    }

    private static void ApplyFileAcl(string filePath)
    {
        try
        {
            var fileInfo = new FileInfo(filePath);
            var security = new FileSecurity();
            var currentUser = WindowsIdentity.GetCurrent();

            if (currentUser.User != null)
            {
                var userRule = new FileSystemAccessRule(
                    currentUser.User,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow
                );

                security.AddAccessRule(userRule);
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

                fileInfo.SetAccessControl(security);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Warning: Failed to apply file ACL: {ex.Message}");
        }
    }
}

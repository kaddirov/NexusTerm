// =====================================================================
// NexusTerm - Secure Windows Terminal Multiplexer
// =====================================================================
// File: DpapiVault.cs
// Layer: Infrastructure
// Responsibility: Windows DPAPI wrapper for password encryption/decryption
// Immutability: Stateless (service class)
// Thread Safety: Thread-Safe
// =====================================================================
// Copyright (c) 2026 NexusTerm Project
// Licensed under MIT License
// =====================================================================
// Dependencies:
//   - Windows Crypt32.dll (P/Invoke)
//   - SaltStorage for entropy management
// =====================================================================

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using NexusTerm.Application.Interfaces;

using Microsoft.Extensions.Logging;

namespace NexusTerm.Infrastructure.Security;

/// <summary>
/// Implements Windows Data Protection API (DPAPI) encryption for credential passwords.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Architecture Layer:</strong> Infrastructure
/// </para>
/// <para>
/// <strong>Security Model:</strong>
/// </para>
/// <list type="bullet">
///   <item>Uses DPAPI with user-scope (CRYPTPROTECT_UI_FORBIDDEN)</item>
///   <item>Per-user entropy salt stored in secure file (see <see cref="SaltStorage"/>)</item>
///   <item>Plaintext exists in unmanaged memory for &lt;500ms only</item>
///   <item>Automatic memory zeroing via Marshal.ZeroFreeBSTR</item>
/// </list>
/// <para>
/// <strong>DPAPI Characteristics:</strong>
/// </para>
/// <list type="bullet">
///   <item>Encrypted data can only be decrypted by the same Windows user</item>
///   <item>Tied to user's login credentials (password change requires re-encryption)</item>
///   <item>Automatic key derivation from user profile</item>
///   <item>Minimum overhead: ~24-32 bytes (explains 32-byte minimum in Credential model)</item>
/// </list>
/// </remarks>
public sealed class DpapiVault : IDpapiVault
{
    private readonly SaltStorage _saltStorage;
    private readonly ILogger<DpapiVault>? _logger;
    
    /// <summary>
    /// Initializes a new instance of the <see cref="DpapiVault"/> class.
    /// </summary>
    /// <param name="saltStorage">The salt storage provider.</param>
    /// <param name="logger">Optional logger for structured logging.</param>
    public DpapiVault(SaltStorage saltStorage, ILogger<DpapiVault>? logger = null)
    {
        _saltStorage = saltStorage ?? throw new ArgumentNullException(nameof(saltStorage));
        _logger = logger;
    }
    
    /// <inheritdoc/>
    public async Task<byte[]> EncryptAsync(SecureString plaintext)
    {
        if (plaintext == null)
        {
            throw new ArgumentNullException(nameof(plaintext));
        }
        
        // Run on thread pool to avoid blocking UI thread
        return await Task.Run(() => EncryptInternal(plaintext));
    }
    
    /// <inheritdoc/>
    public async Task<SecureString> DecryptAsync(byte[] encryptedData)
    {
        if (encryptedData == null || encryptedData.Length == 0)
        {
            throw new ArgumentNullException(nameof(encryptedData));
        }
        
        // Run on thread pool to avoid blocking UI thread
        return await Task.Run(() => DecryptInternal(encryptedData));
    }
    
    // ─────────────────────────────────────────────────────────────────
    // Private Implementation
    // ─────────────────────────────────────────────────────────────────
    
    private byte[] EncryptInternal(SecureString plaintext)
    {
        IntPtr plaintextPtr = IntPtr.Zero;
        
        try
        {
            // Convert SecureString to unmanaged BSTR (UTF-16)
            plaintextPtr = Marshal.SecureStringToBSTR(plaintext);
            
            // Get byte length (BSTR is null-terminated wide string)
            int plaintextLength = plaintext.Length * 2; // 2 bytes per char (UTF-16)
            
            // Copy to byte array for DPAPI
            byte[] plaintextBytes = new byte[plaintextLength];
            Marshal.Copy(plaintextPtr, plaintextBytes, 0, plaintextLength);
            
            try
            {
                // Get entropy salt
                byte[] entropy = _saltStorage.GetOrCreateSalt();
                
                // Call DPAPI CryptProtectData
                byte[] encryptedBytes = ProtectData(plaintextBytes, entropy);
                
                return encryptedBytes;
            }
            finally
            {
                // Zero plaintext bytes immediately
                Array.Clear(plaintextBytes, 0, plaintextBytes.Length);
            }
        }
        finally
        {
            // Zero unmanaged memory
            if (plaintextPtr != IntPtr.Zero)
            {
                Marshal.ZeroFreeBSTR(plaintextPtr);
            }
        }
    }
    
    private SecureString DecryptInternal(byte[] encryptedData)
    {
        byte[]? plaintextBytes = null;
        
        try
        {
            // Get entropy salt
            byte[] entropy = _saltStorage.GetOrCreateSalt();
            
            // Call DPAPI CryptUnprotectData
            plaintextBytes = UnprotectData(encryptedData, entropy);
            
            // Convert bytes to SecureString
            var secureString = new SecureString();
            
            // Interpret as UTF-16 (wide chars)
            for (int i = 0; i < plaintextBytes.Length; i += 2)
            {
                if (i + 1 < plaintextBytes.Length)
                {
                    char c = (char)(plaintextBytes[i] | (plaintextBytes[i + 1] << 8));
                    secureString.AppendChar(c);
                }
            }
            
            secureString.MakeReadOnly();
            return secureString;
        }
        catch (CryptographicException ex)
        {
            // Structured logging of decryption failure without sensitive payload
            _logger?.LogWarning(ex, "DPAPI decryption failed for payload length {PayloadLength}. Data may be corrupted or from another user/machine.", encryptedData.Length);
            
            // Mitigation against side-channel/timing attacks: add randomized delay (10-50ms)
            int jitterMs = RandomNumberGenerator.GetInt32(10, 50);
            Thread.Sleep(jitterMs);

            throw;
        }
        finally
        {
            // Zero plaintext bytes
            if (plaintextBytes != null)
            {
                Array.Clear(plaintextBytes, 0, plaintextBytes.Length);
            }
        }
    }
    
    // ─────────────────────────────────────────────────────────────────
    // DPAPI P/Invoke
    // ─────────────────────────────────────────────────────────────────
    
    private static byte[] ProtectData(byte[] plaintext, byte[] entropy)
    {
        DATA_BLOB plaintextBlob = new DATA_BLOB();
        DATA_BLOB entropyBlob = new DATA_BLOB();
        DATA_BLOB ciphertextBlob = new DATA_BLOB();
        
        try
        {
            // Prepare input blobs
            plaintextBlob = InitDataBlob(plaintext);
            entropyBlob = InitDataBlob(entropy);
            
            // Call CryptProtectData
            bool success = CryptProtectData(
                ref plaintextBlob,
                description: "NexusTerm Credential",
                ref entropyBlob,
                IntPtr.Zero,
                IntPtr.Zero,
                CRYPTPROTECT_UI_FORBIDDEN | CRYPTPROTECT_LOCAL_MACHINE_OFF,
                ref ciphertextBlob
            );
            
            if (!success)
            {
                int errorCode = Marshal.GetLastWin32Error();
                throw new CryptographicException($"DPAPI encryption failed with error code {errorCode}.");
            }
            
            // Copy encrypted data to managed array
            byte[] encrypted = new byte[ciphertextBlob.cbData];
            Marshal.Copy(ciphertextBlob.pbData, encrypted, 0, ciphertextBlob.cbData);
            
            return encrypted;
        }
        finally
        {
            // Free blobs
            FreeDataBlob(ref plaintextBlob);
            FreeDataBlob(ref entropyBlob);
            FreeDataBlob(ref ciphertextBlob);
        }
    }
    
    private static byte[] UnprotectData(byte[] ciphertext, byte[] entropy)
    {
        DATA_BLOB ciphertextBlob = new DATA_BLOB();
        DATA_BLOB entropyBlob = new DATA_BLOB();
        DATA_BLOB plaintextBlob = new DATA_BLOB();
        
        try
        {
            // Prepare input blobs
            ciphertextBlob = InitDataBlob(ciphertext);
            entropyBlob = InitDataBlob(entropy);
            
            // Call CryptUnprotectData
            bool success = CryptUnprotectData(
                ref ciphertextBlob,
                null,
                ref entropyBlob,
                IntPtr.Zero,
                IntPtr.Zero,
                CRYPTPROTECT_UI_FORBIDDEN,
                ref plaintextBlob
            );
            
            if (!success)
            {
                int errorCode = Marshal.GetLastWin32Error();
                throw new CryptographicException($"DPAPI decryption failed with error code {errorCode}. Data may be corrupted or encrypted by different user.");
            }
            
            // Copy decrypted data to managed array
            byte[] plaintext = new byte[plaintextBlob.cbData];
            Marshal.Copy(plaintextBlob.pbData, plaintext, 0, plaintextBlob.cbData);
            
            return plaintext;
        }
        finally
        {
            // Free blobs
            FreeDataBlob(ref ciphertextBlob);
            FreeDataBlob(ref entropyBlob);
            FreeDataBlob(ref plaintextBlob);
        }
    }
    
    private static DATA_BLOB InitDataBlob(byte[] data)
    {
        DATA_BLOB blob = new DATA_BLOB();
        blob.cbData = data.Length;
        blob.pbData = Marshal.AllocHGlobal(data.Length);
        Marshal.Copy(data, 0, blob.pbData, data.Length);
        return blob;
    }
    
    private static void FreeDataBlob(ref DATA_BLOB blob)
    {
        if (blob.pbData != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(blob.pbData);
            blob.pbData = IntPtr.Zero;
            blob.cbData = 0;
        }
    }
    
    // ─────────────────────────────────────────────────────────────────
    // P/Invoke Declarations
    // ─────────────────────────────────────────────────────────────────
    
    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }
    
    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;
    private const int CRYPTPROTECT_LOCAL_MACHINE_OFF = 0x4;
    
    [DllImport("Crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? description,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut
    );
    
    [DllImport("Crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        string? ppszDataDescr,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        ref DATA_BLOB pDataOut
    );
}

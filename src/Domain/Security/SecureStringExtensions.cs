using System;
using System.Runtime.InteropServices;
using System.Security;

namespace NexusTerm.Domain.Security;

/// <summary>
/// Security-related extension methods for SecureString.
/// </summary>
public static class SecureStringExtensions
{
    /// <summary>
    /// Converts a SecureString to a normal string.
    /// </summary>
    /// <param name="secureString">The SecureString to convert.</param>
    /// <returns>A normal string representation of the SecureString.</returns>
    public static string ToNormalString(this SecureString secureString)
    {
        if (secureString == null)
        {
            return string.Empty;
        }

        IntPtr valuePtr = IntPtr.Zero;
        try
        {
            valuePtr = Marshal.SecureStringToGlobalAllocUnicode(secureString);
            return Marshal.PtrToStringUni(valuePtr) ?? string.Empty;
        }
        finally
        {
            if (valuePtr != IntPtr.Zero)
            {
                Marshal.ZeroFreeGlobalAllocUnicode(valuePtr);
            }
        }
    }

    /// <summary>
    /// Executes an action with the decrypted characters in a temporary char array,
    /// immediately zeroing the memory once the action completes.
    /// </summary>
    public static void UseAsCharArray(this SecureString secureString, Action<char[]> action)
    {
        if (secureString == null)
        {
            action(Array.Empty<char>());
            return;
        }

        IntPtr ptr = IntPtr.Zero;
        char[] chars = new char[secureString.Length];
        try
        {
            ptr = Marshal.SecureStringToBSTR(secureString);
            Marshal.Copy(ptr, chars, 0, secureString.Length);
            action(chars);
        }
        finally
        {
            Array.Clear(chars, 0, chars.Length);
            if (ptr != IntPtr.Zero)
            {
                Marshal.ZeroFreeBSTR(ptr);
            }
        }
    }

    /// <summary>
    /// Executes a function with the decrypted characters in a temporary char array,
    /// immediately zeroing the memory once the function completes.
    /// </summary>
    public static T UseAsCharArray<T>(this SecureString secureString, Func<char[], T> func)
    {
        if (secureString == null)
        {
            return func(Array.Empty<char>());
        }

        IntPtr ptr = IntPtr.Zero;
        char[] chars = new char[secureString.Length];
        try
        {
            ptr = Marshal.SecureStringToBSTR(secureString);
            Marshal.Copy(ptr, chars, 0, secureString.Length);
            return func(chars);
        }
        finally
        {
            Array.Clear(chars, 0, chars.Length);
            if (ptr != IntPtr.Zero)
            {
                Marshal.ZeroFreeBSTR(ptr);
            }
        }
    }

    /// <summary>
    /// Executes a function with the decrypted UTF-8 bytes in a temporary byte array,
    /// immediately zeroing the memory once the function completes.
    /// </summary>
    public static T UseAsUtf8Bytes<T>(this SecureString secureString, Func<byte[], T> func)
    {
        return secureString.UseAsCharArray(chars =>
        {
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(chars);
            try
            {
                return func(bytes);
            }
            finally
            {
                Array.Clear(bytes, 0, bytes.Length);
            }
        });
    }
}

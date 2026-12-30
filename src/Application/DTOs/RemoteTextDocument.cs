using System;
using System.Text;

namespace NexusTerm.Application.DTOs;

/// <summary>
/// Represents a remote text document along with its detected encoding, BOM, line ending, and file metadata.
/// </summary>
public sealed record RemoteTextDocument
{
    private const int BinaryScanLength = 8192;

    /// <summary>
    /// Gets the decoded text content of the document.
    /// </summary>
    public string Content { get; init; } = string.Empty;

    /// <summary>
    /// Gets the encoding identifier (for example <c>"utf-8"</c>, <c>"utf-16"</c>, or <c>"utf-16BE"</c>).
    /// </summary>
    public string EncodingName { get; init; } = "utf-8";

    /// <summary>
    /// Gets a value indicating whether the document includes a byte order mark (BOM).
    /// </summary>
    public bool HasBom { get; init; }

    /// <summary>
    /// Gets the dominant line ending sequence (<c>"\n"</c>, <c>"\r\n"</c>, or <c>"\r"</c>).
    /// </summary>
    public string LineEnding { get; init; } = "\n";

    /// <summary>
    /// Gets the remote file size in bytes at load time.
    /// </summary>
    public long Length { get; init; }

    /// <summary>
    /// Gets the remote file last-write timestamp in UTC at load time.
    /// </summary>
    public DateTime LastWriteTimeUtc { get; init; }

    /// <summary>
    /// Determines whether the provided byte sequence is likely binary by scanning the first 8192 bytes for NUL bytes,
    /// while allowing UTF-16 BOM-prefixed text files.
    /// </summary>
    /// <param name="bytes">The raw bytes to inspect.</param>
    /// <returns><see langword="true"/> if a NUL byte is found in a non-UTF-16-BOM payload; otherwise <see langword="false"/>.</returns>
    public static bool IsLikelyBinary(ReadOnlySpan<byte> bytes)
    {
        if (HasUtf16Bom(bytes))
        {
            return false;
        }

        int scanLength = Math.Min(bytes.Length, BinaryScanLength);
        return bytes[..scanLength].Contains((byte)0x00);
    }

    /// <summary>
    /// Detects the dominant line ending sequence in <paramref name="content"/>.
    /// </summary>
    /// <param name="content">The text content to inspect.</param>
    /// <returns><c>"\r\n"</c>, <c>"\r"</c>, or <c>"\n"</c>.</returns>
    public static string DetectLineEnding(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return "\n";
        }

        int crlf = 0;
        int lf = 0;
        int cr = 0;

        int i = 0;
        while (i < content.Length)
        {
            char c = content[i];
            if (c == '\r')
            {
                if (i + 1 < content.Length && content[i + 1] == '\n')
                {
                    crlf++;
                    i += 2;
                    continue;
                }

                cr++;
            }
            else if (c == '\n')
            {
                lf++;
            }

            i++;
        }

        if (crlf > 0 && crlf >= lf && crlf >= cr)
        {
            return "\r\n";
        }

        if (cr > 0 && cr > lf)
        {
            return "\r";
        }

        return "\n";
    }

    /// <summary>
    /// Normalizes all line endings in <paramref name="content"/> to <paramref name="targetLineEnding"/>.
    /// </summary>
    /// <param name="content">The text content to normalize.</param>
    /// <param name="targetLineEnding">The target line ending sequence (for example <c>"\n"</c>, <c>"\r\n"</c>, or <c>"\r"</c>).</param>
    /// <returns>The normalized text content.</returns>
    public static string NormalizeLineEndings(string content, string targetLineEnding)
    {
        if (string.IsNullOrEmpty(content))
        {
            return string.Empty;
        }

        string effectiveTarget = string.IsNullOrEmpty(targetLineEnding) ? "\n" : targetLineEnding;
        string normalizedLf = content
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\r", "\n", StringComparison.Ordinal);

        return effectiveTarget == "\n"
            ? normalizedLf
            : normalizedLf.Replace("\n", effectiveTarget, StringComparison.Ordinal);
    }

    /// <summary>
    /// Decodes raw bytes into a <see cref="RemoteTextDocument"/>, detecting UTF-8 BOM and UTF-16 LE/BE BOM.
    /// </summary>
    /// <param name="bytes">The raw file bytes.</param>
    /// <param name="length">The remote file size in bytes.</param>
    /// <param name="lastWriteTimeUtc">The remote file last-write timestamp in UTC.</param>
    /// <returns>The decoded <see cref="RemoteTextDocument"/>.</returns>
    /// <exception cref="InvalidOperationException">Thrown when <paramref name="bytes"/> appears to be binary.</exception>
    public static RemoteTextDocument Decode(byte[] bytes, long length, DateTime lastWriteTimeUtc)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (IsLikelyBinary(bytes))
        {
            throw new InvalidOperationException("The remote file appears to be binary and cannot be opened as text.");
        }

        var (encodingName, hasBom, preambleLength, encoding) = DetectEncoding(bytes);
        string content = encoding.GetString(bytes, preambleLength, bytes.Length - preambleLength);
        string lineEnding = DetectLineEnding(content);

        return new RemoteTextDocument
        {
            Content = content,
            EncodingName = encodingName,
            HasBom = hasBom,
            LineEnding = lineEnding,
            Length = length,
            LastWriteTimeUtc = lastWriteTimeUtc
        };
    }

    /// <summary>
    /// Encodes a <see cref="RemoteTextDocument"/> back to raw bytes, normalizing line endings and emitting a BOM only when <see cref="HasBom"/> is <see langword="true"/>.
    /// </summary>
    /// <param name="document">The document to encode.</param>
    /// <returns>The encoded bytes.</returns>
    public static byte[] Encode(RemoteTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        string lineEnding = string.IsNullOrEmpty(document.LineEnding) ? "\n" : document.LineEnding;
        string normalized = NormalizeLineEndings(document.Content ?? string.Empty, lineEnding);
        Encoding encoding = ResolveEncoding(document.EncodingName ?? "utf-8", document.HasBom);

        byte[] preamble = document.HasBom ? encoding.GetPreamble() : Array.Empty<byte>();
        byte[] payload = encoding.GetBytes(normalized);

        if (preamble.Length == 0)
        {
            return payload;
        }

        var result = new byte[preamble.Length + payload.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(payload, 0, result, preamble.Length, payload.Length);
        return result;
    }

    private static bool HasUtf16Bom(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 2 &&
        ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF));

    private static (string EncodingName, bool HasBom, int PreambleLength, Encoding Encoding) DetectEncoding(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return ("utf-8", true, 3, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: false));
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return ("utf-16", true, 2, new UnicodeEncoding(bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: false));
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return ("utf-16BE", true, 2, new UnicodeEncoding(bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: false));
        }

        return ("utf-8", false, 0, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false));
    }

    private static Encoding ResolveEncoding(string encodingName, bool hasBom) =>
        encodingName.ToUpperInvariant() switch
        {
            "UTF-16" or "UTF-16LE" => new UnicodeEncoding(bigEndian: false, byteOrderMark: hasBom),
            "UTF-16BE" => new UnicodeEncoding(bigEndian: true, byteOrderMark: hasBom),
            "UTF-8" or "" => new UTF8Encoding(encoderShouldEmitUTF8Identifier: hasBom),
            _ => Encoding.GetEncoding(encodingName)
        };
}

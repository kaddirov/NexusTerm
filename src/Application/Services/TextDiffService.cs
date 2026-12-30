namespace NexusTerm.Application.Services;

/// <summary>
/// Kind of line emitted by <see cref="TextDiffService"/>.
/// </summary>
public enum DiffLineKind
{
    /// <summary>Line exists unchanged in both inputs.</summary>
    Unchanged,

    /// <summary>Line was added in the new input.</summary>
    Added,

    /// <summary>Line was removed from the old input.</summary>
    Removed
}

/// <summary>
/// A single line in a computed line-based text diff.
/// </summary>
/// <param name="Kind">Classification of the diff line.</param>
/// <param name="OldLineNumber">1-based line number in the old text, or <c>null</c> for added lines.</param>
/// <param name="NewLineNumber">1-based line number in the new text, or <c>null</c> for removed lines.</param>
/// <param name="Text">Line text without trailing newline characters.</param>
public sealed record DiffLine(DiffLineKind Kind, int? OldLineNumber, int? NewLineNumber, string Text);

/// <summary>
/// Result of computing a line-based diff between two texts.
/// </summary>
/// <param name="Lines">Ordered sequence of diff lines covering both inputs.</param>
/// <param name="AddedCount">Total number of <see cref="DiffLineKind.Added"/> lines.</param>
/// <param name="RemovedCount">Total number of <see cref="DiffLineKind.Removed"/> lines.</param>
/// <param name="ChangeIndices">
/// Indices in <paramref name="Lines"/> pointing to the first line of each contiguous non-unchanged hunk.
/// </param>
public sealed record TextDiffResult(
    IReadOnlyList<DiffLine> Lines,
    int AddedCount,
    int RemovedCount,
    IReadOnlyList<int> ChangeIndices);

/// <summary>
/// Computes minimal line-based diffs using prefix/suffix trimming and bounded LCS dynamic programming.
/// </summary>
public static class TextDiffService
{
    private const long MaxLcsCells = 1_000_000;

    /// <summary>
    /// Computes a line-based diff between <paramref name="oldText"/> and <paramref name="newText"/>.
    /// Line endings (<c>\r\n</c> and <c>\r</c>) are normalized to <c>\n</c> before comparison.
    /// </summary>
    /// <param name="oldText">Original (base) text.</param>
    /// <param name="newText">Modified (target) text.</param>
    /// <returns>The computed <see cref="TextDiffResult"/>.</returns>
    public static TextDiffResult Compute(string oldText, string newText)
    {
        ArgumentNullException.ThrowIfNull(oldText);
        ArgumentNullException.ThrowIfNull(newText);

        string[] oldLines = SplitNormalizedLines(oldText);
        string[] newLines = SplitNormalizedLines(newText);

        int prefix = FindCommonPrefixLength(oldLines, newLines);
        int suffix = FindCommonSuffixLength(oldLines, newLines, prefix);

        int oldMid = oldLines.Length - prefix - suffix;
        int newMid = newLines.Length - prefix - suffix;

        var lines = new List<DiffLine>(oldLines.Length + newMid);

        for (int i = 0; i < prefix; i++)
        {
            lines.Add(new DiffLine(DiffLineKind.Unchanged, i + 1, i + 1, oldLines[i]));
        }

        if (oldMid > 0 && newMid > 0 && (long)oldMid * newMid <= MaxLcsCells)
        {
            AppendMiddleLcs(lines, oldLines, newLines, prefix, oldMid, newMid);
        }
        else if (oldMid > 0 || newMid > 0)
        {
            AppendMiddleRemovedThenAdded(lines, oldLines, newLines, prefix, oldMid, prefix, newMid);
        }

        for (int i = 0; i < suffix; i++)
        {
            int oldIndex = prefix + oldMid + i;
            int newIndex = prefix + newMid + i;
            lines.Add(new DiffLine(DiffLineKind.Unchanged, oldIndex + 1, newIndex + 1, oldLines[oldIndex]));
        }

        return BuildResult(lines);
    }

    private static string[] SplitNormalizedLines(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        return text
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n');
    }

    private static int FindCommonPrefixLength(string[] oldLines, string[] newLines)
    {
        int max = Math.Min(oldLines.Length, newLines.Length);
        int prefix = 0;
        while (prefix < max && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
        {
            prefix++;
        }

        return prefix;
    }

    private static int FindCommonSuffixLength(string[] oldLines, string[] newLines, int prefix)
    {
        int max = Math.Min(oldLines.Length, newLines.Length) - prefix;
        int suffix = 0;
        while (suffix < max
            && string.Equals(
                oldLines[oldLines.Length - 1 - suffix],
                newLines[newLines.Length - 1 - suffix],
                StringComparison.Ordinal))
        {
            suffix++;
        }

        return suffix;
    }

    private static void AppendMiddleLcs(
        List<DiffLine> lines,
        string[] oldLines,
        string[] newLines,
        int offset,
        int oldMid,
        int newMid)
    {
        var dp = new int[oldMid + 1, newMid + 1];

        for (int i = oldMid - 1; i >= 0; i--)
        {
            string oldLine = oldLines[offset + i];
            for (int j = newMid - 1; j >= 0; j--)
            {
                dp[i, j] = string.Equals(oldLine, newLines[offset + j], StringComparison.Ordinal)
                    ? dp[i + 1, j + 1] + 1
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        int oldIdx = 0;
        int newIdx = 0;
        while (oldIdx < oldMid && newIdx < newMid)
        {
            if (string.Equals(oldLines[offset + oldIdx], newLines[offset + newIdx], StringComparison.Ordinal))
            {
                lines.Add(new DiffLine(DiffLineKind.Unchanged, offset + oldIdx + 1, offset + newIdx + 1, oldLines[offset + oldIdx]));
                oldIdx++;
                newIdx++;
            }
            else if (dp[oldIdx + 1, newIdx] >= dp[oldIdx, newIdx + 1])
            {
                lines.Add(new DiffLine(DiffLineKind.Removed, offset + oldIdx + 1, null, oldLines[offset + oldIdx]));
                oldIdx++;
            }
            else
            {
                lines.Add(new DiffLine(DiffLineKind.Added, null, offset + newIdx + 1, newLines[offset + newIdx]));
                newIdx++;
            }
        }

        AppendMiddleRemovedThenAdded(lines, oldLines, newLines, offset + oldIdx, oldMid - oldIdx, offset + newIdx, newMid - newIdx);
    }

    private static void AppendMiddleRemovedThenAdded(
        List<DiffLine> lines,
        string[] oldLines,
        string[] newLines,
        int oldOffset,
        int oldCount,
        int newOffset,
        int newCount)
    {
        for (int i = 0; i < oldCount; i++)
        {
            lines.Add(new DiffLine(DiffLineKind.Removed, oldOffset + i + 1, null, oldLines[oldOffset + i]));
        }

        for (int j = 0; j < newCount; j++)
        {
            lines.Add(new DiffLine(DiffLineKind.Added, null, newOffset + j + 1, newLines[newOffset + j]));
        }
    }

    private static TextDiffResult BuildResult(List<DiffLine> lines)
    {
        int addedCount = 0;
        int removedCount = 0;
        var changeIndices = new List<int>();
        bool inChange = false;

        for (int i = 0; i < lines.Count; i++)
        {
            DiffLineKind kind = lines[i].Kind;
            bool isChange = kind != DiffLineKind.Unchanged;
            if (isChange && !inChange)
            {
                changeIndices.Add(i);
            }

            if (kind == DiffLineKind.Added)
            {
                addedCount++;
            }
            else if (kind == DiffLineKind.Removed)
            {
                removedCount++;
            }

            inChange = isChange;
        }

        return new TextDiffResult(lines, addedCount, removedCount, changeIndices);
    }
}

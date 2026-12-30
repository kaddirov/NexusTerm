using NexusTerm.Application.Services;
using Xunit;

namespace NexusTerm.Application.UnitTests;

public class TextDiffServiceTests
{
    [Fact]
    public void Compute_IdenticalTexts_ReturnsOnlyUnchangedLines()
    {
        const string text = "alpha\nbeta\ngamma";

        TextDiffResult result = TextDiffService.Compute(text, text);

        Assert.Equal(0, result.AddedCount);
        Assert.Equal(0, result.RemovedCount);
        Assert.Empty(result.ChangeIndices);
        Assert.Equal(
            new[]
            {
                new DiffLine(DiffLineKind.Unchanged, 1, 1, "alpha"),
                new DiffLine(DiffLineKind.Unchanged, 2, 2, "beta"),
                new DiffLine(DiffLineKind.Unchanged, 3, 3, "gamma")
            },
            result.Lines);
    }

    [Fact]
    public void Compute_SingleInsertionAtTop_KeepsRemainingLinesUnchanged()
    {
        const string oldText = "line1\nline2\nline3";
        const string newText = "header\nline1\nline2\nline3";

        TextDiffResult result = TextDiffService.Compute(oldText, newText);

        Assert.Equal(1, result.AddedCount);
        Assert.Equal(0, result.RemovedCount);
        Assert.Equal(new[] { 0 }, result.ChangeIndices);
        Assert.Equal(
            new[]
            {
                new DiffLine(DiffLineKind.Added, null, 1, "header"),
                new DiffLine(DiffLineKind.Unchanged, 1, 2, "line1"),
                new DiffLine(DiffLineKind.Unchanged, 2, 3, "line2"),
                new DiffLine(DiffLineKind.Unchanged, 3, 4, "line3")
            },
            result.Lines);
    }

    [Fact]
    public void Compute_DeletionAndReplacementHunks_ReportsAccurateLineNumbersAndChangeIndices()
    {
        const string oldText = "keep1\ndeleteMe\nkeep2\noldVal\nkeep3";
        const string newText = "keep1\nkeep2\nnewVal1\nnewVal2\nkeep3";

        TextDiffResult result = TextDiffService.Compute(oldText, newText);

        Assert.Equal(2, result.AddedCount);
        Assert.Equal(2, result.RemovedCount);
        Assert.Equal(new[] { 1, 3 }, result.ChangeIndices);
        Assert.Equal(
            new[]
            {
                new DiffLine(DiffLineKind.Unchanged, 1, 1, "keep1"),
                new DiffLine(DiffLineKind.Removed, 2, null, "deleteMe"),
                new DiffLine(DiffLineKind.Unchanged, 3, 2, "keep2"),
                new DiffLine(DiffLineKind.Removed, 4, null, "oldVal"),
                new DiffLine(DiffLineKind.Added, null, 3, "newVal1"),
                new DiffLine(DiffLineKind.Added, null, 4, "newVal2"),
                new DiffLine(DiffLineKind.Unchanged, 5, 5, "keep3")
            },
            result.Lines);
    }

    [Fact]
    public void Compute_EmptyInputs_HandlesEmptyOldNewAndBoth()
    {
        TextDiffResult bothEmpty = TextDiffService.Compute(string.Empty, string.Empty);
        Assert.Empty(bothEmpty.Lines);
        Assert.Equal(0, bothEmpty.AddedCount);
        Assert.Equal(0, bothEmpty.RemovedCount);
        Assert.Empty(bothEmpty.ChangeIndices);

        TextDiffResult addedFromEmpty = TextDiffService.Compute(string.Empty, "a\nb");
        Assert.Equal(2, addedFromEmpty.AddedCount);
        Assert.Equal(0, addedFromEmpty.RemovedCount);
        Assert.Equal(new[] { 0 }, addedFromEmpty.ChangeIndices);
        Assert.Equal(
            new[]
            {
                new DiffLine(DiffLineKind.Added, null, 1, "a"),
                new DiffLine(DiffLineKind.Added, null, 2, "b")
            },
            addedFromEmpty.Lines);

        TextDiffResult removedToEmpty = TextDiffService.Compute("a\nb", string.Empty);
        Assert.Equal(0, removedToEmpty.AddedCount);
        Assert.Equal(2, removedToEmpty.RemovedCount);
        Assert.Equal(new[] { 0 }, removedToEmpty.ChangeIndices);
        Assert.Equal(
            new[]
            {
                new DiffLine(DiffLineKind.Removed, 1, null, "a"),
                new DiffLine(DiffLineKind.Removed, 2, null, "b")
            },
            removedToEmpty.Lines);
    }

    [Fact]
    public void Compute_CrlfAndCrVsLf_TreatedAsEqual()
    {
        const string crlfText = "one\r\ntwo\rthree\r\nfour";
        const string lfText = "one\ntwo\nthree\nfour";

        TextDiffResult result = TextDiffService.Compute(crlfText, lfText);

        Assert.Equal(0, result.AddedCount);
        Assert.Equal(0, result.RemovedCount);
        Assert.Empty(result.ChangeIndices);
        Assert.Equal(4, result.Lines.Count);
        Assert.All(result.Lines, line => Assert.Equal(DiffLineKind.Unchanged, line.Kind));
    }
}

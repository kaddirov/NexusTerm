using NexusTerm.Infrastructure.Services;
using Xunit;

namespace NexusTerm.Infrastructure.UnitTests.Services;

public sealed class SshNetSftpServiceTests
{
    [Fact]
    public void ValidateTextFileSize_WithinLimit_DoesNotThrow()
    {
        var ex = Record.Exception(() =>
            SshNetSftpService.ValidateTextFileSize(1024, SshNetSftpService.MaxEditableTextFileBytes));

        Assert.Null(ex);
    }

    [Fact]
    public void ValidateTextFileSize_ExceedsLimit_ThrowsInvalidOperationException()
    {
        long oversized = SshNetSftpService.MaxEditableTextFileBytes + 1;

        Assert.Throws<InvalidOperationException>(() =>
            SshNetSftpService.ValidateTextFileSize(oversized, SshNetSftpService.MaxEditableTextFileBytes));
    }
}

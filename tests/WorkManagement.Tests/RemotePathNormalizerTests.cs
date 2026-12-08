using System.IO;
using WorkManagement.Services;
using Xunit;

namespace WorkManagement.Tests;

public class RemotePathNormalizerTests
{
    [Fact]
    public void NormalizeRemotePaths_RemovesDuplicatesAndChildRedundancy()
    {
        var raw = new[] { "FolderA", "/FolderA/", "/FolderA/Sub1", "/FolderB" };

        var normalized = FtpCleanupService.NormalizeRemotePaths(raw);

        Assert.Equal(new[] { "/FolderA", "/FolderB" }, normalized);
    }

    [Theory]
    [InlineData("/UCDtoFJN/TenDuAn/file.zip", "UCDtoFJN", "TenDuAn", "file.zip")]
    [InlineData("UCDtoFJN\\TenDuAn\\sub\\a.txt", "UCDtoFJN", "TenDuAn", "sub", "a.txt")]
    [InlineData("//UCDtoFJN//TenDuAn/file.zip", "UCDtoFJN", "TenDuAn", "file.zip")]
    [InlineData("/root.txt", "root.txt")]
    public void BuildBackupFilePath_PreservesExactFtpFolderStructureWithoutTimestamp(
        string remoteFilePath,
        params string[] expectedSegments)
    {
        string backupRoot = Path.Combine("C:", "Backups");
        string expected = Path.Combine(new[] { backupRoot }.Concat(expectedSegments).ToArray());

        string actual = FtpCleanupService.BuildBackupFilePath(backupRoot, remoteFilePath);

        Assert.Equal(expected, actual);
    }
}

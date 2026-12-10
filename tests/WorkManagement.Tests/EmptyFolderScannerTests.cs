using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FluentFTP;
using WorkManagement.Models;
using WorkManagement.Services;
using Xunit;

namespace WorkManagement.Tests;

public class EmptyFolderScannerTests
{
    [Fact]
    public async Task ScanEmptyDirectoryNodeAsync_IdentifiesEmptyAndMixedBranchesCorrectly()
    {
        var logger = new AppLogger();
        var service = new FtpCleanupService(logger);
        var settings = new FtpSettings
        {
            ExcludePatterns = "ExcludedDir"
        };

        var fakeFs = new Dictionary<string, FtpListItem[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["/root"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "HasFiles", FullName = "/root/HasFiles" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "Mixed", FullName = "/root/Mixed" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "AllEmpty", FullName = "/root/AllEmpty" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "ExcludedDir", FullName = "/root/ExcludedDir" }
            },
            ["/root/HasFiles"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.File, Name = "data.zip", FullName = "/root/HasFiles/data.zip", Size = 1024 }
            },
            ["/root/Mixed"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.File, Name = "readme.txt", FullName = "/root/Mixed/readme.txt", Size = 10 },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "EmptySub", FullName = "/root/Mixed/EmptySub" }
            },
            ["/root/Mixed/EmptySub"] = Array.Empty<FtpListItem>(),
            ["/root/AllEmpty"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "Sub1", FullName = "/root/AllEmpty/Sub1" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "Sub2", FullName = "/root/AllEmpty/Sub2" }
            },
            ["/root/AllEmpty/Sub1"] = Array.Empty<FtpListItem>(),
            ["/root/AllEmpty/Sub2"] = Array.Empty<FtpListItem>(),
            ["/root/ExcludedDir"] = Array.Empty<FtpListItem>()
        };

        var (root, _) = await service.ScanEmptyDirectoryNodeAsync(
            "/root",
            "/root",
            "SiteA",
            settings,
            (path, _) => Task.FromResult(fakeFs.TryGetValue(path, out var items) ? items : Array.Empty<FtpListItem>()),
            isRoot: true,
            minDepth: 2,
            ct: CancellationToken.None);

        Assert.NotNull(root);
        Assert.False(root!.IsCheckable);
        Assert.Equal("[SiteA] /root", root.Name);

        // Chỉ có AllEmpty và Mixed (HasFiles và ExcludedDir không xuất hiện)
        Assert.Equal(2, root.Children.Count);

        var allEmpty = root.Children[0];
        Assert.Equal("AllEmpty", allEmpty.Name);
        Assert.True(allEmpty.IsCheckable);
        Assert.Equal(2, allEmpty.Children.Count);
        Assert.True(allEmpty.Children[0].IsCheckable);
        Assert.True(allEmpty.Children[1].IsCheckable);

        var mixed = root.Children[1];
        Assert.Equal("Mixed", mixed.Name);
        Assert.False(mixed.IsCheckable);
        Assert.Single(mixed.Children);
        Assert.Equal("EmptySub", mixed.Children[0].Name);
        Assert.True(mixed.Children[0].IsCheckable);

        // Tổng cộng 4 folder có thể check: AllEmpty, Sub1, Sub2, EmptySub
        Assert.Equal(4, FtpCleanupService.CountCheckableNodes(root));
    }

    [Fact]
    public void EmptyFolderTreeNode_ParentChildCheckboxSync_WorksCorrectly()
    {
        var root = new EmptyFolderTreeNode { Name = "root", FullPath = "/root", IsCheckable = false };
        var parent = new EmptyFolderTreeNode { Name = "AllEmpty", FullPath = "/root/AllEmpty", IsCheckable = true, Parent = root };
        var sub1 = new EmptyFolderTreeNode { Name = "Sub1", FullPath = "/root/AllEmpty/Sub1", IsCheckable = true, Parent = parent };
        var sub2 = new EmptyFolderTreeNode { Name = "Sub2", FullPath = "/root/AllEmpty/Sub2", IsCheckable = true, Parent = parent };

        parent.Children.Add(sub1);
        parent.Children.Add(sub2);
        root.Children.Add(parent);

        // Node không checkable không thể được chọn
        root.IsSelected = true;
        Assert.False(root.IsSelected);

        // Chọn cha -> tự động chọn cả con
        parent.IsSelected = true;
        Assert.True(parent.IsSelected);
        Assert.True(sub1.IsSelected);
        Assert.True(sub2.IsSelected);

        // Bỏ chọn một con -> tự động bỏ chọn cha, giữ nguyên con còn lại
        sub1.IsSelected = false;
        Assert.False(sub1.IsSelected);
        Assert.False(parent.IsSelected);
        Assert.True(sub2.IsSelected);
    }

    [Fact]
    public void SortPathsBottomUp_SortsDeepestPathsFirst()
    {
        var sorted = FtpCleanupService.SortPathsBottomUp(new[]
        {
            "/root/AllEmpty",
            "/root/AllEmpty/Sub1",
            "/root/AllEmpty/Sub1/Deep",
            "/root/AllEmpty/Sub2"
        });

        Assert.Equal("/root/AllEmpty/Sub1/Deep", sorted[0]);
        Assert.Equal("/root/AllEmpty", sorted[^1]);
    }

    [Fact]
    public async Task ScanEmptyDirectoryNodeAsync_DefaultMinDepth3_HidesLevel2EmptyAndShowsLevel3Empty()
    {
        var service = new FtpCleanupService(new AppLogger());
        var settings = new FtpSettings();

        var fakeFs = new Dictionary<string, FtpListItem[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["/UCDtoFJN"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "TenDuAN_Empty", FullName = "/UCDtoFJN/TenDuAN_Empty" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "TenDuAN", FullName = "/UCDtoFJN/TenDuAN" }
            },
            ["/UCDtoFJN/TenDuAN_Empty"] = Array.Empty<FtpListItem>(),
            ["/UCDtoFJN/TenDuAN"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "FolderTrong", FullName = "/UCDtoFJN/TenDuAN/FolderTrong" },
                new FtpListItem { Type = FtpObjectType.Directory, Name = "FolderTrong2", FullName = "/UCDtoFJN/TenDuAN/FolderTrong2" }
            },
            ["/UCDtoFJN/TenDuAN/FolderTrong"] = Array.Empty<FtpListItem>(),
            ["/UCDtoFJN/TenDuAN/FolderTrong2"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "SubTrong", FullName = "/UCDtoFJN/TenDuAN/FolderTrong2/SubTrong" }
            },
            ["/UCDtoFJN/TenDuAN/FolderTrong2/SubTrong"] = Array.Empty<FtpListItem>()
        };

        var (root, _) = await service.ScanEmptyDirectoryNodeAsync(
            "/UCDtoFJN",
            "/UCDtoFJN",
            "SiteA",
            settings,
            (path, _) => Task.FromResult(fakeFs.TryGetValue(path, out var items) ? items : Array.Empty<FtpListItem>()),
            isRoot: true,
            ct: CancellationToken.None);

        Assert.NotNull(root);
        Assert.False(root!.IsCheckable);

        // TenDuAN_Empty (cấp 2, trống hoàn toàn) không hiển thị; chỉ hiển thị TenDuAN
        Assert.Single(root.Children);
        var tenDuAn = root.Children[0];
        Assert.Equal("TenDuAN", tenDuAn.Name);
        Assert.False(tenDuAn.IsCheckable);

        Assert.Equal(2, tenDuAn.Children.Count);
        var folderTrong = tenDuAn.Children[0];
        Assert.Equal("FolderTrong", folderTrong.Name);
        Assert.True(folderTrong.IsCheckable);

        var folderTrong2 = tenDuAn.Children[1];
        Assert.Equal("FolderTrong2", folderTrong2.Name);
        Assert.True(folderTrong2.IsCheckable);
        Assert.Single(folderTrong2.Children);
        Assert.Equal("SubTrong", folderTrong2.Children[0].Name);
        Assert.True(folderTrong2.Children[0].IsCheckable);

        Assert.Equal(3, FtpCleanupService.CountCheckableNodes(root));
    }

    [Fact]
    public async Task ScanEmptyDirectoryNodeAsync_CustomMinDepth2_ShowsLevel2Empty()
    {
        var service = new FtpCleanupService(new AppLogger());
        var settings = new FtpSettings();

        var fakeFs = new Dictionary<string, FtpListItem[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["/UCDtoFJN"] = new[]
            {
                new FtpListItem { Type = FtpObjectType.Directory, Name = "TenDuAN_Empty", FullName = "/UCDtoFJN/TenDuAN_Empty" }
            },
            ["/UCDtoFJN/TenDuAN_Empty"] = Array.Empty<FtpListItem>()
        };

        var (root, _) = await service.ScanEmptyDirectoryNodeAsync(
            "/UCDtoFJN",
            "/UCDtoFJN",
            "SiteA",
            settings,
            (path, _) => Task.FromResult(fakeFs.TryGetValue(path, out var items) ? items : Array.Empty<FtpListItem>()),
            isRoot: true,
            minDepth: 2,
            ct: CancellationToken.None);

        Assert.NotNull(root);
        Assert.Single(root!.Children);
        Assert.Equal("TenDuAN_Empty", root.Children[0].Name);
        Assert.True(root.Children[0].IsCheckable);
    }

    [Theory]
    [InlineData("/", 0)]
    [InlineData("/UCDtoFJN", 1)]
    [InlineData("/UCDtoFJN/TenDuAN", 2)]
    [InlineData("/UCDtoFJN/TenDuAN/FolderTrong", 3)]
    [InlineData(@"UCDtoFJN\TenDuAN\FolderTrong", 3)]
    public void GetPathDepth_CountsSegmentsAccurately(string path, int expectedDepth)
    {
        Assert.Equal(expectedDepth, FtpCleanupService.GetPathDepth(path));
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using WorkManagement.Models;
using WorkManagement.Services;
using WorkManagement.Views;
using Xunit;

namespace WorkManagement.Tests;

public class ProjectManagementTests
{
    [Fact]
    public void ProjectEntry_Clone_CreatesDeepCopy()
    {
        var original = new ProjectEntry
        {
            No = "316",
            ProjectName = "UTSUGI",
            Description = "Customize V10",
            SourceFolder = @"Q:\V10_UTG",
            TnsName = "ORCL19F",
            HostServer = "172.16.6.23",
            ServiceName = "ORCL",
            Port = "1521",
            DbUsers = "UTG_RPS, UTG_USR1",
            Tablespace = "TS_UTSUGI",
            DbaUsername = "SYS",
            DbaPassword = "password123",
            Notes = "2026/06/23 Tạo mới",
            PersonInCharge = "Duy",
            Notes2 = "Note 2",
            IsSelected = true
        };

        var clone = original.Clone();

        Assert.Equal(original.No, clone.No);
        Assert.Equal(original.ProjectName, clone.ProjectName);
        Assert.Equal(original.Description, clone.Description);
        Assert.Equal(original.SourceFolder, clone.SourceFolder);
        Assert.Equal(original.TnsName, clone.TnsName);
        Assert.Equal(original.HostServer, clone.HostServer);
        Assert.Equal(original.ServiceName, clone.ServiceName);
        Assert.Equal(original.Port, clone.Port);
        Assert.Equal(original.DbUsers, clone.DbUsers);
        Assert.Equal(original.Tablespace, clone.Tablespace);
        Assert.Equal(original.DbaUsername, clone.DbaUsername);
        Assert.Equal(original.DbaPassword, clone.DbaPassword);
        Assert.Equal(original.Notes, clone.Notes);
        Assert.Equal(original.PersonInCharge, clone.PersonInCharge);
        Assert.Equal(original.Notes2, clone.Notes2);
        Assert.Equal(original.IsSelected, clone.IsSelected);

        clone.ProjectName = "MODIFIED";
        Assert.Equal("UTSUGI", original.ProjectName);
    }

    [Fact]
    public void ProjectEntry_CloneAsNew_CreatesNewIdAndResetsSelection()
    {
        var original = new ProjectEntry
        {
            No = "316",
            ProjectName = "UTSUGI",
            Description = "Customize V10",
            SourceFolder = @"Q:\V10_UTG",
            HostServer = "172.16.6.23",
            DbUsers = "UTG_RPS, UTG_USR1",
            Tablespace = "TS_UTSUGI",
            IsSelected = true
        };

        var clone = original.CloneAsNew("UTSUGI - Copy", "317");

        Assert.NotEqual(original.Id, clone.Id);
        Assert.Equal("UTSUGI - Copy", clone.ProjectName);
        Assert.Equal("317", clone.No);
        Assert.False(clone.IsSelected);
        Assert.Equal(original.SourceFolder, clone.SourceFolder);
        Assert.Equal(original.HostServer, clone.HostServer);
        Assert.Equal(original.DbUsers, clone.DbUsers);
        Assert.Equal(original.Tablespace, clone.Tablespace);
        Assert.Equal(original.Description, clone.Description);
    }

    [Fact]
    public void ProjectEntry_CloneAsNew_KeepsOriginalNameWhenNewNameNull()
    {
        var original = new ProjectEntry { ProjectName = "ABC" };
        var clone = original.CloneAsNew();

        Assert.NotEqual(original.Id, clone.Id);
        Assert.Equal("ABC", clone.ProjectName);
        Assert.False(clone.IsSelected);
    }

    [Fact]
    public void GenerateUniqueCloneName_FirstCopy()
    {
        var existing = new[] { "Alpha", "Beta" };
        string result = ProjectManagerService.GenerateUniqueCloneName("Alpha", existing);
        Assert.Equal("Alpha - Copy", result);
    }

    [Fact]
    public void GenerateUniqueCloneName_SecondCopy()
    {
        var existing = new[] { "Alpha", "Alpha - Copy" };
        string result = ProjectManagerService.GenerateUniqueCloneName("Alpha", existing);
        Assert.Equal("Alpha - Copy (2)", result);
    }

    [Fact]
    public void GenerateUniqueCloneName_ThirdCopy()
    {
        var existing = new[] { "Alpha", "Alpha - Copy", "Alpha - Copy (2)" };
        string result = ProjectManagerService.GenerateUniqueCloneName("Alpha", existing);
        Assert.Equal("Alpha - Copy (3)", result);
    }

    [Fact]
    public void GenerateUniqueCloneName_CaseInsensitive()
    {
        var existing = new[] { "alpha", "ALPHA - COPY" };
        string result = ProjectManagerService.GenerateUniqueCloneName("Alpha", existing);
        Assert.Equal("Alpha - Copy (2)", result);
    }

    [Fact]
    public void GenerateUniqueCloneName_EmptyName_UsesDefault()
    {
        var existing = Array.Empty<string>();
        string result = ProjectManagerService.GenerateUniqueCloneName("", existing);
        Assert.Equal("Project - Copy", result);
    }

    [Fact]
    public void CreateClone_CopiesAllFieldsWithNewId()
    {
        var source = new ProjectEntry
        {
            No = "100",
            ProjectName = "MyProject",
            HostServer = "192.168.1.1",
            DbUsers = "USER1",
            Tablespace = "TS_MY"
        };

        var clone = ProjectManagerService.CreateClone(source, "MyProject - Copy", "101");

        Assert.NotEqual(source.Id, clone.Id);
        Assert.Equal("MyProject - Copy", clone.ProjectName);
        Assert.Equal("101", clone.No);
        Assert.Equal(source.HostServer, clone.HostServer);
        Assert.Equal(source.DbUsers, clone.DbUsers);
        Assert.Equal(source.Tablespace, clone.Tablespace);
        Assert.False(clone.IsSelected);
    }

    [Fact]
    public void ParseUserList_StripsCommentsAndHandlesDelimiters()
    {
        string rawUsers = "COR_RPS, COR_USR1, COR_USR9, \r\nCOR_LOG\nCOR_TST_USR1(Dùng để test script); USER_EXTRA(ghi chu)";

        var parsed = ProjectCleanupService.ParseUserList(rawUsers);

        Assert.Equal(6, parsed.Count);
        Assert.Contains("COR_RPS", parsed);
        Assert.Contains("COR_USR1", parsed);
        Assert.Contains("COR_USR9", parsed);
        Assert.Contains("COR_LOG", parsed);
        Assert.Contains("COR_TST_USR1", parsed);
        Assert.Contains("USER_EXTRA", parsed);
    }

    [Fact]
    public void ParseTablespaceList_StripsCommentsAndHandlesDelimiters()
    {
        string rawTs = "TS_DATA(primary), TS_INDEX; TS_LOG\r\nTS_ARCHIVE (old)";

        var parsed = ProjectCleanupService.ParseTablespaceList(rawTs);

        Assert.Equal(4, parsed.Count);
        Assert.Contains("TS_DATA", parsed);
        Assert.Contains("TS_INDEX", parsed);
        Assert.Contains("TS_LOG", parsed);
        Assert.Contains("TS_ARCHIVE", parsed);
    }

    [Fact]
    public void ProjectManagerService_SaveAndLoad_RoundtripsSuccessfully()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"wm_proj_test_{Guid.NewGuid():N}.json");

        try
        {
            var service = new ProjectManagerService(tempFile);
            var sample = new ProjectEntry
            {
                No = "324",
                ProjectName = "CUORE",
                SourceFolder = @"Q:\V10_CUORE",
                HostServer = "172.16.6.23",
                DbUsers = "COR_RPS, COR_USR1",
                Tablespace = "TS_CUORE"
            };

            service.SaveAll(new[] { sample });
            var loaded = service.LoadAll();

            Assert.Single(loaded);
            Assert.Equal("CUORE", loaded[0].ProjectName);
            Assert.Equal(@"Q:\V10_CUORE", loaded[0].SourceFolder);
            Assert.Equal("172.16.6.23", loaded[0].HostServer);
            Assert.Equal("TS_CUORE", loaded[0].Tablespace);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task ProjectExcelService_ExportTemplate_GeneratesFile()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"wm_template_{Guid.NewGuid():N}.xlsx");

        try
        {
            var service = new ProjectExcelService();
            await service.ExportTemplateAsync(tempFile);

            Assert.True(File.Exists(tempFile));
            var info = new FileInfo(tempFile);
            Assert.True(info.Length > 0);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task GetTablespacesForUsersAsync_EmptyUsers_ReturnsEmptyListWithoutDbCall()
    {
        var project = new ProjectEntry { HostServer = "127.0.0.1" };
        var result = await ProjectCleanupService.GetTablespacesForUsersAsync(project, "SYSTEM", "pwd", Array.Empty<string>());
        Assert.Empty(result);

        var whitespaceUsers = await ProjectCleanupService.GetTablespacesForUsersAsync(project, "SYSTEM", "pwd", new[] { "", "   " });
        Assert.Empty(whitespaceUsers);
    }

    [Fact]
    public void FilterByPersonInCharge_OnlyImportsSelectedProjects()
    {
        var projects = new List<ProjectEntry>
        {
            new() { ProjectName = "Proj1", PersonInCharge = "Duy" },
            new() { ProjectName = "Proj2", PersonInCharge = "Duy" },
            new() { ProjectName = "Proj3", PersonInCharge = "Tuấn" },
            new() { ProjectName = "Proj4", PersonInCharge = "" }
        };

        // Giả lập người dùng chỉ chọn người phụ trách "Duy"
        var selectedPersons = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Duy" };
        var filtered = projects
            .Where(p => selectedPersons.Contains((p.PersonInCharge ?? string.Empty).Trim()))
            .ToList();

        Assert.Equal(2, filtered.Count);
        Assert.All(filtered, p => Assert.Equal("Duy", p.PersonInCharge));
    }

    [Fact]
    public async Task ReadProjectsFromExcel_Row1And2Ignored_Row3IsTitle_ImportsFromRow4()
    {
        string tempXlsx = Path.Combine(Path.GetTempPath(), $"proj_row3_title_{Guid.NewGuid():N}.xlsx");
        try
        {
            var rows = new List<System.Collections.Generic.Dictionary<string, object>>
            {
                // Dòng 1: Tiêu đề báo cáo (bỏ qua)
                new()
                {
                    { "A", "DANH SÁCH DỰ ÁN NỘI BỘ" },
                    { "B", "" }, { "C", "" }, { "D", "" }, { "E", "" },
                    { "F", "" }, { "G", "" }, { "H", "" }, { "I", "" },
                    { "J", "" }, { "K", "" }, { "L", "" }
                },
                // Dòng 2: Ghi chú phiên bản (bỏ qua)
                new()
                {
                    { "A", "Cập nhật ngày 2026-11-09" },
                    { "B", "" }, { "C", "" }, { "D", "" }, { "E", "" },
                    { "F", "" }, { "G", "" }, { "H", "" }, { "I", "" },
                    { "J", "" }, { "K", "" }, { "L", "" }
                },
                // Dòng 3: Title của các cột
                new()
                {
                    { "A", "STT" },
                    { "B", "Tên Dự Án" },
                    { "C", "Mô tả" },
                    { "D", "Thư mục source" },
                    { "E", "Máy ảo" },
                    { "F", "SID" },
                    { "G", "Port" },
                    { "H", "DB User" },
                    { "I", "Tablespace" },
                    { "J", "Tài khoản DBA" },
                    { "K", "Người phụ trách" },
                    { "L", "Ghi chú" }
                },
                // Dòng 4: Dự án 1
                new()
                {
                    { "A", "1" },
                    { "B", "PROJ_ALPHA" },
                    { "C", "Dự án Alpha" },
                    { "D", @"D:\Sources\Alpha" },
                    { "E", "172.16.6.100" },
                    { "F", "ORCL" },
                    { "G", "1521" },
                    { "H", "USR_ALPHA" },
                    { "I", "TS_ALPHA" },
                    { "J", "SYSTEM" },
                    { "K", "Duy" },
                    { "L", "Khởi tạo" }
                },
                // Dòng 5: Dự án 2
                new()
                {
                    { "A", "2" },
                    { "B", "PROJ_BETA" },
                    { "C", "Dự án Beta" },
                    { "D", @"D:\Sources\Beta" },
                    { "E", "172.16.6.101" },
                    { "F", "ORCL19" },
                    { "G", "1521" },
                    { "H", "USR_BETA" },
                    { "I", "TS_BETA" },
                    { "J", "SYS" },
                    { "K", "Huy" },
                    { "L", "Bảo trì" }
                }
            };

            var workbook = new System.Collections.Generic.Dictionary<string, object>
            {
                { "Projects", rows }
            };

            MiniExcelLibs.MiniExcel.SaveAs(tempXlsx, workbook, overwriteFile: true);

            var service = new ProjectExcelService();
            var result = await service.ReadProjectsFromExcelAsync(tempXlsx);

            Assert.Equal(2, result.Count);

            var p1 = result[0];
            Assert.Equal("1", p1.No);
            Assert.Equal("PROJ_ALPHA", p1.ProjectName);
            Assert.Equal("Dự án Alpha", p1.Description);
            Assert.Equal(@"D:\Sources\Alpha", p1.SourceFolder);
            Assert.Equal("172.16.6.100", p1.HostServer);
            Assert.Equal("USR_ALPHA", p1.DbUsers);
            Assert.Equal("TS_ALPHA", p1.Tablespace);
            Assert.Equal("SYSTEM", p1.DbaUsername);
            Assert.Equal("Duy", p1.PersonInCharge);

            var p2 = result[1];
            Assert.Equal("2", p2.No);
            Assert.Equal("PROJ_BETA", p2.ProjectName);
            Assert.Equal(@"D:\Sources\Beta", p2.SourceFolder);
            Assert.Equal("172.16.6.101", p2.HostServer);
            Assert.Equal("Huy", p2.PersonInCharge);
        }
        finally
        {
            if (File.Exists(tempXlsx)) File.Delete(tempXlsx);
        }
    }

    [Fact]
    public void ImportProjects_AppendAll_KeepsAllDuplicateNames()
    {
        var allEntries = new System.Collections.Generic.List<ProjectEntry>
        {
            new() { Id = "old-1", ProjectName = "AAA", SourceFolder = @"Q:\Old_AAA" }
        };

        // Danh sách import gồm 3 dự án cùng tên "AAA"
        var importedProjects = new System.Collections.Generic.List<ProjectEntry>
        {
            new() { ProjectName = "AAA", SourceFolder = @"Q:\AAA_Branch1", PersonInCharge = "Duy" },
            new() { ProjectName = "AAA", SourceFolder = @"Q:\AAA_Branch2", PersonInCharge = "Duy" },
            new() { ProjectName = "AAA", SourceFolder = @"Q:\AAA_Branch3", PersonInCharge = "Duy" },
        };

        foreach (var item in importedProjects)
        {
            if (string.IsNullOrWhiteSpace(item.Id))
            {
                item.Id = Guid.NewGuid().ToString();
            }
            allEntries.Add(item);
        }

        // Kiểm tra tất cả 4 dự án (1 cũ + 3 mới) đều có trong danh sách
        Assert.Equal(4, allEntries.Count);
        Assert.Equal(4, allEntries.Count(p => p.ProjectName == "AAA"));

        // Tất cả Id phải là duy nhất
        var uniqueIds = allEntries.Select(p => p.Id).Distinct().ToList();
        Assert.Equal(4, uniqueIds.Count);
    }

    [Fact]
    public void OracleConfiguration_AllowsLogonVersion11_ForCompatibilityWithOracle12c()
    {
        // Kích hoạt static constructor
        _ = new ProjectCleanupService();

        var prop = typeof(Oracle.ManagedDataAccess.Client.OracleConfiguration).GetProperty("SqlNetAllowedLogonVersionClient");
        Assert.NotNull(prop);
        Assert.True(prop.CanWrite);

        // Thiết lập không ném Exception
        var exception = Record.Exception(() =>
        {
            Oracle.ManagedDataAccess.Client.OracleConfiguration.SqlNetAllowedLogonVersionClient =
                Oracle.ManagedDataAccess.Client.OracleAllowedLogonVersionClient.Version11;
        });
        Assert.Null(exception);
    }

    [Fact]
    public void CreateOracleConnection_GeneratesServiceNameAndSidDescriptors()
    {
        var project = new ProjectEntry
        {
            HostServer = "192.168.1.100",
            Port = "1521",
            ServiceName = "ORCL"
        };

        using var connService = ProjectCleanupService.CreateOracleConnection(project, "SYSTEM", "pass123", useSid: false);
        Assert.Contains("SERVICE_NAME=ORCL", connService.ConnectionString);

        using var connSid = ProjectCleanupService.CreateOracleConnection(project, "SYSTEM", "pass123", useSid: true);
        Assert.Contains("SID=ORCL", connSid.ConnectionString);
    }

    [Fact]
    public async Task TestConnectionAsync_ReturnsDetailedErrorMessageOnFailure()
    {
        var project = new ProjectEntry
        {
            HostServer = "127.0.0.1",
            Port = "9999",
            ServiceName = "NONEXISTENT"
        };

        var (success, message) = await ProjectCleanupService.TestConnectionAsync(project, "SYSTEM", "wrongpass");
        Assert.False(success);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Theory]
    [InlineData(@"Q:\Source\Project1", true)]
    [InlineData(@"q:\source\project2", true)]
    [InlineData(@"Q:/Source/Project3", true)]
    [InlineData(@"  Q:\WithSpaces  ", true)]
    [InlineData(@"C:\Source\Project1", false)]
    [InlineData(@"D:\Data", false)]
    [InlineData(@"\\server\share\Q", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void IsQDrivePath_ValidatesPrefixCorrectly(string? path, bool expected)
    {
        bool actual = DashboardView.IsQDrivePath(path);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void CheckMissingSourceFolders_FiltersAndDetectsMissingQFolders()
    {
        var projects = new List<ProjectEntry>
        {
            new() { No = "101", ProjectName = "ProjExist", SourceFolder = @"Q:\ExistFolder", PersonInCharge = "Alice" },
            new() { No = "102", ProjectName = "ProjMissing1", SourceFolder = @"Q:\MissingFolder1", PersonInCharge = "Bob" },
            new() { No = "103", ProjectName = "ProjNotQ", SourceFolder = @"C:\OtherFolder", PersonInCharge = "Charlie" },
            new() { No = "104", ProjectName = "ProjEmpty", SourceFolder = "", PersonInCharge = "David" },
            new() { No = "105", ProjectName = "ProjMissing2", SourceFolder = @"q:\missingfolder2\", PersonInCharge = "Eve" }
        };

        // Mock filesystem check
        bool MockDirectoryExists(string path)
        {
            return path.Equals(@"Q:\ExistFolder", StringComparison.OrdinalIgnoreCase);
        }

        var missing = DashboardView.CheckMissingSourceFolders(projects, MockDirectoryExists);

        Assert.Equal(2, missing.Count);

        Assert.Equal("102", missing[0].No);
        Assert.Equal("ProjMissing1", missing[0].ProjectName);
        Assert.Equal(@"Q:\MissingFolder1", missing[0].SourceFolder);
        Assert.Equal("Bob", missing[0].PersonInCharge);
        Assert.Equal(projects[1].Id, missing[0].ProjectId);
        Assert.Same(projects[1], missing[0].Project);
        Assert.False(string.IsNullOrEmpty(missing[0].StatusText));

        Assert.Equal("105", missing[1].No);
        Assert.Equal("ProjMissing2", missing[1].ProjectName);
        Assert.Equal(@"q:\missingfolder2\", missing[1].SourceFolder);
        Assert.Equal("Eve", missing[1].PersonInCharge);
        Assert.Equal(projects[4].Id, missing[1].ProjectId);
        Assert.Same(projects[4], missing[1].Project);
    }

    [Fact]
    public void CheckMissingSourceFolders_HandlesNullOrEmptyCollections()
    {
        var emptyResult1 = DashboardView.CheckMissingSourceFolders(null!);
        Assert.Empty(emptyResult1);

        var emptyResult2 = DashboardView.CheckMissingSourceFolders(new List<ProjectEntry>());
        Assert.Empty(emptyResult2);
    }

    [Fact]
    public async Task ExecuteProjectCleanupAsync_WhenCancelled_ReturnsFalseGracefully()
    {
        var service = new ProjectCleanupService();
        var project = new ProjectEntry
        {
            ProjectName = "CancelTest",
            HostServer = "127.0.0.1",
            Port = "1521",
            ServiceName = "ORCL",
            DbUsers = "USR1, USR2"
        };
        var settings = new ProjectCleanupSettings
        {
            EnableBackupFolder = false,
            EnableBackupDatabase = false,
            EnableDeleteFolder = false,
            EnableDeleteUsers = true,
            EnableDeleteTablespace = false
        };

        using var cts = new CancellationTokenSource();
        cts.Cancel(); // Hủy ngay từ đầu

        bool result = await service.ExecuteProjectCleanupAsync(
            project,
            settings,
            "SYSTEM",
            "password",
            specificUsersToDelete: new List<string> { "USR1" },
            cancellationToken: cts.Token);

        Assert.False(result);
    }

    [Fact]
    public void UserToDeleteItem_SelectionAndNotification_WorksAsExpected()
    {
        var item = new UserToDeleteItem
        {
            UserName = "ESC_RPS",
            ProjectName = "ESCO",
            ProjectId = "p-1",
            HostServer = "192.168.1.1:1521/ORCL"
        };

        bool propertyChangedRaised = false;
        item.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(UserToDeleteItem.IsSelected))
            {
                propertyChangedRaised = true;
            }
        };

        Assert.True(item.IsSelected);
        item.IsSelected = false;
        Assert.False(item.IsSelected);
        Assert.True(propertyChangedRaised);
    }

    [Fact]
    public void ProjectDeleteExecutionDialog_InitializesWithoutCrashing()
    {
        Exception? threadEx = null;
        var thread = new Thread(() =>
        {
            try
            {
                WpfTestHelper.EnsureApplication();

                var projects = new List<ProjectEntry>
                {
                    new()
                    {
                        Id = "p-1",
                        No = "101",
                        ProjectName = "ESCO",
                        HostServer = "192.168.1.1",
                        Port = "1521",
                        ServiceName = "ORCL",
                        DbUsers = "ESC_RPS, ESC_USR1",
                        Tablespace = "TS_ESCO"
                    }
                };

                string tempConfig = Path.Combine(Path.GetTempPath(), $"wm_dialog_test_{Guid.NewGuid():N}.json");
                try
                {
                    var projService = new ProjectManagerService(tempConfig);
                    var dialog = new ProjectDeleteExecutionDialog(projects, projService);
                    Assert.NotNull(dialog);
                }
                finally
                {
                    if (File.Exists(tempConfig)) File.Delete(tempConfig);
                }
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(10000);

        Assert.Null(threadEx);
    }

    [Fact]
    public void ProjectDeleteExecutionDialog_LoadsProjectBackupPathFromConfigService()
    {
        Exception? threadEx = null;
        var thread = new Thread(() =>
        {
            try
            {
                WpfTestHelper.EnsureApplication();

                var projects = new List<ProjectEntry>
                {
                    new()
                    {
                        Id = "p-test-1",
                        No = "102",
                        ProjectName = "TOKAI BUSSAN"
                    }
                };

                string tempDb = Path.Combine(Path.GetTempPath(), $"wm_dialog_cfg_test_{Guid.NewGuid():N}.db");
                try
                {
                    var configService = new ConfigService(tempDb);
                    var ftpSettings = new FtpSettings
                    {
                        ProjectBackupPath = @"D:\SC\_AllProject\BackupSource"
                    };
                    configService.Save(ftpSettings);

                    var projService = new ProjectManagerService(tempDb);
                    var dialog = new ProjectDeleteExecutionDialog(projects, projService, configService);

                    Assert.NotNull(dialog);
                    Assert.Equal(@"D:\SC\_AllProject\BackupSource", dialog.BackupDirectoryText);
                }
                finally
                {
                    if (File.Exists(tempDb))
                    {
                        try { File.Delete(tempDb); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(10000);

        Assert.Null(threadEx);
    }

    [Fact]
    public void UserToDeleteItem_BackupSelection_WorksAsExpected()
    {
        var item = new UserToDeleteItem
        {
            UserName = "ESC_RPS",
            ProjectName = "ESCO",
            ProjectId = "p-1",
            HostServer = "192.168.1.1:1521/ORCL"
        };

        bool backupChanged = false;
        item.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(UserToDeleteItem.IsBackupSelected))
            {
                backupChanged = true;
            }
        };

        Assert.True(item.IsBackupSelected);
        item.IsBackupSelected = false;
        Assert.False(item.IsBackupSelected);
        Assert.True(backupChanged);
    }

    [Fact]
    public void SelectUsersToDeleteDialog_SelectionFilters_DistinguishDeleteAndBackup()
    {
        Exception? threadEx = null;
        var thread = new Thread(() =>
        {
            try
            {
                WpfTestHelper.EnsureApplication();

                var projects = new List<ProjectEntry>
                {
                    new()
                    {
                        Id = "proj-1",
                        ProjectName = "ESCO",
                        DbUsers = "USR1, USR2, USR3"
                    }
                };

                var deleteDict = new Dictionary<string, List<string>>
                {
                    ["proj-1"] = new List<string> { "USR1", "USR2" }
                };
                var backupDict = new Dictionary<string, List<string>>
                {
                    ["proj-1"] = new List<string> { "USR2" }
                };

                var dialog = new SelectUsersToDeleteDialog(projects, deleteDict, backupDict);

                var deleteUsers = dialog.GetSelectedUsersByProjectId()["proj-1"];
                var backupUsers = dialog.GetSelectedBackupUsersByProjectId()["proj-1"];

                Assert.Equal(2, deleteUsers.Count);
                Assert.Contains("USR1", deleteUsers);
                Assert.Contains("USR2", deleteUsers);

                Assert.Single(backupUsers);
                Assert.Contains("USR2", backupUsers);
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(10000);

        Assert.Null(threadEx);
    }

    [Fact]
    public void ProjectCleanupService_ConfirmDeleteRemainingUsersAsync_PropertyCanBeSet()
    {
        var service = new ProjectCleanupService();
        Assert.Null(service.ConfirmDeleteRemainingUsersAsync);

        service.ConfirmDeleteRemainingUsersAsync = (ts, users) => Task.FromResult(true);
        Assert.NotNull(service.ConfirmDeleteRemainingUsersAsync);
    }

    [Fact]
    public void ProjectManagerService_MoveToDeleted_And_Restore_WorkCorrectly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "WM_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string projPath = Path.Combine(tempDir, "projects.json");
            string delPath = Path.Combine(tempDir, "deleted_projects.json");

            var service = new ProjectManagerService(projPath, delPath);

            var p1 = new ProjectEntry { Id = "P1", ProjectName = "Project Alpha", DbUsers = "ALPHA_USR" };
            var p2 = new ProjectEntry { Id = "P2", ProjectName = "Project Beta", DbUsers = "BETA_USR" };
            service.SaveAll(new List<ProjectEntry> { p1, p2 });

            // Move P1 to deleted
            service.MoveToDeleted(new List<ProjectEntry> { p1 });

            var active = service.LoadAll();
            var deleted = service.LoadAllDeleted();

            Assert.Single(active);
            Assert.Equal("P2", active[0].Id);

            Assert.Single(deleted);
            Assert.Equal("P1", deleted[0].Id);

            // Restore P1
            service.RestoreProjects(new List<ProjectEntry> { p1 });

            active = service.LoadAll();
            deleted = service.LoadAllDeleted();

            Assert.Equal(2, active.Count);
            Assert.Contains(active, p => p.Id == "P1");
            Assert.Empty(deleted);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Fact]
    public void ProjectManagerService_PermanentlyDelete_And_ClearAllDeleted_WorkCorrectly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "WM_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string projPath = Path.Combine(tempDir, "projects.json");
            string delPath = Path.Combine(tempDir, "deleted_projects.json");

            var service = new ProjectManagerService(projPath, delPath);

            var p1 = new ProjectEntry { Id = "P1", ProjectName = "Project Alpha" };
            var p2 = new ProjectEntry { Id = "P2", ProjectName = "Project Beta" };
            var p3 = new ProjectEntry { Id = "P3", ProjectName = "Project Gamma" };
            service.SaveAll(new List<ProjectEntry> { p1, p2, p3 });

            // Move P1 and P2 to deleted
            service.MoveToDeleted(new List<ProjectEntry> { p1, p2 });

            var deleted = service.LoadAllDeleted();
            Assert.Equal(2, deleted.Count);

            // Permanently delete P1
            service.PermanentlyDelete(new List<ProjectEntry> { p1 });
            deleted = service.LoadAllDeleted();
            Assert.Single(deleted);
            Assert.Equal("P2", deleted[0].Id);

            // Clear all deleted
            service.ClearAllDeleted();
            deleted = service.LoadAllDeleted();
            Assert.Empty(deleted);

            // Active list remains intact
            var active = service.LoadAll();
            Assert.Single(active);
            Assert.Equal("P3", active[0].Id);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("D:/app/oracle/oradata/ORCL/TS_TEST.DBF", @"D:\app\oracle\oradata\ORCL\TS_TEST.DBF")]
    [InlineData(@"  C:\oracle\data\test.dbf  ", @"C:\oracle\data\test.dbf")]
    public void ProjectCleanupService_NormalizeDatafilePath_NormalizesCorrectly(string? input, string expected)
    {
        string result = ProjectCleanupService.NormalizeDatafilePath(input);
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task ProjectCleanupService_CleanUpPhysicalDatafileAsync_DeletesLocalFileSuccessfully()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "WM_DatafileTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string tempFile = Path.Combine(tempDir, "TEST_TS.DBF");
            File.WriteAllText(tempFile, "fake datafile content");
            Assert.True(File.Exists(tempFile));

            var service = new ProjectCleanupService();
            // Truyền conn null vì nhánh 1 xóa local file trước khi đụng vào conn
            await service.CleanUpPhysicalDatafileAsync(null!, tempFile, System.Threading.CancellationToken.None);

            Assert.False(File.Exists(tempFile));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}

using System;
using System.IO;
using System.Threading.Tasks;
using WorkManagement.Models;
using WorkManagement.Services;
using Xunit;

namespace WorkManagement.Tests;

public class MemberAuthAndRbacTests
{
    [Fact]
    public async Task EnsureDefaultAdmin_And_Authenticate_Works()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wm_auth_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "auth.db");

        try
        {
            var cfg = new DatabaseConnectionConfig { Provider = DatabaseProviderType.Sqlite, SqliteFilePath = dbPath };
            var auth = new MemberAuthService(cfg);

            await auth.EnsureDefaultAdminAsync();
            var admin = await auth.AuthenticateAsync("admin", "Admin@123");
            Assert.NotNull(admin);
            Assert.Equal(MemberRole.Admin, admin!.Role);
            Assert.True(admin.IsAdmin);
            Assert.True(admin.CanEdit);
            Assert.True(admin.EffectiveCanViewSecrets);

            Assert.Null(await auth.AuthenticateAsync("admin", "WrongPass"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
    }

    [Fact]
    public async Task MemberRoles_And_Lockout_And_AuditLogs_BehaveAsExpected()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wm_rbac_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "rbac.db");

        try
        {
            var cfg = new DatabaseConnectionConfig { Provider = DatabaseProviderType.Sqlite, SqliteFilePath = dbPath };
            var auth = new MemberAuthService(cfg);

            var reader = await auth.CreateMemberAsync("viewer1", "Viewer One", "v1@local", "Pass123!", MemberRole.ReadOnly, canViewSecrets: false);
            var editor = await auth.CreateMemberAsync("editor1", "Editor One", "e1@local", "Pass123!", MemberRole.Editor, canViewSecrets: false);

            Assert.False(reader.CanEdit);
            Assert.False(reader.IsAdmin);
            Assert.False(reader.EffectiveCanViewSecrets);

            Assert.True(editor.CanEdit);
            Assert.False(editor.IsAdmin);
            Assert.True(editor.EffectiveCanViewSecrets);

            // Lock reader account
            await auth.UpdateMemberAsync(reader.Id, reader.DisplayName, reader.Email, MemberRole.ReadOnly, canViewSecrets: true, isActive: false);
            Assert.Null(await auth.AuthenticateAsync("viewer1", "Pass123!"));

            // Audit log
            await auth.LogAuditAsync(editor.Id, editor.Username, "Update", "VM", "VM-99", "Updated VM-99");
            var logs = await auth.GetRecentAuditLogsAsync(10);
            Assert.Single(logs);
            Assert.Equal("editor1", logs[0].Username);
            Assert.Equal("Update", logs[0].Action);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
    }
}

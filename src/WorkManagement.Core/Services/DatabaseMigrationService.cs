using System;
using System.IO;
using System.Threading.Tasks;
using WorkManagement.Data;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class DatabaseMigrationSummary
{
    public int ActiveProjectsMigrated { get; set; }
    public int DeletedProjectsMigrated { get; set; }
    public int VirtualMachinesMigrated { get; set; }
    public bool SettingsMigrated { get; set; }
}

public class DatabaseMigrationService
{
    public async Task<DatabaseMigrationSummary> MigrateFromSqliteAsync(
        string sourceSqlitePath,
        DatabaseConnectionConfig targetConfig,
        IProgress<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(sourceSqlitePath) || !File.Exists(sourceSqlitePath))
        {
            throw new FileNotFoundException("Không tìm thấy file SQLite nguồn để migrate.", sourceSqlitePath);
        }

        ArgumentNullException.ThrowIfNull(targetConfig);

        var sourceConfig = new DatabaseConnectionConfig
        {
            Provider = DatabaseProviderType.Sqlite,
            SqliteFilePath = sourceSqlitePath
        };

        var summary = new DatabaseMigrationSummary();

        progress?.Report("Đang đọc dữ liệu từ SQLite nguồn...");
        var srcSettingsRepo = new SettingsRepository(sourceConfig);
        var srcProjectRepo = new ProjectRepository(sourceConfig);
        var srcVmRepo = new VmRepository(sourceConfig);

        bool hasSettings = srcSettingsRepo.HasAppSettings();
        var settings = hasSettings ? srcSettingsRepo.Load() : null;
        var cleanupSettings = srcProjectRepo.LoadCleanupSettings();
        var activeProjects = srcProjectRepo.GetAll(isDeleted: false);
        var deletedProjects = srcProjectRepo.GetAll(isDeleted: true);
        var vms = srcVmRepo.GetAll();

        progress?.Report($"Đang khởi tạo schema trên {targetConfig.Provider}...");
        await using (var targetConn = await DatabaseProviderFactory.OpenConnectionAsync(targetConfig, ensureSchema: true))
        {
            // Schema ensured
        }

        var tgtSettingsRepo = new SettingsRepository(targetConfig);
        var tgtProjectRepo = new ProjectRepository(targetConfig);
        var tgtVmRepo = new VmRepository(targetConfig);

        if (settings != null)
        {
            progress?.Report("Đang migrate cấu hình AppSettings & FTP Profiles...");
            tgtSettingsRepo.Save(settings);
            summary.SettingsMigrated = true;
        }

        tgtProjectRepo.SaveCleanupSettings(cleanupSettings);

        if (activeProjects.Count > 0)
        {
            progress?.Report($"Đang migrate {activeProjects.Count} dự án đang hoạt động...");
            for (int i = 0; i < activeProjects.Count; i++)
            {
                tgtProjectRepo.Upsert(activeProjects[i], isDeleted: false, sortOrder: i);
            }
            summary.ActiveProjectsMigrated = activeProjects.Count;
        }

        if (deletedProjects.Count > 0)
        {
            progress?.Report($"Đang migrate {deletedProjects.Count} dự án đã xóa...");
            for (int i = 0; i < deletedProjects.Count; i++)
            {
                tgtProjectRepo.Upsert(deletedProjects[i], isDeleted: true, sortOrder: i);
            }
            summary.DeletedProjectsMigrated = deletedProjects.Count;
        }

        if (vms.Count > 0)
        {
            progress?.Report($"Đang migrate {vms.Count} máy ảo (VMs)...");
            for (int i = 0; i < vms.Count; i++)
            {
                tgtVmRepo.Upsert(vms[i], sortOrder: i);
            }
            summary.VirtualMachinesMigrated = vms.Count;
        }

        progress?.Report("Đang đảm bảo tài khoản Admin mặc định...");
        var authService = new MemberAuthService(targetConfig);
        await authService.EnsureDefaultAdminAsync();

        progress?.Report("Hoàn tất migrate dữ liệu!");
        return summary;
    }
}

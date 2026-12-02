using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WorkManagement.Data;
using WorkManagement.Helpers;
using WorkManagement.Models;
using WorkManagement.Services;

namespace WorkManagement.Views;

public partial class DatabaseSettingsView : UserControl
{
    private readonly DatabaseConnectionConfigService _configService = new();
    private AppLogger? _logger;
    private bool _suppressProviderChanged;

    public event EventHandler<DatabaseConnectionConfig>? DatabaseConfigSaved;

    public DatabaseSettingsView()
    {
        InitializeComponent();
    }

    public void Initialize(AppLogger? logger)
    {
        _logger = logger;
        LoadSettings();
    }

    public void LoadSettings()
    {
        var cfg = _configService.Load();
        _suppressProviderChanged = true;
        try
        {
            foreach (ComboBoxItem item in CboProvider.Items)
            {
                if (string.Equals(item.Tag?.ToString(), cfg.Provider.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    CboProvider.SelectedItem = item;
                    break;
                }
            }

            TxtSqlitePath.Text = cfg.SqliteFilePath;
            TxtHost.Text = cfg.Host;
            TxtPort.Text = cfg.Port.ToString();
            TxtDatabaseName.Text = cfg.DatabaseName;
            TxtUsername.Text = cfg.Username;
            TxtPassword.Password = cfg.Password;
            TxtSchema.Text = cfg.Schema;
            ChkOracleUseSid.IsChecked = cfg.OracleUseSid;
            ChkTrustServerCert.IsChecked = cfg.TrustServerCertificate;
            TxtCustomConnStr.Text = cfg.CustomConnectionString;
            TxtMasterKey.Text = cfg.SharedEncryptionMasterKey;
        }
        finally
        {
            _suppressProviderChanged = false;
        }

        UpdateProviderPanels(cfg.Provider);
    }

    private DatabaseProviderType GetSelectedProvider()
    {
        if (CboProvider.SelectedItem is ComboBoxItem item &&
            Enum.TryParse<DatabaseProviderType>(item.Tag?.ToString(), out var provider))
        {
            return provider;
        }

        return DatabaseProviderType.Sqlite;
    }

    private void CboProvider_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProviderChanged) return;
        var provider = GetSelectedProvider();
        if (provider == DatabaseProviderType.Oracle && (string.IsNullOrWhiteSpace(TxtPort.Text) || TxtPort.Text == "1433"))
        {
            TxtPort.Text = "1521";
            if (string.IsNullOrWhiteSpace(TxtDatabaseName.Text) || TxtDatabaseName.Text == "WorkManagement")
                TxtDatabaseName.Text = "ORCL";
        }
        else if (provider == DatabaseProviderType.SqlServer && (string.IsNullOrWhiteSpace(TxtPort.Text) || TxtPort.Text == "1521"))
        {
            TxtPort.Text = "1433";
            if (string.IsNullOrWhiteSpace(TxtDatabaseName.Text) || TxtDatabaseName.Text == "ORCL")
                TxtDatabaseName.Text = "WorkManagement";
        }

        UpdateProviderPanels(provider);
    }

    private void UpdateProviderPanels(DatabaseProviderType provider)
    {
        if (PanelSqlite == null || PanelServerDb == null) return;

        bool isSqlite = provider == DatabaseProviderType.Sqlite;
        PanelSqlite.Visibility = isSqlite ? Visibility.Visible : Visibility.Collapsed;
        PanelServerDb.Visibility = isSqlite ? Visibility.Collapsed : Visibility.Visible;

        if (provider == DatabaseProviderType.Oracle)
        {
            TxtServerSectionTitle.Text = "2. Thông Số Kết Nối Oracle Database";
            LblDatabaseName.Text = "Service Name / SID";
            ChkOracleUseSid.Visibility = Visibility.Visible;
            ChkTrustServerCert.Visibility = Visibility.Collapsed;
        }
        else if (provider == DatabaseProviderType.SqlServer)
        {
            TxtServerSectionTitle.Text = "2. Thông Số Kết Nối SQL Server";
            LblDatabaseName.Text = "Tên Database";
            ChkOracleUseSid.Visibility = Visibility.Collapsed;
            ChkTrustServerCert.Visibility = Visibility.Visible;
        }
    }

    private DatabaseConnectionConfig ReadConfigFromUi()
    {
        var provider = GetSelectedProvider();
        int defaultPort = provider == DatabaseProviderType.SqlServer ? 1433 : 1521;
        int port = int.TryParse(TxtPort.Text?.Trim(), out int parsedPort) && parsedPort > 0
            ? parsedPort
            : defaultPort;

        return new DatabaseConnectionConfig
        {
            Provider = provider,
            SqliteFilePath = string.IsNullOrWhiteSpace(TxtSqlitePath.Text)
                ? DatabaseConnectionConfig.GetDefaultSqlitePath()
                : TxtSqlitePath.Text.Trim(),
            Host = TxtHost.Text?.Trim() ?? "localhost",
            Port = port,
            DatabaseName = TxtDatabaseName.Text?.Trim() ?? string.Empty,
            OracleUseSid = ChkOracleUseSid.IsChecked == true,
            Username = TxtUsername.Text?.Trim() ?? string.Empty,
            Password = TxtPassword.Password ?? string.Empty,
            Schema = TxtSchema.Text?.Trim() ?? string.Empty,
            TrustServerCertificate = ChkTrustServerCert.IsChecked == true,
            CustomConnectionString = TxtCustomConnStr.Text?.Trim() ?? string.Empty,
            SharedEncryptionMasterKey = TxtMasterKey.Text?.Trim() ?? string.Empty
        };
    }

    private void BtnBrowseSqlite_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Chọn hoặc tạo mới file SQLite Database",
            Filter = "SQLite Database (*.db)|*.db|All files (*.*)|*.*",
            OverwritePrompt = false,
            FileName = Path.GetFileName(string.IsNullOrWhiteSpace(TxtSqlitePath.Text)
                ? DatabaseConnectionConfig.GetDefaultSqlitePath()
                : TxtSqlitePath.Text)
        };

        if (dlg.ShowDialog() == true)
        {
            TxtSqlitePath.Text = dlg.FileName;
        }
    }

    private void BtnGenerateKey_Click(object sender, RoutedEventArgs e)
    {
        TxtMasterKey.Text = SecretProtector.GenerateRandomMasterKey();
        ShowStatus("Đã tạo Shared Master Key mới. Hãy lưu lại và dùng cùng Key này cho Web App.");
    }

    private async void BtnTestConn_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            var cfg = ReadConfigFromUi();
            var (ok, msg, version) = await DatabaseProviderFactory.TestConnectionAsync(cfg);
            string fullMsg = ok && !string.IsNullOrWhiteSpace(version)
                ? $"{msg}\nPhiên bản Server: {version}"
                : msg;
            ShowStatus(fullMsg);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void BtnInitSchema_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        try
        {
            var cfg = ReadConfigFromUi();
            await using (var conn = await DatabaseProviderFactory.OpenConnectionAsync(cfg, ensureSchema: true))
            {
                // Schema ensured
            }

            var auth = new MemberAuthService(cfg);
            await auth.EnsureDefaultAdminAsync();

            ShowStatus($"Đã khởi tạo toàn bộ bảng và tài khoản Admin mặc định (admin / Admin@123) trên {cfg.GetDisplaySummary()}.");
            _logger?.Info($"[Database] Khởi tạo schema thành công trên {cfg.GetDisplaySummary()}.");
        }
        catch (Exception ex)
        {
            ShowStatus($"Lỗi khởi tạo schema: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void BtnMigrateFromSqlite_Click(object sender, RoutedEventArgs e)
    {
        var cfg = ReadConfigFromUi();
        if (cfg.Provider == DatabaseProviderType.Sqlite)
        {
            ShowStatus("Vui lòng chọn Oracle hoặc SQL Server trước khi thực hiện Migrate từ SQLite.");
            return;
        }

        string sourcePath = string.IsNullOrWhiteSpace(cfg.SqliteFilePath)
            ? DatabaseConnectionConfig.GetDefaultSqlitePath()
            : cfg.SqliteFilePath;

        if (!File.Exists(sourcePath))
        {
            var dlg = new OpenFileDialog
            {
                Title = "Chọn file SQLite nguồn để migrate",
                Filter = "SQLite Database (*.db)|*.db|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;
            sourcePath = dlg.FileName;
        }

        var confirm = MessageBox.Show(
            $"Hệ thống sẽ đọc toàn bộ Projects, VMs và Cấu hình từ:\n{sourcePath}\n\nvà ghi sang:\n{cfg.GetDisplaySummary()}\n\nBạn có muốn tiếp tục?",
            "Xác nhận Migrate dữ liệu",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        SetBusy(true);
        try
        {
            var migration = new DatabaseMigrationService();
            var progress = new Progress<string>(msg => ShowStatus(msg));
            var summary = await migration.MigrateFromSqliteAsync(sourcePath, cfg, progress);

            string result = $"Migrate hoàn tất sang {cfg.GetDisplaySummary()}!\n" +
                            $"- Dự án đang hoạt động: {summary.ActiveProjectsMigrated}\n" +
                            $"- Dự án đã xóa: {summary.DeletedProjectsMigrated}\n" +
                            $"- Máy ảo (VMs): {summary.VirtualMachinesMigrated}\n" +
                            $"- Cấu hình hệ thống: {(summary.SettingsMigrated ? "Đã đồng bộ" : "Chưa có dữ liệu")}";
            ShowStatus(result);
            _logger?.Info($"[Database] Migrate từ SQLite sang {cfg.GetDisplaySummary()} hoàn tất.");
        }
        catch (Exception ex)
        {
            ShowStatus($"Lỗi khi migrate dữ liệu: {ex.Message}");
            _logger?.Error($"[Database] Lỗi migrate: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void BtnSaveDbConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var cfg = ReadConfigFromUi();
            _configService.Save(cfg);
            ShowStatus($"Đã lưu cấu hình kết nối: {cfg.GetDisplaySummary()}. Hệ thống đã chuyển sang sử dụng nguồn dữ liệu này.");
            _logger?.Info($"[Database] Đã lưu và áp dụng cấu hình kết nối: {cfg.GetDisplaySummary()}.");
            DatabaseConfigSaved?.Invoke(this, cfg);
        }
        catch (Exception ex)
        {
            ShowStatus($"Không thể lưu cấu hình: {ex.Message}");
        }
    }

    private void SetBusy(bool busy)
    {
        BtnTestConn.IsEnabled = !busy;
        BtnInitSchema.IsEnabled = !busy;
        BtnMigrateFromSqlite.IsEnabled = !busy;
        BtnSaveDbConfig.IsEnabled = !busy;
    }

    private void ShowStatus(string message)
    {
        StatusBanner.Visibility = Visibility.Visible;
        TxtStatusMessage.Text = message;
    }
}

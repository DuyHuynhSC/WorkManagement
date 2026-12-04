using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Data.Sqlite;
using WorkManagement.Helpers;
using WorkManagement.Models;
using WorkManagement.Services;
using WorkManagement.Views;
using Xunit;

namespace WorkManagement.Tests;

[Collection("WpfApp")]
public class PerFolderRetentionTests
{
    [Fact]
    public void GetDefaultRetentionDaysForPath_AppliesPresetsForUCDtoFJN_And_FJNtoUCD()
    {
        Assert.Equal(7, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("/UCDtoFJN", fallbackRetentionDays: 14));
        Assert.Equal(7, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("ucdtofjn/sub/file.zip", fallbackRetentionDays: 14));
        Assert.Equal(14, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("/FJNtoUCD", fallbackRetentionDays: 5));
        Assert.Equal(14, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("/FJNtoUCD/2026/report.zip", fallbackRetentionDays: 5));
        Assert.Equal(10, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("/OtherFolder", fallbackRetentionDays: 10));
        Assert.Equal(14, RemotePathRetentionHelper.GetDefaultRetentionDaysForPath("/", fallbackRetentionDays: 14));
    }

    [Fact]
    public void ResolveRetentionDays_UsesLongestMatchingPrefix_And_RespectsOverrides()
    {
        var settings = new FtpSettings
        {
            RetentionDays = 30,
            RemotePaths = new List<string> { "/", "/FJNtoUCD", "/UCDtoFJN" },
            RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["/"] = 30,
                ["/UCDtoFJN"] = 7,
                ["/FJNtoUCD"] = 14,
                ["/FJNtoUCD/Temp"] = 2
            }
        };

        Assert.Equal(7, RemotePathRetentionHelper.ResolveRetentionDays("/UCDtoFJN/data.zip", settings));
        Assert.Equal(7, RemotePathRetentionHelper.ResolveRetentionDays("/UCDtoFJN/2026/01/data.zip", settings));
        Assert.Equal(30, RemotePathRetentionHelper.ResolveRetentionDays("/UCDtoFJN_backup/data.zip", settings));
        Assert.Equal(14, RemotePathRetentionHelper.ResolveRetentionDays("/FJNtoUCD/report.zip", settings));
        Assert.Equal(2, RemotePathRetentionHelper.ResolveRetentionDays("/FJNtoUCD/Temp/cache.log", settings));
        Assert.Equal(30, RemotePathRetentionHelper.ResolveRetentionDays("/Misc/file.txt", settings));

        // Changing configured days takes effect immediately
        settings.RemotePathRetentionDays["/UCDtoFJN"] = 21;
        Assert.Equal(21, RemotePathRetentionHelper.ResolveRetentionDays("/UCDtoFJN/data.zip", settings));
    }

    [Fact]
    public void DateFilterRule_ShouldDeleteCandidate_AppliesPerFolderRetentionDays()
    {
        var systemDate = new DateTime(2026, 12, 20, 10, 0, 0);
        var uploadDate = new DateTime(2026, 12, 10, 10, 0, 0); // 10 days old

        var settings = new FtpSettings
        {
            RetentionDays = 14,
            RemotePaths = new List<string> { "/UCDtoFJN", "/FJNtoUCD" },
            RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["/UCDtoFJN"] = 7,
                ["/FJNtoUCD"] = 14
            }
        };

        // 10 days old: > 7 (delete in UCDtoFJN), <= 14 (keep in FJNtoUCD)
        Assert.True(DateFilterRule.ShouldDeleteCandidate("/UCDtoFJN/export.zip", "export.zip", 1024, uploadDate, systemDate, settings));
        Assert.False(DateFilterRule.ShouldDeleteCandidate("/FJNtoUCD/import.zip", "import.zip", 1024, uploadDate, systemDate, settings));

        // User changes retention days for both folders
        settings.RemotePathRetentionDays["/UCDtoFJN"] = 12;
        settings.RemotePathRetentionDays["/FJNtoUCD"] = 5;

        Assert.False(DateFilterRule.ShouldDeleteCandidate("/UCDtoFJN/export.zip", "export.zip", 1024, uploadDate, systemDate, settings));
        Assert.True(DateFilterRule.ShouldDeleteCandidate("/FJNtoUCD/import.zip", "import.zip", 1024, uploadDate, systemDate, settings));
    }

    [Fact]
    public void ConfigService_And_SettingsRepository_PersistPerFolderRetentionDays_AcrossProfiles()
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"ftp_folder_retention_{Guid.NewGuid():N}.db");
        try
        {
            var service = new ConfigService();
            var settings = new FtpSettings
            {
                SelectedProfileName = "UCHIDA",
                Host = "ftp.fujinet.net",
                Port = 6021,
                Username = "uchida",
                RetentionDays = 14,
                RemotePaths = new List<string> { "/FJNtoUCD", "/UCDtoFJN" },
                RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["/FJNtoUCD"] = 14,
                    ["/UCDtoFJN"] = 7
                }
            };
            service.Save(settings, tempDb);

            // Second profile with different per-folder values
            settings.RemotePaths = new List<string> { "/UCDtoFJN", "/Archive" };
            settings.RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["/UCDtoFJN"] = 3,
                ["/Archive"] = 30
            };
            settings.RetentionDays = 10;
            service.UpsertProfile(settings, "SITE_B");
            service.Save(settings, tempDb);

            var reloaded = service.Load(tempDb);
            Assert.Equal(2, reloaded.Profiles.Count);
            Assert.Equal("SITE_B", reloaded.SelectedProfileName);
            Assert.Equal(3, reloaded.RemotePathRetentionDays["/UCDtoFJN"]);
            Assert.Equal(30, reloaded.RemotePathRetentionDays["/Archive"]);

            Assert.True(service.SelectProfile(reloaded, "UCHIDA"));
            Assert.Equal(14, reloaded.RemotePathRetentionDays["/FJNtoUCD"]);
            Assert.Equal(7, reloaded.RemotePathRetentionDays["/UCDtoFJN"]);

            // Verify SettingsRepository reads the same data
            var dbConfig = new DatabaseConnectionConfig
            {
                Provider = DatabaseProviderType.Sqlite,
                SqliteFilePath = tempDb
            };
            var repo = new SettingsRepository(dbConfig);
            var repoLoaded = repo.Load();
            var uchidaProfile = repoLoaded.Profiles.First(p => p.Name == "UCHIDA");
            Assert.Equal(14, uchidaProfile.RemotePathRetentionDays["/FJNtoUCD"]);
            Assert.Equal(7, uchidaProfile.RemotePathRetentionDays["/UCDtoFJN"]);
        }
        finally
        {
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }
    }

    [Fact]
    public void SqliteAutoMigration_UpgradesLegacyDatabaseWithoutRemotePathRetentionsJsonColumn()
    {
        string tempDb = Path.Combine(Path.GetTempPath(), $"legacy_no_col_{Guid.NewGuid():N}.db");
        try
        {
            // Create an old-schema SQLite DB missing RemotePathRetentionsJson
            using (var conn = new SqliteConnection($"Data Source={tempDb};Pooling=False"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    CREATE TABLE AppSettings (
                        Id INTEGER PRIMARY KEY CHECK (Id = 1),
                        SelectedProfileName TEXT NOT NULL DEFAULT 'Default',
                        SelectedScanProfileNamesJson TEXT NOT NULL DEFAULT '[]',
                        Host TEXT NOT NULL DEFAULT '',
                        Port INTEGER NOT NULL DEFAULT 6021,
                        EncryptionMode TEXT NOT NULL DEFAULT 'Implicit',
                        Username TEXT NOT NULL DEFAULT '',
                        Password TEXT NOT NULL DEFAULT '',
                        UseProxy INTEGER NOT NULL DEFAULT 1,
                        ProxyHost TEXT NOT NULL DEFAULT '',
                        ProxyPort INTEGER NOT NULL DEFAULT 8080,
                        ProxyUser TEXT NOT NULL DEFAULT '',
                        ProxyPassword TEXT NOT NULL DEFAULT '',
                        RemotePathsJson TEXT NOT NULL DEFAULT '["/"]',
                        RetentionDays INTEGER NOT NULL DEFAULT 14,
                        ExcludePatterns TEXT NOT NULL DEFAULT '',
                        IncludeExtensions TEXT NOT NULL DEFAULT '',
                        MinFileSizeMb REAL NOT NULL DEFAULT 0,
                        EnableBackup INTEGER NOT NULL DEFAULT 1,
                        LocalBackupPath TEXT NOT NULL DEFAULT '',
                        ProjectBackupPath TEXT NOT NULL DEFAULT '',
                        LastDownloadDirectory TEXT NULL,
                        LogFolderPath TEXT NOT NULL DEFAULT '',
                        IsDarkTheme INTEGER NOT NULL DEFAULT 0,
                        ThemeName TEXT NOT NULL DEFAULT '',
                        MinimizeToTrayOnClose INTEGER NOT NULL DEFAULT 1,
                        SmtpHost TEXT NOT NULL DEFAULT '',
                        SmtpPort INTEGER NOT NULL DEFAULT 25,
                        SmtpEnableSsl INTEGER NOT NULL DEFAULT 0,
                        SmtpUser TEXT NOT NULL DEFAULT '',
                        SmtpPassword TEXT NOT NULL DEFAULT '',
                        SenderEmail TEXT NOT NULL DEFAULT '',
                        RecipientEmailsJson TEXT NOT NULL DEFAULT '[]',
                        AutoSendEmailOnPreview INTEGER NOT NULL DEFAULT 0,
                        AiIsEnabled INTEGER NOT NULL DEFAULT 0,
                        AiBaseUrl TEXT NOT NULL DEFAULT '',
                        AiApiKey TEXT NOT NULL DEFAULT '',
                        AiModelName TEXT NOT NULL DEFAULT '',
                        AiTimeoutSeconds INTEGER NOT NULL DEFAULT 60,
                        AiBypassProxy INTEGER NOT NULL DEFAULT 1,
                        AiTemperature REAL NOT NULL DEFAULT 0.1
                    );
                    CREATE TABLE FtpProfiles (
                        Name TEXT PRIMARY KEY COLLATE NOCASE,
                        SortOrder INTEGER NOT NULL DEFAULT 0,
                        Host TEXT NOT NULL DEFAULT '',
                        Port INTEGER NOT NULL DEFAULT 6021,
                        EncryptionMode TEXT NOT NULL DEFAULT 'Implicit',
                        Username TEXT NOT NULL DEFAULT '',
                        Password TEXT NOT NULL DEFAULT '',
                        UseProxy INTEGER NOT NULL DEFAULT 1,
                        ProxyHost TEXT NOT NULL DEFAULT '',
                        ProxyPort INTEGER NOT NULL DEFAULT 8080,
                        ProxyUser TEXT NOT NULL DEFAULT '',
                        ProxyPassword TEXT NOT NULL DEFAULT '',
                        RemotePathsJson TEXT NOT NULL DEFAULT '["/"]',
                        RetentionDays INTEGER NOT NULL DEFAULT 14,
                        ExcludePatterns TEXT NOT NULL DEFAULT '',
                        IncludeExtensions TEXT NOT NULL DEFAULT '',
                        MinFileSizeMb REAL NOT NULL DEFAULT 0,
                        EnableBackup INTEGER NOT NULL DEFAULT 1,
                        LocalBackupPath TEXT NOT NULL DEFAULT '',
                        SmtpHost TEXT NOT NULL DEFAULT '',
                        SmtpPort INTEGER NOT NULL DEFAULT 25,
                        SmtpEnableSsl INTEGER NOT NULL DEFAULT 0,
                        SmtpUser TEXT NOT NULL DEFAULT '',
                        SmtpPassword TEXT NOT NULL DEFAULT '',
                        SenderEmail TEXT NOT NULL DEFAULT '',
                        RecipientEmailsJson TEXT NOT NULL DEFAULT '[]',
                        AutoSendEmailOnPreview INTEGER NOT NULL DEFAULT 0
                    );
                    INSERT INTO AppSettings (Id, SelectedProfileName, Host, Username, RemotePathsJson, RetentionDays)
                    VALUES (1, 'LegacyUchida', 'ftp.fujinet.net', 'uchida', '["/"]', 14);
                    INSERT INTO FtpProfiles (Name, Host, Username, RemotePathsJson, RetentionDays)
                    VALUES ('LegacyUchida', 'ftp.fujinet.net', 'uchida', '["/"]', 14);
                    """;
                cmd.ExecuteNonQuery();
            }

            var configService = new ConfigService();
            var loaded = configService.Load(tempDb);
            Assert.Equal("LegacyUchida", loaded.SelectedProfileName);
            Assert.Equal(14, loaded.RetentionDays);
            Assert.Empty(loaded.RemotePathRetentionDays);

            // Now save per-folder retention rules into the upgraded DB
            loaded.RemotePaths = new List<string> { "/FJNtoUCD", "/UCDtoFJN" };
            loaded.RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["/FJNtoUCD"] = 14,
                ["/UCDtoFJN"] = 7
            };
            configService.Save(loaded, tempDb);

            var reloaded = configService.Load(tempDb);
            Assert.Equal(14, reloaded.RemotePathRetentionDays["/FJNtoUCD"]);
            Assert.Equal(7, reloaded.RemotePathRetentionDays["/UCDtoFJN"]);
        }
        finally
        {
            if (File.Exists(tempDb)) File.Delete(tempDb);
        }
    }

    [Fact]
    public void EmailNotificationService_IncludesPerFolderRetentionInHtmlReport()
    {
        var service = new EmailNotificationService(new AppLogger());
        var settings = new FtpSettings
        {
            SelectedProfileName = "UCHIDA",
            Host = "ftp.fujinet.net",
            Port = 6021,
            RetentionDays = 14,
            RemotePaths = new List<string> { "/FJNtoUCD", "/UCDtoFJN" },
            RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["/FJNtoUCD"] = 14,
                ["/UCDtoFJN"] = 7
            }
        };

        string html = service.BuildPreviewHtmlBody(settings, Array.Empty<FtpFileCandidate>(), new DateTime(2026, 12, 4, 15, 0, 0));

        Assert.Contains("/FJNtoUCD (+14 ngày)", html);
        Assert.Contains("/UCDtoFJN (+7 ngày)", html);
        Assert.Contains("Theo thư mục", html);
    }

    [Fact]
    public void WpfUi_ConnectionSettingsView_And_SelectProfilesItem_HandlePerFolderRetention()
    {
        Exception? threadEx = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null)
                {
                    var app = new App();
                    app.InitializeComponent();
                }

                var settings = new FtpSettings
                {
                    SelectedProfileName = "UCHIDA",
                    Host = "ftp.fujinet.net",
                    Port = 6021,
                    Username = "uchida",
                    RetentionDays = 14,
                    RemotePaths = new List<string> { "/FJNtoUCD", "/UCDtoFJN" },
                    RemotePathRetentionDays = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["/FJNtoUCD"] = 14,
                        ["/UCDtoFJN"] = 7
                    }
                };

                var view = new ConnectionSettingsView();
                view.Initialize(settings, new ConfigService(), new FtpCleanupService(new AppLogger()), new AppLogger());

                Assert.Equal(2, view.RemotePathItems.Count);
                var ucdRow = view.RemotePathItems.First(r => r.Path == "/UCDtoFJN");
                var fjnRow = view.RemotePathItems.First(r => r.Path == "/FJNtoUCD");
                Assert.Equal(7, ucdRow.RetentionDays);
                Assert.Equal(14, fjnRow.RetentionDays);

                // Edit retention days via UI model
                ucdRow.RetentionDaysText = "5";
                fjnRow.RetentionDaysText = "20";

                var readBack = view.ReadSettingsFromUi();
                Assert.Equal(5, readBack.RemotePathRetentionDays["/UCDtoFJN"]);
                Assert.Equal(20, readBack.RemotePathRetentionDays["/FJNtoUCD"]);

                // Verify SelectProfilesWindow item formatting
                var profile = FtpSiteProfile.FromSettings("UCHIDA", readBack);
                var selectionItem = new ProfileSelectionItem { Profile = profile };
                Assert.Contains("/UCDtoFJN (+5 ngày)", selectionItem.RemotePaths);
                Assert.Contains("/FJNtoUCD (+20 ngày)", selectionItem.RemotePaths);
                Assert.Equal("5–20 ngày", selectionItem.RetentionDaysText);
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(threadEx);
    }
}

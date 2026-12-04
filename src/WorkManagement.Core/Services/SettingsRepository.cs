using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Text.Json;
using WorkManagement.Data;
using WorkManagement.Helpers;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class SettingsRepository
{
    private readonly Func<DatabaseConnectionConfig> _configResolver;

    public SettingsRepository(DatabaseConnectionConfig config)
        : this(() => config)
    {
    }

    public SettingsRepository(DatabaseConnectionConfigService configService)
        : this(configService.Load)
    {
    }

    public SettingsRepository(Func<DatabaseConnectionConfig> configResolver)
    {
        _configResolver = configResolver ?? throw new ArgumentNullException(nameof(configResolver));
    }

    public bool HasAppSettings()
    {
        try
        {
            var config = _configResolver();
            using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(1) FROM AppSettings WHERE Id = 1";
            long count = Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
            return count > 0;
        }
        catch
        {
            return false;
        }
    }

    public FtpSettings Load()
    {
        var config = _configResolver();
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        var settings = new FtpSettings();

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT
                    SelectedProfileName, SelectedScanProfileNamesJson, Host, Port, EncryptionMode,
                    Username, Password, UseProxy, ProxyHost, ProxyPort, ProxyUser, ProxyPassword,
                    RemotePathsJson, RetentionDays, ExcludePatterns, IncludeExtensions, MinFileSizeMb,
                    EnableBackup, LocalBackupPath, ProjectBackupPath, LastDownloadDirectory, LogFolderPath,
                    IsDarkTheme, ThemeName, MinimizeToTrayOnClose,
                    SmtpHost, SmtpPort, SmtpEnableSsl, SmtpUser, SmtpPassword, SenderEmail,
                    RecipientEmailsJson, AutoSendEmailOnPreview,
                    AiIsEnabled, AiBaseUrl, AiApiKey, AiModelName, AiTimeoutSeconds, AiBypassProxy, AiTemperature,
                    RemotePathRetentionsJson
                FROM AppSettings
                WHERE Id = 1
                """;

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                settings.SelectedProfileName = reader.GetSafeString(0, "Default");
                settings.SelectedScanProfileNames = DeserializeStringList(reader.GetSafeString(1));
                settings.Host = reader.GetSafeString(2);
                settings.Port = reader.GetSafeInt32(3, 6021);
                settings.EncryptionMode = reader.GetSafeString(4, "Implicit");
                settings.Username = reader.GetSafeString(5);
                settings.Password = SecretProtector.Unprotect(reader.GetSafeString(6), config.SharedEncryptionMasterKey);
                settings.UseProxy = reader.GetSafeBool(7, true);
                settings.ProxyHost = reader.GetSafeString(8);
                settings.ProxyPort = reader.GetSafeInt32(9, 8080);
                settings.ProxyUser = reader.GetSafeString(10);
                settings.ProxyPassword = SecretProtector.Unprotect(reader.GetSafeString(11), config.SharedEncryptionMasterKey);
                settings.RemotePaths = DeserializeStringList(reader.GetSafeString(12));
                settings.RetentionDays = reader.GetSafeInt32(13, 1);
                settings.ExcludePatterns = reader.GetSafeString(14);
                settings.IncludeExtensions = reader.GetSafeString(15);
                settings.MinFileSizeMb = reader.GetSafeDouble(16);
                settings.EnableBackup = reader.GetSafeBool(17, true);
                settings.LocalBackupPath = reader.GetSafeString(18);
                settings.ProjectBackupPath = reader.GetSafeString(19);
                settings.LastDownloadDirectory = reader.GetNullableString(20);
                settings.LogFolderPath = reader.GetSafeString(21);
                settings.IsDarkTheme = reader.GetSafeBool(22);
                settings.ThemeName = reader.GetSafeString(23);
                settings.MinimizeToTrayOnClose = reader.GetSafeBool(24, true);
                settings.SmtpHost = reader.GetSafeString(25);
                settings.SmtpPort = reader.GetSafeInt32(26, 25);
                settings.SmtpEnableSsl = reader.GetSafeBool(27);
                settings.SmtpUser = reader.GetSafeString(28);
                settings.SmtpPassword = SecretProtector.Unprotect(reader.GetSafeString(29), config.SharedEncryptionMasterKey);
                settings.SenderEmail = reader.GetSafeString(30);
                settings.RecipientEmails = DeserializeStringList(reader.GetSafeString(31));
                settings.AutoSendEmailOnPreview = reader.GetSafeBool(32);

                settings.Ai = new AiSettings
                {
                    IsEnabled = reader.GetSafeBool(33),
                    BaseUrl = reader.GetSafeString(34),
                    ApiKey = SecretProtector.Unprotect(reader.GetSafeString(35), config.SharedEncryptionMasterKey),
                    ModelName = reader.GetSafeString(36),
                    TimeoutSeconds = reader.GetSafeInt32(37, 60),
                    BypassProxy = reader.GetSafeBool(38, true),
                    Temperature = reader.GetSafeDouble(39, 0.1)
                };
                settings.RemotePathRetentionDays = DeserializeRetentionMap(reader.GetSafeString(40));
            }
        }

        settings.Profiles = new List<FtpSiteProfile>();
        using (var profCmd = conn.CreateCommand())
        {
            profCmd.CommandText = """
                SELECT
                    Name, Host, Port, EncryptionMode, Username, Password,
                    UseProxy, ProxyHost, ProxyPort, ProxyUser, ProxyPassword,
                    RemotePathsJson, RetentionDays, ExcludePatterns, IncludeExtensions, MinFileSizeMb,
                    EnableBackup, LocalBackupPath,
                    SmtpHost, SmtpPort, SmtpEnableSsl, SmtpUser, SmtpPassword, SenderEmail,
                    RecipientEmailsJson, AutoSendEmailOnPreview,
                    RemotePathRetentionsJson
                FROM FtpProfiles
                ORDER BY SortOrder ASC, Name ASC
                """;

            using var reader = profCmd.ExecuteReader();
            while (reader.Read())
            {
                settings.Profiles.Add(new FtpSiteProfile
                {
                    Name = reader.GetSafeString(0, "Default"),
                    Host = reader.GetSafeString(1),
                    Port = reader.GetSafeInt32(2, 6021),
                    EncryptionMode = reader.GetSafeString(3, "Implicit"),
                    Username = reader.GetSafeString(4),
                    Password = SecretProtector.Unprotect(reader.GetSafeString(5), config.SharedEncryptionMasterKey),
                    UseProxy = reader.GetSafeBool(6, true),
                    ProxyHost = reader.GetSafeString(7),
                    ProxyPort = reader.GetSafeInt32(8, 8080),
                    ProxyUser = reader.GetSafeString(9),
                    ProxyPassword = SecretProtector.Unprotect(reader.GetSafeString(10), config.SharedEncryptionMasterKey),
                    RemotePaths = DeserializeStringList(reader.GetSafeString(11)),
                    RetentionDays = reader.GetSafeInt32(12, 1),
                    ExcludePatterns = reader.GetSafeString(13),
                    IncludeExtensions = reader.GetSafeString(14),
                    MinFileSizeMb = reader.GetSafeDouble(15),
                    EnableBackup = reader.GetSafeBool(16, true),
                    LocalBackupPath = reader.GetSafeString(17),
                    SmtpHost = reader.GetSafeString(18),
                    SmtpPort = reader.GetSafeInt32(19, 25),
                    SmtpEnableSsl = reader.GetSafeBool(20),
                    SmtpUser = reader.GetSafeString(21),
                    SmtpPassword = SecretProtector.Unprotect(reader.GetSafeString(22), config.SharedEncryptionMasterKey),
                    SenderEmail = reader.GetSafeString(23),
                    RecipientEmails = DeserializeStringList(reader.GetSafeString(24)),
                    AutoSendEmailOnPreview = reader.GetSafeBool(25),
                    RemotePathRetentionDays = DeserializeRetentionMap(reader.GetSafeString(26))
                });
            }
        }

        return settings;
    }

    public void Save(FtpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        UpsertAppSettings(conn, tx, dialect, config, settings);

        using (var delCmd = conn.CreateCommand())
        {
            delCmd.Transaction = tx;
            delCmd.CommandText = "DELETE FROM FtpProfiles";
            delCmd.ExecuteNonQuery();
        }

        if (settings.Profiles != null)
        {
            for (int i = 0; i < settings.Profiles.Count; i++)
            {
                InsertProfile(conn, tx, dialect, config, settings.Profiles[i], i);
            }
        }

        tx.Commit();
    }

    private static void UpsertAppSettings(
        DbConnection conn,
        DbTransaction tx,
        IDbDialect dialect,
        DatabaseConnectionConfig config,
        FtpSettings s)
    {
        using var upd = conn.CreateCommand();
        upd.Transaction = tx;
        upd.CommandText = $"""
            UPDATE AppSettings SET
                SelectedProfileName = {dialect.FormatParam("SelectedProfileName")},
                SelectedScanProfileNamesJson = {dialect.FormatParam("SelectedScanProfileNamesJson")},
                Host = {dialect.FormatParam("Host")},
                Port = {dialect.FormatParam("Port")},
                EncryptionMode = {dialect.FormatParam("EncryptionMode")},
                Username = {dialect.FormatParam("Username")},
                Password = {dialect.FormatParam("Password")},
                UseProxy = {dialect.FormatParam("UseProxy")},
                ProxyHost = {dialect.FormatParam("ProxyHost")},
                ProxyPort = {dialect.FormatParam("ProxyPort")},
                ProxyUser = {dialect.FormatParam("ProxyUser")},
                ProxyPassword = {dialect.FormatParam("ProxyPassword")},
                RemotePathsJson = {dialect.FormatParam("RemotePathsJson")},
                RemotePathRetentionsJson = {dialect.FormatParam("RemotePathRetentionsJson")},
                RetentionDays = {dialect.FormatParam("RetentionDays")},
                ExcludePatterns = {dialect.FormatParam("ExcludePatterns")},
                IncludeExtensions = {dialect.FormatParam("IncludeExtensions")},
                MinFileSizeMb = {dialect.FormatParam("MinFileSizeMb")},
                EnableBackup = {dialect.FormatParam("EnableBackup")},
                LocalBackupPath = {dialect.FormatParam("LocalBackupPath")},
                ProjectBackupPath = {dialect.FormatParam("ProjectBackupPath")},
                LastDownloadDirectory = {dialect.FormatParam("LastDownloadDirectory")},
                LogFolderPath = {dialect.FormatParam("LogFolderPath")},
                IsDarkTheme = {dialect.FormatParam("IsDarkTheme")},
                ThemeName = {dialect.FormatParam("ThemeName")},
                MinimizeToTrayOnClose = {dialect.FormatParam("MinimizeToTrayOnClose")},
                SmtpHost = {dialect.FormatParam("SmtpHost")},
                SmtpPort = {dialect.FormatParam("SmtpPort")},
                SmtpEnableSsl = {dialect.FormatParam("SmtpEnableSsl")},
                SmtpUser = {dialect.FormatParam("SmtpUser")},
                SmtpPassword = {dialect.FormatParam("SmtpPassword")},
                SenderEmail = {dialect.FormatParam("SenderEmail")},
                RecipientEmailsJson = {dialect.FormatParam("RecipientEmailsJson")},
                AutoSendEmailOnPreview = {dialect.FormatParam("AutoSendEmailOnPreview")},
                AiIsEnabled = {dialect.FormatParam("AiIsEnabled")},
                AiBaseUrl = {dialect.FormatParam("AiBaseUrl")},
                AiApiKey = {dialect.FormatParam("AiApiKey")},
                AiModelName = {dialect.FormatParam("AiModelName")},
                AiTimeoutSeconds = {dialect.FormatParam("AiTimeoutSeconds")},
                AiBypassProxy = {dialect.FormatParam("AiBypassProxy")},
                AiTemperature = {dialect.FormatParam("AiTemperature")}
            WHERE Id = 1
            """;
        BindAppSettingsParams(upd, dialect, config, s);

        if (upd.ExecuteNonQuery() == 0)
        {
            using var ins = conn.CreateCommand();
            ins.Transaction = tx;
            ins.CommandText = $"""
                INSERT INTO AppSettings (
                    Id, SelectedProfileName, SelectedScanProfileNamesJson, Host, Port, EncryptionMode,
                    Username, Password, UseProxy, ProxyHost, ProxyPort, ProxyUser, ProxyPassword,
                    RemotePathsJson, RemotePathRetentionsJson, RetentionDays, ExcludePatterns, IncludeExtensions, MinFileSizeMb,
                    EnableBackup, LocalBackupPath, ProjectBackupPath, LastDownloadDirectory, LogFolderPath,
                    IsDarkTheme, ThemeName, MinimizeToTrayOnClose,
                    SmtpHost, SmtpPort, SmtpEnableSsl, SmtpUser, SmtpPassword, SenderEmail,
                    RecipientEmailsJson, AutoSendEmailOnPreview,
                    AiIsEnabled, AiBaseUrl, AiApiKey, AiModelName, AiTimeoutSeconds, AiBypassProxy, AiTemperature
                ) VALUES (
                    1,
                    {dialect.FormatParam("SelectedProfileName")}, {dialect.FormatParam("SelectedScanProfileNamesJson")},
                    {dialect.FormatParam("Host")}, {dialect.FormatParam("Port")}, {dialect.FormatParam("EncryptionMode")},
                    {dialect.FormatParam("Username")}, {dialect.FormatParam("Password")}, {dialect.FormatParam("UseProxy")},
                    {dialect.FormatParam("ProxyHost")}, {dialect.FormatParam("ProxyPort")}, {dialect.FormatParam("ProxyUser")},
                    {dialect.FormatParam("ProxyPassword")}, {dialect.FormatParam("RemotePathsJson")}, {dialect.FormatParam("RemotePathRetentionsJson")}, {dialect.FormatParam("RetentionDays")},
                    {dialect.FormatParam("ExcludePatterns")}, {dialect.FormatParam("IncludeExtensions")}, {dialect.FormatParam("MinFileSizeMb")},
                    {dialect.FormatParam("EnableBackup")}, {dialect.FormatParam("LocalBackupPath")}, {dialect.FormatParam("ProjectBackupPath")},
                    {dialect.FormatParam("LastDownloadDirectory")}, {dialect.FormatParam("LogFolderPath")},
                    {dialect.FormatParam("IsDarkTheme")}, {dialect.FormatParam("ThemeName")}, {dialect.FormatParam("MinimizeToTrayOnClose")},
                    {dialect.FormatParam("SmtpHost")}, {dialect.FormatParam("SmtpPort")}, {dialect.FormatParam("SmtpEnableSsl")},
                    {dialect.FormatParam("SmtpUser")}, {dialect.FormatParam("SmtpPassword")}, {dialect.FormatParam("SenderEmail")},
                    {dialect.FormatParam("RecipientEmailsJson")}, {dialect.FormatParam("AutoSendEmailOnPreview")},
                    {dialect.FormatParam("AiIsEnabled")}, {dialect.FormatParam("AiBaseUrl")}, {dialect.FormatParam("AiApiKey")},
                    {dialect.FormatParam("AiModelName")}, {dialect.FormatParam("AiTimeoutSeconds")}, {dialect.FormatParam("AiBypassProxy")},
                    {dialect.FormatParam("AiTemperature")}
                )
                """;
            BindAppSettingsParams(ins, dialect, config, s);
            ins.ExecuteNonQuery();
        }
    }

    private static void BindAppSettingsParams(DbCommand cmd, IDbDialect dialect, DatabaseConnectionConfig config, FtpSettings s)
    {
        cmd.AddParam(dialect, "SelectedProfileName", s.SelectedProfileName ?? "Default");
        cmd.AddParam(dialect, "SelectedScanProfileNamesJson", SerializeStringList(s.SelectedScanProfileNames));
        cmd.AddParam(dialect, "Host", s.Host ?? string.Empty);
        cmd.AddParam(dialect, "Port", s.Port);
        cmd.AddParam(dialect, "EncryptionMode", s.EncryptionMode ?? "Implicit");
        cmd.AddParam(dialect, "Username", s.Username ?? string.Empty);
        cmd.AddParam(dialect, "Password", ProjectRepository.ProtectSecret(s.Password, config));
        cmd.AddParam(dialect, "UseProxy", s.UseProxy ? 1 : 0);
        cmd.AddParam(dialect, "ProxyHost", s.ProxyHost ?? string.Empty);
        cmd.AddParam(dialect, "ProxyPort", s.ProxyPort);
        cmd.AddParam(dialect, "ProxyUser", s.ProxyUser ?? string.Empty);
        cmd.AddParam(dialect, "ProxyPassword", ProjectRepository.ProtectSecret(s.ProxyPassword, config));
        cmd.AddParam(dialect, "RemotePathsJson", SerializeStringList(s.RemotePaths));
        cmd.AddParam(dialect, "RemotePathRetentionsJson", SerializeRetentionMap(s.RemotePathRetentionDays));
        cmd.AddParam(dialect, "RetentionDays", s.RetentionDays);
        cmd.AddParam(dialect, "ExcludePatterns", s.ExcludePatterns ?? string.Empty);
        cmd.AddParam(dialect, "IncludeExtensions", s.IncludeExtensions ?? string.Empty);
        cmd.AddParam(dialect, "MinFileSizeMb", s.MinFileSizeMb);
        cmd.AddParam(dialect, "EnableBackup", s.EnableBackup ? 1 : 0);
        cmd.AddParam(dialect, "LocalBackupPath", s.LocalBackupPath ?? string.Empty);
        cmd.AddParam(dialect, "ProjectBackupPath", s.ProjectBackupPath ?? string.Empty);
        cmd.AddParam(dialect, "LastDownloadDirectory", s.LastDownloadDirectory);
        cmd.AddParam(dialect, "LogFolderPath", s.LogFolderPath ?? string.Empty);
        cmd.AddParam(dialect, "IsDarkTheme", s.IsDarkTheme ? 1 : 0);
        cmd.AddParam(dialect, "ThemeName", s.ThemeName ?? string.Empty);
        cmd.AddParam(dialect, "MinimizeToTrayOnClose", s.MinimizeToTrayOnClose ? 1 : 0);
        cmd.AddParam(dialect, "SmtpHost", s.SmtpHost ?? string.Empty);
        cmd.AddParam(dialect, "SmtpPort", s.SmtpPort);
        cmd.AddParam(dialect, "SmtpEnableSsl", s.SmtpEnableSsl ? 1 : 0);
        cmd.AddParam(dialect, "SmtpUser", s.SmtpUser ?? string.Empty);
        cmd.AddParam(dialect, "SmtpPassword", ProjectRepository.ProtectSecret(s.SmtpPassword, config));
        cmd.AddParam(dialect, "SenderEmail", s.SenderEmail ?? string.Empty);
        cmd.AddParam(dialect, "RecipientEmailsJson", SerializeStringList(s.RecipientEmails));
        cmd.AddParam(dialect, "AutoSendEmailOnPreview", s.AutoSendEmailOnPreview ? 1 : 0);

        var ai = s.Ai ?? new AiSettings();
        cmd.AddParam(dialect, "AiIsEnabled", ai.IsEnabled ? 1 : 0);
        cmd.AddParam(dialect, "AiBaseUrl", ai.BaseUrl ?? string.Empty);
        cmd.AddParam(dialect, "AiApiKey", ProjectRepository.ProtectSecret(ai.ApiKey, config));
        cmd.AddParam(dialect, "AiModelName", ai.ModelName ?? string.Empty);
        cmd.AddParam(dialect, "AiTimeoutSeconds", ai.TimeoutSeconds);
        cmd.AddParam(dialect, "AiBypassProxy", ai.BypassProxy ? 1 : 0);
        cmd.AddParam(dialect, "AiTemperature", ai.Temperature);
    }

    private static void InsertProfile(
        DbConnection conn,
        DbTransaction tx,
        IDbDialect dialect,
        DatabaseConnectionConfig config,
        FtpSiteProfile p,
        int sortOrder)
    {
        using var ins = conn.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = $"""
            INSERT INTO FtpProfiles (
                Name, SortOrder, Host, Port, EncryptionMode, Username, Password,
                UseProxy, ProxyHost, ProxyPort, ProxyUser, ProxyPassword,
                RemotePathsJson, RemotePathRetentionsJson, RetentionDays, ExcludePatterns, IncludeExtensions, MinFileSizeMb,
                EnableBackup, LocalBackupPath,
                SmtpHost, SmtpPort, SmtpEnableSsl, SmtpUser, SmtpPassword, SenderEmail,
                RecipientEmailsJson, AutoSendEmailOnPreview
            ) VALUES (
                {dialect.FormatParam("Name")}, {dialect.FormatParam("SortOrder")}, {dialect.FormatParam("Host")},
                {dialect.FormatParam("Port")}, {dialect.FormatParam("EncryptionMode")}, {dialect.FormatParam("Username")},
                {dialect.FormatParam("Password")}, {dialect.FormatParam("UseProxy")}, {dialect.FormatParam("ProxyHost")},
                {dialect.FormatParam("ProxyPort")}, {dialect.FormatParam("ProxyUser")}, {dialect.FormatParam("ProxyPassword")},
                {dialect.FormatParam("RemotePathsJson")}, {dialect.FormatParam("RemotePathRetentionsJson")}, {dialect.FormatParam("RetentionDays")}, {dialect.FormatParam("ExcludePatterns")},
                {dialect.FormatParam("IncludeExtensions")}, {dialect.FormatParam("MinFileSizeMb")}, {dialect.FormatParam("EnableBackup")},
                {dialect.FormatParam("LocalBackupPath")}, {dialect.FormatParam("SmtpHost")}, {dialect.FormatParam("SmtpPort")},
                {dialect.FormatParam("SmtpEnableSsl")}, {dialect.FormatParam("SmtpUser")}, {dialect.FormatParam("SmtpPassword")},
                {dialect.FormatParam("SenderEmail")}, {dialect.FormatParam("RecipientEmailsJson")}, {dialect.FormatParam("AutoSendEmailOnPreview")}
            )
            """;

        ins.AddParam(dialect, "Name", p.Name ?? "Default");
        ins.AddParam(dialect, "SortOrder", sortOrder);
        ins.AddParam(dialect, "Host", p.Host ?? string.Empty);
        ins.AddParam(dialect, "Port", p.Port);
        ins.AddParam(dialect, "EncryptionMode", p.EncryptionMode ?? "Implicit");
        ins.AddParam(dialect, "Username", p.Username ?? string.Empty);
        ins.AddParam(dialect, "Password", ProjectRepository.ProtectSecret(p.Password, config));
        ins.AddParam(dialect, "UseProxy", p.UseProxy ? 1 : 0);
        ins.AddParam(dialect, "ProxyHost", p.ProxyHost ?? string.Empty);
        ins.AddParam(dialect, "ProxyPort", p.ProxyPort);
        ins.AddParam(dialect, "ProxyUser", p.ProxyUser ?? string.Empty);
        ins.AddParam(dialect, "ProxyPassword", ProjectRepository.ProtectSecret(p.ProxyPassword, config));
        ins.AddParam(dialect, "RemotePathsJson", SerializeStringList(p.RemotePaths));
        ins.AddParam(dialect, "RemotePathRetentionsJson", SerializeRetentionMap(p.RemotePathRetentionDays));
        ins.AddParam(dialect, "RetentionDays", p.RetentionDays);
        ins.AddParam(dialect, "ExcludePatterns", p.ExcludePatterns ?? string.Empty);
        ins.AddParam(dialect, "IncludeExtensions", p.IncludeExtensions ?? string.Empty);
        ins.AddParam(dialect, "MinFileSizeMb", p.MinFileSizeMb);
        ins.AddParam(dialect, "EnableBackup", p.EnableBackup ? 1 : 0);
        ins.AddParam(dialect, "LocalBackupPath", p.LocalBackupPath ?? string.Empty);
        ins.AddParam(dialect, "SmtpHost", p.SmtpHost ?? string.Empty);
        ins.AddParam(dialect, "SmtpPort", p.SmtpPort);
        ins.AddParam(dialect, "SmtpEnableSsl", p.SmtpEnableSsl ? 1 : 0);
        ins.AddParam(dialect, "SmtpUser", p.SmtpUser ?? string.Empty);
        ins.AddParam(dialect, "SmtpPassword", ProjectRepository.ProtectSecret(p.SmtpPassword, config));
        ins.AddParam(dialect, "SenderEmail", p.SenderEmail ?? string.Empty);
        ins.AddParam(dialect, "RecipientEmailsJson", SerializeStringList(p.RecipientEmails));
        ins.AddParam(dialect, "AutoSendEmailOnPreview", p.AutoSendEmailOnPreview ? 1 : 0);
        ins.ExecuteNonQuery();
    }

    private static string SerializeStringList(List<string>? list) =>
        JsonSerializer.Serialize(list ?? new List<string>());

    private static List<string> DeserializeStringList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch
        {
            return new List<string>();
        }
    }

    private static string SerializeRetentionMap(Dictionary<string, int>? map) =>
        JsonSerializer.Serialize(RemotePathRetentionHelper.NormalizeRetentionMap(map));

    private static Dictionary<string, int> DeserializeRetentionMap(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, int>>(json);
            return RemotePathRetentionHelper.NormalizeRetentionMap(raw);
        }
        catch
        {
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        }
    }
}

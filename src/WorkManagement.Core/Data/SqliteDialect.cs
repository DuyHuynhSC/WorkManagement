using System.Collections.Generic;
using WorkManagement.Models;

namespace WorkManagement.Data;

public sealed class SqliteDialect : IDbDialect
{
    public DatabaseProviderType Provider => DatabaseProviderType.Sqlite;
    public string ParameterPrefix => "$";
    public string FormatParam(string name) => "$" + name;
    public string GetServerVersionQuery() => "SELECT sqlite_version();";

    public IReadOnlyList<string> GetCreateSchemaStatements() => new[]
    {
        """
        CREATE TABLE IF NOT EXISTS AppSettings (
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
            RemotePathRetentionsJson TEXT NOT NULL DEFAULT '{}',
            RetentionDays INTEGER NOT NULL DEFAULT 1,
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
        """,
        """
        CREATE TABLE IF NOT EXISTS FtpProfiles (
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
            RemotePathRetentionsJson TEXT NOT NULL DEFAULT '{}',
            RetentionDays INTEGER NOT NULL DEFAULT 1,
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
        """,
        """
        CREATE TABLE IF NOT EXISTS ProjectCleanupSettings (
            Id INTEGER PRIMARY KEY CHECK (Id = 1),
            BackupRootDirectory TEXT NOT NULL DEFAULT '',
            EnableBackupFolder INTEGER NOT NULL DEFAULT 1,
            EnableBackupDatabase INTEGER NOT NULL DEFAULT 1,
            EnableDeleteFolder INTEGER NOT NULL DEFAULT 1,
            EnableDeleteUsers INTEGER NOT NULL DEFAULT 1,
            EnableDeleteTablespace INTEGER NOT NULL DEFAULT 1,
            DefaultDbaUser TEXT NOT NULL DEFAULT 'SYSTEM'
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS Projects (
            Id TEXT NOT NULL,
            IsDeleted INTEGER NOT NULL DEFAULT 0,
            SortOrder INTEGER NOT NULL DEFAULT 0,
            No TEXT NOT NULL DEFAULT '',
            ProjectName TEXT NOT NULL DEFAULT '',
            Description TEXT NOT NULL DEFAULT '',
            SourceFolder TEXT NOT NULL DEFAULT '',
            TnsName TEXT NOT NULL DEFAULT '',
            HostServer TEXT NOT NULL DEFAULT '',
            ServiceName TEXT NOT NULL DEFAULT 'ORCL',
            Port TEXT NOT NULL DEFAULT '1521',
            DbUsers TEXT NOT NULL DEFAULT '',
            Tablespace TEXT NOT NULL DEFAULT '',
            DbaUsername TEXT NOT NULL DEFAULT 'SYSTEM',
            DbaPassword TEXT NOT NULL DEFAULT '',
            Notes TEXT NOT NULL DEFAULT '',
            PersonInCharge TEXT NOT NULL DEFAULT '',
            Notes2 TEXT NOT NULL DEFAULT '',
            PRIMARY KEY (Id, IsDeleted)
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS VirtualMachines (
            Id TEXT PRIMARY KEY,
            SortOrder INTEGER NOT NULL DEFAULT 0,
            No TEXT NOT NULL DEFAULT '',
            Ip TEXT NOT NULL DEFAULT '',
            MachineName TEXT NOT NULL DEFAULT '',
            DomainOrWorkgroup TEXT NOT NULL DEFAULT '',
            Os TEXT NOT NULL DEFAULT '',
            Username TEXT NOT NULL DEFAULT '',
            Password TEXT NOT NULL DEFAULT '',
            Tns TEXT NOT NULL DEFAULT '',
            DatabaseName TEXT NOT NULL DEFAULT '',
            OracleVersion TEXT NOT NULL DEFAULT '',
            Tester TEXT NOT NULL DEFAULT '',
            Notes TEXT NOT NULL DEFAULT '',
            ExpirationDate TEXT NOT NULL DEFAULT 'Vô hạn',
            DbaUser TEXT NOT NULL DEFAULT '',
            DbaPassword TEXT NOT NULL DEFAULT '',
            IsFavorite INTEGER NOT NULL DEFAULT 0,
            IsPasswordMasked INTEGER NOT NULL DEFAULT 1
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS Members (
            Id TEXT PRIMARY KEY,
            Username TEXT NOT NULL UNIQUE COLLATE NOCASE,
            DisplayName TEXT NOT NULL DEFAULT '',
            Email TEXT NOT NULL DEFAULT '',
            PasswordHash TEXT NOT NULL DEFAULT '',
            Role INTEGER NOT NULL DEFAULT 0,
            CanViewSecrets INTEGER NOT NULL DEFAULT 0,
            IsActive INTEGER NOT NULL DEFAULT 1,
            CreatedAt TEXT NOT NULL DEFAULT '',
            LastLoginAt TEXT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS AuditLogs (
            Id TEXT PRIMARY KEY,
            MemberId TEXT NOT NULL DEFAULT '',
            Username TEXT NOT NULL DEFAULT '',
            Action TEXT NOT NULL DEFAULT '',
            EntityType TEXT NOT NULL DEFAULT '',
            EntityId TEXT NOT NULL DEFAULT '',
            Summary TEXT NOT NULL DEFAULT '',
            IpAddress TEXT NOT NULL DEFAULT '',
            CreatedAt TEXT NOT NULL DEFAULT ''
        );
        CREATE INDEX IF NOT EXISTS IX_AuditLogs_CreatedAt ON AuditLogs (CreatedAt DESC);
        """
    };
}

using System.Collections.Generic;
using WorkManagement.Models;

namespace WorkManagement.Data;

public sealed class SqlServerDialect : IDbDialect
{
    public DatabaseProviderType Provider => DatabaseProviderType.SqlServer;
    public string ParameterPrefix => "@";
    public string FormatParam(string name) => "@" + name;
    public string GetServerVersionQuery() => "SELECT @@VERSION";

    public IReadOnlyList<string> GetCreateSchemaStatements() => new[]
    {
        """
        IF OBJECT_ID(N'AppSettings', N'U') IS NULL
        CREATE TABLE AppSettings (
            Id INT PRIMARY KEY,
            SelectedProfileName NVARCHAR(200) NULL,
            SelectedScanProfileNamesJson NVARCHAR(MAX) NULL,
            Host NVARCHAR(255) NULL,
            Port INT NOT NULL DEFAULT 6021,
            EncryptionMode NVARCHAR(50) NULL,
            Username NVARCHAR(200) NULL,
            Password NVARCHAR(1000) NULL,
            UseProxy BIT NOT NULL DEFAULT 1,
            ProxyHost NVARCHAR(255) NULL,
            ProxyPort INT NOT NULL DEFAULT 8080,
            ProxyUser NVARCHAR(200) NULL,
            ProxyPassword NVARCHAR(1000) NULL,
            RemotePathsJson NVARCHAR(MAX) NULL,
            RemotePathRetentionsJson NVARCHAR(MAX) NULL,
            RetentionDays INT NOT NULL DEFAULT 1,
            ExcludePatterns NVARCHAR(1000) NULL,
            IncludeExtensions NVARCHAR(1000) NULL,
            MinFileSizeMb FLOAT NOT NULL DEFAULT 0,
            EnableBackup BIT NOT NULL DEFAULT 1,
            LocalBackupPath NVARCHAR(1000) NULL,
            ProjectBackupPath NVARCHAR(1000) NULL,
            LastDownloadDirectory NVARCHAR(1000) NULL,
            LogFolderPath NVARCHAR(1000) NULL,
            IsDarkTheme BIT NOT NULL DEFAULT 0,
            ThemeName NVARCHAR(100) NULL,
            MinimizeToTrayOnClose BIT NOT NULL DEFAULT 1,
            SmtpHost NVARCHAR(255) NULL,
            SmtpPort INT NOT NULL DEFAULT 25,
            SmtpEnableSsl BIT NOT NULL DEFAULT 0,
            SmtpUser NVARCHAR(200) NULL,
            SmtpPassword NVARCHAR(1000) NULL,
            SenderEmail NVARCHAR(255) NULL,
            RecipientEmailsJson NVARCHAR(MAX) NULL,
            AutoSendEmailOnPreview BIT NOT NULL DEFAULT 0,
            AiIsEnabled BIT NOT NULL DEFAULT 0,
            AiBaseUrl NVARCHAR(500) NULL,
            AiApiKey NVARCHAR(1000) NULL,
            AiModelName NVARCHAR(200) NULL,
            AiTimeoutSeconds INT NOT NULL DEFAULT 60,
            AiBypassProxy BIT NOT NULL DEFAULT 1,
            AiTemperature FLOAT NOT NULL DEFAULT 0.1
        );
        """,
        """
        IF OBJECT_ID(N'FtpProfiles', N'U') IS NULL
        CREATE TABLE FtpProfiles (
            Name NVARCHAR(200) PRIMARY KEY,
            SortOrder INT NOT NULL DEFAULT 0,
            Host NVARCHAR(255) NULL,
            Port INT NOT NULL DEFAULT 6021,
            EncryptionMode NVARCHAR(50) NULL,
            Username NVARCHAR(200) NULL,
            Password NVARCHAR(1000) NULL,
            UseProxy BIT NOT NULL DEFAULT 1,
            ProxyHost NVARCHAR(255) NULL,
            ProxyPort INT NOT NULL DEFAULT 8080,
            ProxyUser NVARCHAR(200) NULL,
            ProxyPassword NVARCHAR(1000) NULL,
            RemotePathsJson NVARCHAR(MAX) NULL,
            RemotePathRetentionsJson NVARCHAR(MAX) NULL,
            RetentionDays INT NOT NULL DEFAULT 1,
            ExcludePatterns NVARCHAR(1000) NULL,
            IncludeExtensions NVARCHAR(1000) NULL,
            MinFileSizeMb FLOAT NOT NULL DEFAULT 0,
            EnableBackup BIT NOT NULL DEFAULT 1,
            LocalBackupPath NVARCHAR(1000) NULL,
            SmtpHost NVARCHAR(255) NULL,
            SmtpPort INT NOT NULL DEFAULT 25,
            SmtpEnableSsl BIT NOT NULL DEFAULT 0,
            SmtpUser NVARCHAR(200) NULL,
            SmtpPassword NVARCHAR(1000) NULL,
            SenderEmail NVARCHAR(255) NULL,
            RecipientEmailsJson NVARCHAR(MAX) NULL,
            AutoSendEmailOnPreview BIT NOT NULL DEFAULT 0
        );
        """,
        """
        IF OBJECT_ID(N'ProjectCleanupSettings', N'U') IS NULL
        CREATE TABLE ProjectCleanupSettings (
            Id INT PRIMARY KEY,
            BackupRootDirectory NVARCHAR(1000) NULL,
            EnableBackupFolder BIT NOT NULL DEFAULT 1,
            EnableBackupDatabase BIT NOT NULL DEFAULT 1,
            EnableDeleteFolder BIT NOT NULL DEFAULT 1,
            EnableDeleteUsers BIT NOT NULL DEFAULT 1,
            EnableDeleteTablespace BIT NOT NULL DEFAULT 1,
            DefaultDbaUser NVARCHAR(100) NULL
        );
        """,
        """
        IF OBJECT_ID(N'Projects', N'U') IS NULL
        CREATE TABLE Projects (
            Id NVARCHAR(64) NOT NULL,
            IsDeleted BIT NOT NULL DEFAULT 0,
            SortOrder INT NOT NULL DEFAULT 0,
            No NVARCHAR(50) NULL,
            ProjectName NVARCHAR(300) NULL,
            Description NVARCHAR(2000) NULL,
            SourceFolder NVARCHAR(1000) NULL,
            TnsName NVARCHAR(200) NULL,
            HostServer NVARCHAR(255) NULL,
            ServiceName NVARCHAR(200) NULL,
            Port NVARCHAR(20) NULL,
            DbUsers NVARCHAR(1000) NULL,
            Tablespace NVARCHAR(500) NULL,
            DbaUsername NVARCHAR(200) NULL,
            DbaPassword NVARCHAR(1000) NULL,
            Notes NVARCHAR(2000) NULL,
            PersonInCharge NVARCHAR(200) NULL,
            Notes2 NVARCHAR(2000) NULL,
            CONSTRAINT PK_Projects PRIMARY KEY (Id, IsDeleted)
        );
        """,
        """
        IF OBJECT_ID(N'VirtualMachines', N'U') IS NULL
        CREATE TABLE VirtualMachines (
            Id NVARCHAR(64) PRIMARY KEY,
            SortOrder INT NOT NULL DEFAULT 0,
            No NVARCHAR(50) NULL,
            Ip NVARCHAR(100) NULL,
            MachineName NVARCHAR(255) NULL,
            DomainOrWorkgroup NVARCHAR(200) NULL,
            Os NVARCHAR(200) NULL,
            Username NVARCHAR(200) NULL,
            Password NVARCHAR(1000) NULL,
            Tns NVARCHAR(500) NULL,
            DatabaseName NVARCHAR(200) NULL,
            OracleVersion NVARCHAR(100) NULL,
            Tester NVARCHAR(200) NULL,
            Notes NVARCHAR(2000) NULL,
            ExpirationDate NVARCHAR(100) NULL,
            DbaUser NVARCHAR(200) NULL,
            DbaPassword NVARCHAR(1000) NULL,
            IsFavorite BIT NOT NULL DEFAULT 0,
            IsPasswordMasked BIT NOT NULL DEFAULT 1
        );
        """,
        """
        IF OBJECT_ID(N'Members', N'U') IS NULL
        CREATE TABLE Members (
            Id NVARCHAR(64) PRIMARY KEY,
            Username NVARCHAR(100) NOT NULL UNIQUE,
            DisplayName NVARCHAR(200) NULL,
            Email NVARCHAR(255) NULL,
            PasswordHash NVARCHAR(500) NULL,
            Role INT NOT NULL DEFAULT 0,
            CanViewSecrets BIT NOT NULL DEFAULT 0,
            IsActive BIT NOT NULL DEFAULT 1,
            CreatedAt NVARCHAR(50) NULL,
            LastLoginAt NVARCHAR(50) NULL
        );
        """,
        """
        IF OBJECT_ID(N'AuditLogs', N'U') IS NULL
        CREATE TABLE AuditLogs (
            Id NVARCHAR(64) PRIMARY KEY,
            MemberId NVARCHAR(64) NULL,
            Username NVARCHAR(100) NULL,
            Action NVARCHAR(50) NULL,
            EntityType NVARCHAR(50) NULL,
            EntityId NVARCHAR(64) NULL,
            Summary NVARCHAR(2000) NULL,
            IpAddress NVARCHAR(64) NULL,
            CreatedAt NVARCHAR(50) NULL
        );
        """,
        """
        IF COL_LENGTH(N'AppSettings', N'RemotePathRetentionsJson') IS NULL
            ALTER TABLE AppSettings ADD RemotePathRetentionsJson NVARCHAR(MAX) NULL;
        """,
        """
        IF COL_LENGTH(N'FtpProfiles', N'RemotePathRetentionsJson') IS NULL
            ALTER TABLE FtpProfiles ADD RemotePathRetentionsJson NVARCHAR(MAX) NULL;
        """
    };
}

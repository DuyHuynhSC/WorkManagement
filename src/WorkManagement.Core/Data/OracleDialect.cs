using System.Collections.Generic;
using WorkManagement.Models;

namespace WorkManagement.Data;

public sealed class OracleDialect : IDbDialect
{
    public DatabaseProviderType Provider => DatabaseProviderType.Oracle;
    public string ParameterPrefix => ":";
    public string FormatParam(string name) => ":" + name;
    public string GetServerVersionQuery() => "SELECT BANNER FROM V$VERSION WHERE ROWNUM = 1";

    private static string WrapCreateTable(string ddl) =>
        $"""
        BEGIN
            EXECUTE IMMEDIATE q'[{ddl}]';
        EXCEPTION
            WHEN OTHERS THEN
                IF SQLCODE != -955 THEN RAISE; END IF;
        END;
        """;

    public IReadOnlyList<string> GetCreateSchemaStatements() => new[]
    {
        WrapCreateTable("""
            CREATE TABLE AppSettings (
                Id NUMBER(10) PRIMARY KEY,
                SelectedProfileName NVARCHAR2(200),
                SelectedScanProfileNamesJson NCLOB,
                Host NVARCHAR2(255),
                Port NUMBER(10) DEFAULT 6021,
                EncryptionMode NVARCHAR2(50),
                Username NVARCHAR2(200),
                Password NVARCHAR2(1000),
                UseProxy NUMBER(1) DEFAULT 1,
                ProxyHost NVARCHAR2(255),
                ProxyPort NUMBER(10) DEFAULT 8080,
                ProxyUser NVARCHAR2(200),
                ProxyPassword NVARCHAR2(1000),
                RemotePathsJson NCLOB,
                RemotePathRetentionsJson NCLOB,
                RetentionDays NUMBER(10) DEFAULT 1,
                ExcludePatterns NVARCHAR2(1000),
                IncludeExtensions NVARCHAR2(1000),
                MinFileSizeMb BINARY_DOUBLE DEFAULT 0,
                EnableBackup NUMBER(1) DEFAULT 1,
                LocalBackupPath NVARCHAR2(1000),
                ProjectBackupPath NVARCHAR2(1000),
                LastDownloadDirectory NVARCHAR2(1000),
                LogFolderPath NVARCHAR2(1000),
                IsDarkTheme NUMBER(1) DEFAULT 0,
                ThemeName NVARCHAR2(100),
                MinimizeToTrayOnClose NUMBER(1) DEFAULT 1,
                SmtpHost NVARCHAR2(255),
                SmtpPort NUMBER(10) DEFAULT 25,
                SmtpEnableSsl NUMBER(1) DEFAULT 0,
                SmtpUser NVARCHAR2(200),
                SmtpPassword NVARCHAR2(1000),
                SenderEmail NVARCHAR2(255),
                RecipientEmailsJson NCLOB,
                AutoSendEmailOnPreview NUMBER(1) DEFAULT 0,
                AiIsEnabled NUMBER(1) DEFAULT 0,
                AiBaseUrl NVARCHAR2(500),
                AiApiKey NVARCHAR2(1000),
                AiModelName NVARCHAR2(200),
                AiTimeoutSeconds NUMBER(10) DEFAULT 60,
                AiBypassProxy NUMBER(1) DEFAULT 1,
                AiTemperature BINARY_DOUBLE DEFAULT 0.1
            )
            """),
        WrapCreateTable("""
            CREATE TABLE FtpProfiles (
                Name NVARCHAR2(200) PRIMARY KEY,
                SortOrder NUMBER(10) DEFAULT 0,
                Host NVARCHAR2(255),
                Port NUMBER(10) DEFAULT 6021,
                EncryptionMode NVARCHAR2(50),
                Username NVARCHAR2(200),
                Password NVARCHAR2(1000),
                UseProxy NUMBER(1) DEFAULT 1,
                ProxyHost NVARCHAR2(255),
                ProxyPort NUMBER(10) DEFAULT 8080,
                ProxyUser NVARCHAR2(200),
                ProxyPassword NVARCHAR2(1000),
                RemotePathsJson NCLOB,
                RemotePathRetentionsJson NCLOB,
                RetentionDays NUMBER(10) DEFAULT 1,
                ExcludePatterns NVARCHAR2(1000),
                IncludeExtensions NVARCHAR2(1000),
                MinFileSizeMb BINARY_DOUBLE DEFAULT 0,
                EnableBackup NUMBER(1) DEFAULT 1,
                LocalBackupPath NVARCHAR2(1000),
                SmtpHost NVARCHAR2(255),
                SmtpPort NUMBER(10) DEFAULT 25,
                SmtpEnableSsl NUMBER(1) DEFAULT 0,
                SmtpUser NVARCHAR2(200),
                SmtpPassword NVARCHAR2(1000),
                SenderEmail NVARCHAR2(255),
                RecipientEmailsJson NCLOB,
                AutoSendEmailOnPreview NUMBER(1) DEFAULT 0
            )
            """),
        WrapCreateTable("""
            CREATE TABLE ProjectCleanupSettings (
                Id NUMBER(10) PRIMARY KEY,
                BackupRootDirectory NVARCHAR2(1000),
                EnableBackupFolder NUMBER(1) DEFAULT 1,
                EnableBackupDatabase NUMBER(1) DEFAULT 1,
                EnableDeleteFolder NUMBER(1) DEFAULT 1,
                EnableDeleteUsers NUMBER(1) DEFAULT 1,
                EnableDeleteTablespace NUMBER(1) DEFAULT 1,
                DefaultDbaUser NVARCHAR2(100)
            )
            """),
        WrapCreateTable("""
            CREATE TABLE Projects (
                Id NVARCHAR2(64) NOT NULL,
                IsDeleted NUMBER(1) DEFAULT 0 NOT NULL,
                SortOrder NUMBER(10) DEFAULT 0,
                No NVARCHAR2(50),
                ProjectName NVARCHAR2(300),
                Description NVARCHAR2(2000),
                SourceFolder NVARCHAR2(1000),
                TnsName NVARCHAR2(200),
                HostServer NVARCHAR2(255),
                ServiceName NVARCHAR2(200),
                Port NVARCHAR2(20),
                DbUsers NVARCHAR2(1000),
                Tablespace NVARCHAR2(500),
                DbaUsername NVARCHAR2(200),
                DbaPassword NVARCHAR2(1000),
                Notes NVARCHAR2(2000),
                PersonInCharge NVARCHAR2(200),
                Notes2 NVARCHAR2(2000),
                CONSTRAINT PK_Projects PRIMARY KEY (Id, IsDeleted)
            )
            """),
        WrapCreateTable("""
            CREATE TABLE VirtualMachines (
                Id NVARCHAR2(64) PRIMARY KEY,
                SortOrder NUMBER(10) DEFAULT 0,
                No NVARCHAR2(50),
                Ip NVARCHAR2(100),
                MachineName NVARCHAR2(255),
                DomainOrWorkgroup NVARCHAR2(200),
                Os NVARCHAR2(200),
                Username NVARCHAR2(200),
                Password NVARCHAR2(1000),
                Tns NVARCHAR2(500),
                DatabaseName NVARCHAR2(200),
                OracleVersion NVARCHAR2(100),
                Tester NVARCHAR2(200),
                Notes NVARCHAR2(2000),
                ExpirationDate NVARCHAR2(100),
                DbaUser NVARCHAR2(200),
                DbaPassword NVARCHAR2(1000),
                IsFavorite NUMBER(1) DEFAULT 0,
                IsPasswordMasked NUMBER(1) DEFAULT 1
            )
            """),
        WrapCreateTable("""
            CREATE TABLE Members (
                Id NVARCHAR2(64) PRIMARY KEY,
                Username NVARCHAR2(100) NOT NULL,
                DisplayName NVARCHAR2(200),
                Email NVARCHAR2(255),
                PasswordHash NVARCHAR2(500),
                Role NUMBER(10) DEFAULT 0,
                CanViewSecrets NUMBER(1) DEFAULT 0,
                IsActive NUMBER(1) DEFAULT 1,
                CreatedAt NVARCHAR2(50),
                LastLoginAt NVARCHAR2(50),
                CONSTRAINT UQ_Members_Username UNIQUE (Username)
            )
            """),
        WrapCreateTable("""
            CREATE TABLE AuditLogs (
                Id NVARCHAR2(64) PRIMARY KEY,
                MemberId NVARCHAR2(64),
                Username NVARCHAR2(100),
                Action NVARCHAR2(50),
                EntityType NVARCHAR2(50),
                EntityId NVARCHAR2(64),
                Summary NVARCHAR2(2000),
                IpAddress NVARCHAR2(64),
                CreatedAt NVARCHAR2(50)
            )
            """),
        """
        BEGIN
            EXECUTE IMMEDIATE 'ALTER TABLE AppSettings ADD (RemotePathRetentionsJson NCLOB)';
        EXCEPTION
            WHEN OTHERS THEN
                IF SQLCODE != -1430 THEN RAISE; END IF;
        END;
        """,
        """
        BEGIN
            EXECUTE IMMEDIATE 'ALTER TABLE FtpProfiles ADD (RemotePathRetentionsJson NCLOB)';
        EXCEPTION
            WHEN OTHERS THEN
                IF SQLCODE != -1430 THEN RAISE; END IF;
        END;
        """
    };
}

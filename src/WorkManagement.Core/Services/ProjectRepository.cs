using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using WorkManagement.Data;
using WorkManagement.Helpers;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class ProjectRepository
{
    private readonly Func<DatabaseConnectionConfig> _configResolver;

    public ProjectRepository(DatabaseConnectionConfig config)
        : this(() => config)
    {
    }

    public ProjectRepository(DatabaseConnectionConfigService configService)
        : this(configService.Load)
    {
    }

    public ProjectRepository(Func<DatabaseConnectionConfig> configResolver)
    {
        _configResolver = configResolver ?? throw new ArgumentNullException(nameof(configResolver));
    }

    public List<ProjectEntry> GetAll(bool isDeleted = false)
    {
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        var list = new List<ProjectEntry>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT
                Id, No, ProjectName, Description, SourceFolder, TnsName, HostServer,
                ServiceName, Port, DbUsers, Tablespace, DbaUsername, DbaPassword,
                Notes, PersonInCharge, Notes2
            FROM Projects
            WHERE IsDeleted = {dialect.FormatParam("IsDeleted")}
            ORDER BY SortOrder ASC
            """;
        cmd.AddParam(dialect, "IsDeleted", isDeleted ? 1 : 0);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ProjectEntry
            {
                Id = reader.GetSafeString(0),
                No = reader.GetSafeString(1),
                ProjectName = reader.GetSafeString(2),
                Description = reader.GetSafeString(3),
                SourceFolder = reader.GetSafeString(4),
                TnsName = reader.GetSafeString(5),
                HostServer = reader.GetSafeString(6),
                ServiceName = reader.GetSafeString(7, "ORCL"),
                Port = reader.GetSafeString(8, "1521"),
                DbUsers = reader.GetSafeString(9),
                Tablespace = reader.GetSafeString(10),
                DbaUsername = reader.GetSafeString(11, "SYSTEM"),
                DbaPassword = SecretProtector.Unprotect(reader.GetSafeString(12), config.SharedEncryptionMasterKey),
                Notes = reader.GetSafeString(13),
                PersonInCharge = reader.GetSafeString(14),
                Notes2 = reader.GetSafeString(15),
                IsSelected = false
            });
        }

        return list;
    }

    public ProjectEntry? GetById(string id, bool isDeleted = false)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return GetAll(isDeleted).FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal));
    }

    public void Upsert(ProjectEntry project, bool isDeleted = false, int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(project);
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        UpsertInternal(conn, tx, dialect, config, project, isDeleted, sortOrder);
        tx.Commit();
    }

    public void Delete(string id, bool isDeleted = false)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            DELETE FROM Projects
            WHERE Id = {dialect.FormatParam("Id")} AND IsDeleted = {dialect.FormatParam("IsDeleted")}
            """;
        cmd.AddParam(dialect, "Id", id);
        cmd.AddParam(dialect, "IsDeleted", isDeleted ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public void SyncAll(IEnumerable<ProjectEntry> projects, bool isDeleted = false)
    {
        var list = projects?.ToList() ?? new List<ProjectEntry>();
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        var existingIds = new HashSet<string>(StringComparer.Ordinal);
        using (var selCmd = conn.CreateCommand())
        {
            selCmd.Transaction = tx;
            selCmd.CommandText = $"SELECT Id FROM Projects WHERE IsDeleted = {dialect.FormatParam("IsDeleted")}";
            selCmd.AddParam(dialect, "IsDeleted", isDeleted ? 1 : 0);
            using var reader = selCmd.ExecuteReader();
            while (reader.Read())
            {
                existingIds.Add(reader.GetSafeString(0));
            }
        }

        var targetIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            if (string.IsNullOrWhiteSpace(p.Id)) p.Id = Guid.NewGuid().ToString();
            targetIds.Add(p.Id);
            UpsertInternal(conn, tx, dialect, config, p, isDeleted, i);
        }

        foreach (string obsoleteId in existingIds)
        {
            if (!targetIds.Contains(obsoleteId))
            {
                using var delCmd = conn.CreateCommand();
                delCmd.Transaction = tx;
                delCmd.CommandText = $"""
                    DELETE FROM Projects
                    WHERE Id = {dialect.FormatParam("Id")} AND IsDeleted = {dialect.FormatParam("IsDeleted")}
                    """;
                delCmd.AddParam(dialect, "Id", obsoleteId);
                delCmd.AddParam(dialect, "IsDeleted", isDeleted ? 1 : 0);
                delCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
    }

    public void MoveToDeleted(IEnumerable<ProjectEntry> projectsToMove)
    {
        var list = projectsToMove?.ToList() ?? new List<ProjectEntry>();
        if (list.Count == 0) return;

        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        foreach (var p in list)
        {
            if (string.IsNullOrWhiteSpace(p.Id)) continue;

            using var delCmd = conn.CreateCommand();
            delCmd.Transaction = tx;
            delCmd.CommandText = $"DELETE FROM Projects WHERE Id = {dialect.FormatParam("Id")} AND IsDeleted = 0";
            delCmd.AddParam(dialect, "Id", p.Id);
            delCmd.ExecuteNonQuery();

            p.IsSelected = false;
            UpsertInternal(conn, tx, dialect, config, p, isDeleted: true, sortOrder: 0);
        }

        tx.Commit();
    }

    public void RestoreProjects(IEnumerable<ProjectEntry> projectsToRestore)
    {
        var list = projectsToRestore?.ToList() ?? new List<ProjectEntry>();
        if (list.Count == 0) return;

        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        foreach (var p in list)
        {
            if (string.IsNullOrWhiteSpace(p.Id)) continue;

            using var delCmd = conn.CreateCommand();
            delCmd.Transaction = tx;
            delCmd.CommandText = $"DELETE FROM Projects WHERE Id = {dialect.FormatParam("Id")} AND IsDeleted = 1";
            delCmd.AddParam(dialect, "Id", p.Id);
            delCmd.ExecuteNonQuery();

            p.IsSelected = false;
            UpsertInternal(conn, tx, dialect, config, p, isDeleted: false, sortOrder: 9999);
        }

        tx.Commit();
    }

    public ProjectCleanupSettings LoadCleanupSettings()
    {
        var config = _configResolver();
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                BackupRootDirectory, EnableBackupFolder, EnableBackupDatabase,
                EnableDeleteFolder, EnableDeleteUsers, EnableDeleteTablespace, DefaultDbaUser
            FROM ProjectCleanupSettings
            WHERE Id = 1
            """;

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new ProjectCleanupSettings
            {
                BackupRootDirectory = reader.GetSafeString(0),
                EnableBackupFolder = reader.GetSafeBool(1, true),
                EnableBackupDatabase = reader.GetSafeBool(2, true),
                EnableDeleteFolder = reader.GetSafeBool(3, true),
                EnableDeleteUsers = reader.GetSafeBool(4, true),
                EnableDeleteTablespace = reader.GetSafeBool(5, true),
                DefaultDbaUser = reader.GetSafeString(6, "SYSTEM")
            };
        }

        var def = new ProjectCleanupSettings();
        SaveCleanupSettings(def);
        return def;
    }

    public void SaveCleanupSettings(ProjectCleanupSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        using var updCmd = conn.CreateCommand();
        updCmd.CommandText = $"""
            UPDATE ProjectCleanupSettings SET
                BackupRootDirectory = {dialect.FormatParam("BackupRootDirectory")},
                EnableBackupFolder = {dialect.FormatParam("EnableBackupFolder")},
                EnableBackupDatabase = {dialect.FormatParam("EnableBackupDatabase")},
                EnableDeleteFolder = {dialect.FormatParam("EnableDeleteFolder")},
                EnableDeleteUsers = {dialect.FormatParam("EnableDeleteUsers")},
                EnableDeleteTablespace = {dialect.FormatParam("EnableDeleteTablespace")},
                DefaultDbaUser = {dialect.FormatParam("DefaultDbaUser")}
            WHERE Id = 1
            """;
        BindCleanupParams(updCmd, dialect, settings);
        int affected = updCmd.ExecuteNonQuery();

        if (affected == 0)
        {
            using var insCmd = conn.CreateCommand();
            insCmd.CommandText = $"""
                INSERT INTO ProjectCleanupSettings (
                    Id, BackupRootDirectory, EnableBackupFolder, EnableBackupDatabase,
                    EnableDeleteFolder, EnableDeleteUsers, EnableDeleteTablespace, DefaultDbaUser
                ) VALUES (
                    1,
                    {dialect.FormatParam("BackupRootDirectory")},
                    {dialect.FormatParam("EnableBackupFolder")},
                    {dialect.FormatParam("EnableBackupDatabase")},
                    {dialect.FormatParam("EnableDeleteFolder")},
                    {dialect.FormatParam("EnableDeleteUsers")},
                    {dialect.FormatParam("EnableDeleteTablespace")},
                    {dialect.FormatParam("DefaultDbaUser")}
                )
                """;
            BindCleanupParams(insCmd, dialect, settings);
            insCmd.ExecuteNonQuery();
        }
    }

    private static void BindCleanupParams(DbCommand cmd, IDbDialect dialect, ProjectCleanupSettings s)
    {
        cmd.AddParam(dialect, "BackupRootDirectory", s.BackupRootDirectory ?? string.Empty);
        cmd.AddParam(dialect, "EnableBackupFolder", s.EnableBackupFolder ? 1 : 0);
        cmd.AddParam(dialect, "EnableBackupDatabase", s.EnableBackupDatabase ? 1 : 0);
        cmd.AddParam(dialect, "EnableDeleteFolder", s.EnableDeleteFolder ? 1 : 0);
        cmd.AddParam(dialect, "EnableDeleteUsers", s.EnableDeleteUsers ? 1 : 0);
        cmd.AddParam(dialect, "EnableDeleteTablespace", s.EnableDeleteTablespace ? 1 : 0);
        cmd.AddParam(dialect, "DefaultDbaUser", s.DefaultDbaUser ?? "SYSTEM");
    }

    private static void UpsertInternal(
        DbConnection conn,
        DbTransaction tx,
        IDbDialect dialect,
        DatabaseConnectionConfig config,
        ProjectEntry p,
        bool isDeleted,
        int sortOrder)
    {
        string id = string.IsNullOrWhiteSpace(p.Id) ? Guid.NewGuid().ToString() : p.Id;
        p.Id = id;
        string encPass = ProtectSecret(p.DbaPassword, config);

        using var updCmd = conn.CreateCommand();
        updCmd.Transaction = tx;
        updCmd.CommandText = $"""
            UPDATE Projects SET
                SortOrder = {dialect.FormatParam("SortOrder")},
                No = {dialect.FormatParam("No")},
                ProjectName = {dialect.FormatParam("ProjectName")},
                Description = {dialect.FormatParam("Description")},
                SourceFolder = {dialect.FormatParam("SourceFolder")},
                TnsName = {dialect.FormatParam("TnsName")},
                HostServer = {dialect.FormatParam("HostServer")},
                ServiceName = {dialect.FormatParam("ServiceName")},
                Port = {dialect.FormatParam("Port")},
                DbUsers = {dialect.FormatParam("DbUsers")},
                Tablespace = {dialect.FormatParam("Tablespace")},
                DbaUsername = {dialect.FormatParam("DbaUsername")},
                DbaPassword = {dialect.FormatParam("DbaPassword")},
                Notes = {dialect.FormatParam("Notes")},
                PersonInCharge = {dialect.FormatParam("PersonInCharge")},
                Notes2 = {dialect.FormatParam("Notes2")}
            WHERE Id = {dialect.FormatParam("Id")} AND IsDeleted = {dialect.FormatParam("IsDeleted")}
            """;
        BindProjectParams(updCmd, dialect, p, id, isDeleted, sortOrder, encPass);

        if (updCmd.ExecuteNonQuery() == 0)
        {
            using var insCmd = conn.CreateCommand();
            insCmd.Transaction = tx;
            insCmd.CommandText = $"""
                INSERT INTO Projects (
                    Id, IsDeleted, SortOrder, No, ProjectName, Description, SourceFolder,
                    TnsName, HostServer, ServiceName, Port, DbUsers, Tablespace,
                    DbaUsername, DbaPassword, Notes, PersonInCharge, Notes2
                ) VALUES (
                    {dialect.FormatParam("Id")}, {dialect.FormatParam("IsDeleted")}, {dialect.FormatParam("SortOrder")},
                    {dialect.FormatParam("No")}, {dialect.FormatParam("ProjectName")}, {dialect.FormatParam("Description")},
                    {dialect.FormatParam("SourceFolder")}, {dialect.FormatParam("TnsName")}, {dialect.FormatParam("HostServer")},
                    {dialect.FormatParam("ServiceName")}, {dialect.FormatParam("Port")}, {dialect.FormatParam("DbUsers")},
                    {dialect.FormatParam("Tablespace")}, {dialect.FormatParam("DbaUsername")}, {dialect.FormatParam("DbaPassword")},
                    {dialect.FormatParam("Notes")}, {dialect.FormatParam("PersonInCharge")}, {dialect.FormatParam("Notes2")}
                )
                """;
            BindProjectParams(insCmd, dialect, p, id, isDeleted, sortOrder, encPass);
            insCmd.ExecuteNonQuery();
        }
    }

    private static void BindProjectParams(
        DbCommand cmd,
        IDbDialect dialect,
        ProjectEntry p,
        string id,
        bool isDeleted,
        int sortOrder,
        string encPass)
    {
        cmd.AddParam(dialect, "SortOrder", sortOrder);
        cmd.AddParam(dialect, "No", p.No ?? string.Empty);
        cmd.AddParam(dialect, "ProjectName", p.ProjectName ?? string.Empty);
        cmd.AddParam(dialect, "Description", p.Description ?? string.Empty);
        cmd.AddParam(dialect, "SourceFolder", p.SourceFolder ?? string.Empty);
        cmd.AddParam(dialect, "TnsName", p.TnsName ?? string.Empty);
        cmd.AddParam(dialect, "HostServer", p.HostServer ?? string.Empty);
        cmd.AddParam(dialect, "ServiceName", p.ServiceName ?? "ORCL");
        cmd.AddParam(dialect, "Port", p.Port ?? "1521");
        cmd.AddParam(dialect, "DbUsers", p.DbUsers ?? string.Empty);
        cmd.AddParam(dialect, "Tablespace", p.Tablespace ?? string.Empty);
        cmd.AddParam(dialect, "DbaUsername", p.DbaUsername ?? "SYSTEM");
        cmd.AddParam(dialect, "DbaPassword", encPass);
        cmd.AddParam(dialect, "Notes", p.Notes ?? string.Empty);
        cmd.AddParam(dialect, "PersonInCharge", p.PersonInCharge ?? string.Empty);
        cmd.AddParam(dialect, "Notes2", p.Notes2 ?? string.Empty);
        cmd.AddParam(dialect, "Id", id);
        cmd.AddParam(dialect, "IsDeleted", isDeleted ? 1 : 0);
    }

    internal static string ProtectSecret(string? plain, DatabaseConnectionConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.SharedEncryptionMasterKey))
        {
            return SecretProtector.ProtectShared(plain, config.SharedEncryptionMasterKey);
        }

        return config.Provider == DatabaseProviderType.Sqlite
            ? SecretProtector.Protect(plain)
            : (plain ?? string.Empty);
    }
}

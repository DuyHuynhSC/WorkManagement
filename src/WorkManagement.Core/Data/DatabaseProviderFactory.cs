using System;
using System.Data.Common;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Oracle.ManagedDataAccess.Client;
using WorkManagement.Models;

namespace WorkManagement.Data;

public static class DatabaseProviderFactory
{
    public static DbConnection CreateConnection(DatabaseConnectionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        string connStr = config.BuildConnectionString();

        switch (config.Provider)
        {
            case DatabaseProviderType.Oracle:
                return new OracleConnection(connStr);

            case DatabaseProviderType.SqlServer:
                return CreateSqlServerConnection(connStr);

            case DatabaseProviderType.Sqlite:
            default:
            {
                string dbPath = string.IsNullOrWhiteSpace(config.SqliteFilePath)
                    ? DatabaseConnectionConfig.GetDefaultSqlitePath()
                    : config.SqliteFilePath.Trim();
                string? dir = Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                return new SqliteConnection(connStr);
            }
        }
    }

    private static DbConnection CreateSqlServerConnection(string connectionString)
    {
        // Nạp động Microsoft.Data.SqlClient nếu ứng dụng host đã cài driver, tránh phụ thuộc cứng khi build offline
        var sqlConnType = Type.GetType("Microsoft.Data.SqlClient.SqlConnection, Microsoft.Data.SqlClient");
        if (sqlConnType == null)
        {
            throw new InvalidOperationException(
                "Driver SQL Server (Microsoft.Data.SqlClient) chưa được cài đặt trong môi trường hiện tại. " +
                "Vui lòng chọn Oracle hoặc SQLite, hoặc thêm gói Microsoft.Data.SqlClient khi có kết nối NuGet.");
        }

        return (DbConnection)(Activator.CreateInstance(sqlConnType, connectionString)
            ?? throw new InvalidOperationException("Không thể khởi tạo SqlConnection."));
    }

    public static DbConnection OpenConnection(DatabaseConnectionConfig config, bool ensureSchema = true)
    {
        var conn = CreateConnection(config);
        conn.Open();

        if (config.Provider == DatabaseProviderType.Oracle && !string.IsNullOrWhiteSpace(config.Schema))
        {
            using var alterCmd = conn.CreateCommand();
            alterCmd.CommandText = $"ALTER SESSION SET CURRENT_SCHEMA = {config.Schema.Trim()}";
            alterCmd.ExecuteNonQuery();
        }

        if (ensureSchema)
        {
            EnsureSchema(conn, DbDialectFactory.GetDialect(config.Provider));
        }

        return conn;
    }

    public static async Task<DbConnection> OpenConnectionAsync(
        DatabaseConnectionConfig config,
        bool ensureSchema = true,
        CancellationToken cancellationToken = default)
    {
        var conn = CreateConnection(config);
        await conn.OpenAsync(cancellationToken);

        if (config.Provider == DatabaseProviderType.Oracle && !string.IsNullOrWhiteSpace(config.Schema))
        {
            using var alterCmd = conn.CreateCommand();
            alterCmd.CommandText = $"ALTER SESSION SET CURRENT_SCHEMA = {config.Schema.Trim()}";
            await alterCmd.ExecuteNonQueryAsync(cancellationToken);
        }

        if (ensureSchema)
        {
            EnsureSchema(conn, DbDialectFactory.GetDialect(config.Provider));
        }

        return conn;
    }

    public static void EnsureSchema(DbConnection conn, IDbDialect dialect)
    {
        foreach (string stmt in dialect.GetCreateSchemaStatements())
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = stmt;
            cmd.ExecuteNonQuery();
        }

        if (dialect.Provider == DatabaseProviderType.Sqlite)
        {
            EnsureSqliteColumnExists(conn, "AppSettings", "RemotePathRetentionsJson", "TEXT NOT NULL DEFAULT '{}'");
            EnsureSqliteColumnExists(conn, "FtpProfiles", "RemotePathRetentionsJson", "TEXT NOT NULL DEFAULT '{}'");
        }
    }

    private static void EnsureSqliteColumnExists(DbConnection conn, string tableName, string columnName, string columnDefinition)
    {
        using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = checkCmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alterCmd = conn.CreateCommand();
        alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
        alterCmd.ExecuteNonQuery();
    }

    public static async Task<(bool Success, string Message, string? ServerVersion)> TestConnectionAsync(
        DatabaseConnectionConfig config,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var dialect = DbDialectFactory.GetDialect(config.Provider);
            await using var conn = await OpenConnectionAsync(config, ensureSchema: false, cancellationToken);
            using var cmd = conn.CreateCommand();
            cmd.CommandText = dialect.GetServerVersionQuery();
            object? versionObj = await cmd.ExecuteScalarAsync(cancellationToken);
            string version = Convert.ToString(versionObj)?.Split('\n')[0].Trim() ?? "OK";

            return (true, $"Kết nối {config.Provider} thành công!", version);
        }
        catch (Exception ex)
        {
            return (false, $"Lỗi kết nối {config.Provider}: {ex.Message}", null);
        }
    }
}

using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Oracle.ManagedDataAccess.Client;

namespace WorkManagement.Models;

public class DatabaseConnectionConfig
{
    public DatabaseProviderType Provider { get; set; } = DatabaseProviderType.Sqlite;

    // SQLite
    public string SqliteFilePath { get; set; } = GetDefaultSqlitePath();

    // Server DB (Oracle / SQL Server)
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1521;
    public string DatabaseName { get; set; } = "ORCL";
    public bool OracleUseSid { get; set; }
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Schema { get; set; } = string.Empty;
    public bool TrustServerCertificate { get; set; } = true;

    // Nâng cao
    public string CustomConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Master key dùng chung (AES-256-GCM) để mã hóa/giải mã mật khẩu trên DB tập trung giữa WPF và Web.
    /// </summary>
    public string SharedEncryptionMasterKey { get; set; } = string.Empty;

    public static string DefaultAppDataDirectory
    {
        get
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string appDir = Path.Combine(appData, "WorkManagement");
            Directory.CreateDirectory(appDir);
            return appDir;
        }
    }

    public static string GetDefaultSqlitePath() => Path.Combine(DefaultAppDataDirectory, "workmanagement.db");

    public string BuildConnectionString()
    {
        if (!string.IsNullOrWhiteSpace(CustomConnectionString))
        {
            return CustomConnectionString.Trim();
        }

        switch (Provider)
        {
            case DatabaseProviderType.Oracle:
            {
                string host = string.IsNullOrWhiteSpace(Host) ? "localhost" : Host.Trim();
                int port = Port > 0 ? Port : 1521;
                string db = string.IsNullOrWhiteSpace(DatabaseName) ? "ORCL" : DatabaseName.Trim();
                string connectTarget = OracleUseSid
                    ? $"(SID={db})"
                    : $"(SERVICE_NAME={db})";

                string dataSource = $"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCP)(HOST={host})(PORT={port}))(CONNECT_DATA={connectTarget}))";

                var csb = new OracleConnectionStringBuilder
                {
                    DataSource = dataSource,
                    UserID = Username?.Trim() ?? string.Empty,
                    Password = Password ?? string.Empty,
                    ConnectionTimeout = 15
                };
                return csb.ConnectionString;
            }

            case DatabaseProviderType.SqlServer:
            {
                string host = string.IsNullOrWhiteSpace(Host) ? "localhost" : Host.Trim();
                int port = Port > 0 ? Port : 1433;
                string server = host.Contains(',') || host.Contains('\\') ? host : $"{host},{port}";
                string db = string.IsNullOrWhiteSpace(DatabaseName) ? "WorkManagement" : DatabaseName.Trim();
                string trust = TrustServerCertificate ? "True" : "False";

                if (string.IsNullOrWhiteSpace(Username))
                {
                    return $"Server={server};Database={db};Integrated Security=True;TrustServerCertificate={trust};Connect Timeout=15;";
                }

                return $"Server={server};Database={db};User Id={Username.Trim()};Password={Password ?? string.Empty};TrustServerCertificate={trust};Connect Timeout=15;";
            }

            case DatabaseProviderType.Sqlite:
            default:
            {
                string dbPath = string.IsNullOrWhiteSpace(SqliteFilePath)
                    ? GetDefaultSqlitePath()
                    : SqliteFilePath.Trim();

                var csb = new SqliteConnectionStringBuilder
                {
                    DataSource = dbPath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    Pooling = false
                };
                return csb.ToString();
            }
        }
    }

    public string GetDisplaySummary()
    {
        return Provider switch
        {
            DatabaseProviderType.Oracle => $"Oracle ({Host}:{(Port > 0 ? Port : 1521)}/{DatabaseName})",
            DatabaseProviderType.SqlServer => $"SQL Server ({Host}:{(Port > 0 ? Port : 1433)}/{DatabaseName})",
            _ => $"SQLite ({Path.GetFileName(string.IsNullOrWhiteSpace(SqliteFilePath) ? GetDefaultSqlitePath() : SqliteFilePath)})"
        };
    }

    public DatabaseConnectionConfig Clone() => new()
    {
        Provider = Provider,
        SqliteFilePath = SqliteFilePath,
        Host = Host,
        Port = Port,
        DatabaseName = DatabaseName,
        OracleUseSid = OracleUseSid,
        Username = Username,
        Password = Password,
        Schema = Schema,
        TrustServerCertificate = TrustServerCertificate,
        CustomConnectionString = CustomConnectionString,
        SharedEncryptionMasterKey = SharedEncryptionMasterKey
    };
}

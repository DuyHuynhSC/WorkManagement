using System;
using System.IO;
using System.Text.Json;
using WorkManagement.Helpers;
using WorkManagement.Models;

namespace WorkManagement.Data;

public class DatabaseConnectionConfigService
{
    public const string ConfigPathEnvVar = "WORKMANAGEMENT_DB_CONFIG_PATH";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _configPath;

    public string ConfigPath => _configPath;

    public DatabaseConnectionConfigService(string? customConfigPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customConfigPath))
        {
            _configPath = customConfigPath;
        }
        else
        {
            string? envPath = Environment.GetEnvironmentVariable(ConfigPathEnvVar);
            _configPath = !string.IsNullOrWhiteSpace(envPath)
                ? envPath
                : Path.Combine(DatabaseConnectionConfig.DefaultAppDataDirectory, "db_connection.json");
        }
    }

    public DatabaseConnectionConfig Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                var def = new DatabaseConnectionConfig();
                SecretProtector.CurrentSharedMasterKey = def.SharedEncryptionMasterKey;
                return def;
            }

            string json = File.ReadAllText(_configPath);
            var cfg = JsonSerializer.Deserialize<DatabaseConnectionConfig>(json, JsonOptions)
                      ?? new DatabaseConnectionConfig();

            cfg.Password = SecretProtector.Unprotect(cfg.Password, null);
            cfg.CustomConnectionString = SecretProtector.Unprotect(cfg.CustomConnectionString, null);
            cfg.SharedEncryptionMasterKey = SecretProtector.Unprotect(cfg.SharedEncryptionMasterKey, null);

            if (string.IsNullOrWhiteSpace(cfg.SqliteFilePath))
            {
                cfg.SqliteFilePath = DatabaseConnectionConfig.GetDefaultSqlitePath();
            }

            SecretProtector.CurrentSharedMasterKey = cfg.SharedEncryptionMasterKey;
            return cfg;
        }
        catch
        {
            var fallback = new DatabaseConnectionConfig();
            SecretProtector.CurrentSharedMasterKey = null;
            return fallback;
        }
    }

    public void Save(DatabaseConnectionConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        string? dir = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var copy = config.Clone();
        copy.Password = SecretProtector.Protect(copy.Password);
        copy.CustomConnectionString = SecretProtector.Protect(copy.CustomConnectionString);
        copy.SharedEncryptionMasterKey = SecretProtector.Protect(copy.SharedEncryptionMasterKey);

        string json = JsonSerializer.Serialize(copy, JsonOptions);
        File.WriteAllText(_configPath, json);

        SecretProtector.CurrentSharedMasterKey = config.SharedEncryptionMasterKey;
    }
}

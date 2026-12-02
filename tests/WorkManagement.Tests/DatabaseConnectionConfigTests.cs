using System;
using System.IO;
using WorkManagement.Data;
using WorkManagement.Models;
using Xunit;

namespace WorkManagement.Tests;

public class DatabaseConnectionConfigTests
{
    [Fact]
    public void BuildConnectionString_OracleServiceNameAndSid_FormatsCorrectly()
    {
        var cfgService = new DatabaseConnectionConfig
        {
            Provider = DatabaseProviderType.Oracle,
            Host = "10.10.10.5",
            Port = 1521,
            DatabaseName = "ORCLPDB1",
            OracleUseSid = false,
            Username = "WM_USER",
            Password = "Secret"
        };

        string serviceCs = cfgService.BuildConnectionString();
        Assert.Contains("HOST=10.10.10.5", serviceCs);
        Assert.Contains("PORT=1521", serviceCs);
        Assert.Contains("SERVICE_NAME=ORCLPDB1", serviceCs);

        cfgService.OracleUseSid = true;
        cfgService.DatabaseName = "XE";
        string sidCs = cfgService.BuildConnectionString();
        Assert.Contains("SID=XE", sidCs);
    }

    [Fact]
    public void BuildConnectionString_SqlServer_FormatsCorrectly()
    {
        var cfg = new DatabaseConnectionConfig
        {
            Provider = DatabaseProviderType.SqlServer,
            Host = "db.local",
            Port = 1433,
            DatabaseName = "WorkManagement",
            Username = "sa",
            Password = "Pwd",
            TrustServerCertificate = true
        };

        string cs = cfg.BuildConnectionString();
        Assert.Contains("Server=db.local,1433", cs);
        Assert.Contains("Database=WorkManagement", cs);
        Assert.Contains("TrustServerCertificate=True", cs);
    }

    [Fact]
    public void ConfigService_SaveAndLoad_EncryptsSecretsAndRestoresCorrectly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wm_dbcfg_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string cfgPath = Path.Combine(tempDir, "db_connection.json");

        try
        {
            var svc = new DatabaseConnectionConfigService(cfgPath);
            var original = new DatabaseConnectionConfig
            {
                Provider = DatabaseProviderType.Oracle,
                Host = "ora.internal",
                Port = 1521,
                DatabaseName = "PROD",
                Username = "APP",
                Password = "OraPassword!",
                SharedEncryptionMasterKey = "MasterKey-ABC"
            };

            svc.Save(original);
            string rawJson = File.ReadAllText(cfgPath);
            Assert.DoesNotContain("OraPassword!", rawJson);
            Assert.DoesNotContain("MasterKey-ABC", rawJson);

            var loaded = svc.Load();
            Assert.Equal(DatabaseProviderType.Oracle, loaded.Provider);
            Assert.Equal("ora.internal", loaded.Host);
            Assert.Equal("OraPassword!", loaded.Password);
            Assert.Equal("MasterKey-ABC", loaded.SharedEncryptionMasterKey);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
    }
}

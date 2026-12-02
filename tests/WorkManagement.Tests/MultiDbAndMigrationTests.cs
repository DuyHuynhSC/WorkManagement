using System;
using System.IO;
using System.Threading.Tasks;
using WorkManagement.Models;
using WorkManagement.Services;
using Xunit;

namespace WorkManagement.Tests;

public class MultiDbAndMigrationTests
{
    [Fact]
    public void Repositories_SingleRecordUpsertAndDelete_DoNotOverwriteConcurrentRecords()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wm_repo_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "shared.db");

        try
        {
            var cfg = new DatabaseConnectionConfig
            {
                Provider = DatabaseProviderType.Sqlite,
                SqliteFilePath = dbPath,
                SharedEncryptionMasterKey = "RepoTestKey"
            };

            var vmRepo = new VmRepository(cfg);
            var projRepo = new ProjectRepository(cfg);

            var vm1 = new VirtualMachineEntry { Id = "VM-1", Ip = "10.0.0.1", MachineName = "SRV1", Password = "P1" };
            var vm2 = new VirtualMachineEntry { Id = "VM-2", Ip = "10.0.0.2", MachineName = "SRV2", Password = "P2" };
            vmRepo.Upsert(vm1, 0);
            vmRepo.Upsert(vm2, 1);

            vm1.MachineName = "SRV1-UPDATED";
            vmRepo.Upsert(vm1, 0);

            var allVms = vmRepo.GetAll();
            Assert.Equal(2, allVms.Count);
            Assert.Equal("SRV1-UPDATED", allVms.Find(v => v.Id == "VM-1")!.MachineName);
            Assert.Equal("P2", allVms.Find(v => v.Id == "VM-2")!.Password);

            var p1 = new ProjectEntry { Id = "PRJ-1", ProjectName = "Alpha", DbaPassword = "Dba1" };
            projRepo.Upsert(p1);
            projRepo.MoveToDeleted(new[] { p1 });
            Assert.Empty(projRepo.GetAll(isDeleted: false));
            Assert.Single(projRepo.GetAll(isDeleted: true));

            projRepo.RestoreProjects(new[] { p1 });
            Assert.Single(projRepo.GetAll(isDeleted: false));
            Assert.Empty(projRepo.GetAll(isDeleted: true));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }
    }

    [Fact]
    public async Task DatabaseMigrationService_MigratesAllEntities_WithSharedMasterKey()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"wm_mig_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string srcDb = Path.Combine(tempDir, "source.db");
        string dstDb = Path.Combine(tempDir, "target.db");

        try
        {
            var srcCfg = new DatabaseConnectionConfig { Provider = DatabaseProviderType.Sqlite, SqliteFilePath = srcDb };
            new ProjectRepository(srcCfg).Upsert(new ProjectEntry { Id = "P1", ProjectName = "SrcProj", DbaPassword = "DbaSecret" });
            new VmRepository(srcCfg).Upsert(new VirtualMachineEntry { Id = "V1", Ip = "192.168.1.10", Password = "VmSecret" });

            var dstCfg = new DatabaseConnectionConfig
            {
                Provider = DatabaseProviderType.Sqlite,
                SqliteFilePath = dstDb,
                SharedEncryptionMasterKey = "NewSharedKey-999"
            };

            var migrator = new DatabaseMigrationService();
            var summary = await migrator.MigrateFromSqliteAsync(srcDb, dstCfg);

            Assert.Equal(1, summary.ActiveProjectsMigrated);
            Assert.Equal(1, summary.VirtualMachinesMigrated);

            var dstProj = new ProjectRepository(dstCfg).GetById("P1");
            var dstVm = new VmRepository(dstCfg).GetById("V1");
            Assert.NotNull(dstProj);
            Assert.NotNull(dstVm);
            Assert.Equal("DbaSecret", dstProj!.DbaPassword);
            Assert.Equal("VmSecret", dstVm!.Password);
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

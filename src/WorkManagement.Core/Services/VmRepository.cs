using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using WorkManagement.Data;
using WorkManagement.Helpers;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class VmRepository
{
    private readonly Func<DatabaseConnectionConfig> _configResolver;

    public VmRepository(DatabaseConnectionConfig config)
        : this(() => config)
    {
    }

    public VmRepository(DatabaseConnectionConfigService configService)
        : this(configService.Load)
    {
    }

    public VmRepository(Func<DatabaseConnectionConfig> configResolver)
    {
        _configResolver = configResolver ?? throw new ArgumentNullException(nameof(configResolver));
    }

    public List<VirtualMachineEntry> GetAll()
    {
        var config = _configResolver();
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        var list = new List<VirtualMachineEntry>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                Id, No, Ip, MachineName, DomainOrWorkgroup, Os, Username, Password,
                Tns, DatabaseName, OracleVersion, Tester, Notes, ExpirationDate,
                DbaUser, DbaPassword, IsFavorite, IsPasswordMasked
            FROM VirtualMachines
            ORDER BY SortOrder ASC
            """;

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new VirtualMachineEntry
            {
                Id = reader.GetSafeString(0),
                No = reader.GetSafeString(1),
                Ip = reader.GetSafeString(2),
                MachineName = reader.GetSafeString(3),
                DomainOrWorkgroup = reader.GetSafeString(4),
                Os = reader.GetSafeString(5),
                Username = reader.GetSafeString(6),
                Password = SecretProtector.Unprotect(reader.GetSafeString(7), config.SharedEncryptionMasterKey),
                Tns = reader.GetSafeString(8),
                DatabaseName = reader.GetSafeString(9),
                OracleVersion = reader.GetSafeString(10),
                Tester = reader.GetSafeString(11),
                Notes = reader.GetSafeString(12),
                ExpirationDate = reader.GetSafeString(13, "Vô hạn"),
                DbaUser = reader.GetSafeString(14),
                DbaPassword = SecretProtector.Unprotect(reader.GetSafeString(15), config.SharedEncryptionMasterKey),
                IsFavorite = reader.GetSafeBool(16),
                IsPasswordMasked = reader.GetSafeBool(17, true),
                IsSelected = false
            });
        }

        return list;
    }

    public VirtualMachineEntry? GetById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return GetAll().FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.Ordinal));
    }

    public void Upsert(VirtualMachineEntry vm, int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(vm);
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        UpsertInternal(conn, tx, dialect, config, vm, sortOrder);
        tx.Commit();
    }

    public void Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"DELETE FROM VirtualMachines WHERE Id = {dialect.FormatParam("Id")}";
        cmd.AddParam(dialect, "Id", id);
        cmd.ExecuteNonQuery();
    }

    public void SyncAll(IEnumerable<VirtualMachineEntry> vms)
    {
        var list = vms?.ToList() ?? new List<VirtualMachineEntry>();
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        using var conn = DatabaseProviderFactory.OpenConnection(config, ensureSchema: true);
        using var tx = conn.BeginTransaction();

        var existingIds = new HashSet<string>(StringComparer.Ordinal);
        using (var selCmd = conn.CreateCommand())
        {
            selCmd.Transaction = tx;
            selCmd.CommandText = "SELECT Id FROM VirtualMachines";
            using var reader = selCmd.ExecuteReader();
            while (reader.Read())
            {
                existingIds.Add(reader.GetSafeString(0));
            }
        }

        var targetIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < list.Count; i++)
        {
            var vm = list[i];
            if (string.IsNullOrWhiteSpace(vm.Id)) vm.Id = Guid.NewGuid().ToString();
            targetIds.Add(vm.Id);
            UpsertInternal(conn, tx, dialect, config, vm, i);
        }

        foreach (string obsoleteId in existingIds)
        {
            if (!targetIds.Contains(obsoleteId))
            {
                using var delCmd = conn.CreateCommand();
                delCmd.Transaction = tx;
                delCmd.CommandText = $"DELETE FROM VirtualMachines WHERE Id = {dialect.FormatParam("Id")}";
                delCmd.AddParam(dialect, "Id", obsoleteId);
                delCmd.ExecuteNonQuery();
            }
        }

        tx.Commit();
    }

    private static void UpsertInternal(
        DbConnection conn,
        DbTransaction tx,
        IDbDialect dialect,
        DatabaseConnectionConfig config,
        VirtualMachineEntry vm,
        int sortOrder)
    {
        string id = string.IsNullOrWhiteSpace(vm.Id) ? Guid.NewGuid().ToString() : vm.Id;
        vm.Id = id;
        string encPass = ProjectRepository.ProtectSecret(vm.Password, config);
        string encDbaPass = ProjectRepository.ProtectSecret(vm.DbaPassword, config);

        using var updCmd = conn.CreateCommand();
        updCmd.Transaction = tx;
        updCmd.CommandText = $"""
            UPDATE VirtualMachines SET
                SortOrder = {dialect.FormatParam("SortOrder")},
                No = {dialect.FormatParam("No")},
                Ip = {dialect.FormatParam("Ip")},
                MachineName = {dialect.FormatParam("MachineName")},
                DomainOrWorkgroup = {dialect.FormatParam("DomainOrWorkgroup")},
                Os = {dialect.FormatParam("Os")},
                Username = {dialect.FormatParam("Username")},
                Password = {dialect.FormatParam("Password")},
                Tns = {dialect.FormatParam("Tns")},
                DatabaseName = {dialect.FormatParam("DatabaseName")},
                OracleVersion = {dialect.FormatParam("OracleVersion")},
                Tester = {dialect.FormatParam("Tester")},
                Notes = {dialect.FormatParam("Notes")},
                ExpirationDate = {dialect.FormatParam("ExpirationDate")},
                DbaUser = {dialect.FormatParam("DbaUser")},
                DbaPassword = {dialect.FormatParam("DbaPassword")},
                IsFavorite = {dialect.FormatParam("IsFavorite")},
                IsPasswordMasked = {dialect.FormatParam("IsPasswordMasked")}
            WHERE Id = {dialect.FormatParam("Id")}
            """;
        BindVmParams(updCmd, dialect, vm, id, sortOrder, encPass, encDbaPass);

        if (updCmd.ExecuteNonQuery() == 0)
        {
            using var insCmd = conn.CreateCommand();
            insCmd.Transaction = tx;
            insCmd.CommandText = $"""
                INSERT INTO VirtualMachines (
                    Id, SortOrder, No, Ip, MachineName, DomainOrWorkgroup, Os,
                    Username, Password, Tns, DatabaseName, OracleVersion,
                    Tester, Notes, ExpirationDate, DbaUser, DbaPassword,
                    IsFavorite, IsPasswordMasked
                ) VALUES (
                    {dialect.FormatParam("Id")}, {dialect.FormatParam("SortOrder")}, {dialect.FormatParam("No")},
                    {dialect.FormatParam("Ip")}, {dialect.FormatParam("MachineName")}, {dialect.FormatParam("DomainOrWorkgroup")},
                    {dialect.FormatParam("Os")}, {dialect.FormatParam("Username")}, {dialect.FormatParam("Password")},
                    {dialect.FormatParam("Tns")}, {dialect.FormatParam("DatabaseName")}, {dialect.FormatParam("OracleVersion")},
                    {dialect.FormatParam("Tester")}, {dialect.FormatParam("Notes")}, {dialect.FormatParam("ExpirationDate")},
                    {dialect.FormatParam("DbaUser")}, {dialect.FormatParam("DbaPassword")},
                    {dialect.FormatParam("IsFavorite")}, {dialect.FormatParam("IsPasswordMasked")}
                )
                """;
            BindVmParams(insCmd, dialect, vm, id, sortOrder, encPass, encDbaPass);
            insCmd.ExecuteNonQuery();
        }
    }

    private static void BindVmParams(
        DbCommand cmd,
        IDbDialect dialect,
        VirtualMachineEntry vm,
        string id,
        int sortOrder,
        string encPass,
        string encDbaPass)
    {
        cmd.AddParam(dialect, "SortOrder", sortOrder);
        cmd.AddParam(dialect, "No", vm.No ?? string.Empty);
        cmd.AddParam(dialect, "Ip", vm.Ip ?? string.Empty);
        cmd.AddParam(dialect, "MachineName", vm.MachineName ?? string.Empty);
        cmd.AddParam(dialect, "DomainOrWorkgroup", vm.DomainOrWorkgroup ?? string.Empty);
        cmd.AddParam(dialect, "Os", vm.Os ?? string.Empty);
        cmd.AddParam(dialect, "Username", vm.Username ?? string.Empty);
        cmd.AddParam(dialect, "Password", encPass);
        cmd.AddParam(dialect, "Tns", vm.Tns ?? string.Empty);
        cmd.AddParam(dialect, "DatabaseName", vm.DatabaseName ?? string.Empty);
        cmd.AddParam(dialect, "OracleVersion", vm.OracleVersion ?? string.Empty);
        cmd.AddParam(dialect, "Tester", vm.Tester ?? string.Empty);
        cmd.AddParam(dialect, "Notes", vm.Notes ?? string.Empty);
        cmd.AddParam(dialect, "ExpirationDate", vm.ExpirationDate ?? "Vô hạn");
        cmd.AddParam(dialect, "DbaUser", vm.DbaUser ?? string.Empty);
        cmd.AddParam(dialect, "DbaPassword", encDbaPass);
        cmd.AddParam(dialect, "IsFavorite", vm.IsFavorite ? 1 : 0);
        cmd.AddParam(dialect, "IsPasswordMasked", vm.IsPasswordMasked ? 1 : 0);
        cmd.AddParam(dialect, "Id", id);
    }
}

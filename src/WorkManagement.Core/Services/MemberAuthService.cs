using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Threading.Tasks;
using WorkManagement.Data;
using WorkManagement.Models;

namespace WorkManagement.Services;

public class MemberAuthService
{
    private readonly Func<DatabaseConnectionConfig> _configResolver;

    public MemberAuthService(DatabaseConnectionConfig config)
        : this(() => config)
    {
    }

    public MemberAuthService(DatabaseConnectionConfigService configService)
        : this(configService.Load)
    {
    }

    public MemberAuthService(Func<DatabaseConnectionConfig> configResolver)
    {
        _configResolver = configResolver ?? throw new ArgumentNullException(nameof(configResolver));
    }

    public async Task EnsureDefaultAdminAsync()
    {
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(1) FROM Members";
        long count = Convert.ToInt64(await countCmd.ExecuteScalarAsync() ?? 0L);
        if (count > 0)
        {
            return;
        }

        var admin = new MemberAccount
        {
            Id = Guid.NewGuid().ToString(),
            Username = "admin",
            DisplayName = "Administrator",
            Email = "admin@local",
            PasswordHash = PasswordHasherService.Hash("Admin@123"),
            Role = MemberRole.Admin,
            CanViewSecrets = true,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        await InsertMemberAsync(conn, dialect, admin);
    }

    public async Task<MemberAccount?> AuthenticateAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        var member = await GetByUsernameInternalAsync(conn, dialect, username.Trim());
        if (member == null || !member.IsActive)
        {
            return null;
        }

        if (!PasswordHasherService.Verify(password, member.PasswordHash))
        {
            return null;
        }

        member.LastLoginAt = DateTime.UtcNow;
        using var upd = conn.CreateCommand();
        upd.CommandText = $"UPDATE Members SET LastLoginAt = {dialect.FormatParam("LastLoginAt")} WHERE Id = {dialect.FormatParam("Id")}";
        upd.AddParam(dialect, "LastLoginAt", member.LastLoginAt.Value.ToString("O", CultureInfo.InvariantCulture));
        upd.AddParam(dialect, "Id", member.Id);
        await upd.ExecuteNonQueryAsync();

        return member;
    }

    /// <summary>
    /// Tìm hoặc tự động tạo tài khoản thành viên từ tên tài khoản Windows.
    /// Tài khoản mới tạo mặc định có Role = ReadOnly (user thông thường), CanViewSecrets = false.
    /// </summary>
    public async Task<MemberAccount?> GetOrCreateWindowsMemberAsync(string windowsUsername)
    {
        if (string.IsNullOrWhiteSpace(windowsUsername))
        {
            return null;
        }

        string cleanName = windowsUsername.Trim();
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        var member = await GetByUsernameInternalAsync(conn, dialect, cleanName);
        if (member == null)
        {
            string displayName = cleanName.Contains('\\')
                ? cleanName[(cleanName.IndexOf('\\') + 1)..]
                : cleanName;

            member = new MemberAccount
            {
                Id = Guid.NewGuid().ToString(),
                Username = cleanName,
                DisplayName = displayName,
                Email = string.Empty,
                PasswordHash = PasswordHasherService.Hash(Guid.NewGuid().ToString("N")),
                Role = MemberRole.ReadOnly,
                CanViewSecrets = false,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                LastLoginAt = DateTime.UtcNow
            };

            await InsertMemberAsync(conn, dialect, member);
            return member;
        }

        if (!member.IsActive)
        {
            return null;
        }

        member.LastLoginAt = DateTime.UtcNow;
        using var upd = conn.CreateCommand();
        upd.CommandText = $"UPDATE Members SET LastLoginAt = {dialect.FormatParam("LastLoginAt")} WHERE Id = {dialect.FormatParam("Id")}";
        upd.AddParam(dialect, "LastLoginAt", member.LastLoginAt.Value.ToString("O", CultureInfo.InvariantCulture));
        upd.AddParam(dialect, "Id", member.Id);
        await upd.ExecuteNonQueryAsync();

        return member;
    }

    public async Task<List<MemberAccount>> GetAllMembersAsync()
    {
        var config = _configResolver();
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        var list = new List<MemberAccount>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Username, DisplayName, Email, PasswordHash, Role, CanViewSecrets, IsActive, CreatedAt, LastLoginAt
            FROM Members
            ORDER BY Username ASC
            """;

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(ReadMember(reader));
        }

        return list;
    }

    public async Task<MemberAccount?> GetByIdAsync(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT Id, Username, DisplayName, Email, PasswordHash, Role, CanViewSecrets, IsActive, CreatedAt, LastLoginAt
            FROM Members
            WHERE Id = {dialect.FormatParam("Id")}
            """;
        cmd.AddParam(dialect, "Id", id);

        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadMember(reader) : null;
    }

    public async Task<MemberAccount> CreateMemberAsync(
        string username,
        string displayName,
        string email,
        string password,
        MemberRole role,
        bool canViewSecrets)
    {
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("Username không được để trống.", nameof(username));
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Mật khẩu không được để trống.", nameof(password));

        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        var existing = await GetByUsernameInternalAsync(conn, dialect, username.Trim());
        if (existing != null)
        {
            throw new InvalidOperationException($"Tài khoản '{username.Trim()}' đã tồn tại.");
        }

        var member = new MemberAccount
        {
            Id = Guid.NewGuid().ToString(),
            Username = username.Trim(),
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? username.Trim() : displayName.Trim(),
            Email = email?.Trim() ?? string.Empty,
            PasswordHash = PasswordHasherService.Hash(password),
            Role = role,
            CanViewSecrets = role is MemberRole.Admin or MemberRole.Editor || canViewSecrets,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        await InsertMemberAsync(conn, dialect, member);
        return member;
    }

    public async Task UpdateMemberAsync(string id, string displayName, string email, MemberRole role, bool canViewSecrets, bool isActive)
    {
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            UPDATE Members
            SET DisplayName = {dialect.FormatParam("DisplayName")},
                Email = {dialect.FormatParam("Email")},
                Role = {dialect.FormatParam("Role")},
                CanViewSecrets = {dialect.FormatParam("CanViewSecrets")},
                IsActive = {dialect.FormatParam("IsActive")}
            WHERE Id = {dialect.FormatParam("Id")}
            """;

        cmd.AddParam(dialect, "DisplayName", displayName?.Trim() ?? string.Empty);
        cmd.AddParam(dialect, "Email", email?.Trim() ?? string.Empty);
        cmd.AddParam(dialect, "Role", (int)role);
        cmd.AddParam(dialect, "CanViewSecrets", (role is MemberRole.Admin or MemberRole.Editor || canViewSecrets) ? 1 : 0);
        cmd.AddParam(dialect, "IsActive", isActive ? 1 : 0);
        cmd.AddParam(dialect, "Id", id);

        await cmd.ExecuteNonQueryAsync();
    }

    public async Task ResetPasswordAsync(string id, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword))
            throw new ArgumentException("Mật khẩu mới không được để trống.", nameof(newPassword));

        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"UPDATE Members SET PasswordHash = {dialect.FormatParam("PasswordHash")} WHERE Id = {dialect.FormatParam("Id")}";
        cmd.AddParam(dialect, "PasswordHash", PasswordHasherService.Hash(newPassword));
        cmd.AddParam(dialect, "Id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteMemberAsync(string id)
    {
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"DELETE FROM Members WHERE Id = {dialect.FormatParam("Id")}";
        cmd.AddParam(dialect, "Id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task LogAuditAsync(
        string memberId,
        string username,
        string action,
        string entityType,
        string entityId,
        string summary,
        string? ipAddress = null)
    {
        try
        {
            var config = _configResolver();
            var dialect = DbDialectFactory.GetDialect(config.Provider);
            await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                INSERT INTO AuditLogs (Id, MemberId, Username, Action, EntityType, EntityId, Summary, IpAddress, CreatedAt)
                VALUES (
                    {dialect.FormatParam("Id")},
                    {dialect.FormatParam("MemberId")},
                    {dialect.FormatParam("Username")},
                    {dialect.FormatParam("Action")},
                    {dialect.FormatParam("EntityType")},
                    {dialect.FormatParam("EntityId")},
                    {dialect.FormatParam("Summary")},
                    {dialect.FormatParam("IpAddress")},
                    {dialect.FormatParam("CreatedAt")}
                )
                """;

            cmd.AddParam(dialect, "Id", Guid.NewGuid().ToString());
            cmd.AddParam(dialect, "MemberId", memberId ?? string.Empty);
            cmd.AddParam(dialect, "Username", username ?? string.Empty);
            cmd.AddParam(dialect, "Action", action ?? string.Empty);
            cmd.AddParam(dialect, "EntityType", entityType ?? string.Empty);
            cmd.AddParam(dialect, "EntityId", entityId ?? string.Empty);
            cmd.AddParam(dialect, "Summary", summary ?? string.Empty);
            cmd.AddParam(dialect, "IpAddress", ipAddress ?? string.Empty);
            cmd.AddParam(dialect, "CreatedAt", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));

            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Không làm gián đoạn nghiệp vụ chính nếu ghi audit log lỗi
        }
    }

    public async Task<List<AuditLogEntry>> GetRecentAuditLogsAsync(int limit = 100)
    {
        var config = _configResolver();
        var dialect = DbDialectFactory.GetDialect(config.Provider);
        await using var conn = await DatabaseProviderFactory.OpenConnectionAsync(config, ensureSchema: true);

        int safeLimit = Math.Clamp(limit, 1, 1000);
        string sql = config.Provider switch
        {
            DatabaseProviderType.Oracle =>
                $"SELECT Id, MemberId, Username, Action, EntityType, EntityId, Summary, IpAddress, CreatedAt FROM AuditLogs ORDER BY CreatedAt DESC FETCH FIRST {safeLimit} ROWS ONLY",
            DatabaseProviderType.SqlServer =>
                $"SELECT TOP {safeLimit} Id, MemberId, Username, Action, EntityType, EntityId, Summary, IpAddress, CreatedAt FROM AuditLogs ORDER BY CreatedAt DESC",
            _ =>
                $"SELECT Id, MemberId, Username, Action, EntityType, EntityId, Summary, IpAddress, CreatedAt FROM AuditLogs ORDER BY CreatedAt DESC LIMIT {safeLimit}"
        };

        var list = new List<AuditLogEntry>();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new AuditLogEntry
            {
                Id = reader.GetSafeString(0),
                MemberId = reader.GetSafeString(1),
                Username = reader.GetSafeString(2),
                Action = reader.GetSafeString(3),
                EntityType = reader.GetSafeString(4),
                EntityId = reader.GetSafeString(5),
                Summary = reader.GetSafeString(6),
                IpAddress = reader.GetSafeString(7),
                CreatedAt = ParseUtcDate(reader.GetSafeString(8)) ?? DateTime.UtcNow
            });
        }

        return list;
    }

    private static async Task<MemberAccount?> GetByUsernameInternalAsync(DbConnection conn, IDbDialect dialect, string username)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT Id, Username, DisplayName, Email, PasswordHash, Role, CanViewSecrets, IsActive, CreatedAt, LastLoginAt
            FROM Members
            WHERE LOWER(Username) = LOWER({dialect.FormatParam("Username")})
            """;
        cmd.AddParam(dialect, "Username", username);

        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadMember(reader) : null;
    }

    private static async Task InsertMemberAsync(DbConnection conn, IDbDialect dialect, MemberAccount m)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO Members (Id, Username, DisplayName, Email, PasswordHash, Role, CanViewSecrets, IsActive, CreatedAt, LastLoginAt)
            VALUES (
                {dialect.FormatParam("Id")},
                {dialect.FormatParam("Username")},
                {dialect.FormatParam("DisplayName")},
                {dialect.FormatParam("Email")},
                {dialect.FormatParam("PasswordHash")},
                {dialect.FormatParam("Role")},
                {dialect.FormatParam("CanViewSecrets")},
                {dialect.FormatParam("IsActive")},
                {dialect.FormatParam("CreatedAt")},
                {dialect.FormatParam("LastLoginAt")}
            )
            """;

        cmd.AddParam(dialect, "Id", m.Id);
        cmd.AddParam(dialect, "Username", m.Username);
        cmd.AddParam(dialect, "DisplayName", m.DisplayName);
        cmd.AddParam(dialect, "Email", m.Email);
        cmd.AddParam(dialect, "PasswordHash", m.PasswordHash);
        cmd.AddParam(dialect, "Role", (int)m.Role);
        cmd.AddParam(dialect, "CanViewSecrets", m.CanViewSecrets ? 1 : 0);
        cmd.AddParam(dialect, "IsActive", m.IsActive ? 1 : 0);
        cmd.AddParam(dialect, "CreatedAt", m.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        cmd.AddParam(dialect, "LastLoginAt", m.LastLoginAt?.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync();
    }

    private static MemberAccount ReadMember(DbDataReader reader) => new()
    {
        Id = reader.GetSafeString(0),
        Username = reader.GetSafeString(1),
        DisplayName = reader.GetSafeString(2),
        Email = reader.GetSafeString(3),
        PasswordHash = reader.GetSafeString(4),
        Role = (MemberRole)reader.GetSafeInt32(5),
        CanViewSecrets = reader.GetSafeBool(6),
        IsActive = reader.GetSafeBool(7, true),
        CreatedAt = ParseUtcDate(reader.GetSafeString(8)) ?? DateTime.UtcNow,
        LastLoginAt = ParseUtcDate(reader.GetSafeString(9))
    };

    private static DateTime? ParseUtcDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
            ? dt
            : null;
    }
}

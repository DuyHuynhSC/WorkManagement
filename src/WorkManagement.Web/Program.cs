using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using MiniExcelLibs;
using WorkManagement.Data;
using WorkManagement.Helpers;
using WorkManagement.Models;
using WorkManagement.Services;
using WorkManagement.Web.Components;
using WorkManagement.Web.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.AccessDeniedPath = "/access-denied";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("RequireAdmin", p => p.RequireRole(nameof(MemberRole.Admin)));
    options.AddPolicy("RequireEditor", p => p.RequireRole(nameof(MemberRole.Admin), nameof(MemberRole.Editor)));
    options.AddPolicy("RequireViewer", p => p.RequireRole(nameof(MemberRole.Admin), nameof(MemberRole.Editor), nameof(MemberRole.ReadOnly)));
});

string? customDbCfgPath = builder.Configuration["WorkManagement:DatabaseConfigPath"];
var dbConfigService = new DatabaseConnectionConfigService(string.IsNullOrWhiteSpace(customDbCfgPath) ? null : customDbCfgPath);

builder.Services.AddSingleton(dbConfigService);
builder.Services.AddScoped<MemberAuthService>(sp => new MemberAuthService(sp.GetRequiredService<DatabaseConnectionConfigService>()));
builder.Services.AddScoped<ProjectRepository>(sp => new ProjectRepository(sp.GetRequiredService<DatabaseConnectionConfigService>()));
builder.Services.AddScoped<VmRepository>(sp => new VmRepository(sp.GetRequiredService<DatabaseConnectionConfigService>()));
builder.Services.AddScoped<SettingsRepository>(sp => new SettingsRepository(sp.GetRequiredService<DatabaseConnectionConfigService>()));
builder.Services.AddScoped<UserContextService>();

var app = builder.Build();

// Khởi tạo schema & tài khoản admin mặc định nếu DB sẵn sàng
try
{
    using var scope = app.Services.CreateScope();
    var authService = scope.ServiceProvider.GetRequiredService<MemberAuthService>();
    await authService.EnsureDefaultAdminAsync();
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Không thể khởi tạo schema DB khi startup (có thể cần cấu hình DB ở /database-settings).");
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();
app.MapStaticAssets();

// ==========================================
// AUTH & DOWNLOAD MINIMAL API ENDPOINTS
// ==========================================
static async Task SignInMemberAsync(HttpContext ctx, MemberAccount member, MemberAuthService authService, string method)
{
    var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, member.Id),
        new(ClaimTypes.Name, member.Username),
        new("DisplayName", member.DisplayName),
        new(ClaimTypes.Role, member.Role.ToString()),
        new("CanViewSecrets", member.EffectiveCanViewSecrets ? "true" : "false")
    };

    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(
        CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(identity),
        new AuthenticationProperties { IsPersistent = true });

    string ip = ctx.Connection.RemoteIpAddress?.ToString() ?? string.Empty;
    await authService.LogAuditAsync(member.Id, member.Username, "Login", "Auth", member.Id, $"Đăng nhập Web qua {method} (Role: {member.Role})", ip);
}

app.MapPost("/api/auth/login", async (HttpContext ctx, MemberAuthService authService) =>
{
    var form = await ctx.Request.ReadFormAsync();
    string username = form["username"].ToString().Trim();
    string password = form["password"].ToString();
    string returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/'))
    {
        returnUrl = "/";
    }

    var member = await authService.AuthenticateAsync(username, password);
    if (member == null)
    {
        return Results.Redirect("/login?error=invalid");
    }

    await SignInMemberAsync(ctx, member, authService, "Tài khoản hệ thống");
    return Results.Redirect(returnUrl);
}).DisableAntiforgery();

app.MapPost("/api/auth/login-windows", async (HttpContext ctx, MemberAuthService authService) =>
{
    var form = await ctx.Request.ReadFormAsync();
    string username = form["username"].ToString().Trim();
    string password = form["password"].ToString();
    string returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/'))
    {
        returnUrl = "/";
    }

    string? verifiedWinUser = WindowsAuthHelper.AuthenticateWindowsAccount(username, password);
    if (string.IsNullOrWhiteSpace(verifiedWinUser))
    {
        return Results.Redirect("/login?error=windows");
    }

    var member = await authService.GetOrCreateWindowsMemberAsync(verifiedWinUser);
    if (member == null)
    {
        return Results.Redirect("/login?error=locked");
    }

    await SignInMemberAsync(ctx, member, authService, "Tài khoản Windows");
    return Results.Redirect(returnUrl);
}).DisableAntiforgery();

app.MapPost("/api/auth/login-windows-current", async (HttpContext ctx, MemberAuthService authService) =>
{
    var remoteIp = ctx.Connection.RemoteIpAddress;
    if (remoteIp == null || !IPAddress.IsLoopback(remoteIp))
    {
        return Results.Redirect("/login?error=windows");
    }

    var form = await ctx.Request.ReadFormAsync();
    string returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrWhiteSpace(returnUrl) || !returnUrl.StartsWith('/'))
    {
        returnUrl = "/";
    }

    string? currentWinUser = WindowsAuthHelper.GetCurrentWindowsUsername();
    if (string.IsNullOrWhiteSpace(currentWinUser))
    {
        return Results.Redirect("/login?error=windows");
    }

    var member = await authService.GetOrCreateWindowsMemberAsync(currentWinUser);
    if (member == null)
    {
        return Results.Redirect("/login?error=locked");
    }

    await SignInMemberAsync(ctx, member, authService, "Windows Local Session");
    return Results.Redirect(returnUrl);
}).DisableAntiforgery();

app.MapPost("/api/auth/logout", async (HttpContext ctx) =>
{
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).DisableAntiforgery();

app.MapGet("/api/vms/{id}/rdp", (string id, VmRepository vmRepo) =>
{
    var vm = vmRepo.GetById(id);
    if (vm == null || string.IsNullOrWhiteSpace(vm.Ip))
    {
        return Results.NotFound();
    }

    var sb = new StringBuilder();
    sb.AppendLine($"full address:s:{vm.Ip.Trim()}");
    if (!string.IsNullOrWhiteSpace(vm.Username))
    {
        string user = string.IsNullOrWhiteSpace(vm.DomainOrWorkgroup)
            ? vm.Username.Trim()
            : $"{vm.DomainOrWorkgroup.Trim()}\\{vm.Username.Trim()}";
        sb.AppendLine($"username:s:{user}");
    }
    sb.AppendLine("prompt for credentials:i:1");
    sb.AppendLine("administrative session:i:1");

    string fileName = $"{(string.IsNullOrWhiteSpace(vm.MachineName) ? vm.Ip : vm.MachineName)}.rdp";
    return Results.File(Encoding.UTF8.GetBytes(sb.ToString()), "application/x-rdp", fileName);
}).RequireAuthorization();

app.MapGet("/api/export/vms", (HttpContext ctx, VmRepository vmRepo) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var vms = vmRepo.GetAll();
    var rows = vms.Select(v => new
    {
        v.No,
        v.Ip,
        v.MachineName,
        v.DomainOrWorkgroup,
        v.Os,
        v.Username,
        Password = user.EffectiveCanViewSecrets ? v.Password : "******",
        v.Tns,
        v.DatabaseName,
        v.OracleVersion,
        v.Tester,
        v.ExpirationDate,
        v.DbaUser,
        DbaPassword = user.EffectiveCanViewSecrets ? v.DbaPassword : "******",
        v.Notes
    }).ToList();

    using var ms = new MemoryStream();
    ms.SaveAs(rows);
    return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"VMs_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
}).RequireAuthorization();

app.MapGet("/api/export/projects", (HttpContext ctx, ProjectRepository projRepo) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var projects = projRepo.GetAll(isDeleted: false);
    var rows = projects.Select(p => new
    {
        p.No,
        p.ProjectName,
        p.Description,
        p.SourceFolder,
        p.TnsName,
        p.HostServer,
        p.ServiceName,
        p.Port,
        p.DbUsers,
        p.Tablespace,
        p.DbaUsername,
        DbaPassword = user.EffectiveCanViewSecrets ? p.DbaPassword : "******",
        p.PersonInCharge,
        p.Notes
    }).ToList();

    using var ms = new MemoryStream();
    ms.SaveAs(rows);
    return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Projects_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
}).RequireAuthorization();

app.MapPost("/api/vms/save", async (HttpContext ctx, VmRepository vmRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    string id = form["Id"].ToString().Trim();
    bool isNew = string.IsNullOrWhiteSpace(id);

    var existing = isNew ? null : vmRepo.GetById(id);
    var vm = existing ?? new VirtualMachineEntry { Id = Guid.NewGuid().ToString() };

    vm.No = form["No"].ToString();
    vm.Ip = form["Ip"].ToString();
    vm.MachineName = form["MachineName"].ToString();
    vm.DomainOrWorkgroup = form["DomainOrWorkgroup"].ToString();
    vm.Os = form["Os"].ToString();
    vm.Username = form["Username"].ToString();
    vm.Password = form["Password"].ToString();
    vm.Tns = form["Tns"].ToString();
    vm.DatabaseName = form["DatabaseName"].ToString();
    vm.OracleVersion = form["OracleVersion"].ToString();
    vm.DbaUser = form["DbaUser"].ToString();
    vm.DbaPassword = form["DbaPassword"].ToString();
    vm.Tester = form["Tester"].ToString();
    vm.ExpirationDate = string.IsNullOrWhiteSpace(form["ExpirationDate"].ToString()) ? "Vô hạn" : form["ExpirationDate"].ToString();
    vm.Notes = form["Notes"].ToString();

    var all = vmRepo.GetAll();
    int sortOrder = isNew ? all.Count : Math.Max(0, all.FindIndex(x => x.Id == vm.Id));
    vmRepo.Upsert(vm, sortOrder);
    await authService.LogAuditAsync(user.MemberId, user.Username, isNew ? "Create" : "Update", "VM", vm.Id, $"{(isNew ? "Thêm" : "Cập nhật")} VM {vm.MachineName} ({vm.Ip})");
    return Results.Redirect("/vms?toast=" + Uri.EscapeDataString("Đã lưu thông tin máy ảo."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/vms/{id}/toggle-favorite", async (string id, HttpContext ctx, VmRepository vmRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var all = vmRepo.GetAll();
    var idx = all.FindIndex(v => v.Id == id);
    if (idx >= 0)
    {
        var vm = all[idx];
        vm.IsFavorite = !vm.IsFavorite;
        vmRepo.Upsert(vm, idx);
        await authService.LogAuditAsync(user.MemberId, user.Username, "Update", "VM", vm.Id, $"Đổi trạng thái Yêu thích VM {vm.MachineName}: {vm.IsFavorite}");
    }
    return Results.Redirect("/vms");
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/vms/{id}/delete", async (string id, HttpContext ctx, VmRepository vmRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var vm = vmRepo.GetById(id);
    vmRepo.Delete(id);
    await authService.LogAuditAsync(user.MemberId, user.Username, "Delete", "VM", id, $"Xóa VM {vm?.MachineName ?? id} ({vm?.Ip})");
    return Results.Redirect("/vms?toast=" + Uri.EscapeDataString("Đã xóa máy ảo."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/projects/save", async (HttpContext ctx, ProjectRepository projRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    string id = form["Id"].ToString().Trim();
    bool isNew = string.IsNullOrWhiteSpace(id);

    var existing = isNew ? null : projRepo.GetById(id, isDeleted: false);
    var p = existing ?? new ProjectEntry { Id = Guid.NewGuid().ToString() };

    p.No = form["No"].ToString();
    p.ProjectName = form["ProjectName"].ToString();
    p.SourceFolder = form["SourceFolder"].ToString();
    p.TnsName = form["TnsName"].ToString();
    p.HostServer = form["HostServer"].ToString();
    p.ServiceName = string.IsNullOrWhiteSpace(form["ServiceName"].ToString()) ? "ORCL" : form["ServiceName"].ToString();
    p.Port = string.IsNullOrWhiteSpace(form["Port"].ToString()) ? "1521" : form["Port"].ToString();
    p.DbUsers = form["DbUsers"].ToString();
    p.Tablespace = form["Tablespace"].ToString();
    p.DbaUsername = string.IsNullOrWhiteSpace(form["DbaUsername"].ToString()) ? "SYSTEM" : form["DbaUsername"].ToString();
    p.DbaPassword = form["DbaPassword"].ToString();
    p.PersonInCharge = form["PersonInCharge"].ToString();
    p.Description = form["Description"].ToString();

    var all = projRepo.GetAll(isDeleted: false);
    int sortOrder = isNew ? all.Count : Math.Max(0, all.FindIndex(x => x.Id == p.Id));
    projRepo.Upsert(p, isDeleted: false, sortOrder: sortOrder);
    await authService.LogAuditAsync(user.MemberId, user.Username, isNew ? "Create" : "Update", "Project", p.Id, $"{(isNew ? "Thêm" : "Cập nhật")} dự án {p.ProjectName}");
    return Results.Redirect("/projects?toast=" + Uri.EscapeDataString("Đã lưu thông tin dự án."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/projects/{id}/clone", async (string id, HttpContext ctx, ProjectRepository projRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var p = projRepo.GetById(id, isDeleted: false);
    if (p != null)
    {
        var clone = p.CloneAsNew($"{p.ProjectName} - Copy");
        var all = projRepo.GetAll(isDeleted: false);
        projRepo.Upsert(clone, isDeleted: false, sortOrder: all.Count);
        await authService.LogAuditAsync(user.MemberId, user.Username, "Create", "Project", clone.Id, $"Nhân bản dự án {p.ProjectName} -> {clone.ProjectName}");
    }
    return Results.Redirect("/projects?toast=" + Uri.EscapeDataString("Đã nhân bản dự án."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/projects/{id}/delete", async (string id, HttpContext ctx, ProjectRepository projRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var p = projRepo.GetById(id, isDeleted: false);
    if (p != null)
    {
        projRepo.MoveToDeleted(new[] { p });
        await authService.LogAuditAsync(user.MemberId, user.Username, "Delete", "Project", p.Id, $"Chuyển dự án {p.ProjectName} vào thùng rác");
    }
    return Results.Redirect("/projects?toast=" + Uri.EscapeDataString("Đã chuyển dự án vào thùng rác."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/deleted-projects/{id}/restore", async (string id, HttpContext ctx, ProjectRepository projRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var p = projRepo.GetById(id, isDeleted: true);
    if (p != null)
    {
        projRepo.RestoreProjects(new[] { p });
        await authService.LogAuditAsync(user.MemberId, user.Username, "Restore", "Project", p.Id, $"Khôi phục dự án {p.ProjectName}");
    }
    return Results.Redirect("/deleted-projects?toast=" + Uri.EscapeDataString("Đã khôi phục dự án."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/deleted-projects/{id}/delete", async (string id, HttpContext ctx, ProjectRepository projRepo, MemberAuthService authService) =>
{
    var user = UserContextService.FromPrincipal(ctx.User);
    var p = projRepo.GetById(id, isDeleted: true);
    projRepo.Delete(id, isDeleted: true);
    await authService.LogAuditAsync(user.MemberId, user.Username, "Delete", "Project", id, $"Xóa vĩnh viễn dự án {p?.ProjectName ?? id}");
    return Results.Redirect("/deleted-projects?toast=" + Uri.EscapeDataString("Đã xóa vĩnh viễn dự án."));
}).RequireAuthorization("RequireEditor").DisableAntiforgery();

app.MapPost("/api/members/create", async (HttpContext ctx, MemberAuthService authService) =>
{
    var currentUser = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    try
    {
        string username = form["Username"].ToString();
        string displayName = form["DisplayName"].ToString();
        string email = form["Email"].ToString();
        string password = form["Password"].ToString();
        Enum.TryParse<MemberRole>(form["Role"].ToString(), out var role);
        bool canViewSecrets = form["CanViewSecrets"].ToString() == "on";

        var created = await authService.CreateMemberAsync(username, displayName, email, password, role, canViewSecrets);
        await authService.LogAuditAsync(currentUser.MemberId, currentUser.Username, "Create", "Member", created.Id, $"Tạo thành viên {created.Username} (Role: {created.Role})");
        return Results.Redirect("/members?toast=" + Uri.EscapeDataString($"Đã tạo tài khoản '{created.Username}'."));
    }
    catch (Exception ex)
    {
        return Results.Redirect("/members?error=" + Uri.EscapeDataString(ex.Message));
    }
}).RequireAuthorization("RequireAdmin").DisableAntiforgery();

app.MapPost("/api/members/update", async (HttpContext ctx, MemberAuthService authService) =>
{
    var currentUser = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    string id = form["Id"].ToString();
    string displayName = form["DisplayName"].ToString();
    string email = form["Email"].ToString();
    Enum.TryParse<MemberRole>(form["Role"].ToString(), out var role);
    bool canViewSecrets = form["CanViewSecrets"].ToString() == "on";
    bool isActive = form["IsActive"].ToString() == "on";

    await authService.UpdateMemberAsync(id, displayName, email, role, canViewSecrets, isActive);
    await authService.LogAuditAsync(currentUser.MemberId, currentUser.Username, "Update", "Member", id, $"Cập nhật quyền thành viên: Role={role}, Active={isActive}");
    return Results.Redirect("/members?toast=" + Uri.EscapeDataString("Đã cập nhật thông tin thành viên."));
}).RequireAuthorization("RequireAdmin").DisableAntiforgery();

app.MapPost("/api/members/reset-password", async (HttpContext ctx, MemberAuthService authService) =>
{
    var currentUser = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    try
    {
        string id = form["Id"].ToString();
        string newPwd = form["NewPassword"].ToString();
        await authService.ResetPasswordAsync(id, newPwd);
        await authService.LogAuditAsync(currentUser.MemberId, currentUser.Username, "Update", "Member", id, "Đặt lại mật khẩu thành viên");
        return Results.Redirect("/members?toast=" + Uri.EscapeDataString("Đã đặt lại mật khẩu."));
    }
    catch (Exception ex)
    {
        return Results.Redirect("/members?error=" + Uri.EscapeDataString(ex.Message));
    }
}).RequireAuthorization("RequireAdmin").DisableAntiforgery();

app.MapPost("/api/members/{id}/delete", async (string id, HttpContext ctx, MemberAuthService authService) =>
{
    var currentUser = UserContextService.FromPrincipal(ctx.User);
    await authService.DeleteMemberAsync(id);
    await authService.LogAuditAsync(currentUser.MemberId, currentUser.Username, "Delete", "Member", id, $"Xóa thành viên {id}");
    return Results.Redirect("/members?toast=" + Uri.EscapeDataString("Đã xóa thành viên."));
}).RequireAuthorization("RequireAdmin").DisableAntiforgery();

app.MapPost("/api/database/action", async (HttpContext ctx, DatabaseConnectionConfigService dbCfgSvc, MemberAuthService authService) =>
{
    var currentUser = UserContextService.FromPrincipal(ctx.User);
    var form = await ctx.Request.ReadFormAsync();
    string action = form["Action"].ToString();
    Enum.TryParse<DatabaseProviderType>(form["Provider"].ToString(), out var provider);
    int.TryParse(form["Port"].ToString(), out int port);

    var cfg = dbCfgSvc.Load();
    cfg.Provider = provider;
    cfg.SqliteFilePath = string.IsNullOrWhiteSpace(form["SqliteFilePath"].ToString()) ? DatabaseConnectionConfig.GetDefaultSqlitePath() : form["SqliteFilePath"].ToString().Trim();
    cfg.Host = form["Host"].ToString().Trim();
    cfg.Port = port > 0 ? port : (provider == DatabaseProviderType.SqlServer ? 1433 : 1521);
    cfg.DatabaseName = form["DatabaseName"].ToString().Trim();
    cfg.Username = form["Username"].ToString().Trim();
    if (!string.IsNullOrEmpty(form["Password"].ToString())) cfg.Password = form["Password"].ToString();
    cfg.Schema = form["Schema"].ToString().Trim();
    cfg.OracleUseSid = form["OracleUseSid"].ToString() == "on";
    cfg.SharedEncryptionMasterKey = form["SharedEncryptionMasterKey"].ToString().Trim();

    if (action == "test")
    {
        var (ok, msg, ver) = await DatabaseProviderFactory.TestConnectionAsync(cfg);
        string full = ok && !string.IsNullOrWhiteSpace(ver) ? $"{msg} ({ver})" : msg;
        return Results.Redirect($"/database-settings?ok={(ok ? "1" : "0")}&msg={Uri.EscapeDataString(full)}");
    }

    if (action == "init")
    {
        try
        {
            await using (var conn = await DatabaseProviderFactory.OpenConnectionAsync(cfg, ensureSchema: true)) { }
            await new MemberAuthService(cfg).EnsureDefaultAdminAsync();
            return Results.Redirect($"/database-settings?ok=1&msg={Uri.EscapeDataString($"Đã khởi tạo schema & tài khoản admin mặc định trên {cfg.GetDisplaySummary()}.")}");
        }
        catch (Exception ex)
        {
            return Results.Redirect($"/database-settings?ok=0&msg={Uri.EscapeDataString($"Lỗi khởi tạo schema: {ex.Message}")}");
        }
    }

    dbCfgSvc.Save(cfg);
    await authService.LogAuditAsync(currentUser.MemberId, currentUser.Username, "ConfigChange", "DatabaseConfig", "db", $"Đổi cấu hình DB sang {cfg.GetDisplaySummary()}");
    return Results.Redirect($"/database-settings?ok=1&msg={Uri.EscapeDataString($"Đã lưu cấu hình: {cfg.GetDisplaySummary()}.")}");
}).RequireAuthorization("RequireAdmin").DisableAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

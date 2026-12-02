using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using MiniExcelLibs;
using WorkManagement.Data;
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

// ==========================================
// AUTH & DOWNLOAD MINIMAL API ENDPOINTS
// ==========================================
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
    await authService.LogAuditAsync(member.Id, member.Username, "Login", "Auth", member.Id, $"Đăng nhập Web thành công (Role: {member.Role})", ip);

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

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

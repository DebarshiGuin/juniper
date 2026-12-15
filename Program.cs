using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var demo = config.GetValue<bool>("Demo:Enabled");
var username = config["Staff:Username"] ?? "staff";
var password = config["Staff:Password"];
var storage = Directory.CreateDirectory("App_Data");
if (!OperatingSystem.IsWindows())
    File.SetUnixFileMode(storage.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
if (string.IsNullOrEmpty(password))
{
    const string path = "App_Data/staff-password.txt";
    if (!File.Exists(path)) File.WriteAllText(path, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
    password = File.ReadAllText(path).Trim();
}
if (password.Length < 12 || string.IsNullOrWhiteSpace(username))
    throw new InvalidOperationException("Set a username and a staff password of at least 12 characters.");

var sqlServer = string.Equals(config["DatabaseProvider"], "SqlServer", StringComparison.OrdinalIgnoreCase);
var connection = config.GetConnectionString("Bookings") ?? (sqlServer
    ? throw new InvalidOperationException("Provide ConnectionStrings__Bookings for SQL Server.")
    : $"Data Source=App_Data/{(demo ? "demo" : "schedule")}.db");
builder.Services.AddDbContext<Schedule>(o => {
    if (sqlServer) o.UseSqlServer(connection);
    else o.UseSqlite(connection);
});
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 16384);
builder.Services.AddDataProtection().PersistKeysToFileSystem(storage.CreateSubdirectory("keys"));
builder.Services.AddMemoryCache();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "juniper.staff";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = config.GetValue<bool>("SecureCookies") ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(1);
    o.SlidingExpiration = false;
    o.Events.OnValidatePrincipal = ev => {
        var id = ev.Principal?.FindFirstValue(ClaimTypes.Sid);
        if (id == null || !ev.HttpContext.RequestServices.GetRequiredService<IMemoryCache>().TryGetValue(id, out _))
            ev.RejectPrincipal();
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToLogin = ev => { ev.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ev => { ev.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = 429;
    foreach (var (name, limit) in new[] { ("login", 5), ("write", 20) })
        options.AddPolicy(name, ctx => RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "local",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Schedule>();
    await db.Database.EnsureCreatedAsync();
    if (demo) await db.Populate();
}

app.Use(async (ctx, next) => {
    var headers = ctx.Response.Headers;
    headers["Content-Security-Policy"] = "default-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Content-Type-Options"] = "nosniff";
    if (ctx.Request.Path.StartsWithSegments("/api")) headers.CacheControl = "no-store";
    if (ctx.Request.Path.StartsWithSegments("/api/staff") && HttpMethods.IsPost(ctx.Request.Method)
        && ctx.Request.Headers["X-Staff-Request"].ToString() != "1")
    {
        await Calendar.Error("Missing staff request header.").ExecuteAsync(ctx);
        return;
    }
    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapGet("/catalog", (HttpContext ctx) => {
    var today = DateOnly.FromDateTime(Calendar.Now);
    return new { services = Calendar.Services, providers = Calendar.Advisors, timezone = Calendar.Zone,
        today, lastDate = today.AddDays(30), demo, signedIn = ctx.User.Identity?.IsAuthenticated == true };
});
api.MapGet("/availability", Calendar.Availability);
api.MapGet("/next", Calendar.Next);
api.MapPost("/bookings", Calendar.Book).RequireRateLimiting("write");
api.MapPost("/bookings/cancel", Calendar.Cancel).RequireRateLimiting("write");

async Task<IResult> Enter(HttpContext ctx, bool guest)
{
    var cache = ctx.RequestServices.GetRequiredService<IMemoryCache>();
    if (ctx.User.FindFirstValue(ClaimTypes.Sid) is string old) cache.Remove(old);
    string sid = Guid.NewGuid().ToString("N");
    cache.Set(sid, true, TimeSpan.FromHours(1));
    var identity = new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.Name, guest ? "Demo guest" : username),
        new Claim(ClaimTypes.Sid, sid),
        new Claim(ClaimTypes.Role, guest ? "Guest" : "Staff")
    }, CookieAuthenticationDefaults.AuthenticationScheme);
    ctx.User = new ClaimsPrincipal(identity);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, ctx.User);
    return Results.Ok(Staff.Identity(ctx));
}

api.MapPost("/staff/login", async (HttpContext ctx, Credentials input) => {
    if (!CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(input.Password ?? "")),
            SHA256.HashData(Encoding.UTF8.GetBytes(password))) || username != input.Username)
        return Calendar.Error("Check your username and password.", 401);
    return await Enter(ctx, false);
}).RequireRateLimiting("login");
api.MapPost("/staff/demo", async (HttpContext ctx) =>
    demo ? await Enter(ctx, true) : Calendar.Error("Guest access is off.", 404)).RequireRateLimiting("login");
var dashboard = api.MapGroup("/staff").RequireAuthorization();
dashboard.MapGet("/session", (HttpContext ctx) => Results.Ok(Staff.Identity(ctx)));
dashboard.MapPost("/logout", async (HttpContext ctx, IMemoryCache cache) => {
    cache.Remove(ctx.User.FindFirstValue(ClaimTypes.Sid)!);
    await ctx.SignOutAsync();
    return Results.Ok(new { signedOut = true });
}).RequireRateLimiting("write");
dashboard.MapGet("/appointments", Staff.List);
dashboard.MapPost("/appointments/{id:int}/cancel", (int id, HttpContext ctx, Schedule db) =>
    Staff.Change(id, false, ctx, db)).RequireRateLimiting("write");
dashboard.MapGet("/blocks", Staff.Blocks);
dashboard.MapPost("/blocks", Staff.Block).RequireRateLimiting("write");
dashboard.MapPost("/blocks/{id:int}/release", (int id, HttpContext ctx, Schedule db) =>
    Staff.Change(id, true, ctx, db)).RequireRateLimiting("write");
app.Run();

record Credentials(string? Username, string? Password);

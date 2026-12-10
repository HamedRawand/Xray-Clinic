using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using NasimXray.Api.Data;
using NasimXray.Api.Services;
using NasimXray.Shared.Enums;
using Serilog;

// As a Windows Service the working directory is System32, so anchor everything (appsettings.json, relative paths)
// to the folder the exe lives in.
if (Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService())
    Directory.SetCurrentDirectory(AppContext.BaseDirectory);

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseWindowsService(options => options.ServiceName = "DiagnosticClinicManagerServer");

// Per-server settings and secrets (database password, JWT secret, backup password, HTTPS certificate) live in
// %ProgramData%\DiagnosticClinicManager\server.settings.json — outside the install folder so upgrades never touch it,
// and written by the server setup script with an administrators-only ACL. Absent on a development machine.
var serverSettingsPath = Environment.GetEnvironmentVariable("DCM_SERVER_SETTINGS") // lets a test install use its own file
    ?? Path.Combine(NasimXray.Shared.AppFolders.Resolve(Environment.SpecialFolder.CommonApplicationData), "server.settings.json");
if (File.Exists(serverSettingsPath))
    builder.Configuration.AddJsonFile(serverSettingsPath, optional: false, reloadOnChange: false);

// Calling ConfigureKestrel with any explicit Listen call replaces --urls/ASPNETCORE_URLS entirely
// (confirmed via Kestrel's own startup warning) rather than adding to it — so once HTTPS needs
// explicit configuration, HTTP must be configured explicitly here too, not left to --urls.
var httpsSettings = builder.Configuration.GetSection(HttpsSettings.SectionName).Get<HttpsSettings>() ?? new HttpsSettings();
var httpPort = builder.Configuration.GetValue("Http:Port", 5080);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(httpPort);

    if (httpsSettings.Enabled)
    {
        if (string.IsNullOrWhiteSpace(httpsSettings.PfxPath) || !File.Exists(httpsSettings.PfxPath))
            throw new InvalidOperationException($"Https:Enabled is true but Https:PfxPath ('{httpsSettings.PfxPath}') was not found.");

        options.ListenAnyIP(httpsSettings.Port, listenOptions =>
            listenOptions.UseHttps(ServerCertificate.Load(httpsSettings.PfxPath, httpsSettings.PfxPassword)));
    }
});

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    // ASP.NET Core and EF Core write at Information level the FULL URL of every request (with the query string: patient names and phone
    // numbers typed into a search box) and the text of every SQL statement. Only warnings and errors of the framework are wanted in
    // the log; the program's own messages and the one-line request summary (method, path, status, time) stay.
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", Serilog.Events.LogEventLevel.Information)
    .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Warning)
    .WriteTo.Console()
    .WriteTo.File(
        // ProgramData (not LocalAppData): a service account has no useful profile folder, and an admin needs one known place to look.
        Path.Combine(NasimXray.Shared.AppFolders.Resolve(Environment.SpecialFolder.CommonApplicationData), "Logs", "api_.log"),
        rollingInterval: RollingInterval.Day)
    .Enrich.FromLogContext()
    .CreateLogger();
builder.Host.UseSerilog();

// A server that dies while starting (for example a certificate it cannot load) would otherwise leave nothing but a
// Windows Event Log entry; put the reason into the server's own log file as well.
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
{
    Log.Fatal(e.ExceptionObject as Exception, "The server stopped because of an unhandled exception");
    Log.CloseAndFlush();
};

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Clinic API", Version = "v1" });
    var bearerScheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter a valid JWT access token.",
    };
    c.AddSecurityDefinition("Bearer", bearerScheme);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        { new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }, [] },
    });
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default")));

builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));
builder.Services.AddScoped<AuthService>();
// Sign-in throttling (per user name + network address, temporary) and the per-request "is this account still allowed" check.
builder.Services.Configure<SecuritySettings>(builder.Configuration.GetSection(SecuritySettings.SectionName));
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<UserStatusCache>();
builder.Services.AddScoped<AuditService>();

builder.Services.Configure<ClinicSettings>(builder.Configuration.GetSection(ClinicSettings.SectionName));
builder.Services.AddSingleton<ClinicClock>();

builder.Services.Configure<BackupSettings>(builder.Configuration.GetSection(BackupSettings.SectionName));
builder.Services.AddScoped<BackupService>();
builder.Services.AddHostedService<BackupSchedulerService>();

var jwtSettings = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
    ?? throw new InvalidOperationException("Jwt configuration section is missing.");

if (string.IsNullOrWhiteSpace(jwtSettings.Secret))
    throw new InvalidOperationException(
        "Jwt:Secret is not configured. Set it via user-secrets (dev) or the Jwt__Secret environment variable (production) — never commit a real secret to appsettings.json.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Convert.FromBase64String(jwtSettings.Secret)),
            // Microsoft.IdentityModel's default ClockSkew is 5 minutes — far more generous than
            // this app needs, and it means Jwt:AccessTokenMinutes doesn't reflect the token's
            // real accepted lifetime. 30s tolerates ordinary clock drift between the server and
            // clinic PCs without silently extending the token's effective life by 5x.
            ClockSkew = TimeSpan.FromSeconds(30),
        };

        options.Events = new JwtBearerEvents
        {
            // A valid signature is not enough: the account must still exist, be active and not be locked. This is what makes
            // "deactivate user" take effect at once instead of when the (up to 30 minute) access token runs out.
            OnTokenValidated = async context =>
            {
                if (!int.TryParse(context.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId))
                {
                    context.Fail("The token has no user.");
                    return;
                }

                var status = await context.HttpContext.RequestServices.GetRequiredService<UserStatusCache>().GetAsync(userId);
                if (!status.Exists || !status.IsActive || status.IsLocked)
                    context.Fail("This account is not active.");
            },
        };
    });

builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    foreach (var permission in Enum.GetValues<Permission>())
    {
        options.AddPolicy(permission.ToString(), policy =>
            policy.Requirements.Add(new PermissionRequirement(permission)));
    }
});

var app = builder.Build();

// An exception nobody handled becomes a plain 400/409 with a sentence where that is the truth (a value too long, a duplicate, a record
// changed by someone else), otherwise an empty 500. Never any SQL, path or stack trace; the details go to the log.
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var (status, message) = NasimXray.Api.Services.ApiErrors.Describe(error);
    if (status >= 500) Log.Error(error, "Unhandled error on {Method} {Path}", context.Request.Method, context.Request.Path.Value);
    else if (status != 499) Log.Warning("Request refused ({Status}) on {Method} {Path}: {Reason}", status, context.Request.Method, context.Request.Path.Value, error?.GetType().Name);

    context.Response.StatusCode = status;
    if (message is not null) await context.Response.WriteAsJsonAsync(new { message });
}));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbSeeder.SeedAsync(db, builder.Configuration["Seed:InitialAdminPassword"], allowDevelopmentDefault: app.Environment.IsDevelopment());
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseSerilogRequestLogging();
// Deliberately NOT calling app.UseHttpsRedirection() — until every clinic PC has gone through
// the client's trust-on-first-use certificate pinning flow (ServerSettingsWindow), a silent
// HTTP→HTTPS redirect would break them: their ApiClient only wires up the pinned-thumbprint
// validation callback when explicitly configured for an https:// base URL, so a client still
// pointed at http:// that gets redirected hits a generic, unfixable TLS trust failure instead of
// the intended "trust this certificate" prompt. HTTP and HTTPS are both available; each clinic
// PC opts into HTTPS explicitly via Server Settings when ready, not all-at-once via a redirect.
app.UseAuthentication();

// An account that still has to change its password (a new user, or after an administrator's reset) may do nothing else until it
// has: this used to be enforced only by the client's window. Sign-in, token refresh, the password change itself and the public
// system information stay open.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        !context.Request.Path.StartsWithSegments("/api/auth") &&
        !context.Request.Path.StartsWithSegments("/api/system") &&
        int.TryParse(context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId))
    {
        var status = await context.RequestServices.GetRequiredService<UserStatusCache>().GetAsync(userId);
        if (status.MustChangePassword)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = "You must change your password before continuing." });
            return;
        }
    }

    await next();
});

app.UseAuthorization();
app.MapControllers();

// Public (the sign-in screen asks before anyone has an account): the server's version and the oldest client it works with.
app.MapGet("/api/system/version", () => new
{
    version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.0.0",
    minClientVersion = NasimXray.Shared.Compatibility.MinClientVersion,
}).AllowAnonymous();

app.Run();

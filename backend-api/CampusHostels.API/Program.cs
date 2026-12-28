using AutoMapper;
using CampusHostels.API.API.Extensions;
using CampusHostels.API.API.Middleware;
using CampusHostels.API.Application.Mapping;
using CampusHostels.API.Application.Services;
using CampusHostels.API.Application.BackgroundServices;
using CampusHostels.API.Application.Interfaces;
using CampusHostels.API.Application.Validators;
using CampusHostels.API.Infrastructure.Data;
using CampusHostels.API.Infrastructure.Repositories;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using DotNetEnv;
using Serilog;
using Hangfire;
using Hangfire.PostgreSql;

var builder = WebApplication.CreateBuilder(args);
// The repository-root .env is shared by local projects; Docker supplies its own env_file,
// and integration tests provide their own isolated configuration.
if (!builder.Environment.IsEnvironment("Testing"))
{
    var sharedEnvFile = FindRepositoryEnvFile();
    if (sharedEnvFile is not null)
    {
        Env.Load(sharedEnvFile);
    }
}

// Include values loaded from the shared .env file.
builder.Configuration.AddEnvironmentVariables();

if (!builder.Environment.IsDevelopment())
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        // Production traffic is expected through the host proxy and Docker Nginx.
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
        options.ForwardLimit = 2;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

// Secrets are never committed: they come from environment variables or the git-ignored .env file.
// Refuse to start without them (and without a strong signing key) rather than falling back to
// a weak or shared default.
var configuredJwtKey = builder.Configuration["JwtSettings:SecretKey"];
if (string.IsNullOrWhiteSpace(configuredJwtKey) || configuredJwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "JwtSettings:SecretKey is missing or shorter than 32 characters. Set JwtSettings__SecretKey in the " +
        ".env file or environment (generate one with: openssl rand -base64 48). The image server must use the same value.");
}

if (string.IsNullOrWhiteSpace(builder.Configuration.GetConnectionString("DefaultConnection")))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is not set. Set ConnectionStrings__DefaultConnection in the .env file or environment.");
}

if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    var appBaseUrl = builder.Configuration["App:BaseUrl"];
    if (string.IsNullOrWhiteSpace(appBaseUrl) ||
        !Uri.TryCreate(appBaseUrl, UriKind.Absolute, out var parsedAppBaseUrl) ||
        (parsedAppBaseUrl.Scheme != Uri.UriSchemeHttps && parsedAppBaseUrl.Scheme != Uri.UriSchemeHttp))
    {
        throw new InvalidOperationException(
            "App:BaseUrl is missing or invalid. Set App__BaseUrl to this environment's public site URL " +
            "(for example https://hostel.example.com) so email and payment links point to the correct site.");
    }
}

#region Core MVC & API
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.OpenApiInfo
    {
        Title = "CampusHostels API",
        Version = "v1"
    });

    // Add JWT Bearer Authorization
    c.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "Enter JWT token like: Bearer {your token}"
    });

    c.AddSecurityRequirement(_ => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        {
            new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", null, null),
            new List<string>()
        }
    });
});
#endregion

#region AutoMapper
builder.Services.AddSingleton<IMapper>(_ =>
{
    var config = new MapperConfiguration(cfg =>
        cfg.AddProfile(new MappingProfile()),
        Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
    return config.CreateMapper();
});
#endregion

#region Repositories
builder.Services.AddScoped<IPropertyRepository, EfPropertyRepository>();
builder.Services.AddScoped<IUnitRepository, EfUnitRepository>();
builder.Services.AddScoped<ITenancyRepository, EfTenancyRepository>();
builder.Services.AddScoped<IMessageRepository, EfMessageRepository>();
builder.Services.AddScoped<IReviewRatingRepository, EfReviewRatingRepository>();
builder.Services.AddScoped<IManagerPushSubscriptionRepository, EfManagerPushSubscriptionRepository>();
#endregion

#region Services
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<ILoginOtpService, LoginOtpService>();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IManagerService, ManagerService>();
builder.Services.AddScoped<IManagerTokenService, ManagerTokenService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<ITenancyService, TenancyService>();
builder.Services.AddScoped<IWhatsAppService, WhatsAppService>();
builder.Services.AddScoped<EmailService>(); // Not interface-based since it's only used internally by other services
builder.Services.AddEmailSender(builder.Configuration); // Email:Provider selects Smtp (default) or SendGrid
builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();
builder.Services.AddScoped<IReviewRating, ReviewRatingService>();
builder.Services.AddScoped<IManagerPushSubscriptionService, ManagerPushSubscriptionService>();
builder.Services.AddScoped<IAuthAuditService, AuthAuditService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IReportsService, ReportsService>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddScoped<IManagedPaymentsService, ManagedPaymentsService>();
builder.Services.AddScoped<IManagedTenantsService, ManagedTenantsService>();
builder.Services.AddScoped<IManagedPropertiesService, ManagedPropertiesService>();
builder.Services.AddHttpClient<IPushNotificationService, PushNotificationService>();
builder.Services.AddScoped<IManagerActivityNotifier, ManagerActivityNotifier>();
#endregion

#region Background Service
// builder.Services.AddHostedService<MyWorker>();   //uncomment this to get the MyWorker background service running
if (!builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddHostedService<AuthAuditRetentionService>();
    builder.Services.AddHangfire(config =>
        config.UsePostgreSqlStorage(options =>
            options.UseNpgsqlConnection(
                builder.Configuration.GetConnectionString("DefaultConnection"))));

    builder.Services.AddHangfireServer();
}
#endregion

#region WhatsApp Service (Whapi.Cloud)
builder.Services.AddHttpClient<IWhatsAppService, WhatsAppService>(); // Configuration and token handling is done inside the service constructor
#endregion

// #region Email Service (SendGrid)
// builder.Services.AddTransient<EmailService>();
// #endregion

#region Paystack
builder.Services.AddHttpClient<CampusHostels.API.Application.Interfaces.IPaystackService, CampusHostels.API.Application.Services.PaystackService>((client) =>
{
    var baseUrl = builder.Configuration["Paystack:BaseUrl"] ?? "https://api.paystack.co/";
    client.BaseAddress = new Uri(baseUrl);
    client.DefaultRequestHeaders.Accept.Add(new System.Net.Http.Headers.MediaTypeWithQualityHeaderValue("application/json"));
    var secret = builder.Configuration["Paystack:SecretKey"];
    if (!string.IsNullOrEmpty(secret))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secret);
    }
});
#endregion

#region Database
if (builder.Environment.IsEnvironment("Testing"))
{
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
}
else if (builder.Environment.IsDevelopment())
{
    Console.WriteLine("DEVELOPMENT: Using PostgreSQL database");

    var originalConn = builder.Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;
    var resolvedConn = ResolveSqlitePath(originalConn, builder.Environment.ContentRootPath);

    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseNpgsql(resolvedConn));
}
else
{
    Console.WriteLine("PRODUCTION: Using PostgreSQL database");

    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
}
#endregion

#region Authentication & Authorization
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"] ?? throw new Exception("JwtSettings:SecretKey not configured");
var issuer = jwtSettings["Issuer"] ?? "CampusHostels";
var audience = jwtSettings["Audience"] ?? "CampusHostelsUsers";

var signingKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(secretKey));

var tokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
{
    ValidateIssuerSigningKey = true,
    IssuerSigningKey = signingKey,
    ValidateIssuer = true,
    ValidIssuer = issuer,
    ValidateAudience = true,
    ValidAudience = audience,
    ValidateLifetime = true,
    ClockSkew = TimeSpan.Zero
};

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = tokenValidationParameters;

    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var logger = context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Logging.ILogger<Program>>();
            try
            {
                var authHeader = context.Request.Headers["Authorization"].FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    // Trim prefix, surrounding quotes and whitespace
                    var token = authHeader.Substring("Bearer ".Length).Trim().Trim('"').Trim();
                    if (!string.IsNullOrEmpty(token))
                    {
                        logger?.LogTrace("Received Bearer token for {Method} {Path}.", context.Request.Method, context.Request.Path);
                        context.Token = token;
                    }
                }
            }
            catch (Exception ex)
            {
                logger?.LogWarning(ex, "Error processing Authorization header");
            }

            return Task.CompletedTask;
        },

        OnAuthenticationFailed = context =>
        {
            var logger = context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Logging.ILogger<Program>>();
            logger?.LogWarning(context.Exception, "JWT authentication failed");
            return Task.CompletedTask;
        },

        OnTokenValidated = async context =>
        {
            try
            {
                var principal = context.Principal;
                if (principal is null || !principal.HasClaim("scope", "manager"))
                {
                    return;
                }

                if (!Guid.TryParse(principal.FindFirst("managerId")?.Value, out var managerId))
                {
                    context.Fail("Manager token is missing a valid managerId.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
                var manager = await db.Managers
                    .AsNoTracking()
                    .FirstOrDefaultAsync(item => item.ManagerId == managerId);

                if (manager is null || !manager.IsActive)
                {
                    context.Fail("Manager account is inactive.");
                    return;
                }

                var tokenVersion = int.TryParse(principal.FindFirst("tokenVersion")?.Value, out var version)
                    ? version
                    : 0;
                if (tokenVersion != manager.TokenVersion)
                {
                    context.Fail("Manager session has been revoked.");
                }
            }
            catch (Exception ex)
            {
                var logger = context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Logging.ILogger<Program>>();
                logger?.LogWarning(ex, "Manager session validation failed");
                context.Fail("Manager session validation failed.");
            }
        },

        OnChallenge = context =>
        {
            var logger = context.HttpContext.RequestServices.GetService<Microsoft.Extensions.Logging.ILogger<Program>>();
            logger?.LogWarning("JWT challenge: {Error} - {ErrorDescription}", context.Error, context.ErrorDescription);
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization(CampusHostels.API.API.Extensions.AuthorizationPolicies.Configure);
#endregion


#region CORS
var configuredCorsOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>();
var corsOrigins = configuredCorsOrigins is { Length: > 0 }
    ? configuredCorsOrigins
    : [
        "http://localhost:5000",
        "https://localhost:5000",
        "http://localhost:5173",      // React dev server (campushostel-fe)
        "http://localhost:5174",      // React dev server (campushostel-admin)
        "https://campushostels.duckdns.org"
    ];
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.WithOrigins(corsOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});
#endregion

#region FluentValidation
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddValidatorsFromAssemblyContaining<RegisterDtoValidator>();
#endregion

#region Logging
builder.Host.UseSerilog((context, configuration) =>
    configuration.ReadFrom.Configuration(context.Configuration));
#endregion

var app = builder.Build();

app.UseForwardedHeaders();

#region Run hangfire backgrond job
if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

    recurringJobManager.AddOrUpdate<TenancyJob>(
        "tenancy-check-job",
        job => job.CheckTenancies(CancellationToken.None),
        app.Environment.IsDevelopment() ? Cron.Minutely : Cron.Daily, // use Daily later
        new RecurringJobOptions
        {
            TimeZone = TimeZoneInfo.Utc
        });

    // Service reminders about an ending tenancy (3 months, 1 month, 1 week, 1 day). Idempotent, so a daily run is enough.
    recurringJobManager.AddOrUpdate<TenancyReminderJob>(
        "tenancy-reminder-job",
        job => job.SendDueReminders(CancellationToken.None),
        Cron.Daily(8),
        new RecurringJobOptions
        {
            TimeZone = TimeZoneInfo.Utc
        });

    recurringJobManager.AddOrUpdate<ManagerPasswordExpiryJob>(
        "manager-password-expiry-job",
        job => job.EnforcePasswordRotation(),
        Cron.Daily,
        new RecurringJobOptions
        {
            TimeZone = TimeZoneInfo.Utc
        });
}
#endregion

#region Middleware Pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseDeveloperExceptionPage();


    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var migrationLogger = app.Services.GetRequiredService<ILogger<Program>>();

    try
    {
        dbContext.Database.Migrate();
        migrationLogger.LogInformation("Development database migrated.");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("PendingModelChangesWarning"))
    {
        migrationLogger.LogWarning("Pending model changes detected; using EnsureCreated() in development.");
        dbContext.Database.EnsureCreated();
    }
    catch (Exception ex)
    {
        migrationLogger.LogError(ex, "Development database migration failed.");
    }
}
else
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseCors("AllowReactApp");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
// The job dashboard exposes job arguments and lets people re-run jobs, so it is off unless explicitly enabled
// (Hangfire:DashboardEnabled=true) and, when on, only reachable from the machine itself.
if (!app.Environment.IsEnvironment("Testing")
    && (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Hangfire:DashboardEnabled")))
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new Hangfire.Dashboard.LocalRequestsOnlyAuthorizationFilter()]
    });
}

await SuperManagerBootstrap.RunAsync(app.Services, app.Configuration);

var appLogger = app.Services.GetRequiredService<ILogger<Program>>();
foreach (var url in app.Urls)
{
    appLogger.LogInformation("API listening at {Url}", url);
}

app.Run();

static string? FindRepositoryEnvFile()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (directory is not null)
    {
        var envFile = Path.Combine(directory.FullName, ".env");
        if (File.Exists(envFile) && File.Exists(Path.Combine(directory.FullName, "docker-compose.yml")))
        {
            return envFile;
        }

        directory = directory.Parent;
    }

    return null;
}
#endregion

#region Helpers
static string ResolveSqlitePath(string connectionString, string? contentRoot)
{
    try
    {
        const string key = "Data Source=";
        var idx = connectionString.IndexOf(key, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return connectionString;

        var pathPart = connectionString[(idx + key.Length)..];
        var semicolon = pathPart.IndexOf(';');
        var relativePath = semicolon >= 0 ? pathPart[..semicolon] : pathPart;

        if (Path.IsPathRooted(relativePath)) return connectionString;

        var basePath = contentRoot ?? AppContext.BaseDirectory;
        var absPath = Path.GetFullPath(Path.Combine(basePath, relativePath));

        return key + absPath + (semicolon >= 0 ? pathPart[semicolon..] : string.Empty);
    }
    catch
    {
        return connectionString;
    }
}
#endregion

// Expose Program for integration tests
public partial class Program { }

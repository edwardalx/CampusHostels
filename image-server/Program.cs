using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using ImageServer;

// Local development reads secrets from the git-ignored repository-root .env file.
// Existing environment variables always win, so Docker/production settings are never overridden.
if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
{
    var sharedEnvFile = FindRepositoryEnvFile();
    if (sharedEnvFile is not null)
    {
        LoadDotEnv(sharedEnvFile);
    }
}

var builder = WebApplication.CreateBuilder(args);

// Must match backend-api's JwtSettings exactly (same SecretKey/Issuer/Audience) so a
// manager token issued by backend-api is also accepted here.
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"];
if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Length < 32)
{
    throw new InvalidOperationException(
        "JwtSettings:SecretKey is missing or shorter than 32 characters. Set JwtSettings__SecretKey in the environment " +
        "or the .env file; it must match the API's value.");
}
var issuer = jwtSettings["Issuer"] ?? "CampusHostels";
var audience = jwtSettings["Audience"] ?? "CampusHostelsUsers";

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("RequireManager", policy => policy
        .RequireClaim("scope", "manager")
        .RequireAssertion(context => !context.User.HasClaim("mustChangePassword", "true")));
});

var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
{
    options.AddPolicy("UploadClients", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
        }
        else
        {
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        }
    });
});

var storageSection = builder.Configuration.GetSection("Storage");
var storageRoot = Path.GetFullPath(storageSection["RootPath"] ?? "/campus-hostels");
var publicBaseUrl = (storageSection["PublicBaseUrl"] ?? "http://images.campushostels.duckdns.org/campus-hostels").TrimEnd('/');
var maxFileSizeBytes = storageSection.GetValue<long?>("MaxFileSizeBytes") ?? 12 * 1024 * 1024;
var imageOptions = new ImageProcessingOptions(
    MaxEdgePx: storageSection.GetValue<int?>("MaxEdgePx") ?? 1600,
    MinLongEdgePx: storageSection.GetValue<int?>("MinLongEdgePx") ?? 800,
    MinShortEdgePx: storageSection.GetValue<int?>("MinShortEdgePx") ?? 480,
    Quality: storageSection.GetValue<int?>("WebpQuality") ?? 82);
// Decoding is memory-hungry, so only a couple of uploads are processed at once.
var processingGate = new SemaphoreSlim(2);
var allowedExtensions = new HashSet<string>(
    storageSection.GetSection("AllowedExtensions").Get<string[]>() ?? [".jpg", ".jpeg", ".png", ".webp"],
    StringComparer.OrdinalIgnoreCase);
var categories = new HashSet<string>(
    storageSection.GetSection("Categories").Get<string[]>() ?? ["properties", "rooms", "amenities"],
    StringComparer.OrdinalIgnoreCase);

foreach (var category in categories)
{
    Directory.CreateDirectory(Path.Combine(storageRoot, category));
}

var app = builder.Build();

// One-off tidy-up of images uploaded before resizing existed:  dotnet ImageServer.dll --normalize [--apply]
// Without --apply it only reports what would change. Files keep their name and format, so saved links still work.
if (args.Contains("--normalize"))
{
    return NormalizeExisting(storageRoot, categories, imageOptions, apply: args.Contains("--apply"));
}

app.UseCors("UploadClients");
app.UseAuthentication();
app.UseAuthorization();

// Uploaded images are served back out publicly (they're embedded via <img> tags across the
// public site), so static file serving is intentionally not gated behind auth.
foreach (var category in categories)
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(Path.Combine(storageRoot, category)),
        RequestPath = $"/campus-hostels/{category}",
        ContentTypeProvider = new FileExtensionContentTypeProvider()
    });
}

app.MapPost("/campus-hostels/{category}/upload", async (string category, HttpRequest request) =>
{
    if (!categories.Contains(category))
    {
        return Results.BadRequest(new { error = $"Unknown category '{category}'. Allowed: {string.Join(", ", categories)}" });
    }

    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Expected multipart/form-data." });
    }

    var form = await request.ReadFormAsync();
    var file = form.Files["file"];
    if (file is null || file.Length == 0)
    {
        return Results.BadRequest(new { error = "No file was uploaded. Expected a form field named 'file'." });
    }

    if (file.Length > maxFileSizeBytes)
    {
        return Results.BadRequest(new { error = $"File exceeds the maximum allowed size of {maxFileSizeBytes / (1024 * 1024)}MB." });
    }

    var extension = Path.GetExtension(file.FileName);
    if (string.IsNullOrEmpty(extension) || !allowedExtensions.Contains(extension))
    {
        return Results.BadRequest(new { error = $"Unsupported file type '{extension}'. Allowed: {string.Join(", ", allowedExtensions)}" });
    }

    // Optional "name" form field (e.g. "Chiss Towers" or "Chiss Towers room 12") makes the
    // stored file identifiable: chiss-towers-room-12-1.jpg, -2.jpg, ... Falls back to a GUID.
    // Check the content really is an image, then standardise it (orientation, size, format, no metadata).
    ProcessedImage processed;
    await processingGate.WaitAsync();
    try
    {
        await using var upload = file.OpenReadStream();
        processed = ImageProcessor.Process(upload, imageOptions);
    }
    catch (ImageRejectedException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
    finally
    {
        processingGate.Release();
    }

    var slug = Slugify(form["name"].ToString());
    var extensionLower = processed.Extension;
    string fileName;
    FileStream? stream = null;

    if (slug.Length == 0)
    {
        fileName = $"{Guid.NewGuid():N}{extensionLower}";
        stream = new FileStream(Path.Combine(storageRoot, category, fileName), FileMode.CreateNew);
    }
    else
    {
        // CreateNew is atomic, so concurrent uploads can't claim the same number.
        for (var n = 1; stream is null; n++)
        {
            fileName = $"{slug}-{n}{extensionLower}";
            try
            {
                stream = new FileStream(Path.Combine(storageRoot, category, fileName), FileMode.CreateNew);
            }
            catch (IOException) when (File.Exists(Path.Combine(storageRoot, category, $"{slug}-{n}{extensionLower}")))
            {
                // Number taken; try the next one.
            }
        }
        fileName = Path.GetFileName(stream.Name);
    }

    await using (stream)
    {
        await stream.WriteAsync(processed.Bytes);
    }

    // "path" is environment-independent; clients should store it and prefix their own image host.
    return Results.Ok(new
    {
        url = $"{publicBaseUrl}/{category}/{fileName}",
        path = $"/campus-hostels/{category}/{fileName}",
        width = processed.Width,
        height = processed.Height
    });
}).RequireAuthorization("RequireManager");

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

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

static void LoadDotEnv(string path)
{
    if (!File.Exists(path)) return;
    foreach (var rawLine in File.ReadAllLines(path))
    {
        var line = rawLine.Trim();
        if (line.Length == 0 || line.StartsWith('#')) continue;
        var separator = line.IndexOf('=');
        if (separator <= 0) continue;

        var key = line[..separator].Trim();
        var value = line[(separator + 1)..].Trim();
        if (value.Length >= 2 && value[0] == value[^1] && (value[0] == '"' || value[0] == '\''))
        {
            value = value[1..^1];
        }

        if (Environment.GetEnvironmentVariable(key) is null)
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }
}

static int NormalizeExisting(string storageRoot, IEnumerable<string> categories, ImageProcessingOptions options, bool apply)
{
    var changed = 0;
    var failed = 0;
    foreach (var category in categories)
    {
        var folder = Path.Combine(storageRoot, category);
        if (!Directory.Exists(folder)) continue;

        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".webp")) continue;

            try
            {
                byte[] original = File.ReadAllBytes(path);
                if (!ImageProcessor.NeedsNormalising(new MemoryStream(original), options)) continue;

                changed++;
                if (!apply)
                {
                    Console.WriteLine($"would normalise {category}/{Path.GetFileName(path)} ({original.Length / 1024} KB)");
                    continue;
                }

                var result = ImageProcessor.Process(new MemoryStream(original), options, keepOriginalFormat: true);
                File.WriteAllBytes(path, result.Bytes);
                Console.WriteLine($"normalised {category}/{Path.GetFileName(path)}: {original.Length / 1024} KB -> {result.Bytes.Length / 1024} KB ({result.Width}x{result.Height})");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"skipped {category}/{Path.GetFileName(path)}: {ex.Message}");
            }
        }
    }

    Console.WriteLine(apply
        ? $"Done: {changed - failed} normalised, {failed} skipped."
        : $"Dry run: {changed} images would change. Re-run with --apply (after backing up the storage folder) to rewrite them.");
    return failed == 0 ? 0 : 1;
}

static string Slugify(string? value)
{
    if (string.IsNullOrWhiteSpace(value)) return "";
    var sb = new StringBuilder();
    foreach (var c in value.Trim().ToLowerInvariant())
    {
        if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
        else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
    }
    var slug = sb.ToString().Trim('-');
    return slug.Length > 80 ? slug[..80].Trim('-') : slug;
}

app.Run();
return 0;

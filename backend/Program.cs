using System.Text;
using Backend;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET") ?? "change-me";
var jwtExpireMinutes = int.TryParse(Environment.GetEnvironmentVariable("JWT_EXPIRE_MINUTES"), out var exp)
    ? exp
    : 60;
var dbPath = Environment.GetEnvironmentVariable("DB_PATH") ?? "./app.db";
var corsOrigins = Environment.GetEnvironmentVariable("CORS_ORIGINS") ?? "http://localhost:8000";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ValidateLifetime = true,
            NameClaimType = System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub,
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(corsOrigins.Split(",", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// Ensure DB exists
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

// No-cache for APIs
app.Use(async (ctx, next) =>
{
    await next();
    if (ctx.Request.Path.StartsWithSegments("/api"))
    {
        ctx.Response.Headers["Cache-Control"] = "no-store";
    }
});

// Serve frontend static files
var frontendRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "frontend"));
if (!Directory.Exists(frontendRoot))
{
    frontendRoot = Path.Combine(AppContext.BaseDirectory, "frontend");
}

var fileProvider = new PhysicalFileProvider(frontendRoot);
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = fileProvider });
app.UseStaticFiles(new StaticFileOptions { FileProvider = fileProvider });

app.MapPost("/api/signup", async (SignupRequest payload, AppDbContext db) =>
{
    if (await db.Users.AnyAsync(u => u.Username == payload.Username))
        return Results.BadRequest(new { detail = "Username already exists" });

    if (await db.Users.AnyAsync(u => u.Email == payload.Email))
        return Results.BadRequest(new { detail = "Email already exists" });

    var user = new User
    {
        Username = payload.Username,
        Email = payload.Email,
        PasswordHash = Auth.HashPassword(payload.Password),
        CreatedAt = DateTime.UtcNow,
        LastLogin = null
    };

    db.Users.Add(user);
    await db.SaveChangesAsync();

    return Results.Created($"/api/users/{user.Id}", new { id = user.Id, username = user.Username, email = user.Email });
});

app.MapPost("/api/login", async (LoginRequest payload, AppDbContext db) =>
{
    var user = await db.Users.FirstOrDefaultAsync(u => u.Username == payload.Identifier || u.Email == payload.Identifier);
    if (user == null || !Auth.VerifyPassword(payload.Password, user.PasswordHash))
        return Results.Json(new { detail = "Invalid credentials" }, statusCode: 401);

    user.LastLogin = DateTime.UtcNow;
    await db.SaveChangesAsync();

    var token = Auth.CreateToken(user.Username, jwtSecret, jwtExpireMinutes);
    return Results.Ok(new { access_token = token, token_type = "bearer", expires_in_minutes = jwtExpireMinutes });
});

app.MapGet("/api/dashboard", (HttpContext ctx) =>
{
    var sectors = DataLoader.LoadSectors();
    var stocks = DataLoader.LoadStocks();
    var outperformingSectors = sectors.Count(s => s.Outperforming);
    var outperformingStocks = stocks.Count(s => s.Outperforming);
    var rsiSignal = outperformingSectors > 0 ? "Strong" : "Neutral";
    var username = ctx.User?.Identity?.Name ?? "User";

    return Results.Ok(new
    {
        message = $"Welcome {username}",
        cards = new[]
        {
            new { title = "Outperforming Sectors", value = outperformingSectors },
            new { title = "Outperforming Stocks", value = outperformingStocks },
            new { title = "RSI Signal", value = rsiSignal },
        },
        totals = new { sectors = sectors.Count, stocks = stocks.Count }
    });
}).RequireAuthorization();

app.MapGet("/api/stocks", () => Results.Ok(new { stocks = DataLoader.LoadStocks() }))
   .RequireAuthorization();

app.MapGet("/api/sectors", () => Results.Ok(new { sectors = DataLoader.LoadSectors() }))
   .RequireAuthorization();

app.MapGet("/api/metadata", () =>
{
    var metadataPath = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "metadata.json");
    if (!File.Exists(metadataPath))
    {
        metadataPath = Path.Combine(AppContext.BaseDirectory, "metadata.json");
    }
    if (File.Exists(metadataPath))
    {
        var json = File.ReadAllText(metadataPath);
        return Results.Ok(System.Text.Json.JsonSerializer.Deserialize<object>(json));
    }
    return Results.Ok(new { last_updated_utc = DateTime.UtcNow.ToString("o") });
});

app.Run();

record SignupRequest(string Username, string Email, string Password);
record LoginRequest(string Identifier, string Password);

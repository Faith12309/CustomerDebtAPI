using CustomerDebtAPI.Data;
using CustomerDebtAPI.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

// ====================== JWT Authentication ======================
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"])),

            // Security improvements
            ClockSkew = TimeSpan.Zero,               // No tolerance for expired tokens
            RequireExpirationTime = true,
            
        };
    });

builder.Services.AddAuthorization();

// ====================== CORS ======================
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins(
                "http://localhost:5173",
                "https://customer-debt-frontend.vercel.app"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

// ====================== Current store ======================
// Tells the database which store the logged-in user belongs to
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentStore, CurrentStore>();

// ====================== Database ======================
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    ));

// ====================== Email ======================
builder.Services.AddScoped<IEmailService, EmailService>();

// ====================== Swagger ======================
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "CustomerDebtAPI", Version = "v1" });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT Token"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseCors("AllowReact");

// ====================== Pipeline ======================

// Swagger only in Development
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Security Headers
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("X-XSS-Protection", "1; mode=block");
    await next();
});

app.UseStaticFiles();

// Uploads folder
var uploadsPath = Path.Combine(Directory.GetCurrentDirectory(), "Uploads");
Directory.CreateDirectory(uploadsPath);

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/Uploads"
});

app.UseCors("AllowReact");

app.UseAuthentication();

// Every login token must belong to a store that is switched on.
// (The Superadmin has no store.) Old tokens without a store, or tokens of a store
// that was switched off, are rejected, so the user is sent back to the login page.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true &&
        !context.User.IsInRole("Superadmin"))
    {
        var storeClaim = context.User.FindFirst("store_id")?.Value;
        var storeOk = false;

        if (int.TryParse(storeClaim, out var storeId))
        {
            var db = context.RequestServices.GetRequiredService<ApplicationDbContext>();
            storeOk = await db.Stores.AnyAsync(st => st.Id == storeId && st.IsActive);
        }

        if (!storeOk)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new
            {
                code = "STORE_NOT_AVAILABLE",
                message = "Please log in again."
            });
            return;
        }
    }

    await next();
});

// A user who still has a temporary password can only change the password.
// Everything else is blocked until they do.
app.Use(async (context, next) =>
{
    var mustChange = context.User.Identity?.IsAuthenticated == true &&
                     context.User.HasClaim("must_change_password", "true");

    if (mustChange &&
        !context.Request.Path.StartsWithSegments("/api/Auth/change-password", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new
        {
            code = "PASSWORD_CHANGE_REQUIRED",
            message = "Please set a new password first."
        });
        return;
    }

    await next();
});

app.UseAuthorization();

app.MapControllers();

// ====================== Superadmin (created once) ======================
// If there is no Superadmin yet and "Superadmin:Username" and "Superadmin:Password" are set
// (in appsettings.Production.json or user secrets, never in git), the account is created
// when the app starts. The password is temporary: it must be changed at the first login.
app.Lifetime.ApplicationStarted.Register(() =>
{
    try
    {
        var username = app.Configuration["Superadmin:Username"]?.Trim();
        var password = app.Configuration["Superadmin:Password"];
        var email = app.Configuration["Superadmin:Email"]?.Trim();

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var exists = db.Users.IgnoreQueryFilters().Any(u => u.Role == "Superadmin");

        if (exists)
            return;

        if (db.Users.IgnoreQueryFilters().Any(u => u.Username.ToLower() == username.ToLower()))
        {
            app.Logger.LogWarning("Superadmin was not created: the username {Username} is already used.", username);
            return;
        }

        db.Users.Add(new CustomerDebtAPI.Models.User
        {
            Username = username,
            Email = string.IsNullOrWhiteSpace(email) ? null : email,
            Password = BCrypt.Net.BCrypt.HashPassword(password.Trim()),
            Role = "Superadmin",
            StoreId = null,
            MustChangePassword = true
        });

        db.SaveChanges();
        app.Logger.LogInformation("Superadmin account {Username} was created.", username);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "The Superadmin account could not be created.");
    }
});

app.Run();
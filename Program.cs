using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using student_room_finder_api.Data;
using student_room_finder_api.Services;
using student_room_finder_api.Authorization;
using student_room_finder_api.Hubs;
using Serilog;
using Serilog.Events;

// Configure Serilog before building the app
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", LogEventLevel.Information)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console(
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .WriteTo.File(
        path: "Logs/app-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 90,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
    .WriteTo.File(
        path: "Logs/errors-.log",
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 90,
        restrictedToMinimumLevel: LogEventLevel.Error,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}")
    .CreateLogger();

// Check for script commands (e.g., "dotnet run -- geocode-listings")
var commandArgs = Environment.GetCommandLineArgs();
if (commandArgs.Length > 1 && commandArgs[1] == "geocode-listings")
{
    Console.WriteLine("Running geocode-listings script...\n");
    
    var scriptBuilder = WebApplication.CreateBuilder(commandArgs);
    scriptBuilder.Host.UseSerilog();
    scriptBuilder.Configuration.AddJsonFile("appsettings.Secrets.json", optional: true, reloadOnChange: true);
    
    scriptBuilder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseNpgsql(scriptBuilder.Configuration.GetConnectionString("DefaultConnection")));
    
    scriptBuilder.Services.AddHttpClient<IGeocodingService, NominatimGeocodingService>();
    scriptBuilder.Services.AddScoped<IGeocodingService, NominatimGeocodingService>();
    
    var scriptApp = scriptBuilder.Build();
    
    using (var scope = scriptApp.Services.CreateScope())
    {
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var geocodingService = scope.ServiceProvider.GetRequiredService<IGeocodingService>();
        await student_room_finder_api.Scripts.GeocodeExistingListings.RunAsync(context, geocodingService);
    }
    
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Use Serilog for logging
builder.Host.UseSerilog();

// Load secrets configuration (not committed to Git)
builder.Configuration.AddJsonFile("appsettings.Secrets.json", optional: true, reloadOnChange: true);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Add Entity Framework
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["JwtSettings:Issuer"],
            ValidAudience = builder.Configuration["JwtSettings:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["JwtSettings:SecretKey"] ?? "your-super-secret-key-that-is-at-least-32-characters-long"))
        };
        
        // Read JWT token from cookie instead of Authorization header
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                // Try to get token from cookie first
                var token = context.Request.Cookies["auth_token"];
                
                if (!string.IsNullOrEmpty(token))
                {
                    context.Token = token;
                }
                // Fallback to Authorization header (for backward compatibility during migration)
                else if (context.Request.Headers.ContainsKey("Authorization"))
                {
                    var authHeader = context.Request.Headers["Authorization"].ToString();
                    if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        context.Token = authHeader.Substring("Bearer ".Length).Trim();
                    }
                }
                
                // For SignalR WebSocket connections, try to get token from query string
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs/chat"))
                {
                    context.Token = accessToken;
                }
                
                return Task.CompletedTask;
            }
        };
    })
    .AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["GoogleOAuth:ClientId"] ?? "";
        options.ClientSecret = builder.Configuration["GoogleOAuth:ClientSecret"] ?? "";
        options.CallbackPath = "/api/auth/google-callback";
    });

// Add Authorization with Policies
builder.Services.AddSingleton<IAuthorizationHandler, RoleRequirementHandler>();
builder.Services.AddAuthorization(options =>
{
  // Role-based policies
  options.AddPolicy(PolicyNames.RequireAdminRole, policy =>
    policy.Requirements.Add(new RoleRequirement("Admin")));
  
  options.AddPolicy(PolicyNames.RequireStaffRole, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff")));
  
  options.AddPolicy(PolicyNames.RequireStaffOrAdminRole, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff", "Admin")));
  
  options.AddPolicy(PolicyNames.RequireUserRole, policy =>
    policy.Requirements.Add(new RoleRequirement("User")));
  
  // Feature-based policies (Admin only)
  options.AddPolicy(PolicyNames.CanManageUsers, policy =>
    policy.Requirements.Add(new RoleRequirement("Admin")));
  
  options.AddPolicy(PolicyNames.CanManageRoles, policy =>
    policy.Requirements.Add(new RoleRequirement("Admin")));
  
  options.AddPolicy(PolicyNames.CanManageCategories, policy =>
    policy.Requirements.Add(new RoleRequirement("Admin")));
  
  // Feature-based policies (Staff & Admin)
  options.AddPolicy(PolicyNames.CanApproveListings, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff", "Admin")));
  
  options.AddPolicy(PolicyNames.CanViewAllListings, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff", "Admin")));
  
  options.AddPolicy(PolicyNames.CanManageAllListings, policy =>
    policy.Requirements.Add(new RoleRequirement("Admin"))); // Only Admin can restore
  
  options.AddPolicy(PolicyNames.CanDeleteAnyListing, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff", "Admin")));
  
  options.AddPolicy(PolicyNames.CanViewStatistics, policy =>
    policy.Requirements.Add(new RoleRequirement("Staff", "Admin")));
});

// Add SignalR
builder.Services.AddSignalR();

// Add CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAngularApp", policy =>
    {
        policy.WithOrigins("http://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials()
              .SetIsOriginAllowedToAllowWildcardSubdomains()
              .WithExposedHeaders("X-Total-Count", "X-Page", "X-Page-Size");
    });
});

// Add Services
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICloudinaryService, CloudinaryService>();
builder.Services.AddHttpClient<GeminiService>();
builder.Services.AddScoped<GeminiService>();

// Add Geocoding Service
builder.Services.AddHttpClient<IGeocodingService, NominatimGeocodingService>();
builder.Services.AddScoped<IGeocodingService, NominatimGeocodingService>();

// Add VIP & Wallet Services
builder.Services.AddScoped<IWalletService, WalletService>();
builder.Services.AddScoped<IVipService, VipService>();
builder.Services.AddHttpClient<IPayOSService, PayOSService>();

// Add Audit Service
builder.Services.AddScoped<IAuditService, AuditService>();

// Add Background Services
builder.Services.AddHostedService<ListingExpirationService>();
builder.Services.AddHostedService<TransactionCleanupService>();

// Add HttpContextAccessor for IP/UserAgent in AuditService
builder.Services.AddHttpContextAccessor();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Enable CORS
app.UseCors("AllowAngularApp");

// Add headers for Google OAuth
app.Use(async (context, next) =>
{
    context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
    context.Response.Headers["Cross-Origin-Embedder-Policy"] = "unsafe-none";
    await next();
});

app.UseHttpsRedirection();

// Authentication & Authorization
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Map SignalR hub
app.MapHub<ChatHub>("/hubs/chat");

// Ensure database is created
await EnsureDatabaseCreatedAsync(app);
await RunSqlMigrationsAsync(app);

app.Run();

static async Task EnsureDatabaseCreatedAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    try
    {
        await context.Database.EnsureCreatedAsync();
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while creating the database.");
    }
}

static async Task RunSqlMigrationsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    
    try
    {
        var sql = @"
-- Create AI Chat Sessions table
CREATE TABLE IF NOT EXISTS ai_chat_sessions (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    title character varying(200) NOT NULL DEFAULT 'Cuộc trò chuyện mới',
    created_at timestamp with time zone NOT NULL DEFAULT now(),
    updated_at timestamp with time zone NOT NULL DEFAULT now(),
    is_active boolean NOT NULL DEFAULT true
);

-- Create AI Chat Messages table
CREATE TABLE IF NOT EXISTS ai_chat_messages (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    session_id uuid NOT NULL REFERENCES ai_chat_sessions(id) ON DELETE CASCADE,
    role character varying(50) NOT NULL,
    content text NOT NULL,
    function_call text,
    function_response text,
    created_at timestamp with time zone NOT NULL DEFAULT now()
);

-- Create indexes
CREATE INDEX IF NOT EXISTS ix_ai_chat_sessions_user_id ON ai_chat_sessions(user_id);
CREATE INDEX IF NOT EXISTS ix_ai_chat_sessions_is_active ON ai_chat_sessions(is_active);
CREATE INDEX IF NOT EXISTS ix_ai_chat_messages_session_id ON ai_chat_messages(session_id);
";
        
        await context.Database.ExecuteSqlRawAsync(sql);
        logger.LogInformation("AI Chat tables migration completed successfully");
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "AI Chat tables may already exist or error occurred during migration");
    }
}

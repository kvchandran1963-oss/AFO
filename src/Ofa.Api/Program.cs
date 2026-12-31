using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;
using Ofa.Api.Filters;
using Ofa.Api.HostedServices;
using Ofa.Api.Middleware;
using Ofa.Api.Security;
using Ofa.Common.Models;
using Ofa.Infrastructure;
using Ofa.Infrastructure.Persistence;
using Ofa.Infrastructure.Tenancy;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .WriteTo.Console()
    .CreateLogger();
builder.Host.UseSerilog();

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddOfaInfrastructure(builder.Configuration);
builder.Services.AddHostedService<TenantProvisioningWorker>();

var jwtSection = builder.Configuration.GetSection("Jwt");
var signingKey = jwtSection["SigningKey"] ?? throw new InvalidOperationException("Jwt:SigningKey is required.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSection["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwtSection["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SuperAdminOnly", policy =>
        policy.RequireAuthenticatedUser().RequireClaim("is_super_admin", "true"));
});

var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? ["http://localhost:4200"];
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("X-Entitlements-Version", "X-Settings-Version", "X-Masters-Version"));
});

builder.Services.AddControllers(options =>
{
    options.Filters.Add<VersionHeaderFilter>();
})
.AddJsonOptions(opt =>
{
    opt.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
})
.ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var errors = context.ModelState
            .Where(kvp => kvp.Value?.Errors.Count > 0)
            .ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

        return new BadRequestObjectResult(ApiResponse<object>.Fail(
            "One or more validation errors occurred.",
            ErrorCodes.ValidationFailed,
            errors));
    };
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(opt =>
{
    opt.SwaggerDoc("v1", new OpenApiInfo { Title = "OFAPROJECT Enterprise ERP API", Version = "v1" });
    opt.OperationFilter<TenantHeaderOperationFilter>();
    opt.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Enter JWT Bearer token",
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });
    opt.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            []
        }
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var masterDb = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
    await DatabaseSchemaMigrator.EnsureOrMigrateMasterAsync(masterDb);
    await MasterCatalogSeeder.SeedAsync(masterDb);

    // Auto-migrate active tenant MySQL databases safely (zero data loss) on startup
    if (masterDb.Database.IsRelational())
    {
        var opts = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<TenancyOptions>>().Value;
        var clock = scope.ServiceProvider.GetRequiredService<Ofa.Common.Time.IClock>();
        var activeTenants = await masterDb.Tenants
            .Include(t => t.DataStore)
            .Where(t => t.Status == Ofa.Domain.Enums.TenantStatus.Active && t.DataStore != null)
            .ToListAsync();

        foreach (var tenant in activeTenants)
        {
            try
            {
                var ds = tenant.DataStore!;
                var user = Ofa.Common.Security.AesEncryptionHelper.Decrypt(ds.EncryptedUsername, opts.MasterKey);
                var pass = Ofa.Common.Security.AesEncryptionHelper.Decrypt(ds.EncryptedPassword, opts.MasterKey);
                var conn = $"Server={ds.Server};Port={ds.Port};Database={ds.DatabaseName};Uid={user};Pwd={pass};AllowPublicKeyRetrieval=True;SslMode=Preferred;";
                var dbOpt = new DbContextOptionsBuilder<TenantDbContext>()
                    .UseMySql(conn, ServerVersion.AutoDetect(conn))
                    .Options;
                await using var tdb = new TenantDbContext(dbOpt, clock);
                await DatabaseSchemaMigrator.EnsureOrMigrateTenantAsync(tdb);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Startup auto-migration skipped for tenant {TenantKey}", tenant.TenantKey);
            }
        }
    }
}

var enableSwagger = app.Environment.IsDevelopment()
    || builder.Configuration.GetValue("EnableSwagger", true);
if (enableSwagger)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();
app.MapControllers();

app.Run();

sealed class TenantHeaderOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-Tenant-Key",
            In = ParameterLocation.Header,
            Required = false,
            Description = "Target tenant key (optional when already inside JWT; omit for superadmin)"
        });
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "X-Branch-Id",
            In = ParameterLocation.Header,
            Required = false,
            Description = "Optional active branch ID"
        });
    }
}

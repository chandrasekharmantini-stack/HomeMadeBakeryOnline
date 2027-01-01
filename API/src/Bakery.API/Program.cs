using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Bakery.API.Extensions;
using Bakery.API.Filters;
using Bakery.API.Middleware;
using Bakery.Application;
using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Options;
using Bakery.Infrastructure;
using Bakery.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services));

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services
    .AddControllers(options => options.Filters.Add<ValidationFilter>())
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// Multipart uploads are bounded by ImageUpload:MaxFileSizeBytes (checked again in the service).
builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = 10 * 1024 * 1024);

// JWT options are bound lazily so configuration overrides (user-secrets, env vars, tests) are always honoured.
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(o => !string.IsNullOrEmpty(o.SigningKey) && Encoding.UTF8.GetByteCount(o.SigningKey) >= 32,
        "Jwt:SigningKey must be configured with at least 32 characters (use user-secrets or environment variables).")
    .ValidateOnStart();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, jwtOptions) =>
    {
        var jwt = jwtOptions.Value;
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "name",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            // Reject logged-out tokens and tokens issued before a password reset.
            OnTokenValidated = async context =>
            {
                var services = context.HttpContext.RequestServices;
                var ct = context.HttpContext.RequestAborted;
                var principal = context.Principal!;

                var tokenId = principal.GetTokenId();
                if (!string.IsNullOrEmpty(tokenId) &&
                    await services.GetRequiredService<ITokenRevocationService>().IsRevokedAsync(tokenId, ct))
                {
                    context.Fail("Token has been revoked.");
                    return;
                }

                var stamp = principal.FindFirst("sstamp")?.Value;
                var userIdValue = principal.FindFirst("sub")?.Value;
                if (!Guid.TryParse(userIdValue, out var userId) || string.IsNullOrEmpty(stamp) ||
                    !await services.GetRequiredService<IIdentityService>().IsSecurityStampCurrentAsync(userId, stamp, ct))
                {
                    context.Fail("Token is no longer valid.");
                }
            }
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.AdminOnly, p => p.RequireAuthenticatedUser().AddRequirements(new AdminRequirement()))
    .AddPolicy("CustomerOnly", p => p.RequireRole(Roles.Customer));

builder.Services.AddScoped<IAuthorizationHandler, AdminAuthorizationHandler>();
builder.Services.AddCors();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = config.GetValue("RateLimiting:AuthPermitLimit", 10),
                Window = TimeSpan.FromSeconds(config.GetValue("RateLimiting:AuthWindowSeconds", 60)),
                QueueLimit = 0
            });
    });
    options.AddPolicy("contact", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = config.GetValue("RateLimiting:ContactPermitLimit", 5),
                Window = TimeSpan.FromSeconds(config.GetValue("RateLimiting:ContactWindowSeconds", 60)),
                QueueLimit = 0
            });
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Homemade Bakery API",
        Version = "v1",
        Description = "Online shopping API for a homemade biscuits and cakes bakery."
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the JWT returned by /api/auth/login (without the 'Bearer ' prefix)."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });

    var xml = Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml");
    if (File.Exists(xml)) options.IncludeXmlComments(xml);
});

var app = builder.Build();

app.UseSerilogRequestLogging();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    await next();
});

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

if (app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/swagger/v1/swagger.json", "Homemade Bakery API v1"));
}

var uploads = app.Services.GetRequiredService<IOptions<ImageUploadOptions>>().Value;
var uploadRoot = Path.GetFullPath(Path.IsPathRooted(uploads.StorageRoot)
    ? uploads.StorageRoot
    : Path.Combine(app.Environment.ContentRootPath, uploads.StorageRoot));
Directory.CreateDirectory(uploadRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadRoot),
    RequestPath = uploads.PublicBasePath,
    ServeUnknownFileTypes = false,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=86400"
});

app.UseCors(policy =>
{
    var origins = app.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" })).AllowAnonymous();

app.Run();

public partial class Program
{
}

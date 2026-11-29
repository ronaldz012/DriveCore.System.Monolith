using System.Api.Middlewares;
using System.Api.Result;
using System.Threading.RateLimiting;
using Common;
using Common.Contracts.Seeder;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Module.Auth;
using Module.Auth.Domain.Entities;
using Module.Inventory;
using Module.Sales;
using System.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);


builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi(options =>
{
  options.AddDocumentTransformer((document, context, cancellationToken) =>
  {
    document.Info = new()
    {
      Title = "Sales API",
      Version = "v1"
    };
    document.Servers =
    [
        new() { Url = "https://localhost:5253" },
        new() { Url = "http://localhost:5264" }
    ];

    // Session cookie + X-Branch-Id are the two entry points of the API.
    document.Components ??= new Microsoft.OpenApi.Models.OpenApiComponents();
    document.Components.SecuritySchemes.Add("Session", new()
    {
      Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
      In = Microsoft.OpenApi.Models.ParameterLocation.Cookie,
      Name = "Identity.Application",
      Description = "Cookie de sesión establecida por POST /api/Auth/login"
    });

    document.Components.SecuritySchemes.Add("BranchId", new()
    {
      Type = Microsoft.OpenApi.Models.SecuritySchemeType.ApiKey,
      In = Microsoft.OpenApi.Models.ParameterLocation.Header,
      Name = "X-Branch-Id",
      Description = "IDs de sucursal separados por coma (ej: 1,2,3)"
    });

    var requirement = new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
    {
      {
        new() { Reference = new() { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "Session" } },
        Array.Empty<string>()
      },
      {
        new() { Reference = new() { Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme, Id = "BranchId" } },
        Array.Empty<string>()
      }
    };
    document.SecurityRequirements.Add(requirement);

    return Task.CompletedTask;
  });
});

builder.Services.AddHttpContextAccessor();

// ── Authentication: Identity cookies (self-hosted, no JWT/Auth0) ────────
// Cookie domain comes from config: ".mitalla.net" in production (app and api
// share the registrable domain, so the cookie is first-party for both);
// empty in dev so localhost works untouched.
var cookieDomain = builder.Configuration["Cookie:Domain"];

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies(o =>
    {
      o.ApplicationCookie!.Configure(cookie =>
      {
        cookie.Cookie.HttpOnly = true;
        // SameAsRequest: secure on production HTTPS, permissive on plain
        // local HTTP so the dev flow does not require certificates.
        cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        cookie.Cookie.SameSite = SameSiteMode.Lax;
        if (!string.IsNullOrEmpty(cookieDomain))
        {
          cookie.Cookie.Domain = cookieDomain;
        }
        cookie.SlidingExpiration = true;
        // Sliding span = the longest inactivity gap that survives without
        // re-login. Daily use and weekends renew it forever; a full week
        // without touching the system is what expires the session.
        cookie.ExpireTimeSpan = TimeSpan.FromDays(7);

        // API, not MVC: no redirects, just status codes.
        cookie.Events.OnRedirectToLogin = ctx =>
        {
          ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
          return Task.CompletedTask;
        };
        cookie.Events.OnRedirectToAccessDenied = ctx =>
        {
          ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
          return Task.CompletedTask;
        };
      });
    });

// CSRF: with cookies, cross-site requests ride the session automatically.
// The SPA must call GET /api/Auth/antiforgery once and echo the token in
// the X-XSRF-TOKEN header on every unsafe method.
builder.Services.AddAntiforgery(o =>
{
  o.Cookie.Name = "XSRF-TOKEN";
  o.HeaderName = "X-XSRF-TOKEN";
  o.Cookie.HttpOnly = false;
  o.Cookie.SameSite = SameSiteMode.Lax;
  o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});










builder.Services.AddCommon(builder.Configuration);

  builder.Services.AuthDependencyInjection(builder.Configuration);

  builder.Services.AddAppInfrastructure();
  builder.Services.AddInventory();
  builder.Services.AddSales();

builder.Services.AddControllers(options =>
{
  options.Filters.Add<ValidationFilter>();
});
// Desactivar el comportamiento automático de [ApiController]
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
  options.SuppressModelStateInvalidFilter = true;
});
builder.Services.AddMemoryCache();
//EXTRAER en un DI
builder.Services.AddSignalR();
//
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = retryAfter.ToString();

        await context.HttpContext.Response.WriteAsJsonAsync(new
        {
            StatusCode = 429,
            Title = "TooManyRequests",
            Detail = "Demasiadas peticiones. Intente nuevamente en unos segundos."
        }, cancellationToken: ct);
    };
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    {
        var isApiKey = ctx.Request.Headers.ContainsKey("X-Api-Key");
        var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var key = isApiKey ? $"{ip}:admin" : ip;
        var permitLimit = isApiKey ? 10 : 60;
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromSeconds(60),
            QueueLimit = 0,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        });
    });
});

builder.Services.AddCors(options =>
{
  options.AddPolicy("AllowAll", policy =>
  {
    // With cookie credentials a wide-open origin policy is a real hole:
    // origins come from config (empty in dev = allow everything, as before).
    var configuredOrigins = builder.Configuration
        .GetSection("Cors:Origins")
        .Get<string[]>() ?? [];

    if (configuredOrigins.Length == 0)
    {
      policy.SetIsOriginAllowed(_ => true);
    }
    else
    {
      policy.WithOrigins(configuredOrigins);
    }

    policy
      .AllowCredentials()
      .AllowAnyHeader()
      .AllowAnyMethod();
  });
});


var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
  var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Seeder");
  var seederSettings = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<Common.Services.SeederSettings>>().Value;
  if (seederSettings.Enabled)
  {
    logger.LogInformation("Seeder enabled (AdminEmail={AdminEmail}) - running DatabaseSeeder...", seederSettings.AdminEmail);
    var seeder = scope.ServiceProvider
      .GetRequiredService<DatabaseSeeder>();
    await seeder.SeedAllAsync();
    logger.LogInformation("Database seeding completed.");
  }
  else
  {
    logger.LogInformation("Seeder disabled - skipping DatabaseSeeder (Seeder:Enabled=false).");
  }
}

app.UseCors("AllowAll");
app.UseRateLimiter();
app.UseMiddleware<GlobalExceptionHandlerMiddleware>();

// Configure the HTTP request pipeline.

//app.MapHub<NotificationHub>("/hubs/notifications");
app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AntiforgeryMiddleware>();
app.UseMiddleware<TenantMiddleware>();

if (app.Environment.IsDevelopment())
{
  app.MapOpenApi(); // Mapea el JSON (/openapi/v1.json)
    
  app.MapScalarApiReference(options =>
  {
    options
      .WithTitle("Sales API")
      .WithTheme(ScalarTheme.Purple)
      .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
  });
}
app.MapControllers();
app.Run();



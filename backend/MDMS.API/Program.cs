using System.Text;
using System.Threading.RateLimiting;
using MDMS.API;
using MDMS.API.Middleware;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Authentication;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;

var isCliCommand = CliCommands.IsCliCommand(args);
var builder = WebApplication.CreateBuilder(args);

var jwtSettings = isCliCommand
    ? new JwtSettings
    {
        Key = "cli-placeholder-signing-key-at-least-32-chars",
        Issuer = "mdms-cli",
        Audience = "mdms-cli",
        AccessTokenMinutes = 60,
        RememberMeDays = 7
    }
    : JwtSettings.Load(builder.Configuration);

var enableDevUsers = builder.Environment.IsDevelopment()
    && string.Equals(builder.Configuration["SEED_DEV_USERS"], "true", StringComparison.OrdinalIgnoreCase);

builder.Services.AddControllers()
    .ConfigureApplicationPartManager(manager =>
        manager.FeatureProviders.Add(
            new DevelopmentOnlyControllerFeatureProvider(builder.Environment.IsDevelopment(), enableDevUsers)));
builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IForgotPasswordEmailRateLimiter, ForgotPasswordEmailRateLimiter>();
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(services => services.GetRequiredService<HttpCurrentUser>());
builder.Services.AddScoped<ICurrentUserService>(services => services.GetRequiredService<HttpCurrentUser>());
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = AuthCookieNames.CsrfHeader;
    options.Cookie.Name = AuthCookieNames.AntiforgeryCookie;
    options.Cookie.HttpOnly = true;
    var allowHttpCookies = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
    options.Cookie.SameSite = allowHttpCookies ? SameSiteMode.Lax : SameSiteMode.None;
    options.Cookie.SecurePolicy = allowHttpCookies
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too many requests",
            Detail = "Too many requests. Please try again later.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
    };

    var loginLimit = builder.Configuration.GetValue("RateLimiting:LoginPermitLimit", 20);
    options.AddPolicy("AuthLogin", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = loginLimit > 0 ? loginLimit : 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));

    var forgotIpLimit = builder.Configuration.GetValue("RateLimiting:ForgotPasswordIpLimit", 10);
    var forgotWindowMinutes = builder.Configuration.GetValue("RateLimiting:ForgotPasswordWindowMinutes", 15);
    options.AddPolicy("ForgotPassword", context => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = forgotIpLimit > 0 ? forgotIpLimit : 10,
            Window = TimeSpan.FromMinutes(forgotWindowMinutes > 0 ? forgotWindowMinutes : 15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
});

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key)),
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.Zero,
            NameClaimType = "sub",
            RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var authHeader = context.Request.Headers.Authorization.ToString();
                if (string.IsNullOrWhiteSpace(authHeader)
                    && context.Request.Cookies.TryGetValue(AuthCookieNames.SessionCookie, out var cookieToken)
                    && !string.IsNullOrWhiteSpace(cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = "Bearer";
                await JwtProblemDetailsWriter.WriteAsync(
                    context.HttpContext,
                    StatusCodes.Status401Unauthorized,
                    "Unauthorized",
                    "Authentication is required to access this resource.");
            },
            OnTokenValidated = async context =>
            {
                var subject = context.Principal?.FindFirst("sub")?.Value;
                if (!Guid.TryParse(subject, out var userId))
                {
                    context.Fail("The token subject is invalid.");
                    return;
                }

                int? tokenVersion = int.TryParse(context.Principal?.FindFirst("ver")?.Value, out var parsedVersion)
                    ? parsedVersion
                    : null;

                var dbContext = context.HttpContext.RequestServices
                    .GetRequiredService<ApplicationDbContext>();
                var isValid = await JwtTokenAccountStatusValidator.IsTokenValidAsync(
                    dbContext,
                    userId,
                    tokenVersion,
                    context.HttpContext.RequestAborted);
                if (!isValid)
                    context.Fail("The token session is invalid or the account is inactive.");
            },
            OnForbidden = context => JwtProblemDetailsWriter.WriteAsync(
                context.HttpContext,
                StatusCodes.Status403Forbidden,
                "Forbidden",
                "You are not authorized to access this resource.")
        };
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AuthorizationPolicies.EnterpriseAdminOnly,
        policy => policy.RequireRole("EnterpriseAdmin"));
    options.AddPolicy(AuthorizationPolicies.ZoneAdminOrAbove,
        policy => policy.RequireRole("ZoneAdmin", "EnterpriseAdmin"));
    options.AddPolicy(AuthorizationPolicies.AnyAuthenticated,
        policy => policy.RequireAuthenticatedUser());
});
builder.Services.Configure<ApiBehaviorOptions>(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var problem = new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more request values are invalid.",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
        var result = new BadRequestObjectResult(problem);
        result.ContentTypes.Add("application/problem+json");
        return result;
    };
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = Microsoft.OpenApi.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = Microsoft.OpenApi.ParameterLocation.Header,
        Description = "Enter a bearer token. Use POST /api/auth/login to obtain one."
    });
    options.AddSecurityRequirement(document => new Microsoft.OpenApi.OpenApiSecurityRequirement
    {
        [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders()
    .AddSignInManager();
builder.Services.Configure<DataProtectionTokenProviderOptions>(options =>
    options.TokenLifespan = TimeSpan.FromMinutes(30));

var allowedOrigins = ResolveAllowedOrigins(builder.Configuration);
if (!isCliCommand && allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "FRONTEND_URL or Cors:AllowedOrigins must contain at least one allowed frontend origin.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy => policy
        .WithOrigins(allowedOrigins)
        .AllowCredentials()
        .WithHeaders("Authorization", "Content-Type", AuthCookieNames.CsrfHeader)
        .WithMethods("GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
        .WithExposedHeaders("Content-Disposition"));
});

if (!isCliCommand && enableDevUsers)
{
    builder.Services.AddHostedService<DevelopmentDataSeederHostedService>();
}
if (!isCliCommand)
{
    builder.Services.AddHostedService<MonthlyBillGenerationHostedService>();
    builder.Services.AddHostedService<BillLifecycleHostedService>();
    builder.Services.AddHostedService<AlertChecksHostedService>();
    builder.Services.AddHostedService<NotificationDeliveryHostedService>();
    builder.Services.AddHostedService<RetentionCleanupHostedService>();
}

var app = builder.Build();

if (isCliCommand)
{
    var exitCode = await CliCommands.ExecuteAsync(app.Services, args);
    Environment.ExitCode = exitCode;
    return;
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseRouting();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<CsrfProtectionMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.Run();

static string[] ResolveAllowedOrigins(IConfiguration configuration)
{
    var frontendUrl = configuration["FRONTEND_URL"];
    if (!string.IsNullOrWhiteSpace(frontendUrl))
    {
        return frontendUrl
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(raw => Uri.TryCreate(raw, UriKind.Absolute, out var uri)
                ? uri.GetLeftPart(UriPartial.Authority)
                : raw.TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    var corsOrigins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    if (corsOrigins.Length > 0)
        return corsOrigins;

    var fallbackUrl = configuration["FrontendBaseUrl"];
    if (!string.IsNullOrWhiteSpace(fallbackUrl) && Uri.TryCreate(fallbackUrl, UriKind.Absolute, out var fallbackUri))
        return [fallbackUri.GetLeftPart(UriPartial.Authority)];

    return [];
}

public partial class Program;

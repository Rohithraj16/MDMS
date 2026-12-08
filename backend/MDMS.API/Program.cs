using System.Text;
using MDMS.API;
using MDMS.API.Middleware;
using MDMS.API.Email;
using MDMS.API.Security;
using MDMS.Application.Access;
using MDMS.Application.Authentication;
using MDMS.Application.Users;
using MDMS.Domain.Entities;
using MDMS.Domain.Enums;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Authentication;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Persistence.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var jwtSettings = JwtSettings.Load(builder.Configuration);

builder.Services.AddControllers()
    .ConfigureApplicationPartManager(manager =>
        manager.FeatureProviders.Add(
            new DevelopmentOnlyControllerFeatureProvider(builder.Environment.IsDevelopment())));
builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<PasswordRecoveryEmailRateLimiter>();
builder.Services.AddSingleton<BackgroundEmailQueue>();
builder.Services.AddSingleton<MDMS.Application.Email.IEmailQueue>(services =>
    services.GetRequiredService<BackgroundEmailQueue>());
builder.Services.AddHostedService<BackgroundEmailSenderService>();
builder.Services.AddScoped<HttpCurrentUser>();
builder.Services.AddScoped<ICurrentUser>(services => services.GetRequiredService<HttpCurrentUser>());
builder.Services.AddScoped<ICurrentUserService>(services => services.GetRequiredService<HttpCurrentUser>());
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

                var dbContext = context.HttpContext.RequestServices
                    .GetRequiredService<ApplicationDbContext>();
                var isActive = await JwtTokenAccountStatusValidator.IsActiveAsync(
                    dbContext,
                    userId,
                    context.Principal?.FindFirst("security_stamp")?.Value,
                    context.HttpContext.RequestAborted);
                if (!isActive)
                    context.Fail("The token account is inactive or no longer exists.");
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
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth-login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.AddPolicy("auth-password-recovery", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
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
        options.Password.RequiredLength = 10;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = false;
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
var allowedOrigins = builder.Configuration
    .GetSection("Cors:AllowedOrigins")
    .Get<string[]>() ?? [];
if (allowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "Cors:AllowedOrigins must contain at least one allowed frontend origin.");
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy => policy
        .WithOrigins(allowedOrigins)
        .WithHeaders("Authorization", "Content-Type")
        .WithMethods("GET", "HEAD", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
        .WithExposedHeaders("Content-Disposition"));
});

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddHostedService<DevelopmentDataSeederHostedService>();
}

var app = builder.Build();

if (args.Length == 3 && args[0] == "--create-enterprise-admin")
{
    var email = args[1].Trim();
    if (!System.Net.Mail.MailAddress.TryCreate(email, out _))
        throw new InvalidOperationException("Provide a valid email for the first Enterprise Admin.");

    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await dbContext.Database.MigrateAsync();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    if (await userManager.FindByEmailAsync(email) is not null)
        throw new InvalidOperationException("An account with that email already exists.");
    var enterpriseRole = await roleManager.FindByNameAsync("EnterpriseAdmin")
        ?? throw new InvalidOperationException("The EnterpriseAdmin role is missing; apply database migrations first.");

    var admin = new ApplicationUser
    {
        Email = email,
        UserName = email,
        FullName = email.Split('@')[0],
        IsActive = true,
        EmailConfirmed = true,
        LockoutEnabled = true
    };
    var createResult = await userManager.CreateAsync(admin, args[2]);
    if (!createResult.Succeeded)
        throw new InvalidOperationException(
            $"Could not create Enterprise Admin: {string.Join(", ", createResult.Errors.Select(error => error.Code))}");
    var roleResult = await userManager.AddToRoleAsync(admin, enterpriseRole.Name!);
    if (!roleResult.Succeeded)
        throw new InvalidOperationException(
            $"Could not assign EnterpriseAdmin role: {string.Join(", ", roleResult.Errors.Select(error => error.Code))}");

    Console.WriteLine($"Created Enterprise Admin account for {email}.");
    return;
}

if (args.Length == 3 && args[0] is "--create-zone-admin" or "--create-end-user")
{
    var email = args[1].Trim();
    if (!System.Net.Mail.MailAddress.TryCreate(email, out _))
        throw new InvalidOperationException("Provide a valid email for the invited user.");

    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    await dbContext.Database.MigrateAsync();
    var zoneName = args[2].Trim();
    var zoneId = await dbContext.Zones.AsNoTracking()
        .Where(zone => zone.Name.ToLower() == zoneName.ToLower())
        .Select(zone => (Guid?)zone.Id)
        .SingleOrDefaultAsync();
    if (zoneId is null)
        throw new InvalidOperationException($"Zone '{zoneName}' was not found.");

    var role = args[0] == "--create-zone-admin" ? Role.ZoneAdmin : Role.EndUser;
    var accountService = scope.ServiceProvider.GetRequiredService<IUserAccountManagementService>();
    var result = await accountService.CreateAsync(
        new CreateUserCommand(email.Split('@')[0], email, role.ToString(), zoneId.Value),
        Role.Enterprise,
        actorId: null,
        actorZoneId: null,
        invitedBy: "MDMS administrator");
    if (result.Outcome != UserAccountManagementOutcome.Success)
        throw new InvalidOperationException(result.Error ?? "The invited account could not be created.");

    Console.WriteLine($"Created {role} account and queued an invitation for {email} in {zoneName}.");
    return;
}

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
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program;

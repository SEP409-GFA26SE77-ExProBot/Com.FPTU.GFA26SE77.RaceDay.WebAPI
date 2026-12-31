using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Behaviors;
using RaceDay.Shared.Web.Auth;
using RaceDay.Shared.Web.Middleware;
using MediatR;

namespace RaceDay.Shared.Web;

public static class DependencyInjection
{
    public static IServiceCollection AddSharedWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUserAccessor, HttpCurrentUserAccessor>();
        services.AddJwtAuthentication(configuration);

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.PublicUser, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(AuthPolicies.AdminOnly, policy =>
                policy.RequireAuthenticatedUser().RequireRole("Admin"))
            .AddPolicy(AuthPolicies.ManagerOnly, policy =>
                policy.RequireAuthenticatedUser().RequireRole("Manager"))
            .AddPolicy(AuthPolicies.ManagerOrAdmin, policy =>
                policy.RequireAuthenticatedUser().RequireRole("Manager", "Admin"))
            .AddPolicy(AuthPolicies.HumanUser, policy =>
                policy.RequireAuthenticatedUser().RequireAssertion(ctx =>
                    !ctx.User.HasClaim("token_use", "wear")
                    && ctx.User.FindFirst("device_id") is null))
            .AddPolicy(AuthPolicies.OrganizerOrRaceStaff, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireAssertion(ctx =>
                        !ctx.User.HasClaim("token_use", "wear")
                        && ctx.User.FindFirst("device_id") is null)
                    .RequireRole("Admin", "Organizer", "Race-staff"))
            .AddPolicy(AuthPolicies.SosWrite, policy =>
                policy.RequireAuthenticatedUser()
                    .RequireClaim("scope", "sos:create")
                    .RequireClaim("token_use", "wear"));

        var corsOrigins = configuration["ALLOWS_CORS"];
        services.AddCors(options =>
        {
            options.AddPolicy("fe-dev", policy =>
            {
                policy
                    .WithOrigins((string.IsNullOrWhiteSpace(corsOrigins)
                        ? "http://localhost:3000,http://localhost:3001,http://127.0.0.1:3000,http://127.0.0.1:3001"
                        : corsOrigins).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            AddPartitionedWindowPolicy(options, "public", configuration.GetValue("RateLimiting:PublicPermitPerMinute", 6000), queueLimit: 100);
            AddPartitionedWindowPolicy(options, "admin", configuration.GetValue("RateLimiting:AdminPermitPerMinute", 10000), queueLimit: 100);
            // Organizer workspace (shell + page) gọi nhiều GET /event/{id}
            AddPartitionedWindowPolicy(options, "authenticated", configuration.GetValue("RateLimiting:AuthenticatedPermitPerMinute", 10000), queueLimit: 100);
            AddPartitionedWindowPolicy(options, "device-code", configuration.GetValue("RateLimiting:DeviceCodePermitPerMinute", 120), queueLimit: 0);
            AddPartitionedWindowPolicy(options, "device-token", configuration.GetValue("RateLimiting:DeviceTokenPermitPerMinute", 300), queueLimit: 0);
            // Organizer tìm nhân sự theo email (GET /event/organizer/staff/lookup): hạn chế dò email.
            AddPartitionedWindowPolicy(options, "staff-lookup", configuration.GetValue("RateLimiting:StaffLookupPermitPerMinute", 30), queueLimit: 0);
            // Auth & OTP endpoints (/iam/auth/*): chống brute-force mật khẩu / OTP từ Internet mà không nghẽn BFF.
            AddPartitionedWindowPolicy(options, "auth-strict", configuration.GetValue("RateLimiting:AuthPermitPerMinute", 60), queueLimit: 0);
            // Trưởng nhóm tra tài khoản theo email: hạn chế dò email và thông tin của người khác.
            AddPartitionedWindowPolicy(options, "member-lookup", configuration.GetValue("RateLimiting:MemberLookupPermitPerMinute", 20), queueLimit: 0, ResolveAccountPartitionKey);
            // Ảnh giấy tờ tùy thân: tải lên tốn CPU để giải mã ảnh, xem ảnh là truy cập dữ liệu nhạy cảm.
            AddPartitionedWindowPolicy(options, "identity-photo-upload", configuration.GetValue("RateLimiting:IdentityPhotoUploadPermitPerMinute", 10), queueLimit: 0, ResolveAccountPartitionKey);
            AddPartitionedWindowPolicy(options, "identity-photo-view", configuration.GetValue("RateLimiting:IdentityPhotoViewPermitPerMinute", 30), queueLimit: 0, ResolveAccountPartitionKey);
        });

        return services;
    }

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var signingKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            throw new InvalidOperationException("Jwt:SigningKey is missing. Set it via .env or configuration.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateIssuerSigningKey = true,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,
                    ClockSkew = TimeSpan.Zero,
                    ValidIssuer = configuration["Jwt:Issuer"] ?? "raceday",
                    ValidAudience = configuration["Jwt:Audience"] ?? "raceday-clients",
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    RoleClaimType = System.Security.Claims.ClaimTypes.Role
                };
            });

        return services;
    }

    public static IApplicationBuilder UseSharedWeb(this IApplicationBuilder app)
    {
        app.UseMiddleware<CorrelationIdMiddleware>();
        app.UseMiddleware<ExceptionHandlingMiddleware>();
        app.UseCors("fe-dev");
        app.UseRateLimiter();
        return app;
    }

    private static void AddPartitionedWindowPolicy(
        RateLimiterOptions options,
        string policyName,
        int permitLimit,
        int queueLimit,
        Func<HttpContext, string>? partitionKey = null)
    {
        var resolveKey = partitionKey ?? ResolveRateLimitPartitionKey;
        options.AddPolicy(policyName, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                resolveKey(httpContext),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, permitLimit),
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = Math.Max(0, queueLimit),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    AutoReplenishment = true
                }));
    }

    /// <summary>
    /// Hạn mức theo tài khoản. Rate limiter chạy trước bước xác thực nên context.User còn trống, và mọi người dùng UserWeb
    /// gọi tới từ cùng một địa chỉ IP, vì vậy phải đọc mã tài khoản trong JWT. Token giả chỉ được chia nhóm ở đây rồi bị
    /// từ chối ở bước xác thực ngay sau đó.
    /// </summary>
    public static string ResolveAccountPartitionKey(HttpContext context)
    {
        const string scheme = "Bearer ";
        var header = context.Request.Headers.Authorization.ToString();
        if (context.User.Identity?.IsAuthenticated != true && header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var subject = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(header[scheme.Length..].Trim()).Subject;
                if (!string.IsNullOrWhiteSpace(subject)) return $"user:{subject}";
            }
            catch (ArgumentException)
            {
                // Không phải JWT: dùng IP như bình thường, bước xác thực sẽ từ chối.
            }
        }

        return ResolveRateLimitPartitionKey(context);
    }

    /// <summary>
    /// Resolve rate-limit partition per authenticated user or client IP so users do not share a single global bucket.
    /// </summary>
    public static string ResolveRateLimitPartitionKey(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.User.FindFirst("sub")?.Value;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                return $"user:{userId}";
            }
        }

        // Prefer Nginx-overwritten X-Real-IP (derived from verified Cloudflare CF-Connecting-IP via set_real_ip_from)
        // before X-Forwarded-For, and take the rightmost proxy-appended IP in X-Forwarded-For so clients cannot spoof bucket keys.
        var realIp = context.Request.Headers["X-Real-IP"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(realIp))
        {
            return $"ip:{realIp.Trim()}";
        }

        var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwardedFor))
        {
            var proxyAppendedIp = forwardedFor
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .LastOrDefault();
            if (!string.IsNullOrWhiteSpace(proxyAppendedIp))
            {
                return $"ip:{proxyAppendedIp}";
            }
        }

        return $"ip:{context.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}";
    }
}

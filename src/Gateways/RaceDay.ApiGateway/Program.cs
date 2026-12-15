using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins("http://localhost:3000", "http://localhost:3001")
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("gateway", httpContext =>
    {
        var forwarded = httpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var ip = forwarded?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";
        var gatewayPermitPerMinute = Math.Max(1, builder.Configuration.GetValue("RateLimiting:GatewayPermitPerMinute", 6000));
        return RateLimitPartition.GetFixedWindowLimiter(
            $"ip:{ip}",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = gatewayPermitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 100,
                AutoReplenishment = true
            });
    });
});

builder.Services.AddAuthentication().AddJwtBearer();
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseCors("AllowFrontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "RaceDay.ApiGateway" }))
    .RequireRateLimiting("gateway");

// Production public gateway: never proxy /admin to the monolith.
if (!app.Environment.IsDevelopment())
{
    app.Map("/admin/{**catch-all}", () => Results.Json(
            new { error = "Admin API is not publicly accessible." },
            statusCode: StatusCodes.Status403Forbidden));
}

app.MapReverseProxy();

app.Run();

using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RaceDay.Modules.Iam.Application.Auth.ChangePassword;
using RaceDay.Modules.Iam.Application.Auth.ForgotPassword;
using RaceDay.Modules.Iam.Application.Auth.Login;
using RaceDay.Modules.Iam.Application.Auth.Register;
using RaceDay.Modules.Iam.Application.Auth.ResendOtp;
using RaceDay.Modules.Iam.Application.Auth.ResetPassword;
using RaceDay.Modules.Iam.Application.Auth.VerifyEmail;
using RaceDay.Modules.Iam.Application.Notifications;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Application.Users.CreateUser;
using RaceDay.Modules.Iam.Application.Users.DeleteUser;
using RaceDay.Modules.Iam.Application.Users.GetUser;
using RaceDay.Modules.Iam.Application.Users.ListUsers;
using RaceDay.Modules.Iam.Application.Users.LockUser;
using RaceDay.Modules.Iam.Application.Users.UnlockUser;
using RaceDay.Modules.Iam.Application.Users.UpdateMe;
using RaceDay.Modules.Iam.Application.Users.UpdateUser;
using RaceDay.Modules.Iam.Infrastructure;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Web.Auth;
using RaceDay.Shared.Web.OpenApi;

namespace RaceDay.Modules.Iam.Api;

public static class IamModule
{
    public static IServiceCollection AddIamModule(this IServiceCollection services, IConfiguration configuration)
    {
        // MediatR đăng ký tập trung ở Host (Program.cs)
        services.AddValidatorsFromAssembly(typeof(RegisterUserCommand).Assembly);
        services.AddIamInfrastructure(configuration);
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
        {
            var previous = options.Events.OnTokenValidated;
            options.Events.OnTokenValidated = async context =>
            {
                if (previous is not null)
                {
                    await previous(context);
                }
                if (context.Result?.Failure is null)
                {
                    await CurrentAccountValidation.ValidateAsync(context);
                }
            };
        });
        return services;
    }

    public static IEndpointRouteBuilder MapIamEndpoints(this IEndpointRouteBuilder app)
    {
        var publicApi = app.MapGroup("/api/v1/iam")
            .WithTags(ApiTags.IamAuth)
            .RequireRateLimiting("public");

        publicApi.MapPost("/auth/register", async (RegisterUserCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/iam/users/{result.UserId}", result);
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("1. Đăng ký tài khoản → gửi OTP email");

        publicApi.MapPost("/auth/verify-email", async (VerifyEmailCommand command, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(command, ct);
            return Results.Ok(new { message = "Email đã được xác thực. Bạn có thể đăng nhập." });
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("2. Xác thực email bằng OTP");

        publicApi.MapPost("/auth/resend-otp", async (ResendEmailVerificationOtpCommand command, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(command, ct);
            return Results.Ok(new { message = "Đã gửi lại OTP xác thực email." });
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("Gửi lại OTP xác thực email (chưa Active)");

        publicApi.MapPost("/auth/login", async (LoginCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Ok(result);
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("3. Đăng nhập bằng tên đăng nhập → accessToken (dán vào Authorize)");

        publicApi.MapPost("/auth/forgot-password", async (ForgotPasswordCommand command, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(command, ct);
            return Results.Ok(new { message = "Nếu email tồn tại, OTP đặt lại mật khẩu đã được gửi." });
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("Quên mật khẩu → gửi OTP");

        publicApi.MapPost("/auth/reset-password", async (ResetPasswordWithOtpCommand command, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(command, ct);
            return Results.Ok(new { message = "Đã đặt lại mật khẩu thành công." });
        })
        .RequireRateLimiting("auth-strict")
        .WithSummary("Đặt lại mật khẩu bằng OTP");

        publicApi.MapPost("/auth/change-password", async (ChangePasswordCommand command, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(command, ct);
            return Results.Ok(new { message = "Đã đổi mật khẩu thành công." });
        })
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Đổi mật khẩu (cần JWT)");

        publicApi.MapGet("/me", async (IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetMyProfileQuery(), ct);
            return Results.Ok(result);
        })
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Hồ sơ user đang đăng nhập");

        publicApi.MapPut("/me", async (UpdateMyProfileBody body, IMediator mediator, CancellationToken ct) =>
        {
            // CÁCH SỬA LỖI CS1503: Sử dụng Named Arguments (truyền đích danh tham số)
            var result = await mediator.Send(new UpdateMyProfileCommand(
                FullName: body.FullName,
                Phone: body.Phone,
                AvatarUrl: body.AvatarUrl,
                DateOfBirth: body.DateOfBirth,
                Gender: body.Gender,
                IdNumber: body.IdNumber), ct);
            return Results.Ok(result);
        })
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Cập nhật hồ sơ cá nhân (họ tên, SĐT, DOB, gender, CCCD/hộ chiếu, avatarUrl)")
            .WithDescription("idNumber: CCCD gồm 12 chữ số, hoặc hộ chiếu gồm 6–12 chữ và số, theo loại giấy tờ của ảnh trong hồ sơ. Không nhận CMND. "
                + "Bỏ qua/null để giữ giá trị hiện tại; gửi chuỗi rỗng để xóa.");

        publicApi.MapPost("/me/avatar", async (
            IFormFile file,
            IMediator mediator,
            IFileStorage storage,
            CancellationToken ct) =>
        {
            if (file.Length == 0)
            {
                return Results.BadRequest(new { message = "File trống." });
            }

            var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant();
            var extOk = ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif";
            if (!file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) && !extOk)
            {
                return Results.BadRequest(new { message = "Chỉ chấp nhận ảnh JPG, PNG, WEBP, GIF." });
            }

            if (file.Length > 2 * 1024 * 1024)
            {
                return Results.BadRequest(new { message = "Ảnh tối đa 2MB." });
            }

            await using var stream = file.OpenReadStream();
            var stored = await storage.UploadAsync(
                stream,
                file.FileName,
                string.IsNullOrWhiteSpace(file.ContentType) ? "image/jpeg" : file.ContentType,
                folder: "avatars",
                ct);

            var me = await mediator.Send(new GetMyProfileQuery(), ct);

            // CÁCH SỬA LỖI CS1503: Sử dụng Named Arguments (truyền đích danh tham số)
            var updated = await mediator.Send(new UpdateMyProfileCommand(
                FullName: me.FullName,
                Phone: me.Phone,
                AvatarUrl: stored.FileUrl,
                DateOfBirth: me.DateOfBirth,
                Gender: me.Gender,
                IdNumber: null), ct); // null = giữ nguyên số đã lưu

            return Results.Ok(updated);
        })
            .DisableAntiforgery()
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Upload ảnh đại diện → avatars/ + cập nhật profile");

        publicApi.MapPost("/me/identity-photo",
            [RequestSizeLimit(2 * IdentityPhotoPolicy.MaxBytes)] async (
                IFormFile file, [FromForm] string? documentType, [FromForm] bool? isGuardianDocument, [FromForm] bool? consent,
                HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            NoStore(response);
            if (file.Length is <= 0 or > IdentityPhotoPolicy.MaxBytes)
            {
                throw new DomainException("Ảnh giấy tờ tối đa 5 MB.");
            }

            using var content = new MemoryStream((int)file.Length);
            await file.CopyToAsync(content, ct);
            return Results.Ok(await mediator.Send(new UploadIdentityPhotoCommand(
                content.ToArray(), documentType, isGuardianDocument ?? false, consent ?? false), ct));
        })
            .DisableAntiforgery()
            .RequireAuthorization(AuthPolicies.PublicUser)
            .RequireRateLimiting("identity-photo-upload")
            .Produces<IdentityPhotoUploadDto>()
            .WithSummary("Tải hoặc thay ảnh giấy tờ tùy thân trong hồ sơ")
            .WithDescription("Form: file (JPG/PNG, tối đa 5 MB), documentType = cccd | passport, isGuardianDocument, consent = true. "
                + "CCCD có QR thì trả fields để điền hồ sơ, không đọc được thì qrDetected = false và ảnh vẫn được lưu. "
                + "Hồ sơ chỉ đổi khi gọi PUT /me.");

        publicApi.MapGet("/me/identity-photo", async (HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            NoStore(response);
            var photo = await mediator.Send(new GetMyIdentityPhotoQuery(), ct);
            return photo is null ? Results.NotFound() : Results.File(photo, "image/jpeg");
        })
            .RequireAuthorization(AuthPolicies.PublicUser)
            .RequireRateLimiting("identity-photo-view")
            .WithSummary("Ảnh giấy tờ của chính mình");

        publicApi.MapGet("/me/push-tokens", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListMyPushTokensQuery(), ct)))
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Danh sách thiết bị đã đăng ký nhận FCM Push");

        publicApi.MapPost("/me/push-tokens", async (RegisterPushTokenBody body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RegisterPushTokenCommand(body.Token, body.Platform ?? "web", body.DeviceLabel), ct)))
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Đăng ký / cập nhật FCM device token (Web, Android, iOS)");

        publicApi.MapDelete("/me/push-tokens", async (string? token, IMediator mediator, CancellationToken ct) =>
        {
            var removed = string.IsNullOrWhiteSpace(token) ? 0 : await mediator.Send(new UnregisterPushTokenCommand(token), ct);
            return Results.Ok(new { removed });
        })
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Hủy đăng ký FCM device token theo query ?token=...");

        publicApi.MapPost("/me/push-tokens/remove", async (UnregisterPushTokenBody body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(new { removed = await mediator.Send(new UnregisterPushTokenCommand(body.Token), ct) }))
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Hủy đăng ký FCM device token theo body");

        publicApi.MapPost("/me/push-tokens/test", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SendTestPushCommand(), ct)))
            .RequireAuthorization(AuthPolicies.PublicUser)
            .WithSummary("Gửi thử thông báo FCM tới các thiết bị của tài khoản hiện tại");

        var adminApi = app.MapGroup("/api/v1/iam/admin")
            .WithTags(ApiTags.IamAdmin)
            .RequireAuthorization(AuthPolicies.AdminOnly)
            .RequireRateLimiting("admin");

        adminApi.MapGet("/dashboard", async (DateOnly? from, DateOnly? to, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RaceDay.Modules.Iam.Application.Dashboard.GetAdminDashboardQuery(from, to), ct)))
            .Produces<RaceDay.Modules.Iam.Application.Dashboard.AdminDashboardDto>()
            .WithSummary("Dashboard Admin: tài khoản hiện tại và tài khoản mới theo ngày Việt Nam");

        adminApi.MapGet("/users", async (int? page, int? pageSize, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListUsersQuery(page ?? 1, pageSize ?? 20), ct);
            return Results.Ok(result);
        })
        .WithSummary("Danh sách users (phân trang)");

        adminApi.MapGet("/users/{userId:guid}", async (Guid userId, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GetUserByIdQuery(userId), ct);
            return Results.Ok(result);
        })
        .WithSummary("Chi tiết user");

        adminApi.MapPost("/users", async (CreateUserCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var userId = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/iam/admin/users/{userId}", new { userId });
        })
        .WithSummary("Tạo user (admin provision)");

        adminApi.MapPut("/users/{userId:guid}", async (Guid userId, UpdateUserRequest body, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new UpdateUserCommand(
                userId,
                body.Username,
                body.FullName,
                body.Phone,
                body.DateOfBirth,
                body.Gender,
                body.RoleId,
                body.Status,
                body.ProfileDescription,
                body.ContactEmail,
                body.ContactPhone,
                body.IdNumber), ct);
            return Results.NoContent();
        })
        .WithSummary("Cập nhật user")
        .WithDescription("Hỗ trợ idNumber (Identity number). Bỏ qua/null để giữ giá trị hiện tại; gửi chuỗi rỗng để xóa.");

        adminApi.MapPost("/users/{userId:guid}/lock", async (Guid userId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new LockUserCommand(userId), ct);
            return Results.NoContent();
        })
        .WithSummary("Khóa user");

        adminApi.MapPost("/users/{userId:guid}/unlock", async (Guid userId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new UnlockUserCommand(userId), ct);
            return Results.NoContent();
        })
        .WithSummary("Mở khóa user");

        adminApi.MapPost("/users/{userId:guid}/reset-password", async (Guid userId, AdminResetPasswordRequest body, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new AdminResetPasswordCommand(userId, body.NewPassword), ct);
            return Results.Ok(new { message = "Đã đặt lại mật khẩu thành công." });
        })
        .WithSummary("Admin đặt lại mật khẩu user");

        adminApi.MapDelete("/users/{userId:guid}/identity-photo", async (Guid userId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeleteIdentityPhotoCommand(userId), ct);
            return Results.NoContent();
        })
        .WithSummary("Xóa ảnh giấy tờ của user khi có yêu cầu rút đồng ý")
        .WithDescription("Xóa cả file trong kho và dữ liệu đọc từ QR. Thông tin trong hồ sơ và trên vé giữ nguyên.");

        adminApi.MapDelete("/users/{userId:guid}", async (Guid userId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeleteUserCommand(userId), ct);
            return Results.NoContent();
        })
        .WithSummary("Xóa user");

        return app;
    }

    private static void NoStore(HttpResponse response)
    {
        response.Headers.CacheControl = "private, no-store";
        response.Headers["X-Content-Type-Options"] = "nosniff";
    }
}

public sealed record AdminResetPasswordRequest(string NewPassword);

public sealed record RegisterPushTokenBody(string Token, string? Platform = "web", string? DeviceLabel = null);

public sealed record UnregisterPushTokenBody(string Token);

public sealed record UpdateMyProfileBody(
    string FullName,
    string? Phone,
    DateOnly? DateOfBirth,
    GenderDto Gender,
    string? AvatarUrl = null,
    string? IdNumber = null);

public sealed record UpdateUserRequest(
    string Username,
    string FullName,
    string? Phone,
    DateOnly? DateOfBirth,
    GenderDto Gender,
    Guid RoleId,
    UserStatusDto Status,
    string? ProfileDescription,
    string? ContactEmail,
    string? ContactPhone,
    string? IdNumber = null);

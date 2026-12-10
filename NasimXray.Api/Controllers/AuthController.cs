using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NasimXray.Api.Services;
using NasimXray.Shared.Dtos.Auth;
using NasimXray.Shared.Dtos.Users;

namespace NasimXray.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService authService, LoginThrottle throttle) : ControllerBase
{
    // The network address the request came from (IPv4-mapped IPv6 addresses are written as plain IPv4).
    private string Caller()
    {
        var ip = HttpContext.Connection.RemoteIpAddress;
        if (ip is null) return "unknown";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return ip.ToString();
    }

    private ObjectResult TooManyAttempts(TimeSpan wait)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling(wait.TotalMinutes));
        Response.Headers["Retry-After"] = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
        // 403 on purpose: the clients already in use show their "account is locked" message for a 403 from this endpoint.
        return StatusCode(StatusCodes.Status403Forbidden,
            new { message = $"Too many failed sign-in attempts from this PC. Try again in {minutes} minute(s)." });
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var caller = Caller();
        if (throttle.LoginBlocked(request.Username, caller) is { } wait)
            return TooManyAttempts(wait);

        try
        {
            var result = await authService.LoginAsync(request.Username, request.Password);
            if (result is null)
            {
                throttle.LoginFailed(request.Username, caller);
                return Unauthorized(new { message = "Invalid username or password." });
            }

            throttle.LoginSucceeded(request.Username, caller);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = ex.Message });
        }
    }

    [HttpPost("refresh")]
    public async Task<ActionResult<LoginResponse>> Refresh(RefreshRequest request)
    {
        var result = await authService.RefreshAsync(request.RefreshToken);
        return result is null ? Unauthorized(new { message = "Invalid or expired refresh token." }) : Ok(result);
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        int? session = int.TryParse(User.FindFirst(AuthService.SessionClaim)?.Value, out var id) ? id : null;
        var (result, message) = await authService.ChangePasswordAsync(User.GetUserId(), request.CurrentPassword, request.NewPassword, session);
        return result == AuthService.ChangeResult.Changed ? NoContent() : BadRequest(new { message });
    }

    [HttpPost("verify-password")]
    [Authorize]
    public async Task<IActionResult> VerifyPassword(VerifyPasswordRequest request)
    {
        var userId = User.GetUserId();
        var caller = Caller();
        if (throttle.VerifyBlocked(userId, caller) is not null)
            return StatusCode(StatusCodes.Status429TooManyRequests);

        var ok = await authService.VerifyPasswordAsync(userId, request.Password);
        if (ok) { throttle.VerifySucceeded(userId, caller); return NoContent(); }

        throttle.VerifyFailed(userId, caller);
        return Unauthorized();
    }
}

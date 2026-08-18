using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Business_Layer.Business;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Presentation_Layer.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Presentation_Layer.Policies;
using Presentation_Layer.Extensions;
using Shared.DTO.Requests;
using Shared.DTO.Response;

namespace Presentation_Layer.Controllers;

using ProjectUser = Business_Layer.Business.User;
using BCryptHelper = BCrypt.Net.BCrypt;



[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly TokenService _tokenService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(TokenService tokenService, ILogger<AuthController> logger)
    {
        this._tokenService = tokenService;
        this._logger = logger;
    }


    [EnableRateLimiting(RateLimitPolicies.AuthPolicy)]
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        ProjectUser user = await ProjectUser.Get(request.email);

        if (user == null)
        {
            _logger.LogWarning("Failed login attempt (email not found). Email={Email}, IP={IP}", request.email, HttpContext.GetIp());
            return Unauthorized("Invalid credentials");
        }

        if (!BCryptHelper.Verify(request.password, user.HashedPassword))
        {
            _logger.LogWarning("Failed login attempt (invalid password). Email={Email}, IP={IP}", request.email, HttpContext.GetIp());
            return Unauthorized("Invalid credentials");
        }

        var refreshToken = _tokenService.GenerateRefreshToken();

        user.SetRefreshToken(refreshToken);

        if (!await user.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        _logger.LogInformation("Successful login. UserId={UserId}, Email={Email}, IP={IP}", user.Id, user.Email, HttpContext.GetIp());

        return Ok(new TokenResponse
        {
            AccessToken = await _tokenService.CreateAccessToken(user),
            RefreshToken = refreshToken
        });
    }



    [EnableRateLimiting(RateLimitPolicies.AuthPolicy)]
    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        if (request.password != request.confirmPassword)
        {
            return BadRequest("Invalid confirm password");
        }

        if (await ProjectUser.Exists(request.email))
        {
            return Unauthorized("Invalid credentials");
        }

        ProjectUser user = new ProjectUser()
        {
            Name = request.name,
            Email = request.email,
            HashedPassword = BCryptHelper.HashPassword(request.password)
        };

        var refreshToken = _tokenService.GenerateRefreshToken();

        user.SetRefreshToken(refreshToken);

        if (!await user.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        return Ok(new TokenResponse
        {
            AccessToken = await _tokenService.CreateAccessToken(user),
            RefreshToken = refreshToken
        });
    }



    [EnableRateLimiting(RateLimitPolicies.AuthPolicy)]
    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokensRequest request)
    {
        ProjectUser user = await ProjectUser.Get(request.Email);


        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";


        if (user == null)
        {
            _logger.LogWarning("Invalid refresh attempt (email not found). Email={Email}, IP={IP}", request.Email, ip);
            return Unauthorized("Invalid refresh request");
        }

        if (user.RefreshTokenRevokedAt != null)
        {
            _logger.LogWarning("Refresh attempt using revoked token. Email={Email}, IP={IP}", request.Email, ip);
            return Unauthorized("Refresh token is revoked");
        }

        if (user.RefreshTokenExpireAt == null || user.RefreshTokenExpireAt <= DateTime.UtcNow)
        {
            _logger.LogWarning("Refresh attempt using expired token. Email={Email}, IP={IP}", request.Email, ip);
            return Unauthorized("Refresh token expired");
        }

        if (!BCryptHelper.Verify(request.RefreshToken, user.HashedRefreshToken))
        {
            _logger.LogWarning("Refresh attempt using invalid token. Email={Email}, IP={IP}", request.Email, ip);
            return Unauthorized("Invalid refresh token");
        }

        var refreshToken = _tokenService.GenerateRefreshToken();

        user.SetRefreshToken(refreshToken);

        if (!await user.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        _logger.LogInformation("Refresh tokens succeeded. UserId={UserId}, Email={Email}, IP={IP}", user.Id, user.Email, ip);

        return Ok(new TokenResponse
        {
            AccessToken = await _tokenService.CreateAccessToken(user),
            RefreshToken = refreshToken
        });
    }



    [EnableRateLimiting(RateLimitPolicies.AuthPolicy)]
    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request)
    {
        ProjectUser user = await ProjectUser.Get(request.Email);

        if (user == null)
        {
            return Ok();
        }

        if (!user.Logout(request.RefreshToken))
        {
            return Ok();
        }

        if (!await user.Save())
        {
            return Problem("Something went wrong", statusCode: StatusCodes.Status500InternalServerError);
        }

        return Ok("Logged out successfully");

    }
}
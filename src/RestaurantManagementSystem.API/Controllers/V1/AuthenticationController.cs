using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using RestaurantManagementSystem.Application.CQRS.Authentication.Commands.ChangePassword;
using RestaurantManagementSystem.Application.CQRS.Authentication.Commands.Login;
using RestaurantManagementSystem.Application.CQRS.Authentication.Commands.RefreshSession;
using RestaurantManagementSystem.Application.CQRS.Authentication.Queries.GetCurrentUser;
using RestaurantManagementSystem.Application.Requests.Authentication;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Authentication.ControllerRoute)]
public class AuthenticationController : ControllerBase
{
    private readonly IMediator _mediator;

    public AuthenticationController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LoginRateLimit.Policy)]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(
            new LoginCommand(request.Username, request.Password),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpPost("refresh")]
    [Authorize]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(new RefreshSessionCommand(), cancellationToken);

        return Ok(response);
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<EmployeeDto>> GetCurrentUser(
        CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(
            new GetCurrentUserQuery(),
            cancellationToken);

        return Ok(response);
    }
    
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(
            new ChangePasswordCommand(
                request.CurrentPassword,
                request.NewPassword,
                request.ConfirmNewPassword),
            cancellationToken);

        return NoContent();
    }
}
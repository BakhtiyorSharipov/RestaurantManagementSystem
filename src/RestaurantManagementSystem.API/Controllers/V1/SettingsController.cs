using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Settings.Commands.UpdateRestaurantSettings;
using RestaurantManagementSystem.Application.CQRS.Settings.Queries.GetRestaurantSettings;
using RestaurantManagementSystem.Application.Requests.Settings;
using RestaurantManagementSystem.Application.Responses.Settings;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Settings.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class SettingsController(IMediator mediator) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(typeof(RestaurantSettingsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var query = new GetRestaurantSettingsQuery();
        var response = await mediator.Send(query, cancellationToken);
        return Ok(response);
    }

    [HttpPut]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(RestaurantSettingsDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        [FromForm] UpdateRestaurantSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateRestaurantSettingsCommand(request);
        var response = await mediator.Send(command, cancellationToken);
        return Ok(response);
    }
}
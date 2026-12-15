using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Categories.Commands.CreateCategory;
using RestaurantManagementSystem.Application.CQRS.Categories.Commands.DeactivateCategory;
using RestaurantManagementSystem.Application.CQRS.Categories.Commands.ReactivateCategory;
using RestaurantManagementSystem.Application.CQRS.Categories.Commands.UpdateCategory;
using RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategories;
using RestaurantManagementSystem.Application.CQRS.Categories.Queries.GetCategoryById;
using RestaurantManagementSystem.Application.Requests.Categories;
using RestaurantManagementSystem.Application.Responses.Categories;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Categories.ControllerRoute)]
[ApiController]
public class CategoriesController : ControllerBase
{
    private readonly IMediator _mediator;

    public CategoriesController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> CreateCategory(
        [FromBody] CreateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateCategoryCommand(request);

        var response = await _mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }
    
    [HttpGet]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier,Cook")]
    public async Task<IActionResult> GetCategories(
        [FromQuery] GetCategoriesRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetCategoriesQuery(request);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("{id}")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier,Cook")]
    public async Task<IActionResult> GetCategoryById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetCategoryByIdQuery(id);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id}")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<ActionResult<CategoryDto>> UpdateCategory(
        Guid id,
        [FromBody] UpdateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new UpdateCategoryCommand(id, request),
            cancellationToken);

        return Ok(result);
    }
    
    [HttpPut("{id}/deactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> DeactivateCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(
            new DeactivateCategoryCommand(id),
            cancellationToken);

        return NoContent();
    }

    [HttpPut("{id}/reactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> ReactivateCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(
            new ReactivateCategoryCommand(id),
            cancellationToken);

        return NoContent();
    }
}
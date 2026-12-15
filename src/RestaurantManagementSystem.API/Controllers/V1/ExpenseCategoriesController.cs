using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.CreateExpenseCategory;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.DeactivateExpenseCategory;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.ReactivateExpenseCategory;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Commands.UpdateExpenseCategory;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategories;
using RestaurantManagementSystem.Application.CQRS.ExpenseCategories.Queries.GetExpenseCategoryById;
using RestaurantManagementSystem.Application.Requests.ExpenseCategories;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.ExpenseCategories;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.ExpenseCategories.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class ExpenseCategoriesController(IMediator mediator) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ExpenseCategoryDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ExpenseCategoryDto>> CreateExpenseCategory(
        [FromBody] CreateExpenseCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateExpenseCategoryCommand(request);

        var response = await mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }
    
    [HttpGet]
    [ProducesResponseType(
        typeof(PaginationResponse<ExpenseCategoryDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<PaginationResponse<ExpenseCategoryDto>>> GetExpenseCategories(
        [FromQuery] GetExpenseCategoriesRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetExpenseCategoriesQuery(request);

        var response = await mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ExpenseCategoryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseCategoryDto>> GetExpenseCategoryById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetExpenseCategoryByIdQuery(id);

        var response = await mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(ExpenseCategoryDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseCategoryDto>> UpdateExpenseCategory(
        Guid id,
        [FromBody] UpdateExpenseCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateExpenseCategoryCommand(id, request);

        var response = await mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id:guid}/deactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateExpenseCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new DeactivateExpenseCategoryCommand(id);

        await mediator.Send(command, cancellationToken);

        return NoContent();
    }
    
    [HttpPut("{id:guid}/reactivate")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReactivateExpenseCategory(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new ReactivateExpenseCategoryCommand(id);

        await mediator.Send(command, cancellationToken);

        return NoContent();
    }
}
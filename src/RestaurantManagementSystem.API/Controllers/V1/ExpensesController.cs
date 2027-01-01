using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Expenses.Commands.CreateExpense;
using RestaurantManagementSystem.Application.CQRS.Expenses.Commands.DeleteExpense;
using RestaurantManagementSystem.Application.CQRS.Expenses.Commands.UpdateExpense;
using RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenseById;
using RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenses;
using RestaurantManagementSystem.Application.Requests.Expenses;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Expenses;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Expenses.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class ExpensesController : ControllerBase
{
    private readonly IMediator _mediator;

    public ExpensesController(IMediator mediator)
    {
        _mediator = mediator;
    }
    
    [HttpPost]
    [ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<ExpenseDto>> CreateExpense(
        [FromBody] CreateExpenseRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateExpenseCommand(request);

        var response = await _mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }
    
    [HttpGet]
    [ProducesResponseType(
        typeof(PaginationResponse<ExpenseDto>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<PaginationResponse<ExpenseDto>>> GetExpenses(
        [FromQuery] GetExpensesRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetExpensesQuery(request);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseDto>> GetExpenseById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetExpenseByIdQuery(id);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }

    [HttpPut("{id}")]
    [ProducesResponseType(typeof(ExpenseDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExpenseDto>> UpdateExpense(
        Guid id,
        [FromBody] UpdateExpenseRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(new UpdateExpenseCommand(id, request), cancellationToken);

        return Ok(response);
    }

    [HttpDelete("{id}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteExpense(
        Guid id,
        CancellationToken cancellationToken)
    {
        await _mediator.Send(new DeleteExpenseCommand(id), cancellationToken);

        return NoContent();
    }
}

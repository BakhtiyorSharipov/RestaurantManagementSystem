using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.ChangeEmployeeRole;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.CreateEmployee;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.DeactivateEmployee;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.ReactivateEmployee;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.ResetEmployeePassword;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.UpdateEmployee;
using RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployeeById;
using RestaurantManagementSystem.Application.CQRS.Employees.Queries.GetEmployees;
using RestaurantManagementSystem.Application.Requests.Employees;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Employees.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin")]
public class EmployeesController : ControllerBase
{
    private readonly IMediator _mediator;

    public EmployeesController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [ProducesResponseType(typeof(EmployeeDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(
        [FromBody] CreateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateEmployeeCommand(
            request.Username,
            request.FullName,
            request.Password,
            request.Role);

        var response = await _mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }
    
    [HttpGet]
    public async Task<IActionResult> GetEmployees(
        [FromQuery] GetEmployeesRequest request,
        CancellationToken cancellationToken)
    {
        var query = new GetEmployeesQuery(request);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("{id}")]
    public async Task<IActionResult> GetEmployeeById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var query = new GetEmployeeByIdQuery(id);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateEmployee(
        Guid id,
        [FromBody] UpdateEmployeeRequest request,
        CancellationToken cancellationToken)
    {
        var command = new UpdateEmployeeCommand(id, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id}/role")]
    [Authorize(Roles = "SystemAdmin")]
    public async Task<IActionResult> ChangeEmployeeRole(
        Guid id,
        [FromBody] ChangeEmployeeRoleRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ChangeEmployeeRoleCommand(id, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{id}/deactivate")]
    public async Task<IActionResult> DeactivateEmployee(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new DeactivateEmployeeCommand(id);

        await _mediator.Send(command, cancellationToken);

        return NoContent();
    }
    
    [HttpPut("{id}/reactivate")]
    public async Task<IActionResult> ReactivateEmployee(
        Guid id,
        CancellationToken cancellationToken)
    {
        var command = new ReactivateEmployeeCommand(id);

        await _mediator.Send(command, cancellationToken);

        return NoContent();
    }
    
    [HttpPut("{id}/reset-password")]
    public async Task<IActionResult> ResetEmployeePassword(
        Guid id,
        [FromBody] ResetEmployeePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ResetEmployeePasswordCommand(id, request);

        await _mediator.Send(command, cancellationToken);

        return NoContent();
    }
}
using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Customers;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Responses.Customers;
using RestaurantManagementSystem.Application.Responses.Dtos;

namespace RestaurantManagementSystem.API.Controllers.V1;

/// <summary>
/// Regular customers: their own prices, regular orders, pay later and statements. Managers run
/// the accounts; cashiers find and add customers and take their payments.
/// </summary>
[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Customers.ControllerRoute)]
[Authorize(Roles = "SystemAdmin,Admin,Cashier")]
public class CustomersController(IMediator mediator) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PaginationResponse<CustomerListDto>>> GetCustomers(
        [FromQuery] GetCustomersRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetCustomersQuery(request), cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<CustomerDto>> GetCustomer(Guid id, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetCustomerByIdQuery(id), cancellationToken));

    [HttpPost]
    public async Task<ActionResult<CustomerListDto>> CreateCustomer(
        [FromBody] CreateCustomerRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created, await mediator.Send(new CreateCustomerCommand(request), cancellationToken));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<ActionResult<CustomerListDto>> UpdateCustomer(
        Guid id, [FromBody] UpdateCustomerRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new UpdateCustomerCommand(id, request), cancellationToken));

    [HttpPut("{id:guid}/deactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> DeactivateCustomer(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new SetCustomerActiveCommand(id, false), cancellationToken);
        return NoContent();
    }

    [HttpPut("{id:guid}/reactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> ReactivateCustomer(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new SetCustomerActiveCommand(id, true), cancellationToken);
        return NoContent();
    }

    [HttpPut("{id:guid}/prices")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> UpdatePrices(
        Guid id, [FromBody] UpdateCustomerPricesRequest request, CancellationToken cancellationToken)
    {
        await mediator.Send(new UpdateCustomerPricesCommand(id, request), cancellationToken);
        return NoContent();
    }

    [HttpGet("{id:guid}/statement")]
    public async Task<ActionResult<CustomerStatementDto>> GetStatement(
        Guid id, [FromQuery] GetCustomerStatementRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetCustomerStatementQuery(id, request), cancellationToken));

    [HttpPost("{id:guid}/payments")]
    public async Task<ActionResult<CustomerPaymentDto>> RecordPayment(
        Guid id, [FromBody] RecordCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created,
            await mediator.Send(new RecordCustomerPaymentCommand(id, request), cancellationToken));

    [HttpPut("{id:guid}/payments/{paymentId:guid}/cancel")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> CancelPayment(
        Guid id, Guid paymentId, [FromBody] CancelCustomerPaymentRequest request, CancellationToken cancellationToken)
    {
        await mediator.Send(new CancelCustomerPaymentCommand(id, paymentId, request), cancellationToken);
        return NoContent();
    }

    [HttpGet("regular-orders/today")]
    public async Task<ActionResult<List<TodayRegularOrderDto>>> GetTodayRegularOrders(CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new GetTodayRegularOrdersQuery(), cancellationToken));

    [HttpPost("{id:guid}/regular-orders")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<ActionResult<RegularOrderDto>> CreateRegularOrder(
        Guid id, [FromBody] SaveRegularOrderRequest request, CancellationToken cancellationToken) =>
        StatusCode(StatusCodes.Status201Created,
            await mediator.Send(new CreateRegularOrderCommand(id, request), cancellationToken));

    [HttpPut("regular-orders/{id:guid}")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<ActionResult<RegularOrderDto>> UpdateRegularOrder(
        Guid id, [FromBody] SaveRegularOrderRequest request, CancellationToken cancellationToken) =>
        Ok(await mediator.Send(new UpdateRegularOrderCommand(id, request), cancellationToken));

    [HttpPut("regular-orders/{id:guid}/deactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> DeactivateRegularOrder(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new SetRegularOrderActiveCommand(id, false), cancellationToken);
        return NoContent();
    }

    [HttpPut("regular-orders/{id:guid}/reactivate")]
    [Authorize(Roles = "SystemAdmin,Admin")]
    public async Task<IActionResult> ReactivateRegularOrder(Guid id, CancellationToken cancellationToken)
    {
        await mediator.Send(new SetRegularOrderActiveCommand(id, true), cancellationToken);
        return NoContent();
    }
}

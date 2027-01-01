using Asp.Versioning;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CompleteOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.MarkOrderReady;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.StartPreparingOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetActiveKitchenOrders;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetHallActiveOrders;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetKitchenProduction;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrderById;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrders;
using RestaurantManagementSystem.Application.Requests.Common;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.API.Controllers.V1;

[ApiController]
[ApiVersion(ApiEndpoints.Versions.V1)]
[Route(ApiEndpoints.Versions.Orders.ControllerRoute)]
public class OrdersController : ControllerBase
{
    private readonly IMediator _mediator;

    public OrdersController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(CreateOrderResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateOrder(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CreateOrderCommand(request);

        var response = await _mediator.Send(command, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, response);
    }
    
    [HttpPut("{orderId}/payment-method")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(SelectPaymentMethodResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> SelectPaymentMethod(
        Guid orderId,
        [FromBody] SelectPaymentMethodRequest request,
        CancellationToken cancellationToken)
    {
        var command = new SelectPaymentMethodCommand(orderId, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    // Corrects the lines of an order that is still awaiting payment; it keeps its order number.
    [HttpPut("{orderId}/items")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(CreateOrderResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateItems(
        Guid orderId,
        [FromBody] UpdateOrderItemsRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(
            new UpdateOrderItemsCommand(orderId, request), cancellationToken);

        return Ok(response);
    }

    [HttpPut("{orderId}/confirm-payment")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(ConfirmPaymentResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> ConfirmPayment(
        Guid orderId,
        [FromBody] ConfirmPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ConfirmPaymentCommand(orderId, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    // Today's totals per kitchen product ("Strips: 42.5 kg"), for planning production.
    [HttpGet("kitchen/production")]
    [Authorize(Roles = "SystemAdmin,Admin,Cook")]
    [ProducesResponseType(typeof(List<KitchenProductionResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetKitchenProduction(CancellationToken cancellationToken)
    {
        var response = await _mediator.Send(new GetKitchenProductionQuery(), cancellationToken);

        return Ok(response);
    }

    [HttpGet("kitchen/active")]
    [Authorize(Roles = "SystemAdmin,Admin,Cook")]
    [ProducesResponseType(typeof(List<KitchenOrderResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActiveKitchenOrders(
        CancellationToken cancellationToken)
    {
        var query = new GetActiveKitchenOrdersQuery();

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{orderId}/start-preparing")]
    [Authorize(Roles = "SystemAdmin,Admin,Cook")]
    [ProducesResponseType(typeof(UpdateOrderStatusResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> StartPreparingOrder(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var command = new StartPreparingOrderCommand(orderId);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{orderId}/mark-ready")]
    [Authorize(Roles = "SystemAdmin,Admin,Cook")]
    [ProducesResponseType(typeof(UpdateOrderStatusResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkOrderReady(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var command = new MarkOrderReadyCommand(orderId);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{orderId}/complete")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(UpdateOrderStatusResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> CompleteOrder(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var command = new CompleteOrderCommand(orderId);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpPut("{orderId}/cancel")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(CancelOrderResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> CancelOrder(
        Guid orderId,
        [FromBody] CancelOrderRequest request,
        CancellationToken cancellationToken)
    {
        var command = new CancelOrderCommand(orderId, request);

        var response = await _mediator.Send(command, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("{orderId}")]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(typeof(GetOrderByIdResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrderById(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var query = new GetOrderByIdQuery(orderId);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet]
    [Authorize(Roles = "SystemAdmin,Admin,Cashier")]
    [ProducesResponseType(
        typeof(PaginationResponse<OrderListItemResponse>),
        StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOrders(
        [FromQuery] PaginationRequest pagination,
        [FromQuery] OrderStatus? status = null,
        [FromQuery] OrderType? orderType = null,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetOrdersQuery(
            pagination,
            status,
            orderType,
            startDate,
            endDate,
            search);

        var response = await _mediator.Send(query, cancellationToken);

        return Ok(response);
    }
    
    [HttpGet("hall/active")]
    [AllowAnonymous]
    [ProducesResponseType(
        typeof(List<HallActiveOrderResponse>),
        StatusCodes.Status200OK)]
    public async Task<ActionResult<List<HallActiveOrderResponse>>> GetHallActiveOrders(
        CancellationToken cancellationToken)
    {
        var result = await _mediator.Send(
            new GetHallActiveOrdersQuery(),
            cancellationToken);

        return Ok(result);
    }
}
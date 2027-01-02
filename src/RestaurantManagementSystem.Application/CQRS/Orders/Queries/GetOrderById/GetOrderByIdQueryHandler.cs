
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrderById;

public class GetOrderByIdQueryHandler(
    IRestaurantDbContext context,
    IUserDataProvider userDataProvider)
    : IRequestHandler<GetOrderByIdQuery, GetOrderByIdResponse>
{
    public async Task<GetOrderByIdResponse> Handle(
        GetOrderByIdQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = userDataProvider.GetCurrentUser();

        var orderQuery = context.Orders
            .AsNoTracking()
            .Where(x => x.Id == query.OrderId);

        if (currentUser.Role == nameof(EmployeeRole.Cashier))
        {
            orderQuery = orderQuery.Where(
                x => x.CreatedBy == currentUser.Id);
        }

        var order = await orderQuery.FirstOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            throw new KeyNotFoundException("Order not found.");
        }

        var showCost = currentUser.Role != nameof(EmployeeRole.Cashier);

        var items = await context.OrderItems
            .AsNoTracking()
            .Where(x => x.OrderId == order.Id)
            .Select(x => new GetOrderItemResponse(
                x.ProductId,
                x.ProductName,
                x.UnitPrice,
                showCost ? x.UnitCost : 0m,
                x.Quantity,
                x.LineTotal,
                x.SendToKitchen,
                x.Options.Select(option => new GetOrderItemOptionResponse(
                    option.OptionName,
                    option.Type,
                    option.AdditionalPrice
                )).ToList(),
                x.Note,
                x.Unit,
                x.Components
                        .OrderBy(c => c.SortOrder)
                        .Select(c => new OrderItemComponentResponse(
                            c.ProductId, c.ProductName, c.GroupName, c.Quantity, c.Unit, c.ExtraPrice))
                        .ToList()
            ))
            .ToListAsync(cancellationToken);

        var payment = await context.Payments
            .AsNoTracking()
            .Where(x => x.OrderId == order.Id)
            .Select(x => new GetOrderPaymentResponse(
                x.Method,
                x.Status,
                x.Amount,
                x.TransactionReference,
                x.CreatedAtUtc,
                x.ConfirmedAtUtc,
                x.Provider,
                x.AmountReceived,
                x.ChangeGiven))
            .FirstOrDefaultAsync(cancellationToken);

        return new GetOrderByIdResponse(
            order.Id,
            order.DailyOrderNumber,
            order.BusinessDate,
            order.OrderType,
            order.Status,
            order.TotalAmount,
            order.CustomerName,
            order.CustomerPhone,
            order.DeliveryAddress,
            order.DeliveryInstructions,
            items,
            payment,
            order.CreatedAtUtc,
            order.PaidAtUtc,
            order.CompletedAtUtc,
            order.CancelledAtUtc,
            order.CancellationReason,
            order.TableNumber,
            order.CustomerId);
    }
}

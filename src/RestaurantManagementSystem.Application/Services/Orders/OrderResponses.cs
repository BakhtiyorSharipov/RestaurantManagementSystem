using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Services.Orders;

/// <summary>The order as the till sees it after creating or changing it.</summary>
public static class OrderResponses
{
    public static CreateOrderResponse ToCreateResponse(
        OrderEntity order,
        IEnumerable<OrderItemEntity> items,
        PaymentEntity payment) =>
        new(
            order.Id,
            order.DailyOrderNumber,
            order.OrderType,
            order.Status,
            order.TotalAmount,
            items.Select(x => new CreateOrderItemResponse(
                x.ProductId,
                x.ProductName,
                x.UnitPrice,
                x.Quantity,
                x.LineTotal,
                x.SendToKitchen,
                x.Options.Select(option => new CreateOrderItemOptionResponse(
                    option.OptionName,
                    option.Type,
                    option.AdditionalPrice)).ToList(),
                x.Note,
                x.Unit,
                x.Components
                        .OrderBy(c => c.SortOrder)
                        .Select(c => new OrderItemComponentResponse(
                            c.ProductId, c.ProductName, c.GroupName, c.Quantity, c.Unit, c.ExtraPrice))
                        .ToList())).ToList(),
            new CreateOrderPaymentResponse(
                payment.Method,
                payment.Status,
                payment.Amount),
            order.CreatedAtUtc,
            order.TableNumber,
            order.CustomerId,
            order.CustomerName);
}

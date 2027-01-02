using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Services.Orders;

/// <summary>The regular customer an order is for, and the regular order it came from.</summary>
public static class OrderCustomers
{
    public static async Task<CustomerEntity?> FindAsync(
        IRestaurantDbContext context,
        Guid? customerId,
        CancellationToken cancellationToken)
    {
        if (customerId is null)
        {
            return null;
        }

        return await context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == customerId && x.IsActive, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found or deactivated. Choose the customer again.");
    }

    public static async Task EnsureRegularOrderAsync(
        IRestaurantDbContext context,
        Guid? regularOrderId,
        CustomerEntity? customer,
        CancellationToken cancellationToken)
    {
        if (regularOrderId is null)
        {
            return;
        }

        var belongs = customer is not null && await context.RegularOrders.AnyAsync(
            x => x.Id == regularOrderId && x.CustomerId == customer.Id,
            cancellationToken);

        if (!belongs)
        {
            throw new InvalidOperationException("This regular order belongs to another customer. Load it again.");
        }
    }

    /// <summary>What the cashier typed, or else the customer's saved value.</summary>
    public static string? OrFrom(string? typed, string? saved) =>
        string.IsNullOrWhiteSpace(typed) ? saved : typed.Trim();
}

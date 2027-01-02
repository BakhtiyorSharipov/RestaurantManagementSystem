using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.Services.Customers;

/// <summary>
/// What a customer owes, and the rules for paying later. An order bought on account adds its
/// amount once the sale is confirmed; a cancelled order drops out; payments subtract.
/// </summary>
public static class CustomerAccounts
{
    /// <summary>"+992 (90) 123-45-67" → "992901234567"; null when there are no digits.</summary>
    public static string? PhoneDigits(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? null : digits;
    }

    /// <summary>Orders bought on account, with the amount owed for each, for the given customers.</summary>
    public static IQueryable<AccountSale> AccountSales(IRestaurantDbContext context) =>
        context.Orders
            .AsNoTracking()
            .Where(order => order.CustomerId != null && order.Status != OrderStatus.Cancelled)
            .Join(
                context.Payments.AsNoTracking().Where(payment =>
                    payment.Method == PaymentMethod.Account && payment.Status == PaymentStatus.Succeeded),
                order => order.Id,
                payment => payment.OrderId,
                // An object initializer, not a constructor, so EF can filter and group on it.
                (order, payment) => new AccountSale
                {
                    CustomerId = order.CustomerId!.Value,
                    OrderId = order.Id,
                    OrderNumber = order.DailyOrderNumber,
                    AtUtc = payment.ConfirmedAtUtc ?? order.CreatedAtUtc,
                    Amount = payment.Amount
                });

    public static async Task<Dictionary<Guid, decimal>> BalancesAsync(
        IRestaurantDbContext context,
        IReadOnlyCollection<Guid> customerIds,
        CancellationToken cancellationToken)
    {
        var owed = await AccountSales(context)
            .Where(x => customerIds.Contains(x.CustomerId))
            .GroupBy(x => x.CustomerId)
            .Select(g => new { g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Amount, cancellationToken);

        var paid = await context.CustomerPayments
            .AsNoTracking()
            .Where(x => customerIds.Contains(x.CustomerId) && x.CancelledAtUtc == null)
            .GroupBy(x => x.CustomerId)
            .Select(g => new { g.Key, Amount = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Amount, cancellationToken);

        return customerIds.Distinct().ToDictionary(
            id => id,
            id => owed.GetValueOrDefault(id) - paid.GetValueOrDefault(id));
    }

    public static async Task<decimal> BalanceAsync(
        IRestaurantDbContext context,
        Guid customerId,
        CancellationToken cancellationToken) =>
        (await BalancesAsync(context, [customerId], cancellationToken))[customerId];

    /// <summary>
    /// Pay later needs the restaurant setting, an active customer who may pay later, and room
    /// under the customer's limit for this amount.
    /// </summary>
    public static async Task EnsurePayLaterAllowedAsync(
        IRestaurantDbContext context,
        OrderEntity order,
        decimal amount,
        CancellationToken cancellationToken)
    {
        var enabled = await context.RestaurantSettingsEntities
            .AsNoTracking()
            .Select(x => x.PayLaterEnabled)
            .FirstOrDefaultAsync(cancellationToken);

        if (!enabled)
        {
            throw Invalid("Pay later is turned off in Settings.");
        }

        if (order.CustomerId is not { } customerId)
        {
            throw Invalid("Choose a regular customer to pay later.");
        }

        var customer = await context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == customerId, cancellationToken);

        if (customer is null || !customer.IsActive || !customer.AllowPayLater)
        {
            throw Invalid("This customer may not pay later.");
        }

        if (customer.CreditLimit is { } limit)
        {
            var balance = await BalanceAsync(context, customerId, cancellationToken);

            if (balance + amount > limit)
            {
                throw Invalid(
                    $"Over the customer's limit: owes {balance:0.00} of {limit:0.00}, this order is {amount:0.00}.");
            }
        }
    }

    private static ValidationException Invalid(string message) =>
        new([new ValidationFailure("Method", message)]);
}

public record AccountSale
{
    public Guid CustomerId { get; init; }
    public Guid OrderId { get; init; }
    public int OrderNumber { get; init; }
    public DateTimeOffset AtUtc { get; init; }
    public decimal Amount { get; init; }
}

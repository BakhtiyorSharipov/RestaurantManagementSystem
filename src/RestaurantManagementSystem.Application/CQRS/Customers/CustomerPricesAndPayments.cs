using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Responses.Customers;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Application.Services.Customers;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Customers;

public record UpdateCustomerPricesCommand(Guid CustomerId, UpdateCustomerPricesRequest Request) : IRequest;

public record RecordCustomerPaymentCommand(Guid CustomerId, RecordCustomerPaymentRequest Request)
    : IRequest<CustomerPaymentDto>;

public record CancelCustomerPaymentCommand(Guid CustomerId, Guid PaymentId, CancelCustomerPaymentRequest Request)
    : IRequest;

public class UpdateCustomerPricesCommandValidator : AbstractValidator<UpdateCustomerPricesCommand>
{
    public const int MaxPrices = 500;

    public UpdateCustomerPricesCommandValidator()
    {
        RuleFor(x => x.Request.Prices)
            .Must(p => p == null || p.Count <= MaxPrices)
            .WithMessage($"At most {MaxPrices} customer prices.")
            .Must(p => p == null || p.Select(x => x.ProductId).Distinct().Count() == p.Count)
            .WithMessage("Each product can have one customer price.");

        RuleForEach(x => x.Request.Prices).ChildRules(price =>
        {
            price.RuleFor(x => x.ProductId).NotEmpty();
            price.RuleFor(x => x.Price).GreaterThan(0).PrecisionScale(18, 2, true);
        });
    }
}

public class RecordCustomerPaymentCommandValidator : AbstractValidator<RecordCustomerPaymentCommand>
{
    public RecordCustomerPaymentCommandValidator()
    {
        RuleFor(x => x.Request.Amount).GreaterThan(0).LessThanOrEqualTo(10_000_000).PrecisionScale(18, 2, true);
        RuleFor(x => x.Request.Method)
            .Must(m => m is PaymentMethod.Cash or PaymentMethod.NonCash)
            .WithMessage("A customer pays in cash or non-cash.");
        RuleFor(x => x.Request.Note).MaximumLength(200);
        RuleFor(x => x.Request.Provider).MaximumLength(50);
    }
}

public class CancelCustomerPaymentCommandValidator : AbstractValidator<CancelCustomerPaymentCommand>
{
    public CancelCustomerPaymentCommandValidator() =>
        RuleFor(x => x.Request.Reason).NotEmpty().MaximumLength(200);
}

public class CustomerPricesAndPaymentsHandlers(
    IRestaurantDbContext context,
    IUserDataProvider users)
    : IRequestHandler<UpdateCustomerPricesCommand>,
      IRequestHandler<RecordCustomerPaymentCommand, CustomerPaymentDto>,
      IRequestHandler<CancelCustomerPaymentCommand>
{
    /// <summary>Replaces the customer's own prices; products left out go back to the menu price.</summary>
    public async Task Handle(UpdateCustomerPricesCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        if (!await context.Customers.AnyAsync(x => x.Id == command.CustomerId, cancellationToken))
        {
            throw new KeyNotFoundException("Customer not found.");
        }

        var requested = command.Request.Prices ?? [];
        var productIds = requested.Select(x => x.ProductId).ToList();

        var known = await context.Products
            .Where(x => productIds.Contains(x.Id))
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (known.Count != productIds.Count)
        {
            throw new KeyNotFoundException("One or more products do not exist.");
        }

        var existing = await context.CustomerPrices
            .Where(x => x.CustomerId == command.CustomerId)
            .ToListAsync(cancellationToken);

        foreach (var price in requested)
        {
            var row = existing.FirstOrDefault(x => x.ProductId == price.ProductId);

            if (row is null)
            {
                context.CustomerPrices.Add(new CustomerPriceEntity
                {
                    Id = Guid.CreateVersion7(),
                    CustomerId = command.CustomerId,
                    ProductId = price.ProductId,
                    Price = price.Price
                });
            }
            else
            {
                row.Price = price.Price;
            }
        }

        context.CustomerPrices.RemoveRange(existing.Where(x => !productIds.Contains(x.ProductId)));
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<CustomerPaymentDto> Handle(RecordCustomerPaymentCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);
        var request = command.Request;

        var customer = await context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == command.CustomerId, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");

        string? provider = null;

        if (request.Method == PaymentMethod.NonCash && !string.IsNullOrWhiteSpace(request.Provider))
        {
            var configured = await context.RestaurantSettingsEntities
                .AsNoTracking()
                .Select(x => x.NonCashProviders)
                .FirstOrDefaultAsync(cancellationToken);

            provider = PaymentProviders.Parse(configured)
                .FirstOrDefault(x => string.Equals(x, request.Provider.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new ValidationException([
                    new FluentValidation.Results.ValidationFailure("Provider", "This payment provider is not set up in Settings.")
                ]);
        }

        var payment = new CustomerPaymentEntity
        {
            Id = Guid.CreateVersion7(),
            CustomerId = customer.Id,
            Amount = request.Amount,
            Method = request.Method,
            Provider = provider,
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            ReceivedBy = users.GetCurrentUser().Id,
            ReceivedAtUtc = DateTimeOffset.UtcNow
        };

        context.CustomerPayments.Add(payment);
        await context.SaveChangesAsync(cancellationToken);

        var balance = await CustomerAccounts.BalanceAsync(context, customer.Id, CancellationToken.None);

        return new CustomerPaymentDto(
            payment.Id, customer.Id, payment.Amount, payment.Method, payment.Provider, payment.Note,
            payment.ReceivedAtUtc, balance);
    }

    public async Task Handle(CancelCustomerPaymentCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        var payment = await context.CustomerPayments
            .FirstOrDefaultAsync(x => x.Id == command.PaymentId && x.CustomerId == command.CustomerId, cancellationToken)
            ?? throw new KeyNotFoundException("Payment not found.");

        if (payment.CancelledAtUtc is not null)
        {
            throw new InvalidOperationException("This payment is already cancelled.");
        }

        payment.CancelledAtUtc = DateTimeOffset.UtcNow;
        payment.CancelledBy = users.GetCurrentUser().Id;
        payment.CancellationReason = command.Request.Reason.Trim();
        await context.SaveChangesAsync(cancellationToken);
    }
}

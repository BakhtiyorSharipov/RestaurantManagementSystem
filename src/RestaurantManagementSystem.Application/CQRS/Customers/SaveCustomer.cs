using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Responses.Customers;
using RestaurantManagementSystem.Application.Services.Customers;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.CQRS.Customers;

public record CreateCustomerCommand(CreateCustomerRequest Request) : IRequest<CustomerListDto>;

public record UpdateCustomerCommand(Guid Id, UpdateCustomerRequest Request) : IRequest<CustomerListDto>;

public record SetCustomerActiveCommand(Guid Id, bool IsActive) : IRequest;

internal static class CustomerFieldRules
{
    public static void Apply<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> name,
        System.Linq.Expressions.Expression<Func<T, string?>> phone,
        System.Linq.Expressions.Expression<Func<T, string?>> address,
        System.Linq.Expressions.Expression<Func<T, string?>> notes,
        System.Linq.Expressions.Expression<Func<T, decimal?>> creditLimit)
    {
        validator.RuleFor(name).NotEmpty().MaximumLength(150);
        validator.RuleFor(phone).MaximumLength(30);
        validator.RuleFor(address).MaximumLength(500);
        validator.RuleFor(notes).MaximumLength(500);
        validator.RuleFor(creditLimit)
            .GreaterThanOrEqualTo(0)
            .PrecisionScale(18, 2, true);
    }
}

public class CreateCustomerCommandValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerCommandValidator() =>
        CustomerFieldRules.Apply(this, x => x.Request.Name, x => x.Request.Phone, x => x.Request.Address,
            x => x.Request.Notes, x => x.Request.CreditLimit);
}

public class UpdateCustomerCommandValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerCommandValidator() =>
        CustomerFieldRules.Apply(this, x => x.Request.Name, x => x.Request.Phone, x => x.Request.Address,
            x => x.Request.Notes, x => x.Request.CreditLimit);
}

public class SaveCustomerHandlers(
    IRestaurantDbContext context,
    IUserDataProvider users)
    : IRequestHandler<CreateCustomerCommand, CustomerListDto>,
      IRequestHandler<UpdateCustomerCommand, CustomerListDto>,
      IRequestHandler<SetCustomerActiveCommand>
{
    public async Task<CustomerListDto> Handle(CreateCustomerCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);
        var request = command.Request;
        var isManager = CustomerRoles.IsManager(users);
        var digits = CustomerAccounts.PhoneDigits(request.Phone);

        await EnsurePhoneFreeAsync(digits, null, cancellationToken);

        var customer = new CustomerEntity
        {
            Id = Guid.CreateVersion7(),
            Name = request.Name.Trim(),
            Phone = Clean(request.Phone),
            PhoneDigits = digits,
            Address = Clean(request.Address),
            Notes = Clean(request.Notes),
            // A cashier can add a customer at the till, but only a manager can let them pay later.
            AllowPayLater = isManager && request.AllowPayLater,
            CreditLimit = isManager ? request.CreditLimit : null,
            IsActive = true,
            CreatedBy = users.GetCurrentUser().Id,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };

        context.Customers.Add(customer);
        await SaveAsync(cancellationToken);

        return ToListDto(customer, 0);
    }

    public async Task<CustomerListDto> Handle(UpdateCustomerCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);
        var request = command.Request;

        var customer = await context.Customers.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");

        var digits = CustomerAccounts.PhoneDigits(request.Phone);

        if (customer.IsActive)
        {
            await EnsurePhoneFreeAsync(digits, customer.Id, cancellationToken);
        }

        customer.Name = request.Name.Trim();
        customer.Phone = Clean(request.Phone);
        customer.PhoneDigits = digits;
        customer.Address = Clean(request.Address);
        customer.Notes = Clean(request.Notes);
        customer.AllowPayLater = request.AllowPayLater;
        customer.CreditLimit = request.CreditLimit;
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await SaveAsync(cancellationToken);

        var balance = await CustomerAccounts.BalanceAsync(context, customer.Id, CancellationToken.None);
        return ToListDto(customer, balance);
    }

    public async Task Handle(SetCustomerActiveCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        var customer = await context.Customers.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");

        if (customer.IsActive == command.IsActive)
        {
            throw new InvalidOperationException(
                command.IsActive ? "The customer is already active." : "The customer is already deactivated.");
        }

        if (command.IsActive)
        {
            await EnsurePhoneFreeAsync(customer.PhoneDigits, customer.Id, cancellationToken);
        }

        customer.IsActive = command.IsActive;
        customer.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await SaveAsync(cancellationToken);
    }

    private async Task EnsurePhoneFreeAsync(string? digits, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (digits is null)
        {
            return;
        }

        var other = await context.Customers
            .AsNoTracking()
            .Where(x => x.IsActive && x.PhoneDigits == digits && x.Id != exceptId)
            .Select(x => x.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (other is not null)
        {
            throw new InvalidOperationException($"This phone number already belongs to '{other}'.");
        }
    }

    // Two tills adding the same phone at the same moment: the unique index turns it into a 409.
    private Task SaveAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    internal static CustomerListDto ToListDto(CustomerEntity x, decimal balance) =>
        new(x.Id, x.Name, x.Phone, x.Address, x.AllowPayLater, x.CreditLimit, x.IsActive, balance, x.CreatedAtUtc);
}

using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Responses.Customers;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Application.Services.Customers;

namespace RestaurantManagementSystem.Application.CQRS.Customers;

public record GetCustomersQuery(GetCustomersRequest Request) : IRequest<PaginationResponse<CustomerListDto>>;

public record GetCustomerByIdQuery(Guid Id) : IRequest<CustomerDto>;

public record GetCustomerStatementQuery(Guid Id, GetCustomerStatementRequest Request) : IRequest<CustomerStatementDto>;

public class GetCustomersQueryValidator : AbstractValidator<GetCustomersQuery>
{
    public GetCustomersQueryValidator()
    {
        RuleFor(x => x.Request.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Request.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Request.Search).MaximumLength(100);
    }
}

public class GetCustomerStatementQueryValidator : AbstractValidator<GetCustomerStatementQuery>
{
    public GetCustomerStatementQueryValidator()
    {
        RuleFor(x => x.Request)
            .Must(r => r.FromDate is null || r.ToDate is null || r.FromDate <= r.ToDate)
            .WithMessage("The start date must not be after the end date.")
            .Must(r => (r.FromDate is null || r.FromDate.Value.Year is >= 2000 and <= 2100) &&
                       (r.ToDate is null || r.ToDate.Value.Year is >= 2000 and <= 2100))
            .WithMessage("Dates must be between 2000 and 2100.");
    }
}

public class CustomerQueryHandlers(
    IRestaurantDbContext context,
    IUserDataProvider users)
    : IRequestHandler<GetCustomersQuery, PaginationResponse<CustomerListDto>>,
      IRequestHandler<GetCustomerByIdQuery, CustomerDto>,
      IRequestHandler<GetCustomerStatementQuery, CustomerStatementDto>
{
    public async Task<PaginationResponse<CustomerListDto>> Handle(
        GetCustomersQuery query,
        CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);
        var request = query.Request;
        var customers = context.Customers.AsNoTracking();

        // The till only works with active customers; managers can filter.
        if (!CustomerRoles.IsManager(users))
        {
            customers = customers.Where(x => x.IsActive);
        }
        else if (request.IsActive is { } isActive)
        {
            customers = customers.Where(x => x.IsActive == isActive);
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var text = request.Search.Trim().ToLower();
            var digits = CustomerAccounts.PhoneDigits(text);

            customers = customers.Where(x =>
                x.Name.ToLower().Contains(text) ||
                (digits != null && digits.Length >= 3 && x.PhoneDigits != null && x.PhoneDigits.Contains(digits)));
        }

        var total = await customers.CountAsync(cancellationToken);

        var page = await customers
            .OrderBy(x => x.Name)
            .ThenBy(x => x.Id)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        var balances = await CustomerAccounts.BalancesAsync(
            context, page.Select(x => x.Id).ToList(), cancellationToken);

        return new PaginationResponse<CustomerListDto>(
            request.Page,
            request.PageSize,
            total,
            page.Select(x => SaveCustomerHandlers.ToListDto(x, balances[x.Id])).ToList());
    }

    public async Task<CustomerDto> Handle(GetCustomerByIdQuery query, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);
        var isManager = CustomerRoles.IsManager(users);

        var customer = await context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == query.Id && (isManager || x.IsActive), cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");

        var prices = await context.CustomerPrices
            .AsNoTracking()
            .Where(x => x.CustomerId == customer.Id)
            .OrderBy(x => x.ProductEntity.Name)
            .Select(x => new CustomerPriceDto(
                x.ProductId,
                x.ProductEntity.Name,
                x.ProductEntity.Unit,
                x.ProductEntity.Price,
                x.Price,
                x.ProductEntity.IsActive && x.ProductEntity.CategoryEntity.IsActive))
            .ToListAsync(cancellationToken);

        var regularOrders = await RegularOrderReader.LoadAsync(
            context, x => x.CustomerId == customer.Id, cancellationToken);

        var balance = await CustomerAccounts.BalanceAsync(context, customer.Id, cancellationToken);

        return new CustomerDto(
            customer.Id,
            customer.Name,
            customer.Phone,
            customer.Address,
            customer.Notes,
            customer.AllowPayLater,
            customer.CreditLimit,
            customer.IsActive,
            balance,
            customer.CreatedAtUtc,
            customer.UpdatedAtUtc,
            prices,
            regularOrders);
    }

    public async Task<CustomerStatementDto> Handle(GetCustomerStatementQuery query, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);

        var customer = await context.Customers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == query.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");

        var toDate = query.Request.ToDate ?? BusinessClock.Today();
        var fromDate = query.Request.FromDate ?? toDate.AddDays(-29);
        var startUtc = BusinessClock.MomentOn(fromDate);
        var endUtc = BusinessClock.MomentOn(toDate.AddDays(1));

        var sales = await CustomerAccounts.AccountSales(context)
            .Where(x => x.CustomerId == customer.Id)
            .ToListAsync(cancellationToken);

        var payments = await context.CustomerPayments
            .AsNoTracking()
            .Where(x => x.CustomerId == customer.Id)
            .ToListAsync(cancellationToken);

        decimal Before(DateTimeOffset moment) =>
            sales.Where(x => x.AtUtc < moment).Sum(x => x.Amount) -
            payments.Where(x => x.CancelledAtUtc == null && x.ReceivedAtUtc < moment).Sum(x => x.Amount);

        var entries = sales
            .Where(x => x.AtUtc >= startUtc && x.AtUtc < endUtc)
            .Select(x => new CustomerStatementEntryDto(
                x.AtUtc, "Order", x.Amount, x.OrderId, x.OrderNumber, null, Domain.Enums.PaymentMethod.Account,
                null, null, false))
            .Concat(payments
                .Where(x => x.ReceivedAtUtc >= startUtc && x.ReceivedAtUtc < endUtc)
                .Select(x => new CustomerStatementEntryDto(
                    x.ReceivedAtUtc, "Payment", -x.Amount, null, null, x.Id, x.Method, x.Provider,
                    x.CancelledAtUtc is null ? x.Note : x.CancellationReason, x.CancelledAtUtc is not null)))
            .OrderBy(x => x.AtUtc)
            .ToList();

        return new CustomerStatementDto(
            customer.Id,
            customer.Name,
            fromDate,
            toDate,
            Before(startUtc),
            Before(endUtc),
            Before(DateTimeOffset.MaxValue),
            entries);
    }
}

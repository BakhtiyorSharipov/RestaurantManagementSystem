using System.Linq.Expressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Responses.Customers;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.Application.CQRS.Customers;

public record CreateRegularOrderCommand(Guid CustomerId, SaveRegularOrderRequest Request) : IRequest<RegularOrderDto>;

public record UpdateRegularOrderCommand(Guid Id, SaveRegularOrderRequest Request) : IRequest<RegularOrderDto>;

public record SetRegularOrderActiveCommand(Guid Id, bool IsActive) : IRequest;

/// <summary>Regular orders due today, for the till.</summary>
public record GetTodayRegularOrdersQuery : IRequest<List<TodayRegularOrderDto>>;

public static class RegularOrderDays
{
    public const int All = 0b111_1111;

    /// <summary>Bit 0 = Monday … bit 6 = Sunday.</summary>
    public static int BitOf(DateOnly day) => 1 << (((int)day.DayOfWeek + 6) % 7);
}

public abstract class SaveRegularOrderValidator<T> : AbstractValidator<T>
{
    public const int MaxItems = 50;

    protected SaveRegularOrderValidator(Func<T, SaveRegularOrderRequest> request)
    {
        RuleFor(x => request(x).Name).NotEmpty().MaximumLength(100);
        RuleFor(x => request(x).Note).MaximumLength(200);
        RuleFor(x => request(x).OrderType).IsInEnum();
        RuleFor(x => request(x).DaysOfWeek)
            .InclusiveBetween(1, RegularOrderDays.All)
            .WithMessage("Choose at least one day.");
        RuleFor(x => request(x).Items)
            .NotEmpty()
            .Must(items => items == null || items.Count <= MaxItems)
            .WithMessage($"A regular order can have at most {MaxItems} lines.");
        RuleForEach(x => request(x).Items).ChildRules(item =>
        {
            item.RuleFor(x => x.ProductId).NotEmpty();
            item.RuleFor(x => x.Quantity).GreaterThan(0).LessThanOrEqualTo(SalesUnits.MaxQuantity).PrecisionScale(18, 3, true);
        });
    }
}

public sealed class CreateRegularOrderCommandValidator()
    : SaveRegularOrderValidator<CreateRegularOrderCommand>(x => x.Request);

public sealed class UpdateRegularOrderCommandValidator()
    : SaveRegularOrderValidator<UpdateRegularOrderCommand>(x => x.Request);

internal static class RegularOrderReader
{
    public static async Task<List<RegularOrderDto>> LoadAsync(
        IRestaurantDbContext context,
        Expression<Func<RegularOrderEntity, bool>> filter,
        CancellationToken cancellationToken) =>
        await context.RegularOrders
            .AsNoTracking()
            .Where(filter)
            .OrderBy(x => x.CustomerEntity.Name)
            .ThenBy(x => x.Name)
            .Select(x => new RegularOrderDto(
                x.Id,
                x.CustomerId,
                x.CustomerEntity.Name,
                x.Name,
                x.DaysOfWeek,
                x.OrderType,
                x.Note,
                x.IsActive,
                x.Items
                    .OrderBy(i => i.SortOrder)
                    .Select(i => new RegularOrderItemDto(
                        i.ProductId,
                        i.ProductEntity.Name,
                        i.ProductEntity.Unit,
                        i.Quantity,
                        i.ProductEntity.IsActive && i.ProductEntity.CategoryEntity.IsActive))
                    .ToList()))
            .ToListAsync(cancellationToken);
}

public class RegularOrderHandlers(
    IRestaurantDbContext context,
    IUserDataProvider users)
    : IRequestHandler<CreateRegularOrderCommand, RegularOrderDto>,
      IRequestHandler<UpdateRegularOrderCommand, RegularOrderDto>,
      IRequestHandler<SetRegularOrderActiveCommand>,
      IRequestHandler<GetTodayRegularOrdersQuery, List<TodayRegularOrderDto>>
{
    public async Task<RegularOrderDto> Handle(CreateRegularOrderCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        if (!await context.Customers.AnyAsync(x => x.Id == command.CustomerId && x.IsActive, cancellationToken))
        {
            throw new KeyNotFoundException("Active customer not found.");
        }

        var order = new RegularOrderEntity
        {
            Id = Guid.CreateVersion7(),
            CustomerId = command.CustomerId,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            IsActive = true
        };

        await ApplyAsync(order, command.Request, cancellationToken);
        context.RegularOrders.Add(order);
        await context.SaveChangesAsync(cancellationToken);

        return (await RegularOrderReader.LoadAsync(context, x => x.Id == order.Id, CancellationToken.None)).Single();
    }

    public async Task<RegularOrderDto> Handle(UpdateRegularOrderCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        var order = await context.RegularOrders
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Regular order not found.");

        context.RegularOrderItems.RemoveRange(order.Items);
        order.Items.Clear();
        await ApplyAsync(order, command.Request, cancellationToken);
        order.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await context.SaveChangesAsync(cancellationToken);

        return (await RegularOrderReader.LoadAsync(context, x => x.Id == order.Id, CancellationToken.None)).Single();
    }

    public async Task Handle(SetRegularOrderActiveCommand command, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireManager(users);

        var order = await context.RegularOrders.FirstOrDefaultAsync(x => x.Id == command.Id, cancellationToken)
            ?? throw new KeyNotFoundException("Regular order not found.");

        order.IsActive = command.IsActive;
        order.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<TodayRegularOrderDto>> Handle(GetTodayRegularOrdersQuery query, CancellationToken cancellationToken)
    {
        CustomerRoles.RequireTill(users);
        var today = BusinessClock.Today();
        var bit = RegularOrderDays.BitOf(today);

        var due = await RegularOrderReader.LoadAsync(
            context,
            x => x.IsActive && x.CustomerEntity.IsActive && (x.DaysOfWeek & bit) != 0,
            cancellationToken);

        var ids = due.Select(x => x.Id).ToList();

        var done = await context.Orders
            .AsNoTracking()
            .Where(x => x.RegularOrderId != null && ids.Contains(x.RegularOrderId.Value) &&
                        x.BusinessDate == today && x.Status != OrderStatus.Cancelled)
            .GroupBy(x => x.RegularOrderId!.Value)
            .Select(g => new { g.Key, Number = g.Min(x => x.DailyOrderNumber) })
            .ToDictionaryAsync(x => x.Key, x => x.Number, cancellationToken);

        var customerIds = due.Select(x => x.CustomerId).Distinct().ToList();
        var contacts = await context.Customers
            .AsNoTracking()
            .Where(x => customerIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => new { x.Phone, x.Address }, cancellationToken);

        return due
            .Select(x => new TodayRegularOrderDto(
                x,
                contacts[x.CustomerId].Phone,
                contacts[x.CustomerId].Address,
                done.TryGetValue(x.Id, out var number) ? number : null))
            .OrderBy(x => x.DoneOrderNumber.HasValue)
            .ThenBy(x => x.Order.CustomerName)
            .ToList();
    }

    /// <summary>Products must be on the menu and not combos (a combo needs choices at the till).</summary>
    private async Task ApplyAsync(RegularOrderEntity order, SaveRegularOrderRequest request, CancellationToken cancellationToken)
    {
        var items = request.Items ?? [];
        var productIds = items.Select(x => x.ProductId).Distinct().ToList();

        var products = await context.Products
            .AsNoTracking()
            .Where(x => productIds.Contains(x.Id) && x.IsActive)
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        if (products.Count != productIds.Count)
        {
            throw new KeyNotFoundException("One or more products do not exist or are not active.");
        }

        foreach (var item in items)
        {
            var product = products[item.ProductId];

            if (product.IsCombo)
            {
                throw Invalid($"'{product.Name}' is a combo; add combos at the till.");
            }

            if (!SalesUnits.IsValidQuantity(product.Unit, item.Quantity))
            {
                throw Invalid(SalesUnits.IsWhole(product.Unit)
                    ? $"'{product.Name}' is sold in whole numbers."
                    : $"'{product.Name}' allows at most 3 decimals.");
            }
        }

        order.Name = request.Name.Trim();
        order.DaysOfWeek = request.DaysOfWeek;
        order.OrderType = request.OrderType;
        order.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        var sort = 0;
        foreach (var item in items)
        {
            var entity = new RegularOrderItemEntity
            {
                Id = Guid.CreateVersion7(),
                RegularOrderId = order.Id,
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                SortOrder = sort++
            };
            order.Items.Add(entity);
            context.RegularOrderItems.Add(entity);
        }
    }

    private static ValidationException Invalid(string message) =>
        new([new FluentValidation.Results.ValidationFailure("Items", message)]);
}

using FluentValidation;
using RestaurantManagementSystem.Application.CQRS.Employees.Commands.ChangeEmployeeRole;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetActiveKitchenOrders;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetOrderById;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.CreateProduct;
using RestaurantManagementSystem.Application.Exceptions;
using RestaurantManagementSystem.Application.Requests.Employees;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.UnitTests;

public class BusinessRuleTests
{
    private static OrderEntity Order(TestDb db, EmployeeEntity cashier, OrderStatus status, DateOnly? day = null)
    {
        var order = new OrderEntity
        {
            Id = Guid.NewGuid(),
            BusinessDate = day ?? BusinessClock.Today(),
            DailyOrderNumber = db.Orders.Count() + 1,
            OrderType = OrderType.Takeaway,
            Status = status,
            TotalAmount = 30,
            CreatedBy = cashier.Id,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Orders.Add(order);
        db.OrderItems.Add(new OrderItemEntity
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            ProductId = Guid.NewGuid(),
            ProductName = "Burger",
            UnitPrice = 30,
            UnitCost = 12,
            Quantity = 1,
            LineTotal = 30,
            SendToKitchen = true
        });
        db.SaveChanges();
        return order;
    }

    private static Task<Application.Responses.Orders.CancelOrderResponse> Cancel(
        TestDb db, EmployeeEntity user, Guid id, string? reason) =>
        new CancelOrderCommandHandler(db, new SignedIn(user), new NoNotifications())
            .Handle(new CancelOrderCommand(id, new CancelOrderRequest(reason)), CancellationToken.None);

    [Fact]
    public async Task CancellingAPaidOrderNeedsAReason()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var paid = Order(db, cashier, OrderStatus.Paid);

        var error = await Assert.ThrowsAsync<ValidationException>(() => Cancel(db, cashier, paid.Id, "   "));
        Assert.Contains(error.Errors, e => e.PropertyName == "CancellationReason");

        await Cancel(db, cashier, paid.Id, "  Customer left  ");
        Assert.Equal(OrderStatus.Cancelled, paid.Status);
        Assert.Equal("Customer left", paid.CancellationReason);
    }

    [Fact]
    public async Task AnUnpaidOrderCanBeCancelledWithoutAReason()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var pending = Order(db, cashier, OrderStatus.PendingPayment);

        await Cancel(db, cashier, pending.Id, null);

        Assert.Equal(OrderStatus.Cancelled, pending.Status);
        Assert.Null(pending.CancellationReason);
    }

    [Fact]
    public async Task ACashierCannotCancelAnotherCashiersOrder()
    {
        using var db = new TestDb();
        var owner = db.Employee(EmployeeRole.Cashier);
        var other = db.Employee(EmployeeRole.Cashier);
        var order = Order(db, owner, OrderStatus.PendingPayment);

        await Assert.ThrowsAsync<ForbiddenException>(() => Cancel(db, other, order.Id, null));
    }

    private static Task<Application.Responses.Dtos.EmployeeDto> ChangeRole(
        TestDb db, EmployeeEntity user, Guid id, EmployeeRole role) =>
        new ChangeEmployeeRoleQueryHandler(db, new SignedIn(user))
            .Handle(new ChangeEmployeeRoleCommand(id, new ChangeEmployeeRoleRequest(role)), CancellationToken.None);

    [Fact]
    public async Task TheLastSystemAdminKeepsTheRole()
    {
        using var db = new TestDb();
        var systemAdmin = db.Employee(EmployeeRole.SystemAdmin);
        var second = db.Employee(EmployeeRole.SystemAdmin);

        // Two exist, so one may be demoted.
        await ChangeRole(db, systemAdmin, second.Id, EmployeeRole.Admin);
        Assert.Equal(EmployeeRole.Admin, second.Role);

        // A deactivated SystemAdmin does not count, so the only active one stays.
        var inactive = db.Employee(EmployeeRole.SystemAdmin, active: false);
        var onlyActive = db.Employee(EmployeeRole.SystemAdmin);
        systemAdmin.IsActive = false;
        db.SaveChanges();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ChangeRole(db, inactive, onlyActive.Id, EmployeeRole.Cashier));
    }

    [Fact]
    public async Task NobodyChangesTheirOwnRoleAndANoChangeKeepsSessions()
    {
        using var db = new TestDb();
        var systemAdmin = db.Employee(EmployeeRole.SystemAdmin);
        var cook = db.Employee(EmployeeRole.Cook);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ChangeRole(db, systemAdmin, systemAdmin.Id, EmployeeRole.Cashier));

        await ChangeRole(db, systemAdmin, cook.Id, EmployeeRole.Cook);
        Assert.Equal(0, cook.TokenVersion);
    }

    [Theory]
    [InlineData(EmployeeRole.Cashier, 0)]
    [InlineData(EmployeeRole.Admin, 12)]
    public async Task CostPricesAreHiddenFromCashiers(EmployeeRole viewer, decimal expected)
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var order = Order(db, cashier, OrderStatus.Paid);
        var user = viewer == EmployeeRole.Cashier ? cashier : db.Employee(viewer);

        var result = await new GetOrderByIdQueryHandler(db, new SignedIn(user))
            .Handle(new GetOrderByIdQuery(order.Id), CancellationToken.None);

        Assert.Equal(expected, Assert.Single(result.Items).UnitCost);
    }

    [Fact]
    public async Task TheKitchenShowsOnlyTodayAndYesterday()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var today = BusinessClock.Today();
        var current = Order(db, cashier, OrderStatus.Paid, today);
        var lastNight = Order(db, cashier, OrderStatus.Preparing, today.AddDays(-1));
        Order(db, cashier, OrderStatus.Ready, today.AddDays(-2));

        var result = await new GetActiveKitchenOrdersQueryHandler(db)
            .Handle(new GetActiveKitchenOrdersQuery(), CancellationToken.None);

        Assert.Equal(new[] { current.Id, lastNight.Id }.Order(), result.Select(x => x.OrderId).Order());
    }

    [Fact]
    public void OrderInputMustFitTheDatabase()
    {
        var validator = new CreateOrderCommandValidator();
        CreateOrderCommand Command(string? name = null, decimal quantity = 1, int lines = 1) => new(new CreateOrderRequest(
            OrderType.Takeaway, name, null, null, null,
            Enumerable.Range(0, lines).Select(_ => new CreateOrderItemRequest(Guid.NewGuid(), quantity)).ToList()));

        Assert.True(validator.Validate(Command()).IsValid);
        Assert.False(validator.Validate(Command(name: new string('a', 151))).IsValid);
        Assert.False(validator.Validate(Command(quantity: CreateOrderCommandValidator.MaxQuantity + 1)).IsValid);
        Assert.False(validator.Validate(Command(lines: CreateOrderCommandValidator.MaxItems + 1)).IsValid);
    }

    [Fact]
    public void ProductPricesHaveTwoDecimalsAndOptionNamesAreUnique()
    {
        var validator = new CreateProductCommandValidator();
        CreateProductCommand Command(decimal price, params ProductOptionRequest[] options) =>
            new(new CreateProductRequest(Guid.NewGuid(), "Burger", price, 10, true, null, options.ToList()));

        Assert.True(validator.Validate(Command(25.50m,
            new ProductOptionRequest("Cheese", ProductOptionType.Extra, 3),
            new ProductOptionRequest("Cheese", ProductOptionType.Remove, 0))).IsValid);
        Assert.False(validator.Validate(Command(25.505m)).IsValid);
        Assert.False(validator.Validate(Command(25,
            new ProductOptionRequest("Cheese", ProductOptionType.Extra, 3),
            new ProductOptionRequest(" cheese ", ProductOptionType.Extra, 4))).IsValid);
    }
}

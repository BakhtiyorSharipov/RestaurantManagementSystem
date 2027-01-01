using Microsoft.Extensions.Caching.Memory;
using RestaurantManagementSystem.Application.CQRS.Authentication.Commands.Login;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetHallActiveOrders;
using RestaurantManagementSystem.Application.Exceptions;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;
using RestaurantManagementSystem.Infrastructure.Authentication;

namespace RestaurantManagementSystem.UnitTests;

public class ReviewFixTests
{
    private static ProductEntity Product(TestDb db)
    {
        var category = new CategoryEntity { Id = Guid.NewGuid(), Name = "Burgers", IsActive = true };
        var product = new ProductEntity
        {
            Id = Guid.NewGuid(),
            CategoryId = category.Id,
            Name = "Burger",
            Price = 30,
            UnitCost = 12,
            IsActive = true,
            SendToKitchen = true
        };
        db.Categories.Add(category);
        db.Products.Add(product);
        db.SaveChanges();
        return product;
    }

    [Fact]
    public async Task RepeatingAnOrderAttemptReturnsTheSameOrderInsteadOfADuplicate()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var product = Product(db);
        var attempt = Guid.NewGuid();
        var handler = new CreateOrderCommandHandler(db, new SignedIn(cashier));
        var request = new CreateOrderRequest(OrderType.Takeaway, null, null, null, null,
            [new CreateOrderItemRequest(product.Id, 2)], attempt);

        var first = await handler.Handle(new CreateOrderCommand(request), CancellationToken.None);
        var retry = await handler.Handle(new CreateOrderCommand(request), CancellationToken.None);

        Assert.Equal(first.Id, retry.Id);
        Assert.Equal(60, retry.TotalAmount);
        Assert.Single(db.Orders);
        Assert.Single(db.Payments);

        // A new attempt is a new order.
        var next = await handler.Handle(new CreateOrderCommand(request with { ClientRequestId = Guid.NewGuid() }),
            CancellationToken.None);
        Assert.NotEqual(first.Id, next.Id);
    }

    [Fact]
    public async Task TheTillCannotCancelAnOrderThatWasPaidInTheMeantime()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var order = new OrderEntity
        {
            Id = Guid.NewGuid(),
            BusinessDate = BusinessClock.Today(),
            DailyOrderNumber = 1,
            Status = OrderStatus.Paid,
            TotalAmount = 30,
            CreatedBy = cashier.Id,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        db.Orders.Add(order);
        db.SaveChanges();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelOrderCommandHandler(db, new SignedIn(cashier), new NoNotifications()).Handle(
                new CancelOrderCommand(order.Id, new CancelOrderRequest("Cart changed before payment", OnlyIfUnpaid: true)),
                CancellationToken.None));

        Assert.Equal(OrderStatus.Paid, order.Status);
    }

    private sealed class Passwords : IPasswordService
    {
        public string HashPassword(EmployeeEntity employee, string password) => "hash:" + password;
        public bool VerifyPassword(EmployeeEntity employee, string password) => employee.PasswordHash == "hash:" + password;
    }

    private sealed class Tokens : IJwtTokenGenerator
    {
        public (string Token, DateTimeOffset ExpiresAt) GenerateToken(EmployeeEntity employee) =>
            ("token", DateTimeOffset.UtcNow.AddHours(1));
    }

    [Fact]
    public async Task FailedLoginsLockOnlyTheGuessedAccount()
    {
        using var db = new TestDb();
        var cook = db.Employee(EmployeeRole.Cook);
        var cashier = db.Employee(EmployeeRole.Cashier);
        cook.PasswordHash = "hash:right-cook";
        cashier.PasswordHash = "hash:right-cashier";
        db.SaveChanges();
        var handler = new LoginCommandHandler(db, new Passwords(), new Tokens(),
            new LoginAttemptTracker(new MemoryCache(new MemoryCacheOptions())));

        for (var i = 0; i < LoginAttemptTracker.MaxFailures; i++)
        {
            await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
                handler.Handle(new LoginCommand(cook.Username, "wrong"), CancellationToken.None));
        }

        // Locked now, even with the right password...
        await Assert.ThrowsAsync<TooManyAttemptsException>(() =>
            handler.Handle(new LoginCommand(cook.Username, "right-cook"), CancellationToken.None));

        // ...but everyone else on the same Wi-Fi can still sign in.
        var response = await handler.Handle(new LoginCommand(cashier.Username, "right-cashier"), CancellationToken.None);
        Assert.Equal("token", response.AccessToken);
    }

    [Fact]
    public async Task TheHallBoardKeepsLastNightsOrdersAfterMidnight()
    {
        using var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var yesterday = BusinessClock.Today().AddDays(-1);
        db.Orders.Add(new OrderEntity
        {
            Id = Guid.NewGuid(),
            BusinessDate = yesterday,
            DailyOrderNumber = 42,
            Status = OrderStatus.Preparing,
            CreatedBy = cashier.Id,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        db.SaveChanges();

        var board = await new GetHallActiveOrdersQueryHandler(db)
            .Handle(new GetHallActiveOrdersQuery(), CancellationToken.None);

        Assert.Equal(42, Assert.Single(board).DailyOrderNumber);
    }
}

using FluentValidation;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetKitchenProduction;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.CreateProduct;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.UnitTests;

public class UnitsTests
{
    private static (TestDb Db, EmployeeEntity Cashier, ProductEntity Strips, ProductEntity Burger) Setup()
    {
        var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var category = new CategoryEntity { Id = Guid.NewGuid(), Name = "Menu", IsActive = true };
        var strips = new ProductEntity
        {
            Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Strips", Price = 12.99m, UnitCost = 7,
            IsActive = true, SendToKitchen = true, Unit = SalesUnit.Kilogram, QuickAmounts = "1, 5, 10"
        };
        var burger = new ProductEntity
        {
            Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Burger", Price = 30, UnitCost = 12,
            IsActive = true, SendToKitchen = true
        };
        db.Categories.Add(category);
        db.Products.AddRange(strips, burger);
        db.SaveChanges();
        return (db, cashier, strips, burger);
    }

    [Fact]
    public async Task WeightIsSoldInDecimalsAndEachLineIsRoundedToTheCent()
    {
        var (db, cashier, strips, burger) = Setup();
        using var _ = db;

        var order = await new CreateOrderCommandHandler(db, new SignedIn(cashier)).Handle(
            new CreateOrderCommand(new CreateOrderRequest(OrderType.Takeaway, null, null, null, null,
            [
                new CreateOrderItemRequest(strips.Id, 5.5m),
                new CreateOrderItemRequest(burger.Id, 2)
            ])),
            CancellationToken.None);

        var line = order.Items.Single(x => x.ProductName == "Strips");
        Assert.Equal(5.5m, line.Quantity);
        Assert.Equal(SalesUnit.Kilogram, line.Unit);
        Assert.Equal(71.45m, line.LineTotal); // 5.5 × 12.99 = 71.445
        Assert.Equal(131.45m, order.TotalAmount);
    }

    [Fact]
    public async Task CountedProductsRefuseFractions()
    {
        var (db, cashier, _, burger) = Setup();
        using var __ = db;

        await Assert.ThrowsAsync<ValidationException>(() =>
            new CreateOrderCommandHandler(db, new SignedIn(cashier)).Handle(
                new CreateOrderCommand(new CreateOrderRequest(OrderType.Takeaway, null, null, null, null,
                    [new CreateOrderItemRequest(burger.Id, 2.5m)])),
                CancellationToken.None));
    }

    [Theory]
    [InlineData(SalesUnit.Kilogram, "1, 5.5, 10, 25", true)]
    [InlineData(SalesUnit.Kilogram, "0.125", true)]
    [InlineData(SalesUnit.Kilogram, "0.1234", false)]
    [InlineData(SalesUnit.Box, "1, 2, 5", true)]
    [InlineData(SalesUnit.Box, "1.5", false)]
    [InlineData(SalesUnit.Piece, "1, 2, 3, 4, 5, 6, 7", false)]
    [InlineData(SalesUnit.Kilogram, "abc", false)]
    public void QuickAmountsMustFitTheUnit(SalesUnit unit, string amounts, bool valid)
    {
        var validator = new CreateProductCommandValidator();
        var command = new CreateProductCommand(new CreateProductRequest(
            Guid.NewGuid(), "Strips", 12, 7, true, null, null, unit, amounts));

        Assert.Equal(valid, validator.Validate(command).IsValid);
    }

    [Fact]
    public async Task TheKitchenSeesTodaysTotalPerProduct()
    {
        var (db, cashier, strips, burger) = Setup();
        using var __ = db;
        var today = BusinessClock.Today();

        void Order(OrderStatus status, decimal strips_, int burgers, DateOnly day)
        {
            var order = new OrderEntity
            {
                Id = Guid.NewGuid(), BusinessDate = day, DailyOrderNumber = db.Orders.Count() + 1,
                Status = status, CreatedBy = cashier.Id, CreatedAtUtc = DateTimeOffset.UtcNow
            };
            db.Orders.Add(order);
            db.OrderItems.Add(new OrderItemEntity
            {
                Id = Guid.NewGuid(), OrderId = order.Id, ProductId = strips.Id, ProductName = "Strips",
                Quantity = strips_, Unit = SalesUnit.Kilogram, SendToKitchen = true
            });
            db.OrderItems.Add(new OrderItemEntity
            {
                Id = Guid.NewGuid(), OrderId = order.Id, ProductId = burger.Id, ProductName = "Burger",
                Quantity = burgers, SendToKitchen = true
            });
            db.SaveChanges();
        }

        Order(OrderStatus.Paid, 10, 1, today);
        Order(OrderStatus.Completed, 5.5m, 2, today);
        Order(OrderStatus.Cancelled, 27, 4, today);        // cancelled: not counted
        Order(OrderStatus.PendingPayment, 3, 1, today);    // unpaid: not counted
        Order(OrderStatus.Paid, 8, 1, today.AddDays(-1));  // yesterday: not counted

        var totals = await new GetKitchenProductionQueryHandler(db)
            .Handle(new GetKitchenProductionQuery(), CancellationToken.None);

        var stripsTotal = totals.Single(x => x.ProductName == "Strips");
        Assert.Equal(15.5m, stripsTotal.Quantity);
        Assert.Equal(5.5m, stripsTotal.Done);
        Assert.Equal(SalesUnit.Kilogram, stripsTotal.Unit);
        Assert.Equal(3, totals.Single(x => x.ProductName == "Burger").Quantity);
    }
}

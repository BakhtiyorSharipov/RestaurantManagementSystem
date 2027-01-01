using FluentValidation;
using RestaurantManagementSystem.Application.CQRS.Expenses.Commands.CreateExpense;
using RestaurantManagementSystem.Application.CQRS.Expenses.Commands.DeleteExpense;
using RestaurantManagementSystem.Application.CQRS.Expenses.Queries.GetExpenses;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;
using RestaurantManagementSystem.Application.Requests.Expenses;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.UnitTests;

public class QuickWinTests
{
    private static (TestDb Db, EmployeeEntity Cashier, ProductEntity Burger, ProductEntity Cola) Setup()
    {
        var db = new TestDb();
        var cashier = db.Employee(EmployeeRole.Cashier);
        var category = new CategoryEntity { Id = Guid.NewGuid(), Name = "Menu", IsActive = true };
        var burger = new ProductEntity
        {
            Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Burger", Price = 30, UnitCost = 12,
            IsActive = true, SendToKitchen = true
        };
        var cola = new ProductEntity
        {
            Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Cola", Price = 8, UnitCost = 3,
            IsActive = true, SendToKitchen = false
        };
        db.Categories.Add(category);
        db.Products.AddRange(burger, cola);
        db.RestaurantSettingsEntities.Add(new RestaurantSettingsEntity
        {
            Id = Guid.NewGuid(), RestaurantName = "Test", NonCashProviders = "Alif, DC"
        });
        db.SaveChanges();
        return (db, cashier, burger, cola);
    }

    private static Task<CreateOrderResponse> Create(TestDb db, EmployeeEntity user, CreateOrderRequest request) =>
        new CreateOrderCommandHandler(db, new SignedIn(user)).Handle(new CreateOrderCommand(request), CancellationToken.None);

    [Fact]
    public async Task AnUnpaidOrderCanBeCorrectedAndKeepsItsNumber()
    {
        var (db, cashier, burger, cola) = Setup();
        using var _ = db;
        var order = await Create(db, cashier, new CreateOrderRequest(
            OrderType.DineIn, null, null, null, null,
            [new CreateOrderItemRequest(burger.Id, 1, Note: " no onion ")], TableNumber: " 5 "));

        Assert.Equal("5", order.TableNumber);
        Assert.Equal("no onion", Assert.Single(order.Items).Note);

        var updated = await new UpdateOrderItemsCommandHandler(db, new SignedIn(cashier)).Handle(
            new UpdateOrderItemsCommand(order.Id, new UpdateOrderItemsRequest(
            [
                new CreateOrderItemRequest(burger.Id, 2),
                new CreateOrderItemRequest(cola.Id, 1)
            ])),
            CancellationToken.None);

        Assert.Equal(order.DailyOrderNumber, updated.DailyOrderNumber);
        Assert.Equal(68, updated.TotalAmount);
        Assert.Equal(68, db.Payments.Single().Amount);
        Assert.Equal(2, db.OrderItems.Count());
    }

    [Fact]
    public async Task APaidOrderCannotBeCorrected()
    {
        var (db, cashier, burger, _) = Setup();
        using var __ = db;
        var order = await Create(db, cashier, new CreateOrderRequest(
            OrderType.Takeaway, null, null, null, null, [new CreateOrderItemRequest(burger.Id, 1)]));
        var entity = db.Orders.Single();
        entity.Status = OrderStatus.Paid;
        db.Payments.Single().Status = PaymentStatus.Succeeded;
        db.SaveChanges();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new UpdateOrderItemsCommandHandler(db, new SignedIn(cashier)).Handle(
                new UpdateOrderItemsCommand(order.Id, new UpdateOrderItemsRequest([new CreateOrderItemRequest(burger.Id, 3)])),
                CancellationToken.None));
    }

    [Fact]
    public async Task ATableNumberIsOnlyKeptForDineIn()
    {
        var (db, cashier, burger, _) = Setup();
        using var __ = db;
        var takeaway = await Create(db, cashier, new CreateOrderRequest(
            OrderType.Takeaway, null, null, null, null, [new CreateOrderItemRequest(burger.Id, 1)], TableNumber: "5"));

        Assert.Null(takeaway.TableNumber);
    }

    [Fact]
    public async Task NonCashProvidersMustBeSetUpAndCashChangeIsSaved()
    {
        var (db, cashier, burger, _) = Setup();
        using var __ = db;
        var select = new SelectPaymentMethodCommandHandler(db, new SignedIn(cashier));
        var order = await Create(db, cashier, new CreateOrderRequest(
            OrderType.Takeaway, null, null, null, null, [new CreateOrderItemRequest(burger.Id, 1)]));

        await Assert.ThrowsAsync<ValidationException>(() => select.Handle(
            new SelectPaymentMethodCommand(order.Id, new SelectPaymentMethodRequest(PaymentMethod.NonCash, "Unknown bank")),
            CancellationToken.None));

        var alif = await select.Handle(
            new SelectPaymentMethodCommand(order.Id, new SelectPaymentMethodRequest(PaymentMethod.NonCash, "alif")),
            CancellationToken.None);
        Assert.Equal("Alif", alif.Provider);

        // The customer switches to cash; the provider is dropped.
        var cash = await select.Handle(
            new SelectPaymentMethodCommand(order.Id, new SelectPaymentMethodRequest(PaymentMethod.Cash, "Alif")),
            CancellationToken.None);
        Assert.Null(cash.Provider);

        var confirm = new ConfirmPaymentCommandHandler(db, new SignedIn(cashier), new NoNotifications());
        await Assert.ThrowsAsync<ValidationException>(() => confirm.Handle(
            new ConfirmPaymentCommand(order.Id, new ConfirmPaymentRequest(null, AmountReceived: 20)),
            CancellationToken.None));

        var paid = await confirm.Handle(
            new ConfirmPaymentCommand(order.Id, new ConfirmPaymentRequest(null, AmountReceived: 50)),
            CancellationToken.None);
        Assert.Equal(50, paid.AmountReceived);
        Assert.Equal(20, paid.ChangeGiven);
    }

    [Fact]
    public async Task ExpensesCanBeBackDatedAndDeletedOnesDisappear()
    {
        using var db = new TestDb();
        var owner = db.Employee(EmployeeRole.Admin);
        var category = new ExpenseCategoryEntity { Id = Guid.NewGuid(), Name = "Meat", IsActive = true };
        db.ExpenseCategories.Add(category);
        db.SaveChanges();
        var yesterday = BusinessClock.Today().AddDays(-1);

        var created = await new CreateExpenseCommandHandler(db, new SignedIn(owner)).Handle(
            new CreateExpenseCommand(new CreateExpenseRequest(category.Id, 120, "Chicken", yesterday)),
            CancellationToken.None);
        Assert.Equal(yesterday, BusinessClock.DateOf(created.SpentAt));

        await new DeleteExpenseCommandHandler(db, new SignedIn(owner)).Handle(
            new DeleteExpenseCommand(created.Id), CancellationToken.None);

        var list = await new GetExpensesQueryHandler(db, new SignedIn(owner)).Handle(
            new GetExpensesQuery(new GetExpensesRequest { Page = 1, PageSize = 20 }), CancellationToken.None);
        Assert.Empty(list.Items);
    }

    [Fact]
    public void ExpensesCannotBeDatedInTheFuture()
    {
        var validator = new CreateExpenseCommandValidator();
        var tomorrow = BusinessClock.Today().AddDays(1);

        Assert.False(validator.Validate(new CreateExpenseCommand(
            new CreateExpenseRequest(Guid.NewGuid(), 10, null, tomorrow))).IsValid);
    }
}

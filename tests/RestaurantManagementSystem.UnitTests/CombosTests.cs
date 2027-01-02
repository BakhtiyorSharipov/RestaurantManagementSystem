using FluentValidation;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetActiveKitchenOrders;
using RestaurantManagementSystem.Application.CQRS.Orders.Queries.GetKitchenProduction;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateCombo;
using RestaurantManagementSystem.Application.CQRS.Products.Commands.UpdateProduct;
using RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProductById;
using RestaurantManagementSystem.Application.CQRS.Products.Queries.GetProducts;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetTopProductsReport;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Products;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Products;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.UnitTests;

public class CombosTests
{
    private sealed class Menu
    {
        public TestDb Db = null!;
        public EmployeeEntity Admin = null!;
        public EmployeeEntity Cashier = null!;
        public ProductEntity Combo = null!;
        public ProductEntity Burger = null!;
        public ProductEntity Fries = null!;
        public ProductEntity Cola = null!;
        public ProductEntity Juice = null!;
        public ProductEntity Ketchup = null!;
        public ProductEntity Mayo = null!;
    }

    private static ProductEntity Product(CategoryEntity category, string name, decimal price, decimal cost, bool kitchen) =>
        new()
        {
            Id = Guid.NewGuid(), CategoryId = category.Id, Name = name, Price = price, UnitCost = cost,
            SendToKitchen = kitchen, IsActive = true
        };

    private static Menu Setup()
    {
        var db = new TestDb();
        var food = new CategoryEntity { Id = Guid.NewGuid(), Name = "Food", IsActive = true };
        var combos = new CategoryEntity { Id = Guid.NewGuid(), Name = "Combos", IsActive = true };
        var menu = new Menu
        {
            Db = db,
            Admin = db.Employee(EmployeeRole.Admin),
            Cashier = db.Employee(EmployeeRole.Cashier),
            Combo = Product(combos, "Burger menu", 45, 0, false),
            Burger = Product(food, "Burger", 30, 12, true),
            Fries = Product(food, "Fries", 12, 3, true),
            Cola = Product(food, "Cola", 8, 2.5m, false),
            Juice = Product(food, "Juice", 10, 4, false),
            Ketchup = Product(food, "Ketchup", 2, 0.3m, false),
            Mayo = Product(food, "Mayo", 2, 0.4m, false)
        };
        db.Categories.AddRange(food, combos);
        db.Products.AddRange(menu.Combo, menu.Burger, menu.Fries, menu.Cola, menu.Juice, menu.Ketchup, menu.Mayo);
        db.SaveChanges();
        return menu;
    }

    private static UpdateComboRequest BurgerMenu(Menu m) => new(
        [new ComboItemRequest(m.Burger.Id), new ComboItemRequest(m.Fries.Id)],
        [
            new ComboGroupRequest("Drink", 1, 1,
                [new ComboChoiceRequest(m.Cola.Id), new ComboChoiceRequest(m.Juice.Id, 1, 3)]),
            new ComboGroupRequest("Sauces", 0, 2,
                [new ComboChoiceRequest(m.Ketchup.Id), new ComboChoiceRequest(m.Mayo.Id)])
        ]);

    private static async Task<ComboDto> SaveCombo(Menu m, UpdateComboRequest? request = null) =>
        await new UpdateComboCommandHandler(m.Db, new SignedIn(m.Admin)).Handle(
            new UpdateComboCommand(m.Combo.Id, request ?? BurgerMenu(m)), CancellationToken.None);

    private static Guid Choice(ComboDto combo, string group, string product) =>
        combo.Groups.Single(x => x.Name == group).Choices.Single(x => x.ProductName == product).Id;

    private static Task<Application.Responses.Orders.CreateOrderResponse> Order(
        Menu m, decimal quantity, params Guid[] choices) =>
        new CreateOrderCommandHandler(m.Db, new SignedIn(m.Cashier)).Handle(
            new CreateOrderCommand(new CreateOrderRequest(OrderType.Takeaway, null, null, null, null,
                [new CreateOrderItemRequest(m.Combo.Id, quantity, null, null, choices.ToList())])),
            CancellationToken.None);

    [Fact]
    public async Task TheCashierSeesWhatTheComboHoldsAndWhatToChoose()
    {
        var m = Setup();
        using var _ = m.Db;
        var saved = await SaveCombo(m);

        // Managers see the least the combo costs: burger 12 + fries 3 + cheapest drink 2.5.
        Assert.Equal(17.5m, saved.BaseCost);

        var seen = await new GetProductByIdQueryHandler(m.Db, new SignedIn(m.Cashier)).Handle(
            new GetProductByIdQuery(m.Combo.Id), CancellationToken.None);

        Assert.True(seen.IsCombo);
        Assert.NotNull(seen.Combo);
        Assert.Equal(["Burger", "Fries"], seen.Combo!.Items.Select(x => x.ProductName));
        Assert.Equal(["Drink", "Sauces"], seen.Combo.Groups.Select(x => x.Name));
        Assert.Equal(3m, seen.Combo.Groups[0].Choices.Single(x => x.ProductName == "Juice").ExtraPrice);
        Assert.Equal(0m, seen.Combo.BaseCost); // costs are hidden from staff
    }

    [Fact]
    public async Task AComboIsPricedWithUpgradesAndCostsWhatItsProductsCost()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);

        var order = await Order(m, 2, Choice(combo, "Drink", "Juice"), Choice(combo, "Sauces", "Mayo"));

        var line = Assert.Single(order.Items);
        Assert.Equal(48m, line.UnitPrice);   // 45 + juice upgrade 3
        Assert.Equal(96m, line.LineTotal);
        Assert.True(line.SendToKitchen);      // burger and fries go to the kitchen
        Assert.Equal(["Burger", "Fries", "Juice", "Mayo"], line.Components!.Select(x => x.ProductName));
        Assert.Equal("Drink", line.Components!.Single(x => x.ProductName == "Juice").GroupName);

        var stored = m.Db.OrderItems.Single();
        Assert.True(stored.IsCombo);
        Assert.Equal(19.4m, stored.UnitCost); // 12 + 3 + 4 + 0.4
    }

    [Fact]
    public async Task ChoicesMustFitEachGroup()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);
        var cola = Choice(combo, "Drink", "Cola");
        var juice = Choice(combo, "Drink", "Juice");

        // No drink, two drinks: the drink group needs exactly one.
        await Assert.ThrowsAsync<ValidationException>(() => Order(m, 1));
        await Assert.ThrowsAsync<ValidationException>(() => Order(m, 1, cola, juice));
        // A choice from another combo or an old menu.
        await Assert.ThrowsAsync<InvalidOperationException>(() => Order(m, 1, cola, Guid.NewGuid()));
        // Fractions of a combo.
        await Assert.ThrowsAsync<ValidationException>(() => Order(m, 1.5m, cola));

        var ok = await Order(m, 1, cola);
        Assert.Equal(45m, ok.TotalAmount);
    }

    [Fact]
    public async Task AComboWhoseFixedItemIsOffTheMenuCannotBeSold()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);
        m.Burger.IsActive = false;
        m.Db.SaveChanges();

        var menu = await new GetProductsQueryHandler(m.Db, new SignedIn(m.Cashier)).Handle(
            new GetProductsQuery(new GetProductsRequest { PageSize = 100 }), CancellationToken.None);
        Assert.DoesNotContain(menu.Items, x => x.Id == m.Combo.Id);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Order(m, 1, Choice(combo, "Drink", "Cola")));
    }

    [Fact]
    public async Task AChoiceOffTheMenuIsHiddenAndRefused()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);
        var juice = Choice(combo, "Drink", "Juice");
        m.Juice.IsActive = false;
        m.Db.SaveChanges();

        var seen = await new GetProductByIdQueryHandler(m.Db, new SignedIn(m.Cashier)).Handle(
            new GetProductByIdQuery(m.Combo.Id), CancellationToken.None);
        Assert.Equal(["Cola"], seen.Combo!.Groups[0].Choices.Select(x => x.ProductName));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Order(m, 1, juice));

        // With no drink left at all, the combo leaves the till.
        m.Cola.IsActive = false;
        m.Db.SaveChanges();
        var menu = await new GetProductsQueryHandler(m.Db, new SignedIn(m.Cashier)).Handle(
            new GetProductsQuery(new GetProductsRequest { PageSize = 100 }), CancellationToken.None);
        Assert.DoesNotContain(menu.Items, x => x.Id == m.Combo.Id);
    }

    [Fact]
    public async Task SavingAgainKeepsTheChoiceIdsThatStay()
    {
        var m = Setup();
        using var _ = m.Db;
        var first = await SaveCombo(m);

        var changed = BurgerMenu(m) with
        {
            Groups =
            [
                new ComboGroupRequest("Drink", 1, 1,
                    [new ComboChoiceRequest(m.Cola.Id), new ComboChoiceRequest(m.Juice.Id, 1, 4)])
            ]
        };
        var second = await SaveCombo(m, changed);

        Assert.Equal(Choice(first, "Drink", "Cola"), Choice(second, "Drink", "Cola"));
        Assert.Equal(Choice(first, "Drink", "Juice"), Choice(second, "Drink", "Juice"));
        Assert.Equal(4m, second.Groups.Single().Choices.Single(x => x.ProductName == "Juice").ExtraPrice);
        Assert.Single(second.Groups);
        Assert.Equal(4, m.Db.ComboComponents.Count()); // burger, fries, cola, juice; the sauces are gone
    }

    [Fact]
    public async Task EmptyingTheComboMakesItAnOrdinaryProductAgain()
    {
        var m = Setup();
        using var _ = m.Db;
        await SaveCombo(m);

        var result = await SaveCombo(m, new UpdateComboRequest([], []));

        Assert.Empty(result.Items);
        Assert.False(m.Db.Products.Single(x => x.Id == m.Combo.Id).IsCombo);
        Assert.Empty(m.Db.ComboComponents);
        Assert.Empty(m.Db.ComboGroups);
    }

    [Fact]
    public async Task CombosCannotHoldCombosAndAreSoldByThePiece()
    {
        var m = Setup();
        using var _ = m.Db;
        await SaveCombo(m);

        // The burger is inside a combo, so it cannot become one.
        await Assert.ThrowsAsync<ValidationException>(() =>
            new UpdateComboCommandHandler(m.Db, new SignedIn(m.Admin)).Handle(
                new UpdateComboCommand(m.Burger.Id, new UpdateComboRequest([new ComboItemRequest(m.Cola.Id)], null)),
                CancellationToken.None));

        // A combo cannot go inside another product's combo.
        await Assert.ThrowsAsync<ValidationException>(() =>
            new UpdateComboCommandHandler(m.Db, new SignedIn(m.Admin)).Handle(
                new UpdateComboCommand(m.Juice.Id, new UpdateComboRequest([new ComboItemRequest(m.Combo.Id)], null)),
                CancellationToken.None));

        // The combo's own unit stays "piece".
        await Assert.ThrowsAsync<ValidationException>(() =>
            new UpdateProductCommandHandler(m.Db, new SignedIn(m.Admin), new NoImages()).Handle(
                new UpdateProductCommand(m.Combo.Id, new UpdateProductRequest(
                    m.Combo.CategoryId, "Burger menu", 45, 0, false, null, false, Unit: SalesUnit.Kilogram)),
                CancellationToken.None));

        // Cashiers cannot change combos.
        await Assert.ThrowsAsync<RestaurantManagementSystem.Application.Exceptions.ForbiddenException>(() =>
            new UpdateComboCommandHandler(m.Db, new SignedIn(m.Cashier)).Handle(
                new UpdateComboCommand(m.Combo.Id, BurgerMenu(m)), CancellationToken.None));
    }

    [Theory]
    [InlineData(1, 1, 2, true)]
    [InlineData(0, 2, 2, true)]
    [InlineData(2, 1, 2, false)]   // minimum above maximum
    [InlineData(1, 3, 2, false)]   // maximum above the number of choices
    [InlineData(0, 0, 2, false)]   // must allow at least one
    public void GroupLimitsMustMakeSense(int min, int max, int choices, bool valid)
    {
        var request = new UpdateComboRequest(null,
        [
            new ComboGroupRequest("Drink", min, max,
                Enumerable.Range(0, choices).Select(_ => new ComboChoiceRequest(Guid.NewGuid())).ToList())
        ]);

        var result = new UpdateComboCommandValidator().Validate(new UpdateComboCommand(Guid.NewGuid(), request));

        Assert.Equal(valid, result.IsValid);
    }

    [Fact]
    public async Task TheKitchenPreparesTheProductsInsideTheCombo()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);
        var order = await Order(m, 2, Choice(combo, "Drink", "Cola"));
        var entity = m.Db.Orders.Single(x => x.Id == order.Id);
        entity.Status = OrderStatus.Paid;
        entity.BusinessDate = BusinessClock.Today();
        m.Db.SaveChanges();

        var card = Assert.Single(await new GetActiveKitchenOrdersQueryHandler(m.Db).Handle(
            new GetActiveKitchenOrdersQuery(), CancellationToken.None));
        var line = Assert.Single(card.Items);
        Assert.Equal("Burger menu", line.ProductName);
        // Only kitchen products, as totals for the line: 2 burgers, 2 fries (the cola is not cooked).
        Assert.Equal([("Burger", 2m), ("Fries", 2m)], line.Components!.Select(x => (x.ProductName, x.Quantity)));

        var production = await new GetKitchenProductionQueryHandler(m.Db).Handle(
            new GetKitchenProductionQuery(), CancellationToken.None);
        Assert.Equal(2m, production.Single(x => x.ProductName == "Burger").Quantity);
        Assert.Equal(2m, production.Single(x => x.ProductName == "Fries").Quantity);
        Assert.DoesNotContain(production, x => x.ProductName is "Burger menu" or "Cola");
    }

    [Fact]
    public async Task ReportsCountTheComboAndTheProductsInsideIt()
    {
        var m = Setup();
        using var _ = m.Db;
        var combo = await SaveCombo(m);
        var order = await Order(m, 3, Choice(combo, "Drink", "Juice"));
        var entity = m.Db.Orders.Single(x => x.Id == order.Id);
        entity.Status = OrderStatus.Completed;
        entity.CompletedAtUtc = DateTimeOffset.UtcNow;
        m.Db.Payments.Single(x => x.OrderId == order.Id).Status = PaymentStatus.Succeeded;
        m.Db.SaveChanges();
        var today = BusinessClock.Today();

        var report = await new GetTopProductsReportQueryHandler(m.Db, new SignedIn(m.Admin)).Handle(
            new GetTopProductsReportQuery(new GetTopProductsReportRequest(new ReportDateRangeRequest(today, today))),
            CancellationToken.None);

        var sold = Assert.Single(report.Products);
        Assert.Equal(("Burger menu", 3m, 144m), (sold.ProductName, sold.QuantitySold, sold.TotalRevenue));
        Assert.Equal(3m, report.InCombos!.Single(x => x.ProductName == "Burger").QuantitySold);
        Assert.Equal(3m, report.InCombos!.Single(x => x.ProductName == "Juice").QuantitySold);
        Assert.DoesNotContain(report.InCombos!, x => x.ProductName == "Cola");
    }
}

internal sealed class NoImages : RestaurantManagementSystem.Application.Interfaces.Files.IProductImageStorage
{
    public Task<string> SaveAsync(Microsoft.AspNetCore.Http.IFormFile file, CancellationToken cancellationToken) =>
        Task.FromResult("/uploads/test.png");

    public Task DeleteAsync(string imageUrl, CancellationToken cancellationToken) => Task.CompletedTask;
}

using FluentValidation;
using RestaurantManagementSystem.Application.Exceptions;
using RestaurantManagementSystem.Application.CQRS.Customers;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CancelOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.ConfirmPayment;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.CreateOrder;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.SelectPaymentMethod;
using RestaurantManagementSystem.Application.CQRS.Orders.Commands.UpdateOrderItems;
using RestaurantManagementSystem.Application.CQRS.Reports.Queries.GetSalesReport;
using RestaurantManagementSystem.Application.Requests.Customers;
using RestaurantManagementSystem.Application.Requests.Orders;
using RestaurantManagementSystem.Application.Requests.Reports;
using RestaurantManagementSystem.Application.Responses.Orders;
using RestaurantManagementSystem.Application.Services;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;

namespace RestaurantManagementSystem.UnitTests;

public class CustomerAccountsTests
{
    private sealed class Shop
    {
        public TestDb Db = null!;
        public EmployeeEntity Admin = null!;
        public EmployeeEntity Cashier = null!;
        public ProductEntity Strips = null!;
        public ProductEntity Cola = null!;
        public RestaurantSettingsEntity Settings = null!;
    }

    private static Shop Setup(bool payLater = true)
    {
        var db = new TestDb();
        var category = new CategoryEntity { Id = Guid.NewGuid(), Name = "Food", IsActive = true };
        var shop = new Shop
        {
            Db = db,
            Admin = db.Employee(EmployeeRole.Admin),
            Cashier = db.Employee(EmployeeRole.Cashier),
            Strips = new ProductEntity
            {
                Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Strips", Price = 100, UnitCost = 60,
                Unit = SalesUnit.Kilogram, IsActive = true, SendToKitchen = true
            },
            Cola = new ProductEntity
            {
                Id = Guid.NewGuid(), CategoryId = category.Id, Name = "Cola", Price = 8, UnitCost = 3, IsActive = true
            },
            Settings = new RestaurantSettingsEntity
            {
                Id = Guid.NewGuid(), RestaurantName = "Test", NonCashProviders = "Alif", PayLaterEnabled = payLater
            }
        };
        db.Categories.Add(category);
        db.Products.AddRange(shop.Strips, shop.Cola);
        db.RestaurantSettingsEntities.Add(shop.Settings);
        db.SaveChanges();
        return shop;
    }

    private static SaveCustomerHandlers Customers(Shop s, EmployeeEntity user) => new(s.Db, new SignedIn(user));

    private static async Task<Guid> Customer(Shop s, bool payLater = true, decimal? limit = null, string phone = "+992 90 111-22-33") =>
        (await Customers(s, s.Admin).Handle(
            new CreateCustomerCommand(new CreateCustomerRequest("Corner shop", phone, "Rudaki 1", null, payLater, limit)),
            CancellationToken.None)).Id;

    private static Task<CreateOrderResponse> Order(Shop s, Guid? customerId, decimal kg = 2, Guid? regularOrderId = null) =>
        new CreateOrderCommandHandler(s.Db, new SignedIn(s.Cashier)).Handle(
            new CreateOrderCommand(new CreateOrderRequest(customerId is null ? OrderType.Takeaway : OrderType.Delivery,
                null, null, null, null, [new CreateOrderItemRequest(s.Strips.Id, kg)], CustomerId: customerId, RegularOrderId: regularOrderId)),
            CancellationToken.None);

    private static async Task Pay(Shop s, Guid orderId, PaymentMethod method)
    {
        await new SelectPaymentMethodCommandHandler(s.Db, new SignedIn(s.Cashier)).Handle(
            new SelectPaymentMethodCommand(orderId, new SelectPaymentMethodRequest(method)), CancellationToken.None);
        await new ConfirmPaymentCommandHandler(s.Db, new SignedIn(s.Cashier), new NoNotifications()).Handle(
            new ConfirmPaymentCommand(orderId, new ConfirmPaymentRequest(null)), CancellationToken.None);
    }

    private static Task<decimal> Balance(Shop s, Guid customerId) =>
        RestaurantManagementSystem.Application.Services.Customers.CustomerAccounts.BalanceAsync(
            s.Db, customerId, CancellationToken.None);

    [Fact]
    public async Task CashierCanAddACustomerButNotLetThemPayLater()
    {
        var s = Setup();
        using var _ = s.Db;

        var created = await Customers(s, s.Cashier).Handle(
            new CreateCustomerCommand(new CreateCustomerRequest("Office", "90 555 44 33", null, null, true, 1000)),
            CancellationToken.None);

        Assert.False(created.AllowPayLater);
        Assert.Null(created.CreditLimit);
        Assert.Equal("905554433", s.Db.Customers.Single().PhoneDigits);

        await Assert.ThrowsAsync<ForbiddenException>(() => Customers(s, s.Cashier).Handle(
            new UpdateCustomerCommand(created.Id, new UpdateCustomerRequest("Office", null, null, null, true)),
            CancellationToken.None));
    }

    [Fact]
    public async Task OnePhoneNumberBelongsToOneActiveCustomer()
    {
        var s = Setup();
        using var _ = s.Db;
        await Customer(s, phone: "+992 90 111-22-33");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Customer(s, phone: "992901112233"));
        Assert.Contains("Corner shop", error.Message);
    }

    [Fact]
    public async Task PhoneSearchFindsTheCustomerWhateverTheFormat()
    {
        var s = Setup();
        using var _ = s.Db;
        await Customer(s);

        var found = await new CustomerQueryHandlers(s.Db, new SignedIn(s.Cashier)).Handle(
            new GetCustomersQuery(new GetCustomersRequest { Search = "111 22 33" }), CancellationToken.None);

        Assert.Equal("Corner shop", Assert.Single(found.Items).Name);
    }

    [Fact]
    public async Task CustomerPricesReplaceTheMenuPriceAndFillContactDetails()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s);
        await new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Admin)).Handle(
            new UpdateCustomerPricesCommand(customerId, new UpdateCustomerPricesRequest([new(s.Strips.Id, 85)])),
            CancellationToken.None);

        var order = await Order(s, customerId, 10);
        var walkIn = await Order(s, null, 10);

        Assert.Equal(850m, order.TotalAmount);
        Assert.Equal(1000m, walkIn.TotalAmount);
        var saved = s.Db.Orders.Single(x => x.Id == order.Id);
        Assert.Equal(("Corner shop", "+992 90 111-22-33", "Rudaki 1"), (saved.CustomerName, saved.CustomerPhone, saved.DeliveryAddress));
    }

    [Fact]
    public async Task ADeliveryForACustomerWithoutAnAddressNeedsOne()
    {
        var s = Setup();
        using var _ = s.Db;
        var noAddress = (await Customers(s, s.Admin).Handle(
            new CreateCustomerCommand(new CreateCustomerRequest("Kiosk", "8", null, null)), CancellationToken.None)).Id;

        var error = await Assert.ThrowsAsync<ValidationException>(() => Order(s, noAddress));
        Assert.Contains("address", error.Message);
        Assert.True(new CreateOrderCommandValidator().Validate(new CreateOrderCommand(new CreateOrderRequest(
            OrderType.Delivery, null, null, null, null, [new(s.Strips.Id, 1)], CustomerId: noAddress))).IsValid);
    }

    [Fact]
    public async Task PayLaterNeedsTheSettingAndTheCustomersPermission()
    {
        var s = Setup(payLater: false);
        using var _ = s.Db;
        var allowed = await Customer(s);
        var notAllowed = await Customer(s, payLater: false, phone: "5");

        var order = await Order(s, allowed);
        var error = await Assert.ThrowsAsync<ValidationException>(() => Pay(s, order.Id, PaymentMethod.Account));
        Assert.Contains("turned off", error.Message);

        s.Settings.PayLaterEnabled = true;
        s.Db.SaveChanges();
        var other = await Order(s, notAllowed);
        await Assert.ThrowsAsync<ValidationException>(() => Pay(s, other.Id, PaymentMethod.Account));

        var walkIn = await Order(s, null);
        await Assert.ThrowsAsync<ValidationException>(() => Pay(s, walkIn.Id, PaymentMethod.Account));

        await Pay(s, order.Id, PaymentMethod.Account);
        Assert.Equal(200m, await Balance(s, allowed));
    }

    [Fact]
    public async Task CreditLimitStopsNewOrdersOnAccount()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s, limit: 300);

        var first = await Order(s, customerId, 2);
        await Pay(s, first.Id, PaymentMethod.Account);
        var second = await Order(s, customerId, 2);

        var error = await Assert.ThrowsAsync<ValidationException>(() => Pay(s, second.Id, PaymentMethod.Account));
        Assert.Contains("limit", error.Message);

        // A payment frees room under the limit.
        await new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Cashier)).Handle(
            new RecordCustomerPaymentCommand(customerId, new RecordCustomerPaymentRequest(150, PaymentMethod.Cash)),
            CancellationToken.None);
        await Pay(s, second.Id, PaymentMethod.Account);
        Assert.Equal(250m, await Balance(s, customerId));
    }

    [Fact]
    public async Task PaymentsAndCancelledOrdersLowerTheBalance()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s);
        var first = await Order(s, customerId, 3);
        await Pay(s, first.Id, PaymentMethod.Account);
        var second = await Order(s, customerId, 1);
        await Pay(s, second.Id, PaymentMethod.Account);
        Assert.Equal(400m, await Balance(s, customerId));

        var payments = new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Cashier));
        var paid = await payments.Handle(
            new RecordCustomerPaymentCommand(customerId, new RecordCustomerPaymentRequest(250, PaymentMethod.NonCash, "alif")),
            CancellationToken.None);
        Assert.Equal(150m, paid.Balance);
        Assert.Equal("Alif", paid.Provider);

        await new CancelOrderCommandHandler(s.Db, new SignedIn(s.Admin), new NoNotifications()).Handle(
            new CancelOrderCommand(second.Id, new CancelOrderRequest("Wrong order")), CancellationToken.None);
        Assert.Equal(50m, await Balance(s, customerId));

        // Only a manager cancels a customer payment; then it no longer counts.
        await Assert.ThrowsAsync<ForbiddenException>(() => payments.Handle(
            new CancelCustomerPaymentCommand(customerId, paid.Id, new CancelCustomerPaymentRequest("Typo")),
            CancellationToken.None));
        await new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Admin)).Handle(
            new CancelCustomerPaymentCommand(customerId, paid.Id, new CancelCustomerPaymentRequest("Typo")),
            CancellationToken.None);
        Assert.Equal(300m, await Balance(s, customerId));

        var statement = await new CustomerQueryHandlers(s.Db, new SignedIn(s.Cashier)).Handle(
            new GetCustomerStatementQuery(customerId, new GetCustomerStatementRequest()), CancellationToken.None);
        Assert.Equal(300m, statement.ClosingBalance);
        Assert.Equal(1, statement.Entries.Count(x => x.Kind == "Order"));
        Assert.True(Assert.Single(statement.Entries, x => x.Kind == "Payment").IsCancelled);
    }

    [Fact]
    public async Task ChangingTheCustomerRepricesTheOrderAndDropsPayLater()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s);
        await new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Admin)).Handle(
            new UpdateCustomerPricesCommand(customerId, new UpdateCustomerPricesRequest([new(s.Strips.Id, 90)])),
            CancellationToken.None);
        var order = await Order(s, customerId, 1);
        await new SelectPaymentMethodCommandHandler(s.Db, new SignedIn(s.Cashier)).Handle(
            new SelectPaymentMethodCommand(order.Id, new SelectPaymentMethodRequest(PaymentMethod.Account)),
            CancellationToken.None);

        var updated = await new UpdateOrderItemsCommandHandler(s.Db, new SignedIn(s.Cashier)).Handle(
            new UpdateOrderItemsCommand(order.Id, new UpdateOrderItemsRequest([new(s.Strips.Id, 1)], null)),
            CancellationToken.None);

        Assert.Equal(100m, updated.TotalAmount);
        Assert.Null(s.Db.Payments.Single(x => x.OrderId == order.Id).Method);
        Assert.Null(s.Db.Orders.Single(x => x.Id == order.Id).CustomerId);
    }

    [Fact]
    public async Task RegularOrdersDueTodayShowWhenTheyAreDone()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s);
        var regular = new RegularOrderHandlers(s.Db, new SignedIn(s.Admin));
        var today = RegularOrderDays.BitOf(BusinessClock.Today());

        var due = await regular.Handle(new CreateRegularOrderCommand(customerId, new SaveRegularOrderRequest(
            "Morning", today, OrderType.Delivery, null, [new(s.Strips.Id, 10.5m), new(s.Cola.Id, 6)])), CancellationToken.None);
        await regular.Handle(new CreateRegularOrderCommand(customerId, new SaveRegularOrderRequest(
            "Other days", RegularOrderDays.All & ~today, OrderType.Delivery, null, [new(s.Cola.Id, 1)])), CancellationToken.None);

        var till = new RegularOrderHandlers(s.Db, new SignedIn(s.Cashier));
        var list = await till.Handle(new GetTodayRegularOrdersQuery(), CancellationToken.None);
        var item = Assert.Single(list);
        Assert.Equal(("Morning", null), (item.Order.Name, item.DoneOrderNumber));
        Assert.Equal([10.5m, 6m], item.Order.Items.Select(x => x.Quantity));

        var order = await Order(s, customerId, 10.5m, due.Id);
        list = await till.Handle(new GetTodayRegularOrdersQuery(), CancellationToken.None);
        Assert.Equal(order.DailyOrderNumber, Assert.Single(list).DoneOrderNumber);

        // A cola is sold by the piece: half a cola is refused.
        await Assert.ThrowsAsync<ValidationException>(() => regular.Handle(new UpdateRegularOrderCommand(due.Id,
            new SaveRegularOrderRequest("Morning", today, OrderType.Delivery, null, [new(s.Cola.Id, 0.5m)])),
            CancellationToken.None));
    }

    [Fact]
    public async Task ARegularOrderOfAnotherCustomerIsRefused()
    {
        var s = Setup();
        using var _ = s.Db;
        var first = await Customer(s);
        var second = await Customer(s, phone: "7");
        var regular = await new RegularOrderHandlers(s.Db, new SignedIn(s.Admin)).Handle(
            new CreateRegularOrderCommand(first, new SaveRegularOrderRequest(
                "Morning", RegularOrderDays.All, OrderType.Delivery, null, [new(s.Cola.Id, 1)])),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Order(s, second, 1, regular.Id));
    }

    [Fact]
    public async Task SalesReportShowsCustomerSalesApart()
    {
        var s = Setup();
        using var _ = s.Db;
        var customerId = await Customer(s);
        var onAccount = await Order(s, customerId, 2);
        await Pay(s, onAccount.Id, PaymentMethod.Account);
        var customerCash = await Order(s, customerId, 1);
        await Pay(s, customerCash.Id, PaymentMethod.Cash);
        var walkIn = await Order(s, null, 3);
        await Pay(s, walkIn.Id, PaymentMethod.Cash);
        foreach (var order in s.Db.Orders)
        {
            order.Status = OrderStatus.Completed;
            order.CompletedAtUtc = DateTimeOffset.UtcNow;
        }
        s.Db.SaveChanges();
        await new CustomerPricesAndPaymentsHandlers(s.Db, new SignedIn(s.Cashier)).Handle(
            new RecordCustomerPaymentCommand(customerId, new RecordCustomerPaymentRequest(120, PaymentMethod.Cash)),
            CancellationToken.None);
        var today = BusinessClock.Today();

        var report = await new GetSalesReportQueryHandler(s.Db, new SignedIn(s.Admin)).Handle(
            new GetSalesReportQuery(new GetSalesReportRequest(new ReportDateRangeRequest(today, today))),
            CancellationToken.None);

        var customers = report.Customers!;
        Assert.Equal((1, 300m), (customers.WalkInOrdersCount, customers.WalkInRevenue));
        Assert.Equal((2, 300m, 200m), (customers.CustomerOrdersCount, customers.CustomerRevenue, customers.OnAccountRevenue));
        Assert.Equal(("Corner shop", 300m), (Assert.Single(customers.ByCustomer).CustomerName, customers.ByCustomer[0].Revenue));
        Assert.Equal(120m, customers.PaymentsReceived);
        Assert.Contains(report.ByPayment!, x => x.Method == PaymentMethod.Account && x.Amount == 200m);
    }
}

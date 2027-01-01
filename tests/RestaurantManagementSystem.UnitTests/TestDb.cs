using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Authentication;
using RestaurantManagementSystem.Application.Interfaces.Notifications;
using RestaurantManagementSystem.Application.Responses.Dtos;
using RestaurantManagementSystem.Application.Responses.Notifications;
using RestaurantManagementSystem.Domain.Entities;
using RestaurantManagementSystem.Domain.Enums;
using RestaurantManagementSystem.Infrastructure.Persistence;

namespace RestaurantManagementSystem.UnitTests;

/// <summary>The real model on an in-memory store. PostgreSQL's xmin row version is not generated here.</summary>
internal sealed class TestDb : RestaurantDbContext, RestaurantManagementSystem.Application.Interfaces.Data.IRestaurantDbContext
{
    private int _orderNumber;

    // The real one calls a PostgreSQL function that the in-memory store does not have.
    Task<int> RestaurantManagementSystem.Application.Interfaces.Data.IRestaurantDbContext.GenerateDailyOrderNumberAsync(
        DateOnly businessDate, CancellationToken cancellationToken) =>
        Task.FromResult(++_orderNumber);

    public TestDb() : base(new DbContextOptionsBuilder<RestaurantDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<OrderEntity>().Property<uint>("RowVersion").ValueGeneratedNever();
        modelBuilder.Entity<PaymentEntity>().Property<uint>("RowVersion").ValueGeneratedNever();
    }

    public EmployeeEntity Employee(EmployeeRole role, bool active = true)
    {
        var employee = new EmployeeEntity
        {
            Id = Guid.NewGuid(),
            Username = role + Guid.NewGuid().ToString("N")[..6],
            FullName = role.ToString(),
            PasswordHash = "x",
            Role = role,
            IsActive = active
        };
        Employees.Add(employee);
        SaveChanges();
        return employee;
    }
}

internal sealed class SignedIn(EmployeeEntity employee) : IUserDataProvider
{
    public UserData GetCurrentUser() => new(employee.Id, employee.Username, employee.Role.ToString());
}

internal sealed class NoNotifications : IOrderNotificationService
{
    public Task NotifyKitchenOrderPaidAsync(KitchenOrderPaidNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task NotifyKitchenOrderStatusChangedAsync(OrderStatusChangedNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task NotifyCashierOrderReadyAsync(Guid cashierId, OrderStatusChangedNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
    public Task NotifyHallOrderStatusChangedAsync(HallOrderStatusChangedNotification notification, CancellationToken cancellationToken) => Task.CompletedTask;
}

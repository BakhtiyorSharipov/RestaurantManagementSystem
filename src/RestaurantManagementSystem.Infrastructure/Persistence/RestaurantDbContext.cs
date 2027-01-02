using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Application.Interfaces.Data;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence;

public class RestaurantDbContext : DbContext, IRestaurantDbContext
{
    public RestaurantDbContext(
        DbContextOptions<RestaurantDbContext> options)
        : base(options)
    {
    }

    public DbSet<EmployeeEntity> Employees { get; set; }
    public DbSet<CategoryEntity> Categories { get; set; }
    public DbSet<ProductEntity> Products { get; set; }
    public DbSet<OrderEntity> Orders { get; set; }
    public DbSet<OrderItemEntity> OrderItems { get; set; }
    public DbSet<PaymentEntity> Payments { get; set; }
    public DbSet<ExpenseCategoryEntity> ExpenseCategories { get; set; }
    public DbSet<ExpenseEntity> Expenses { get; set; }
    public DbSet<OrderNumberCounterEntity> OrderNumberCounters { get; set; }
    public DbSet<RestaurantSettingsEntity> RestaurantSettingsEntities { get; set; }
    public DbSet<ProductOptionEntity> ProductOptions { get; set; }
    public DbSet<OrderItemOptionEntity> OrderItemOptions { get; set; }
    public DbSet<ComboGroupEntity> ComboGroups { get; set; }
    public DbSet<ComboComponentEntity> ComboComponents { get; set; }
    public DbSet<OrderItemComponentEntity> OrderItemComponents { get; set; }
    public DbSet<CustomerEntity> Customers { get; set; }
    public DbSet<CustomerPriceEntity> CustomerPrices { get; set; }
    public DbSet<CustomerPaymentEntity> CustomerPayments { get; set; }
    public DbSet<RegularOrderEntity> RegularOrders { get; set; }
    public DbSet<RegularOrderItemEntity> RegularOrderItems { get; set; }

    public async Task<int> GenerateDailyOrderNumberAsync(
        DateOnly businessDate,
        CancellationToken cancellationToken)
    {
        return await Database
            .SqlQuery<int>($"""
                            SELECT generate_daily_order_number({businessDate}) AS "Value"
                            """)
            .SingleAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(RestaurantDbContext).Assembly);
    }
}
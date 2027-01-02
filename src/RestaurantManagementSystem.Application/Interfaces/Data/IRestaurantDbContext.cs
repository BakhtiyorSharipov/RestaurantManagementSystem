using Microsoft.EntityFrameworkCore;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Application.Interfaces.Data;

public interface IRestaurantDbContext
{
    DbSet<EmployeeEntity> Employees { get; }
    DbSet<CategoryEntity> Categories { get; }
    DbSet<ProductEntity> Products { get; }
    DbSet<OrderEntity> Orders { get; }
    DbSet<OrderItemEntity> OrderItems { get; }
    DbSet<PaymentEntity> Payments { get; }
    DbSet<ExpenseCategoryEntity> ExpenseCategories { get; }
    DbSet<ExpenseEntity> Expenses { get; }
    DbSet<OrderNumberCounterEntity> OrderNumberCounters { get; set; }
    DbSet<RestaurantSettingsEntity> RestaurantSettingsEntities { get; set; }
    public DbSet<ProductOptionEntity> ProductOptions { get; set; }
    public DbSet<OrderItemOptionEntity> OrderItemOptions { get; set; }
    DbSet<ComboGroupEntity> ComboGroups { get; }
    DbSet<ComboComponentEntity> ComboComponents { get; }
    DbSet<OrderItemComponentEntity> OrderItemComponents { get; }
    DbSet<CustomerEntity> Customers { get; }
    DbSet<CustomerPriceEntity> CustomerPrices { get; }
    DbSet<CustomerPaymentEntity> CustomerPayments { get; }
    DbSet<RegularOrderEntity> RegularOrders { get; }
    DbSet<RegularOrderItemEntity> RegularOrderItems { get; }

    Task<int> GenerateDailyOrderNumberAsync(
        DateOnly businessDate,
        CancellationToken cancellationToken);
    
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
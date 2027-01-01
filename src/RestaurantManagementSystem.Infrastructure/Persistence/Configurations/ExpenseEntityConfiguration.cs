using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class ExpenseEntityConfiguration : IEntityTypeConfiguration<ExpenseEntity>
{
    public void Configure(EntityTypeBuilder<ExpenseEntity> builder)
    {
        builder.ToTable("expenses");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(x => x.Description)
            .HasMaxLength(500);

        builder.Property(x => x.CreatedAtUtc)
            .IsRequired();

        builder.HasOne(x => x.CategoryEntity)
            .WithMany(x => x.Expenses)
            .HasForeignKey(x => x.ExpenseCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<EmployeeEntity>()
            .WithMany()
            .HasForeignKey(x => x.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.ExpenseCategoryId);

        builder.HasIndex(x => x.CreatedAtUtc);
        builder.HasIndex(x => x.SpentAtUtc);

        // Deleted expenses stay in the table for the owner's history but vanish from every list,
        // report and dashboard.
        builder.HasQueryFilter(x => x.DeletedAtUtc == null);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_expenses_amount",
                "\"Amount\" > 0");
        });
    }
}
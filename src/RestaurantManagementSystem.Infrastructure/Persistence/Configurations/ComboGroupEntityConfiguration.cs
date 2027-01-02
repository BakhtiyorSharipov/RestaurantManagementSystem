using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RestaurantManagementSystem.Domain.Entities;

namespace RestaurantManagementSystem.Infrastructure.Persistence.Configurations;

public class ComboGroupEntityConfiguration
    : IEntityTypeConfiguration<ComboGroupEntity>
{
    public void Configure(EntityTypeBuilder<ComboGroupEntity> builder)
    {
        builder.ToTable("combo_groups");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasOne<ProductEntity>()
            .WithMany(x => x.ComboGroups)
            .HasForeignKey(x => x.ComboProductId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ComboProductId);

        builder.ToTable(table =>
        {
            table.HasCheckConstraint(
                "ck_combo_groups_choices",
                "\"MinChoices\" >= 0 AND \"MaxChoices\" >= 1 AND \"MinChoices\" <= \"MaxChoices\"");
        });
    }
}

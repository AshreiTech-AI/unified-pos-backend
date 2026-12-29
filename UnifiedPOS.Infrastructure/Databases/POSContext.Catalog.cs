using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Domain.Entities;

namespace UnifiedPOS.Infrastructure.Databases;

public partial class POSContext
{
    private static void ConfigureCatalogAdditions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Category>().Property(x => x.Revision).IsConcurrencyToken().HasDefaultValue(1L);
        modelBuilder.Entity<Product>().Property(x => x.VariantAttributesJson).HasMaxLength(500);
        modelBuilder.Entity<Product>().HasIndex(x => x.ParentProductId);

        var stock = modelBuilder.Entity<WarehouseStock>();
        stock.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        stock.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        stock.HasIndex(x => new { x.OrganizationId, x.ProductId }).IsUnique();
        stock.ToTable("WarehouseStock", t => t.HasCheckConstraint("CK_WarehouseStock_Quantity", "[Quantity] >= 0"));

        var movement = modelBuilder.Entity<WarehouseMovement>();
        movement.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrganizationId);
        movement.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        movement.HasOne<Location>().WithMany().HasForeignKey(x => x.StoreId);
        movement.HasIndex(x => new { x.OrganizationId, x.CreatedOn });
        movement.Property(x => x.Reason).HasMaxLength(16);
        movement.Property(x => x.Note).HasMaxLength(500);
    }
}

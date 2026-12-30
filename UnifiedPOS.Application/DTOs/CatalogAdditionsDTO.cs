using System.ComponentModel.DataAnnotations;

namespace UnifiedPOS.Application.DTOs;

public static class CatalogAdditionsDTO
{
    public record BulkDeleteView(int Deleted, int Kept);
    public class CategoryInput
    {
        [Required, StringLength(100)] public string Name { get; set; } = "";
    }

    public class CategoryUpdateInput : CategoryInput
    {
        [Range(1, long.MaxValue)] public long ExpectedRevision { get; set; }
    }

    public class StoreQuantityInput
    {
        public Guid StoreId { get; set; }
        [Range(1, 1_000_000)] public int Quantity { get; set; }
    }

    public class WarehouseReceiptInput
    {
        public Guid ProductId { get; set; }
        [Range(1, 1_000_000)] public int Quantity { get; set; }
        [StringLength(500)] public string Note { get; set; } = "";
        // Optional: divide part or all of the received quantity between stores in the same transaction.
        [MaxLength(100)] public StoreQuantityInput[] Allocations { get; set; } = [];
    }

    /// <summary>The counted quantity of one product, in a store or in the warehouse when StoreId is empty.</summary>
    public class WarehouseCountInput
    {
        public Guid ProductId { get; set; }
        public Guid? StoreId { get; set; }
        [Range(0, 1_000_000)] public int Quantity { get; set; }
        [StringLength(500)] public string Note { get; set; } = "";
    }

    /// <summary>Pieces a store sends back to the central warehouse.</summary>
    public class WarehouseReturnInput
    {
        public Guid ProductId { get; set; }
        public Guid StoreId { get; set; }
        [Range(1, 1_000_000)] public int Quantity { get; set; }
        [StringLength(500)] public string Note { get; set; } = "";
    }

    public class TransferLineInput : StoreQuantityInput
    {
        public Guid ProductId { get; set; }
    }

    public class TransferInput
    {
        [Required, MinLength(1), MaxLength(500)] public TransferLineInput[] Lines { get; set; } = [];
        [StringLength(500)] public string Note { get; set; } = "";
    }

    public record WarehouseStockView(Guid ProductId, string Name, string Sku, int OnHand, DateTime UpdatedAt);
    public record WarehouseBalanceView(Guid ProductId, int OnHand);
    /// <summary>Where one sellable product's pieces are: still in the warehouse, and across the active stores.</summary>
    public record WarehouseOverviewView(Guid ProductId, string Name, string? Barcode, int InWarehouse, decimal InStores);
    public record TransferView(Guid Id, Guid ProductId, string ProductName, Guid StoreId, string StoreName, int Quantity, string Note, DateTime CreatedAt);

    public class ImportVariantInput
    {
        [StringLength(64)] public string? Sku { get; set; }
        [StringLength(64)] public string? Barcode { get; set; }
        // Option name to value, for example {"color":"Red","size":"M"}.
        [Required] public Dictionary<string, string> Attributes { get; set; } = [];
        [Range(0, 10_000_000_000L)] public long? PriceCents { get; set; }
        [Range(0, 10_000_000_000L)] public long? CostCents { get; set; }
        public bool IsActive { get; set; } = true;
        // Opening pieces received into the central warehouse; not for a manager.
        [Range(0, 1_000_000)] public int WarehouseQuantity { get; set; }
        [MaxLength(100)] public StoreQuantityInput[] Stock { get; set; } = [];
    }

    public class ImportProductInput
    {
        [Required, StringLength(160)] public string Name { get; set; } = "";
        [Required, StringLength(100)] public string Category { get; set; } = "";
        [StringLength(1000)] public string Description { get; set; } = "";
        [StringLength(64)] public string? Sku { get; set; }
        [StringLength(64)] public string? Barcode { get; set; }
        [Range(0, 10_000_000_000L)] public long? PriceCents { get; set; }
        [Range(0, 10_000_000_000L)] public long? CostCents { get; set; }
        public bool IsActive { get; set; } = true;
        // Opening pieces received into the central warehouse; not for a manager.
        [Range(0, 1_000_000)] public int WarehouseQuantity { get; set; }
        [MaxLength(100)] public StoreQuantityInput[] Stock { get; set; } = [];
        // Applies to every variant too.
        public bool Refundable { get; set; } = true;
        public bool Exchangeable { get; set; } = true;
        // A product with variants is priced and stocked per variant only.
        [MaxLength(100)] public ImportVariantInput[] Variants { get; set; } = [];
    }

    public class ProductImportInput
    {
        public bool DryRun { get; set; }
        // Report products whose name, SKU or barcode already exists as "exists" instead of an error.
        public bool SkipExisting { get; set; }
        [Required, MinLength(1), MaxLength(200)] public ImportProductInput[] Products { get; set; } = [];
    }

    public record ImportItemView(int Index, string Name, string Status, string[] Errors, Guid? ProductId);
    // Saved is false for a dry run and whenever any item has errors: an import is all or nothing.
    public record ProductImportView(bool Saved, int Created, int Existing, int Failed, ImportItemView[] Items);
}

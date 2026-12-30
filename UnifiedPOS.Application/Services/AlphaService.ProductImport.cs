using System.Text.Json;
using System.Text.RegularExpressions;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    public const string CreatedImportStatus = "created";
    public const string ValidImportStatus = "valid";
    public const string ExistingImportStatus = "exists";
    public const string ErrorImportStatus = "error";
    private const int MaximumImportRows = 1000;
    private static readonly Regex SkuPattern = new("^[A-Z0-9][A-Z0-9._-]{0,63}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex BarcodePattern = new("^[A-Z0-9-]{1,64}$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    // One row per product that will be saved: the parent of a variant product, or a sellable product.
    private sealed record ImportRow(Product Product, StoreQuantityInput[] Stock, int WarehouseQuantity);

    public Task<ResponseMessage> ImportProductsAsync(Guid organizationId, ProductImportInput model, string key, CancellationToken ct) => MutateAsync("Alpha.Product.Import", key, new { organizationId, model }, async () =>
    {
        if (request.Role == UserRole.Cashier) throw PosException.Forbidden();
        await CatalogReadScopeAsync(organizationId, null, ct);
        var products = model.Products ?? [];
        if (products.Length is < 1 or > 200 || products.Any(x => x == null)) throw PosException.Invalid("Send 1–200 products.");
        if (products.Sum(x => Math.Max(1, x.Variants?.Length ?? 0)) > MaximumImportRows) throw PosException.Invalid("Send at most 1,000 product rows in one import.");

        var organization = await Repository.FindAsync<Organization>(x => x.Id == organizationId, ct) ?? throw PosException.Missing();
        // A manager's products belong to, and can only be stocked in, the selected store.
        Guid? managerStore = request.Role == UserRole.Manager ? await SelectedStoreAsync(ct) : null;
        var storeIds = (await Repository.ListAsync<Location, Guid>(x => x.OrganizationId == organizationId && x.IsActive, x => x.Id, 1000, ct)).ToHashSet();
        if (managerStore.HasValue) storeIds.IntersectWith([managerStore.Value]);
        var categories = (await Repository.TrackedListAsync<Category>(x => x.OrganizationId == organizationId, ct))
            .ToDictionary(x => x.Name, StringComparer.OrdinalIgnoreCase);

        var usedNames = new HashSet<string>(StringComparer.Ordinal);
        var usedSkus = new HashSet<string>(StringComparer.Ordinal);
        var usedBarcodes = new HashSet<string>(StringComparer.Ordinal);
        var items = new List<ImportItemView>();
        var rows = new List<ImportRow>();
        var newCategories = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < products.Length; index++)
        {
            var input = products[index];
            var errors = new List<string>();
            var exists = false;
            var own = new List<ImportRow>();
            var name = input.Name?.Trim() ?? "";
            var categoryName = input.Category?.Trim() ?? "";
            var variants = input.Variants ?? [];
            if (name.Length is < 1 or > 160) errors.Add("Name must be 1–160 characters.");
            if (categoryName.Length is < 1 or > 100) errors.Add("Category must be 1–100 characters.");
            if ((input.Description?.Length ?? 0) > 1000) errors.Add("Description must be at most 1000 characters.");
            if (variants.Any(x => x == null)) errors.Add("A variant row is empty.");
            if (variants.Length > 0 && (input.PriceCents.HasValue || input.CostCents.HasValue || (input.Stock?.Length ?? 0) > 0 || input.WarehouseQuantity != 0 || !string.IsNullOrWhiteSpace(input.Sku) || !string.IsNullOrWhiteSpace(input.Barcode)))
                errors.Add("A product with variants takes its SKU, barcode, price, cost and stock on each variant.");

            Category? category = null;
            if (errors.Count == 0 && !categories.TryGetValue(categoryName, out category) && !newCategories.TryGetValue(categoryName, out category))
                category = new Category { OrganizationId = organizationId, Name = categoryName };

            async Task AddRowAsync(string rowName, string? sku, string? barcode, long? price, long? cost, bool active, StoreQuantityInput[]? stock, int warehouseQuantity, Guid? parentId, string? attributes, bool hasVariants)
            {
                var normalized = NormalizeName(rowName);
                var code = string.IsNullOrWhiteSpace(sku) ? "AUTO-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant() : sku.Trim().ToUpperInvariant();
                var bar = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim().ToUpperInvariant();
                var quantities = stock ?? [];
                if (rowName.Length > 160) errors.Add($"{rowName}: the name with its options is longer than 160 characters.");
                if (normalized.Length == 0) errors.Add("Name needs letters or digits.");
                if (!SkuPattern.IsMatch(code)) errors.Add($"SKU {code}: use letters, digits, dots, dashes or underscores (at most 64).");
                if (bar != null && !BarcodePattern.IsMatch(bar)) errors.Add($"Barcode {bar}: use letters, digits or dashes (at most 64).");
                if (price is < 0 or > 10_000_000_000L || cost is < 0 or > 10_000_000_000L) errors.Add($"{rowName}: price and cost must be 0–10,000,000,000 minor units.");
                if (cost.HasValue && request.Role == UserRole.Manager) errors.Add("Only administrators set the cost.");
                if (quantities.Any(x => x == null || x.Quantity is < 1 or > UnifiedPOS.Application.DTOs.InsightsDTO.MaximumStockDelta) || quantities.Select(x => x?.StoreId).Distinct().Count() != quantities.Length)
                    errors.Add($"{rowName}: list each store once with a quantity of 1–1,000,000.");
                else if (quantities.Any(x => !storeIds.Contains(x.StoreId))) errors.Add($"{rowName}: a store is unknown, inactive or outside your access.");

                if (warehouseQuantity is < 0 or > UnifiedPOS.Application.DTOs.InsightsDTO.MaximumStockDelta) errors.Add($"{rowName}: the quantity must be 0–1,000,000.");
                if (warehouseQuantity != 0 && request.Role == UserRole.Manager) errors.Add("Only administrators receive stock into the warehouse.");

                var batchDuplicate = !usedNames.Add(normalized) || !usedSkus.Add(code) || (bar != null && !usedBarcodes.Add(bar));
                if (batchDuplicate) errors.Add($"{rowName}: the same name, SKU or barcode appears more than once in this import.");
                else if (await Repository.AnyAsync(ExactProductMatch(organizationId, normalized, code, bar), ct))
                {
                    exists = true;
                    if (!model.SkipExisting) errors.Add($"{rowName}: a product with the same SKU, barcode or name already exists.");
                }

                if (errors.Count > 0 || category == null) return;
                own.Add(new ImportRow(new Product
                {
                    OrganizationId = organizationId, SubmittedAtLocationId = managerStore, CategoryId = category.Id, ParentProductId = parentId,
                    Name = rowName, NormalizedName = normalized, Sku = code, Barcode = bar, Description = input.Description?.Trim() ?? "",
                    PriceCents = price, CostCents = cost, Currency = price.HasValue || cost.HasValue ? organization.Currency : null,
                    IsActive = active, NotRefundable = !input.Refundable, NotExchangeable = !input.Exchangeable, IsTaxable = false, MinimumAge = 0, HasVariants = hasVariants, VariantAttributesJson = attributes
                }, quantities, warehouseQuantity));
            }

            if (errors.Count == 0 && variants.Length == 0)
                await AddRowAsync(name, input.Sku, input.Barcode, input.PriceCents, input.CostCents, input.IsActive, input.Stock, input.WarehouseQuantity, null, null, false);
            else if (errors.Count == 0)
            {
                await AddRowAsync(name, null, null, null, null, input.IsActive, null, 0, null, null, true);
                var parentId = own.FirstOrDefault()?.Product.Id;
                var combinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var variant in variants)
                {
                    var attributes = (variant.Attributes ?? []).ToDictionary(x => x.Key.Trim().ToLowerInvariant(), x => x.Value?.Trim() ?? "");
                    if (attributes.Count is < 1 or > 3 || attributes.Count != variant.Attributes!.Count || attributes.Any(x => x.Key.Length is < 1 or > 40 || x.Value.Length is < 1 or > 60))
                    {
                        errors.Add($"{name}: each variant needs 1–3 options with a name and a value.");
                        continue;
                    }
                    var ordered = attributes.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Value);
                    if (!combinations.Add(string.Join('|', ordered.Select(x => x.Key + "=" + x.Value))))
                    {
                        errors.Add($"{name}: two variants have the same options.");
                        continue;
                    }
                    await AddRowAsync($"{name} ({string.Join(" / ", attributes.Values)})", variant.Sku, variant.Barcode, variant.PriceCents, variant.CostCents,
                        variant.IsActive && input.IsActive, variant.Stock, variant.WarehouseQuantity, parentId, JsonSerializer.Serialize(ordered), false);
                }
            }

            var status = errors.Count > 0 ? ErrorImportStatus : exists ? ExistingImportStatus : ValidImportStatus;
            if (status == ValidImportStatus)
            {
                if (category != null && !categories.ContainsKey(category.Name)) newCategories[category.Name] = category;
                rows.AddRange(own);
            }
            items.Add(new ImportItemView(index, name, status, errors.ToArray(), status == ValidImportStatus ? own[0].Product.Id : null));
        }

        var failed = items.Count(x => x.Status == ErrorImportStatus);
        var existing = items.Count(x => x.Status == ExistingImportStatus);
        if (model.DryRun || failed > 0)
            return new ProductImportView(false, 0, existing, failed, items.Select(x => x with { ProductId = null }).ToArray());

        foreach (var category in newCategories.Values) Repository.Add(category);
        foreach (var row in rows)
        {
            Repository.Add(row.Product);
            foreach (var quantity in row.Stock)
            {
                var stock = new StoreStock { LocationId = quantity.StoreId, ProductId = row.Product.Id };
                Repository.Add(stock);
                AddStoreStock(organizationId, stock, quantity.Quantity, "received", "Opening stock", null);
            }
            if (row.WarehouseQuantity > 0)
            {
                var warehouse = new WarehouseStock { OrganizationId = organizationId, ProductId = row.Product.Id };
                Repository.Add(warehouse);
                MoveWarehouse(warehouse, row.WarehouseQuantity, WarehouseReceiptReason, "Opening stock", null);
            }
            AuditOrganization(organizationId, "Alpha.Product.CreatedPending", row.Product.Id, managerStore);
        }
        var created = items.Count(x => x.Status == ValidImportStatus);
        return new ProductImportView(true, created, existing, 0, items.Select(x => x.Status == ValidImportStatus ? x with { Status = CreatedImportStatus } : x).ToArray());
    }, ct);
}

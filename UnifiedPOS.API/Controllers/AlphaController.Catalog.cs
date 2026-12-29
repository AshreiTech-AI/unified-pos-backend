using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.Application.Common;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;

namespace UnifiedPOS.API.Controllers;

public sealed partial class AlphaController
{
    [EndpointDescription("Create a category. PlatformAdmin any organization; Owner/Admin; selected-store Manager. Names are unique per organization, ignoring case.")]
    [ProducesResponseType(typeof(Envelope<CategoryView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/categories")] public Task<ResponseMessage> CreateCategory(Guid organizationId, CategoryInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CreateCategoryAsync(organizationId, model, key, ct);

    [EndpointDescription("Rename a category with expectedRevision. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<CategoryView>), 200)]
    [HttpPut("categories/{id:guid}")] public Task<ResponseMessage> UpdateCategory(Guid id, CategoryUpdateInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.UpdateCategoryAsync(id, model, key, ct);

    [EndpointDescription("Delete an unused category with expectedRevision; 409 while products use it. PlatformAdmin or Owner/Admin.")]
    [HttpDelete("categories/{id:guid}")] public Task<ResponseMessage> DeleteCategory(Guid id, RevisionInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteCategoryAsync(id, model, key, ct);

    [EndpointDescription("Delete every product never sold, carted or discounted, with its stock records and store prices; the rest are kept and counted. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<BulkDeleteView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/products/delete-all")] public Task<ResponseMessage> DeleteAllProducts(Guid organizationId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteAllProductsAsync(organizationId, key, ct);

    [EndpointDescription("Delete every category no product or discount uses; the rest are kept and counted. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<BulkDeleteView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/categories/delete-all")] public Task<ResponseMessage> DeleteAllCategories(Guid organizationId, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.DeleteAllCategoriesAsync(organizationId, key, ct);

    [EndpointDescription("Central warehouse quantities per product; searchString matches name or SKU. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<WarehouseStockView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/warehouse/stock")] public Task<ResponseMessage> WarehouseStock(Guid organizationId, [FromQuery] Guid[]? productIds, [FromQuery] Pagination page, CancellationToken ct) => service.WarehouseStockAsync(organizationId, productIds, page, ct);

    [EndpointDescription("Every sellable product with its warehouse and store quantities. show: all, unassigned (no store holds any) or empty (none anywhere). searchString matches name or barcode. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<WarehouseOverviewView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/warehouse/overview")] public Task<ResponseMessage> WarehouseOverview(Guid organizationId, [FromQuery] string? show, [FromQuery] Pagination page, CancellationToken ct) => service.WarehouseOverviewAsync(organizationId, show, page, ct);

    [EndpointDescription("Set the counted quantity of a product in one store, or in the warehouse when storeId is empty. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<WarehouseBalanceView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/warehouse/counts")] public Task<ResponseMessage> CountStock(Guid organizationId, WarehouseCountInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.CountStockAsync(organizationId, model, key, ct);

    [EndpointDescription("Receive into the warehouse and optionally divide the quantity between stores, atomically. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<WarehouseBalanceView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/warehouse/receipts")] public Task<ResponseMessage> ReceiveIntoWarehouse(Guid organizationId, WarehouseReceiptInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ReceiveIntoWarehouseAsync(organizationId, model, key, ct);

    [EndpointDescription("Send store stock back to the warehouse; 409 when the store holds less than requested. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<WarehouseBalanceView>), 200)]
    [HttpPost("organizations/{organizationId:guid}/warehouse/returns")] public Task<ResponseMessage> ReturnToWarehouse(Guid organizationId, WarehouseReturnInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ReturnStockAsync(organizationId, model, key, ct);

    [EndpointDescription("Move warehouse stock to stores, atomically; 409 when the warehouse holds less than requested. PlatformAdmin or Owner/Admin.")]
    [ProducesResponseType(typeof(Envelope<WarehouseBalanceView[]>), 200)]
    [HttpPost("organizations/{organizationId:guid}/transfers")] public Task<ResponseMessage> Transfer(Guid organizationId, TransferInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.TransferStockAsync(organizationId, model, key, ct);

    [EndpointDescription("Transfer history, newest first. PlatformAdmin and Owner/Admin see all stores; a Manager sees the selected store.")]
    [ProducesResponseType(typeof(Envelope<DataListResponse<TransferView>>), 200)]
    [HttpGet("organizations/{organizationId:guid}/transfers")] public Task<ResponseMessage> Transfers(Guid organizationId, [FromQuery] Pagination page, CancellationToken ct) => service.TransfersAsync(organizationId, page, ct);

    [EndpointDescription("Create products, with or without variants, their categories and opening stock in one all-or-nothing request. dryRun validates without saving. Prices use the organization currency. PlatformAdmin or Owner/Admin; a Manager for the selected store.")]
    [ProducesResponseType(typeof(Envelope<ProductImportView>), 200)]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [HttpPost("organizations/{organizationId:guid}/product-imports")] public Task<ResponseMessage> ImportProducts(Guid organizationId, ProductImportInput model, [FromHeader(Name = "Idempotency-Key")] string key, CancellationToken ct) => service.ImportProductsAsync(organizationId, model, key, ct);
}

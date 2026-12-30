using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Common;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Enums;
using Xunit;
using static UnifiedPOS.Application.DTOs.AlphaDTO;
using static UnifiedPOS.Application.DTOs.CatalogAdditionsDTO;
using static UnifiedPOS.Application.DTOs.OperationsDTO;

namespace UnifiedPOS.Tests;

public partial class AlphaWorkflowTests
{
    private static T Data<T>(ResponseMessage response) => Assert.IsType<T>(response.data);

    [Fact]
    public async Task Delete_all_removes_unused_products_with_their_stock_and_keeps_sold_ones()
    {
        using var f = await Fixture.Create(stocked: false);
        var organizationId = f.Actor.OrganizationId;
        var (owner, session) = await f.AddActor(UserRole.Owner);
        var service = f.For(owner, session);
        var spare = new Product { OrganizationId = organizationId, CategoryId = f.Product.CategoryId, Name = "Spare", Sku = "SPARE" };
        f.Context.AddRange(spare,
            new StoreStock { LocationId = f.Store.Id, ProductId = spare.Id, Quantity = 3 },
            new StockMovement { OrganizationId = organizationId, StoreId = f.Store.Id, ProductId = spare.Id, QuantityDelta = 3, ResultingOnHand = 3, Reason = "received" },
            new SaleLine { ProductId = f.Product.Id });
        await f.Context.SaveChangesAsync(); f.Context.ChangeTracker.Clear();

        await AssertStatus(403, () => f.Service.DeleteAllProductsAsync(organizationId, Key(), default));
        var result = Data<BulkDeleteView>(await service.DeleteAllProductsAsync(organizationId, Key(), default));

        Assert.Equal((1, 1), (result.Deleted, result.Kept));
        Assert.Equal(f.Product.Id, Assert.Single(f.Context.Set<Product>().ToList()).Id);
        Assert.Empty(f.Context.Set<StockMovement>().ToList());
        var categories = Data<BulkDeleteView>(await service.DeleteAllCategoriesAsync(organizationId, Key(), default));
        Assert.Equal((0, 1), (categories.Deleted, categories.Kept));
    }

    [Fact]
    public async Task CategoriesAreUniqueRevisionControlledAndProtectedWhileUsed()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;

        var created = Data<CategoryView>(await service.CreateCategoryAsync(organizationId, new() { Name = " Drinks " }, Key(), default));
        Assert.Equal("Drinks", created.Name);
        await AssertStatus(409, () => service.CreateCategoryAsync(organizationId, new() { Name = "drinks" }, Key(), default));
        await AssertStatus(403, () => f.Service.CreateCategoryAsync(organizationId, new() { Name = "Cashier" }, Key(), default));

        var renamed = Data<CategoryView>(await service.UpdateCategoryAsync(created.Id, new() { Name = "Beverages", ExpectedRevision = 1 }, Key(), default));
        Assert.Equal(2, renamed.Revision);
        await AssertStatus(409, () => service.UpdateCategoryAsync(created.Id, new() { Name = "Stale", ExpectedRevision = 1 }, Key(), default));
        await service.DeleteCategoryAsync(created.Id, new() { ExpectedRevision = 2 }, Key(), default);

        var used = (await f.Context.Set<Category>().SingleAsync()).Id;
        await AssertStatus(409, () => service.DeleteCategoryAsync(used, new() { ExpectedRevision = 1 }, Key(), default));
    }

    [Fact]
    public async Task ImportCreatesVariantsWithOpeningStockOrNothingAtAll()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;
        var shirt = new ImportProductInput
        {
            Name = "Shirt", Category = "Clothing",
            Variants =
            [
                new() { Sku = "S-RM", Attributes = new() { ["Color"] = "Red", ["Size"] = "M" }, PriceCents = 200, Stock = [new() { StoreId = f.Store.Id, Quantity = 4 }] },
                new() { Attributes = new() { ["Color"] = "Blue", ["Size"] = "M" }, PriceCents = 180 }
            ]
        };
        var duplicate = new ImportProductInput { Name = "Coffee", Category = "General" };

        var failed = Data<ProductImportView>(await service.ImportProductsAsync(organizationId, new() { Products = [shirt, duplicate] }, Key(), default));
        Assert.False(failed.Saved);
        Assert.Equal(1, failed.Failed);
        Assert.Equal(1, await f.Context.Set<Product>().CountAsync());

        var checkedOnly = Data<ProductImportView>(await service.ImportProductsAsync(organizationId, new() { Products = [shirt], DryRun = true }, Key(), default));
        Assert.False(checkedOnly.Saved);
        Assert.Equal("valid", checkedOnly.Items.Single().Status);
        Assert.Equal(1, await f.Context.Set<Product>().CountAsync());

        var saved = Data<ProductImportView>(await service.ImportProductsAsync(organizationId, new() { Products = [shirt, duplicate], SkipExisting = true }, Key(), default));
        Assert.True(saved.Saved);
        Assert.Equal((1, 1), (saved.Created, saved.Existing));
        f.Context.ChangeTracker.Clear();
        var parent = await f.Context.Set<Product>().SingleAsync(x => x.HasVariants);
        var variants = await f.Context.Set<Product>().Where(x => x.ParentProductId == parent.Id).OrderBy(x => x.Name).ToListAsync();
        Assert.Equal(["Shirt (Blue / M)", "Shirt (Red / M)"], variants.Select(x => x.Name));
        Assert.StartsWith("AUTO-", variants[0].Sku);
        Assert.Equal("PKR", variants[1].Currency);
        Assert.Equal(4, (await f.Context.Set<StoreStock>().SingleAsync(x => x.ProductId == variants[1].Id)).Quantity);
        var view = Data<ProductView>(await service.ProductAsync(variants[1].Id, default));
        Assert.Equal("Red", view.Attributes!["color"]);

        // The parent only groups its variants: it cannot be stocked, sold or looked up.
        await AssertStatus(404, () => service.AdjustStockAsync(f.Store.Id, new() { ProductId = parent.Id, QuantityDelta = 1, Reason = "received" }, Key(), default));
        await AssertStatus(404, () => f.Service.LookupProductAsync(f.Register.Id, parent.Sku, default));
        await AssertStatus(403, () => f.Service.ImportProductsAsync(organizationId, new() { Products = [shirt] }, Key(), default));
    }

    [Fact]
    public async Task ARegisterCanAskForJustTheProductsInItsCart()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;

        var asked = Data<DataListResponse<ProductView>>(await service.ProductsAsync(organizationId, null, "all", new(), default, productIds: [f.Product.Id]));
        var none = Data<DataListResponse<ProductView>>(await service.ProductsAsync(organizationId, null, "all", new(), default, productIds: [Guid.NewGuid()]));

        Assert.Equal(f.Product.Id, Assert.Single(asked.Items).Id);
        Assert.Empty(none.Items);
        await AssertStatus(400, () => service.ProductsAsync(organizationId, null, "all", new(), default, productIds: Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray()));
    }

    [Fact]
    public async Task WarehouseReceiptsDivideStockAndTransfersNeverGoNegative()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;

        var balance = Data<WarehouseBalanceView>(await service.ReceiveIntoWarehouseAsync(organizationId,
            new() { ProductId = f.Product.Id, Quantity = 100, Allocations = [new() { StoreId = f.Store.Id, Quantity = 60 }] }, Key(), default));
        Assert.Equal(40, balance.OnHand);
        await AssertStatus(400, () => service.ReceiveIntoWarehouseAsync(organizationId,
            new() { ProductId = f.Product.Id, Quantity = 1, Allocations = [new() { StoreId = f.Store.Id, Quantity = 2 }] }, Key(), default));
        await AssertStatus(409, () => service.TransferStockAsync(organizationId,
            new() { Lines = [new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 41 }] }, Key(), default));
        await service.TransferStockAsync(organizationId, new() { Lines = [new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 40 }] }, Key(), default);

        f.Context.ChangeTracker.Clear();
        Assert.Equal(0, (await f.Context.Set<WarehouseStock>().SingleAsync()).Quantity);
        Assert.Equal(100, (await f.Context.Set<StoreStock>().SingleAsync()).Quantity);
        Assert.Equal(3, await f.Context.Set<WarehouseMovement>().CountAsync());
        await AssertStatus(403, () => f.Service.TransferStockAsync(organizationId, new() { Lines = [new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 1 }] }, Key(), default));
    }

    [Fact]
    public async Task ImportedOpeningQuantitiesAreReceivedIntoTheWarehouse()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);

        await service.ImportProductsAsync(f.Actor.OrganizationId, new() { Products = [
            new() { Name = "Mug", Category = "Home", PriceCents = 500, WarehouseQuantity = 50 },
            new() { Name = "Cap", Category = "Clothing", Variants = [new() { Attributes = new() { ["size"] = "M" }, PriceCents = 900, WarehouseQuantity = 20 }] } ] }, Key(), default);

        f.Context.ChangeTracker.Clear();
        Assert.Equal(new[] { 20, 50 }, (await f.Context.Set<WarehouseStock>().Select(x => x.Quantity).ToListAsync()).OrderBy(x => x).ToList());
        Assert.Equal(2, await f.Context.Set<WarehouseMovement>().CountAsync());
        Assert.Empty(await f.Context.Set<StoreStock>().ToListAsync());
    }

    [Fact]
    public async Task OverviewShowsWhereEachProductIs()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;
        async Task<List<WarehouseOverviewView>> Show(string show) =>
            Data<DataListResponse<WarehouseOverviewView>>(await service.WarehouseOverviewAsync(organizationId, show, new(), default)).Items.ToList();

        Assert.Single(await Show("empty"));
        await service.ReceiveIntoWarehouseAsync(organizationId, new() { ProductId = f.Product.Id, Quantity = 10 }, Key(), default);
        Assert.Empty(await Show("empty"));
        Assert.Equal(10, Assert.Single(await Show("unassigned")).InWarehouse);
        await service.TransferStockAsync(organizationId, new() { Lines = [new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 4 }] }, Key(), default);
        Assert.Empty(await Show("unassigned"));
        var row = Assert.Single(await Show("all"));
        Assert.Equal(6, row.InWarehouse);
        Assert.Equal(4, row.InStores);
        await AssertStatus(400, () => service.WarehouseOverviewAsync(organizationId, "other", new(), default));
        await AssertStatus(403, () => f.Service.WarehouseOverviewAsync(organizationId, "all", new(), default));
    }

    [Fact]
    public async Task CountsSetTheQuantityInAStoreOrTheWarehouse()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;

        await service.ReceiveIntoWarehouseAsync(organizationId, new() { ProductId = f.Product.Id, Quantity = 10 }, Key(), default);
        Assert.Equal(7, Data<WarehouseBalanceView>(await service.CountStockAsync(organizationId, new() { ProductId = f.Product.Id, Quantity = 7 }, Key(), default)).OnHand);
        await service.CountStockAsync(organizationId, new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 5 }, Key(), default);
        await service.CountStockAsync(organizationId, new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 0 }, Key(), default);
        await AssertStatus(400, () => service.CountStockAsync(organizationId, new() { ProductId = f.Product.Id, Quantity = -1 }, Key(), default));
        await AssertStatus(403, () => f.Service.CountStockAsync(organizationId, new() { ProductId = f.Product.Id, Quantity = 1 }, Key(), default));

        f.Context.ChangeTracker.Clear();
        Assert.Equal(7, (await f.Context.Set<WarehouseStock>().SingleAsync()).Quantity);
        Assert.Equal(0, (await f.Context.Set<StoreStock>().SingleAsync()).Quantity);
    }

    [Fact]
    public async Task StoreStockReturnsToTheWarehouseWithoutGoingNegative()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var service = f.For(admin.User, admin.Session);
        var organizationId = f.Actor.OrganizationId;
        await service.ReceiveIntoWarehouseAsync(organizationId,
            new() { ProductId = f.Product.Id, Quantity = 10, Allocations = [new() { StoreId = f.Store.Id, Quantity = 8 }] }, Key(), default);

        await AssertStatus(409, () => service.ReturnStockAsync(organizationId, new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 9 }, Key(), default));
        await AssertStatus(400, () => service.ReturnStockAsync(organizationId, new() { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 0 }, Key(), default));
        var key = Key();
        var back = new WarehouseReturnInput { ProductId = f.Product.Id, StoreId = f.Store.Id, Quantity = 5 };
        Assert.Equal(7, Data<WarehouseBalanceView>(await service.ReturnStockAsync(organizationId, back, key, default)).OnHand);
        // A retried request does not move the pieces twice.
        await service.ReturnStockAsync(organizationId, back, key, default);
        await AssertStatus(403, () => f.Service.ReturnStockAsync(organizationId, back, Key(), default));

        f.Context.ChangeTracker.Clear();
        Assert.Equal(7, (await f.Context.Set<WarehouseStock>().SingleAsync()).Quantity);
        Assert.Equal(3, (await f.Context.Set<StoreStock>().SingleAsync()).Quantity);
        var movement = await f.Context.Set<WarehouseMovement>().SingleAsync(x => x.Reason == "return");
        Assert.Equal(5, movement.QuantityDelta);
        Assert.Equal(f.Store.Id, movement.StoreId);
    }

    [Fact]
    public async Task SalesDeductTrackedStockAndRefundsRestockOnlyWhenChosen()
    {
        using var f = await Fixture.Create(stocked: false);
        var admin = await f.AddActor(UserRole.Admin);
        var manager = f.For(admin.User, admin.Session);
        await manager.AdjustStockAsync(f.Store.Id, new() { ProductId = f.Product.Id, QuantityDelta = 3, Reason = "received" }, Key(), default);

        var first = Guid.NewGuid();
        await f.Service.SaveDraftAsync(first, f.Input(), Key(), default);
        var key = Key();
        await f.Service.CompleteDraftAsync(first, await f.Context.Paid(first, 1), key, default);
        await f.Service.CompleteDraftAsync(first, await f.Context.Paid(first, 1), key, default);
        f.Context.ChangeTracker.Clear();
        Assert.Equal(1, (await f.Context.Set<StoreStock>().SingleAsync()).Quantity);

        // Two more units are needed than the single one left.
        var second = Guid.NewGuid();
        await f.Service.SaveDraftAsync(second, f.Input(), Key(), default);
        await AssertStatus(409, async () => await f.Service.CompleteDraftAsync(second, await f.Context.Paid(second, 1), Key(), default));
        f.Context.ChangeTracker.Clear();
        Assert.Null((await f.Context.Set<CheckoutDraft>().SingleAsync(x => x.Id == second)).CompletedOn);

        var line = await f.Context.Set<CheckoutDraftLine>().AsNoTracking().SingleAsync(x => x.CheckoutDraftId == first);
        await AssertStatus(400, () => manager.RefundSaleAsync(first, new() { Lines = [new() { LineId = line.Id, Quantity = 1 }], Reason = "Returned" }, Key(), default));
        await manager.RefundSaleAsync(first, new() { Lines = [new() { LineId = line.Id, Quantity = 1, Disposition = "restock" }], Reason = "Returned" }, Key(), default);
        await manager.RefundSaleAsync(first, new() { ExpectedRevision = 1, Lines = [new() { LineId = line.Id, Quantity = 1, Disposition = "discard" }], Reason = "Damaged" }, Key(), default);
        f.Context.ChangeTracker.Clear();
        Assert.Equal(2, (await f.Context.Set<StoreStock>().SingleAsync()).Quantity);
    }
}

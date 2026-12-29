using UnifiedPOS.Application.Common;
using UnifiedPOS.Application.LoyaltyProgram;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Domain.Loyalty.Entities;
using UnifiedPOS.Domain.Loyalty.Rules;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Application.Services;

public sealed partial class AlphaService
{
    private async Task<RedemptionResult> RedeemAsync(QuoteInput model, Location store, long grossCents, long discountCents, CancellationToken ct)
    {
        if (loyalty == null || model.CustomerId is not Guid customerId || !await IsActiveMemberAsync(customerId, ct))
            throw PosException.Invalid("Only an active loyalty member can use points. Choose the member as the customer.");
        // The loyalty rules decide the value, the minimum, the steps, the cap and whether the balance covers it.
        var quote = await loyalty.QuoteAsync(new SaleInput(store.Id, customerId,
            [new SaleLineInput("SALE", "Sale", "General", 1, grossCents)], discountCents, 0, model.RedeemPoints), ct);
        if (quote.Redemption.PointsApplied == 0)
            throw PosException.Invalid("This sale is too small to use points.");
        return quote.Redemption;
    }

    private async Task<bool> IsActiveMemberAsync(Guid customerId, CancellationToken ct) =>
        await uow.LoyaltyMemberRepository.FindMemberAsync(x => x.OrganizationId == OrgId && x.CustomerId == customerId, ct, tracked: false)
            is { Status: CustomerStatus.Active };

    // Runs inside the completion transaction: the sale, the points used and the points earned save together or not at all.
    private async Task RecordLoyaltyAsync(CheckoutDraft draft, CancellationToken ct)
    {
        if (draft.CustomerId is not Guid customerId || loyalty == null || !await IsActiveMemberAsync(customerId, ct))
        {
            if (draft.PointsRedeemed > 0) throw PosException.Conflict("Points can no longer be used on this sale. Remove them and review totals.");
            return;
        }
        var pointsValue = draft.Discounts.Where(x => x.Source == PointsDiscountSource).Sum(x => x.AmountCents);
        var categories = new Dictionary<Guid, string>();
        var lines = new List<SaleLineInput>();
        foreach (var line in draft.Lines)
        {
            var product = await Repository.FindAsync<Product>(x => x.Id == line.ProductId, ct);
            var category = "General";
            if (product != null)
            {
                if (!categories.TryGetValue(product.CategoryId, out var name))
                {
                    var categoryId = product.CategoryId;
                    name = (await Repository.FindAsync<Category>(x => x.Id == categoryId, ct))?.Name ?? category;
                    categories[categoryId] = name;
                }
                category = name;
            }
            // The loyalty record accepts shorter texts than the catalog.
            lines.Add(new(Shorten(line.Sku, 32), Shorten(line.Name, 200), Shorten(category, 32), line.Quantity, line.UnitPriceCents));
        }
        var result = await loyalty.RecordWithinAsync(new CommitSaleInput(new SaleInput(draft.StoreId, customerId, lines,
            draft.DiscountCents - pointsValue, draft.TaxAmountCents, draft.PointsRedeemed), draft.Id.ToString(), TransactionSource.Realtime), ct);
        if (result.Transaction.PointsRedeemed != draft.PointsRedeemed || result.Transaction.PointsValueCents != pointsValue)
            throw PosException.Conflict("The loyalty rules changed. Request a new quote and save before completing.");
        draft.PointsEarned = result.Transaction.PointsEarned;
    }

    private static string Shorten(string value, int length) => value.Length <= length ? value : value[..length];
}

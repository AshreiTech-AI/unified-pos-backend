using Microsoft.EntityFrameworkCore;
using UnifiedPOS.Application.Services;
using UnifiedPOS.Domain.Entities;
using UnifiedPOS.Infrastructure.Databases;
using static UnifiedPOS.Application.DTOs.AlphaDTO;

namespace UnifiedPOS.Tests;

internal static class CompletionInputs
{
    /// <summary>Completes a saved draft paying exactly the split it planned, as the register does.</summary>
    public static async Task<CompleteDraftInput> Paid(this POSContext context, Guid draftId, long revision)
    {
        var draft = await context.Set<CheckoutDraft>().AsNoTracking().SingleAsync(x => x.Id == draftId);
        var tenders = new List<TenderInput>();
        if (draft.PlannedCashCents > 0) tenders.Add(new() { Method = AlphaService.CashTender, AmountCents = draft.PlannedCashCents });
        if (draft.PlannedCardCents > 0) tenders.Add(new() { Method = AlphaService.ExternalCardTender, AmountCents = draft.PlannedCardCents });
        return new() { ExpectedRevision = revision, Tenders = tenders.Count > 0 ? [.. tenders] : null };
    }
}

using UnifiedPOS.Application.Interfaces.RepositoryInterface;
using UnifiedPOS.Domain.Loyalty;

namespace UnifiedPOS.Application.LoyaltyProgram.Services;

internal static class MemberCodes
{
    private const int Attempts = 5;

    /// <summary>A member code no one in the organization uses yet.</summary>
    public static async Task<string> NewAsync(IUnitOfWork uow, Guid organizationId, CancellationToken ct)
    {
        for (var i = 0; i < Attempts; i++)
        {
            var code = MemberCode.Generate();
            if (!await uow.LoyaltyMemberRepository.AnyMembersAsync(m => m.OrganizationId == organizationId && m.MemberCode == code, ct))
            {
                return code;
            }
        }
        throw new InvalidOperationException("Could not find an unused member code.");
    }
}

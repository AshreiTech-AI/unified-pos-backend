namespace UnifiedPOS.API.Loyalty;

/// <summary>Optional <c>skip</c> and <c>take</c> on the list endpoints; without <c>take</c> a list is returned whole.</summary>
internal static class Paging
{
    public static int Skip(int skip) => Math.Max(0, skip);
    public static int Take(int take) => take <= 0 ? int.MaxValue : Math.Min(take, 101);
}

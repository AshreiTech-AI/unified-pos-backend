using UnifiedPOS.Application.Services;
using Xunit;
using static UnifiedPOS.Application.DTOs.DiscountDTO;

namespace UnifiedPOS.Tests;

public class BuyGetDiscountTests
{
    private static readonly Guid Shirt = Guid.NewGuid(), Socks = Guid.NewGuid(), Category = Guid.NewGuid();
    private static DiscountEngine.CartLine Line(Guid product, int quantity, long price) => new(product, Category, quantity, price);
    private static Target Only(Guid product) => new() { Mode = "products", ProductIds = [product] };
    private static ConfigurationInput Offer(int buy, int get, Target? reward = null, string method = "free", int? percent = null, int? repeats = null) => new()
    {
        Benefit = new BuyGet { BuyQuantity = buy, RewardQuantity = get, Reward = new() { Method = method, BasisPoints = percent } },
        Qualifying = reward == null ? new() : Only(Shirt),
        Reward = reward,
        Usage = new() { ApplicationsPerSale = repeats }
    };
    private static long Saving(ConfigurationInput offer, params DiscountEngine.CartLine[] cart) => DiscountEngine.Saving(offer, cart, new HashSet<Guid>());

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 100)]
    [InlineData(5, 100)]
    [InlineData(6, 200)]
    public void BuyTwoGetOneOfTheSameItem(int quantity, long expected) =>
        Assert.Equal(expected, Saving(Offer(2, 1), Line(Shirt, quantity, 100)));

    [Fact]
    public void TheCheapestUnitIsTheFreeOne() =>
        Assert.Equal(40, Saving(Offer(2, 1), Line(Shirt, 2, 100), Line(Socks, 1, 40)));

    [Fact]
    public void ADifferentItemIsFreeOnlyWhenBoughtOnesAreInTheCart()
    {
        var offer = Offer(1, 1, Only(Socks));
        Assert.Equal(40, Saving(offer, Line(Shirt, 1, 100), Line(Socks, 2, 40)));
        Assert.Equal(0, Saving(offer, Line(Socks, 2, 40)));
        Assert.Equal(0, Saving(offer, Line(Shirt, 1, 100)));
    }

    [Fact]
    public void PercentageRewardAndRepeatLimit()
    {
        Assert.Equal(100, Saving(Offer(1, 1, method: "percentage", percent: 5000), Line(Shirt, 4, 100)));
        Assert.Equal(100, Saving(Offer(1, 1, repeats: 1), Line(Shirt, 4, 100)));
    }

    [Fact]
    public void FreeAndPercentageOffersCanBeActivated()
    {
        Assert.Empty(DiscountEngine.UnsupportedFeatures(Offer(2, 1, Only(Socks))));
        Assert.NotEmpty(DiscountEngine.UnsupportedFeatures(Offer(2, 1, method: "amount")));
    }
}

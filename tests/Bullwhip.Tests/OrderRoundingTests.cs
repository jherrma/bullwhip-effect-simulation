using Bullwhip.Core.Chain;
using Bullwhip.Core.Validation;
using Xunit;

namespace Bullwhip.Tests;

// Whole-unit orders (DECISIONS C90, C91): every order of every stage is rounded up after clipping, in every configuration;
// demand stays real-valued.
public class OrderRoundingTests
{
    private static ChainResult Run(ChainConfig cfg) =>
        SerialChain.Run(cfg with { LeadTimeSeed = GateA.LeadTimeSeed(3) }, GateA.Demand(3, 1200, 100, 0, 10));

    private static ChainConfig Clipped() =>
        CountermeasureTestChains.BaseChain() with { Z = new[] { 1.0, 1.0, 1.0, 1.0 }, AllowNegativeOrders = false };

    [Fact]
    public void Default_RoundsEveryOrderUpToAWholeNonNegativeUnit()
    {
        var res = Run(Clipped());
        foreach (var orders in res.Orders)
        {
            Assert.All(orders, q => Assert.True(q >= 0.0 && q == Math.Floor(q), $"order {q} is not a whole unit ≥ 0"));
        }
    }

    // Negative orders allowed (unclipped returns): the ceiling still gives whole units, and returns are rounded towards zero.
    [Fact]
    public void Unclipped_OrdersAreWholeUnits()
    {
        var res = Run(Clipped() with { AllowNegativeOrders = true });
        foreach (var orders in res.Orders)
        {
            Assert.All(orders, q => Assert.True(q == Math.Floor(q), $"order {q} is not a whole unit"));
        }
    }

    // Constant integer demand at z = 0: S − IP is an integer, so the ceiling keeps the order at exactly μ = 100 (no extra
    // unit), the raw order itself.
    [Fact]
    public void IntegerRawOrder_IsNotRaised()
    {
        var flat = Enumerable.Repeat(100.0, 600).ToArray();
        var cfg = CountermeasureTestChains.BaseChain(w: 1, r: 1) with { StochasticLeadTimes = null, LeadTimes = new double[] { 2, 2, 2, 2 }, Warmup = 0 };
        var res = SerialChain.Run(cfg, flat);
        foreach (var orders in res.Orders)
        {
            Assert.All(orders, q => Assert.Equal(100.0, q));
        }
    }
}

using Bullwhip.Core.Chain;
using Bullwhip.Core.Costs;
using KSweep;
using Xunit;

namespace Bullwhip.Tests;

/// <summary>
/// Empty start (InitialMean = 0, DECISIONS C11, C92): no prefilled forecast and no pipeline. The first order at t = 0 sees
/// μ̂(0) = d0 (one real period in the first bucket), σ̂ = 0 and IP = −d0 (backlog of d0), so q(0) = ⌈c·d0 + d0⌉ = ⌈(c + 1)·d0⌉.
/// </summary>
public class EmptyStartHandExampleTests
{
    // d0 = 2, then the demand of t = 1..17.
    private static readonly double[] Demand = { 2, 2, 3, 3, 2, 2, 4, 4, 5, 5, 1, 1, 2, 2, 2, 2, 3, 1 };

    private static ChainConfig HandConfig() => new()
    {
        LeadTimes = new double[] { 2 }, R = 4, Window = 8, Z = new[] { 1.0 }, InitialMean = 0, Warmup = 0,
    };

    /// <remarks>
    /// One stage, deterministic L = 2, R = 4, p = 8, z = 1, c = L + R − 1 = 5, errors settled after SettleLag 8.
    /// t = 0: μ̂ = 2, IP = −2, S = 10, q = 12. t = 4: μ̂ = 12/5 = 2.4, IP = 0, S = 12, q = 12.
    /// t = 8: e(0) = D(1..5) − 5·2 = 2, σ̂ = 2, μ̂ = 25/8, IP = 24 − 27 = −3, S = 17.625, q = ⌈20.625⌉ = 21.
    /// t = 12: e(4) = 20 − 12 = 8, σ̂ = √34, μ̂ = 3, IP = 45 − 36 = 9, q = ⌈20.831 − 9⌉ = 12.
    /// t = 16: e(8) = 11 − 15.625 = −4.625, σ̂ = √(89.390625/3), μ̂ = 2.25, IP = 57 − 45 = 12, q = ⌈4.709⌉ = 5.
    /// </remarks>
    [Fact]
    public void Orders_FollowTheHandExample()
    {
        var res = SerialChain.Run(HandConfig(), Demand);

        Assert.Equal(5.0, res.CoverPeriods[0]);
        var expected = new double[Demand.Length];
        expected[0] = 12;
        expected[4] = 12;
        expected[8] = 21;
        expected[12] = 12;
        expected[16] = 5;
        Assert.Equal(expected, res.Orders[0]);
        Assert.Equal((2 + 8 - 4.625) / 3, res.ProtectionErrorMean[0], 12);
        Assert.Equal(Math.Sqrt((4 + 64 + 4.625 * 4.625) / 3), res.ProtectionErrorRms[0], 12);
    }

    // Up to t = 8 only the error of t = 0 is settled: e = 2, and σ̂ at the order times 0, 4, 8 is 0, 0, 2.
    [Fact]
    public void FirstSettledError_AtEight_IsTwo()
    {
        var res = SerialChain.Run(HandConfig(), Demand[..9]);

        Assert.Equal(2.0, res.ProtectionErrorMean[0], 12);
        Assert.Equal(2.0, res.ProtectionErrorRms[0], 12);
        Assert.Equal(2.0 / 3, res.MeanSigmaHat[0], 12);
    }

    // The evaluator of every study starts prefilled (InitialMean = μ, DECISIONS S11, C26, C92 Berichtigung): forecasts and pipeline
    // sit at μ, so the retailer's first order is about d0 + (c·d0 - on-order) rather than the empty start's ⌈(c + 1)·d0⌉.
    // The hand example (above) starts empty only for explanation. The expected value is the observed run.
    [Fact]
    public void BaseEvaluator_StartsPrefilled_FirstOrder()
    {
        var costs = new CostParameters();
        var evaluator = new ChainCostEvaluator(new SweepSettings { Costs = costs });
        double d0 = evaluator.Demand(costs, 1000)[0];
        var res = evaluator.Run(costs, 4, new[] { 3.0, 1.5, 1.75, 1.5 }, 1000);

        double emptyStart = Math.Ceiling((res.CoverPeriods[0] + 1) * d0 - 1e-9);
        Assert.True(res.Orders[0][0] < emptyStart);
        Assert.Equal(443.0, res.Orders[0][0]);
    }
}

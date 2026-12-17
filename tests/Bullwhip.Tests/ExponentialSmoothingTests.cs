using Bullwhip.Core.Chain;
using Bullwhip.Core.Forecast;
using Bullwhip.Core.Validation;
using KSweep;
using Xunit;

namespace Bullwhip.Tests;

/// <summary>Countermeasure 04: exponential-smoothing forecast (Chen, Ryan &amp; Simchi-Levi 2000, NRL 47, p. 271) and the countermeasure id "es".</summary>
public class ExponentialSmoothingTests
{
    private const double Tolerance = 1e-12;

    [Fact]
    public void R1_Prefilled_FollowsRecursionByHand()
    {
        // α = 0.5, μ̂ before the first observation = 10. D = 20, 0, 10, 30:
        // 0.5·20 + 0.5·10 = 15; 0.5·0 + 0.5·15 = 7.5; 0.5·10 + 0.5·7.5 = 8.75; 0.5·30 + 0.5·8.75 = 19.375.
        var f = new StageExponentialSmoothing(0.5, 1);
        f.Prefill(10.0);
        Assert.Equal(10.0, f.Mean);
        var demand = new[] { 20.0, 0.0, 10.0, 30.0 };
        var expected = new[] { 15.0, 7.5, 8.75, 19.375 };
        for (int t = 0; t < demand.Length; t++)
        {
            f.Observe(demand[t]);
            f.CloseBucket();
            Assert.True(Math.Abs(f.Mean - expected[t]) < Tolerance, $"t={t}: {f.Mean} vs {expected[t]}");
        }
    }

    [Fact]
    public void R1_EmptyStart_FirstObservationSetsLevel()
    {
        // α = 0.25: μ̂ = 0 before any close, then D_0 = 40, then 0.25·80 + 0.75·40 = 50.
        var f = new StageExponentialSmoothing(0.25, 1);
        Assert.Equal(0.0, f.Mean);
        f.Observe(40.0);
        f.CloseBucket();
        Assert.Equal(40.0, f.Mean);
        f.Observe(80.0);
        f.CloseBucket();
        Assert.True(Math.Abs(f.Mean - 50.0) < Tolerance);
    }

    [Fact]
    public void R4_Prefilled_SmoothsBucketMeanWithMeanAgeConstant()
    {
        // α = 2/9 (MA(8) age), R = 4: β = 2R/(p + R) = 8/12 = 2/3.
        var f = new StageExponentialSmoothing(2.0 / 9.0, 4);
        Assert.True(Math.Abs(f.BucketSmoothingConstant - 2.0 / 3.0) < Tolerance);

        // Phase 1: the first bucket holds R − 1 − phase = 2 pre-start periods at μ = 10 and the real periods t = 0, 1.
        // Bucket mean (10 + 10 + 14 + 18)/4 = 13, μ̂ = 2/3·13 + 1/3·10 = 12. Next bucket 4 periods at 3: 2/3·3 + 1/3·12 = 6.
        f.Prefill(10.0, phase: 1);
        f.Observe(14.0);
        f.Observe(18.0);
        f.CloseBucket();
        Assert.True(Math.Abs(f.Mean - 12.0) < Tolerance, $"{f.Mean}");
        for (int i = 0; i < 4; i++)
        {
            f.Observe(3.0);
        }

        f.CloseBucket();
        Assert.True(Math.Abs(f.Mean - 6.0) < Tolerance, $"{f.Mean}");
    }

    [Fact]
    public void R4_LumpyInput_IsUnbiasedAtTheOrderTime()
    {
        // Upstream input at R = 4: one lump of 4μ every 4 periods, the bucket (4 periods each) closing right after it.
        // μ̂ stays at μ; per-period smoothing read at the same time would give α·4μ/(1 − (1 − α)^4) = 1.26·μ at α = 0.154.
        var f = new StageExponentialSmoothing(StageExponentialSmoothing.SmoothingForWindow(12), 4);
        for (int t = 0; t < 200; t++)
        {
            f.Observe(t % 4 == 3 ? 400.0 : 0.0);
            if (t % 4 == 3)
            {
                f.CloseBucket();
                Assert.True(Math.Abs(f.Mean - 100.0) < 1e-9, $"t={t}: {f.Mean}");
            }
        }
    }

    [Theory]
    [InlineData(12, 0.154)]
    [InlineData(16, 0.118)]
    [InlineData(24, 0.080)]
    [InlineData(32, 0.061)]
    public void SmoothingForWindow_MatchesMovingAverageMeanAge(int p, double rounded)
    {
        double alpha = StageExponentialSmoothing.SmoothingForWindow(p);
        Assert.Equal(rounded, Math.Round(alpha, 3));

        // MA(p) weights 1/p on ages 0..p−1: mean age (p − 1)/2. ES weights α(1 − α)^j: mean age (1 − α)/α.
        double maAge = Enumerable.Range(0, p).Average(j => (double)j);
        double esAge = Enumerable.Range(0, 5000).Sum(j => j * alpha * Math.Pow(1 - alpha, j));
        Assert.True(Math.Abs(maAge - (p - 1) / 2.0) < Tolerance);
        Assert.True(Math.Abs(esAge - maAge) < 1e-9, $"p={p}: ES age {esAge} vs MA age {maAge}");

        // At R = 4 the bucket constant keeps the age in periods: R·(1 − β)/β + (R − 1)/2 = (p − 1)/2.
        double beta = StageExponentialSmoothing.BucketSmoothing(alpha, 4);
        Assert.True(Math.Abs(4 * (1 - beta) / beta + 1.5 - maAge) < 1e-9);
    }

    [Fact]
    public void Constructor_RejectsOutOfRangeArguments()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new StageExponentialSmoothing(0.0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StageExponentialSmoothing(1.5, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StageExponentialSmoothing(0.41, 4)); // > 2/(R + 1) = 0.4
        Assert.Throws<ArgumentOutOfRangeException>(() => new StageExponentialSmoothing(0.2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => StageExponentialSmoothing.SmoothingForWindow(0));
    }

    [Fact]
    public void DefaultConfig_FingerprintsUnchanged()
    {
        // Default ForecastMethod is the moving average, and ForecastSmoothing is ignored under it.
        Assert.Equal(ForecastMethod.MovingAverage, new ChainConfig { LeadTimes = new double[] { 2 } }.ForecastMethod);
        Assert.Equal(FingerprintTests.Expected, FingerprintTests.Fingerprint(c => c with { ForecastMethod = ForecastMethod.MovingAverage, ForecastSmoothing = 0.3 }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void Chain_LargestAlphaEqualsMovingAverageOverOneBucket(int r)
    {
        // α = 2/(R + 1) gives β = 1: μ̂ is the last bucket mean, the same as MA(p = R), so the whole run must be identical.
        var ma = CountermeasureTestChains.BaseChain(0, r) with { Window = r, SigmaWindow = 8, Phases = Enumerable.Range(0, 4).Select(k => k % r).ToArray() };
        var es = ma with { ForecastMethod = ForecastMethod.ExponentialSmoothing, ForecastSmoothing = 2.0 / (r + 1) };
        for (int rep = 0; rep < 3; rep++)
        {
            var demand = GateA.Demand(rep, 600, CountermeasureTestChains.Mu, 0, CountermeasureTestChains.Sigma);
            var a = SerialChain.Run(ma with { LeadTimeSeed = GateA.LeadTimeSeed(rep) }, demand);
            var b = SerialChain.Run(es with { LeadTimeSeed = GateA.LeadTimeSeed(rep) }, demand);
            Assert.Equal(a.Orders, b.Orders);
            Assert.Equal(a.OnHandPeriod, b.OnHandPeriod);
            Assert.Equal(a.ProtectionErrorRms, b.ProtectionErrorRms);
            Assert.Equal(a.MeanSigmaHat, b.MeanSigmaHat);
        }
    }

    [Fact]
    public void Chain_RejectsInvalidSmoothingOrSigmaSource()
    {
        var d = Enumerable.Repeat(100.0, 50).ToArray();
        var cfg = new ChainConfig { LeadTimes = new double[] { 2 }, ForecastMethod = ForecastMethod.ExponentialSmoothing };
        Assert.Throws<ArgumentException>(() => SerialChain.Run(cfg, d)); // α missing
        Assert.Throws<ArgumentException>(() => SerialChain.Run(cfg with { ForecastSmoothing = 0.5, R = 4 }, d)); // > 2/(R + 1)
        Assert.Throws<ArgumentException>(() => SerialChain.Run(cfg with { ForecastSmoothing = 0.2, Safety = SafetySource.ChenOnePeriodError }, d));
        SerialChain.Run(cfg with { ForecastSmoothing = 0.2 }, d);
    }

    [Fact]
    public void Registry_EsHasFiveMeanAgeVariantsWithSigmaWindowEight()
    {
        var variants = Countermeasures.For("es");
        Assert.Equal(new[] { "es alpha=0.222", "es alpha=0.154", "es alpha=0.118", "es alpha=0.080", "es alpha=0.061" }, variants.Select(v => v.Name).ToArray());
        var windows = new[] { 8, 12, 16, 24, 32 };
        for (int i = 0; i < variants.Count; i++)
        {
            Assert.Equal(2.0 / (windows[i] + 1), variants[i].ForecastSmoothing);
            Assert.Equal(8, variants[i].SigmaWindow);
            Assert.Null(variants[i].ForecastWindow);
        }
    }

    [Fact]
    public void Evaluator_PassesSmoothingToTheChain()
    {
        // At R = 4, α = 0.4 is β = 1, which equals MA(p = 4); a smaller α changes the orders.
        var costs = new Bullwhip.Core.Costs.CostParameters { OrderCostScale = 1 };
        var settings = new SweepSettings { Costs = costs, Periods = 300, Warmup = 50 };
        var z = new[] { 1.0, 1.0, 1.0, 1.0 };
        double[][] Orders(Variant v) => new ChainCostEvaluator(settings with { Variant = v }).Run(costs, 4, z, 1000).Orders;

        var ma4 = Orders(new Variant { ForecastWindow = 4, SigmaWindow = 8 });
        Assert.Equal(ma4, Orders(new Variant { ForecastSmoothing = 0.4, SigmaWindow = 8 }));
        Assert.NotEqual(ma4, Orders(Countermeasures.For("es")[0]));
    }
}

using Bullwhip.Core.Chain;
using Bullwhip.Core.Costs;
using Bullwhip.Core.Demand;

namespace KSweep;

/// <summary>
/// Settings of the held-out K sweep (DECISIONS C28). The defaults are the pre-registered C28 values: K scales around the
/// calibration factor 1 and no upstream shortage cost (β = 0). They are not the base case of the thesis; the base case
/// (BME factor 6331/2400, β = 1, DECISIONS C38, C41) is built in <c>Program.BaseSweep</c>.
/// </summary>
public sealed record SweepSettings
{
    /// <summary>Warm-up periods, not measured.</summary>
    public int Warmup { get; init; } = 200;

    /// <summary>Measured periods per replication.</summary>
    public int Periods { get; init; } = 2000;

    /// <summary>Standard deviation of the weekly demand (mean from the cost parameters).</summary>
    public double Sigma { get; init; } = 10;

    /// <summary>Forecast window p of the moving average.</summary>
    public int Window { get; init; } = 8;

    /// <summary>First training replication; the safety factors are optimised on TrainReps replications from here.</summary>
    public int TrainFirst { get; init; } = 0;

    /// <summary>Number of training replications.</summary>
    public int TrainReps { get; init; } = 50;

    /// <summary>First held-out replication; costs and intervals use TestReps fresh replications from here.</summary>
    public int TestFirst { get; init; } = 1000;

    /// <summary>Number of held-out replications.</summary>
    public int TestReps { get; init; } = 200;

    /// <summary>Two-sided 95 % Student t quantile for TestReps − 1 degrees of freedom (t(0.975, 199) = 1.972).</summary>
    public double T975 { get; init; } = 1.972;

    /// <summary>Coordinate-search passes over the stages.</summary>
    public int Passes { get; init; } = 2;

    /// <summary>AR(1) autocorrelation of demand (DECISIONS C50); the stationary standard deviation stays at Sigma.</summary>
    public double Rho { get; init; } = 0;

    /// <summary>Demand pattern (DECISIONS C51); Stable is the base case. Only one of Pattern and Rho may be non-default.</summary>
    public DemandPattern Pattern { get; init; } = DemandPattern.Stable;

    /// <summary>Parameters of the C51 mean profile; Mu and Sigma are overridden by the cost parameters and <see cref="Sigma"/>.</summary>
    public DemandPatternParameters PatternParameters { get; init; } = new();

    /// <summary>If true, negative orders are passed to the chain unclipped (Chen et al. 2000); false clips them at zero (base case).</summary>
    public bool AllowNegativeOrders { get; init; }

    /// <summary>Candidate safety factors: 0 to 8 in steps of 0.25.</summary>
    public double[] Grid { get; init; } = Enumerable.Range(0, 33).Select(i => 0.25 * i).ToArray();

    /// <summary>Scales of the fixed order cost K relative to the calibrated base values.</summary>
    public double[] Scales { get; init; } = { 0.25, 0.5, 1.0, 2.0, 4.0 };

    /// <summary>Order intervals R compared.</summary>
    public int[] Intervals { get; init; } = { 1, 2, 4, 8 };

    /// <summary>
    /// Lead-time lag distribution of the base case (<see cref="BaseLeadTime"/>): transit T = L − 1 of 1 to 4 weeks, so the
    /// model lead time L is 2 to 5 weeks with E[L] = 2.43 and CV(L) = 0.30.
    /// </summary>
    public double[] LagPmf { get; init; } = BaseLeadTime.LagPmf();

    /// <summary>Base cost parameters (mean demand, rates, item values). <see cref="CostParameters.OrderCostScale"/> is set per run.</summary>
    public CostParameters Costs { get; init; } = new() { OrderCostScale = 1, UpstreamShortageMultiplier = 0 }; // factor 1, β = 0 as in C28–C40 (C38, C41)

    /// <summary>Countermeasure configuration; the default is the base case.</summary>
    public Variant Variant { get; init; } = new();
}

/// <summary>
/// One countermeasure configuration. Every property defaults to the base case. Do not compare two variants with <c>==</c>:
/// record equality compares <see cref="LagPmfPerStage"/> by array reference, so check the fields one by one.
/// </summary>
public sealed record Variant
{
    /// <summary>Label in the report. Base value: "base".</summary>
    public string Name { get; init; } = "base";

    /// <summary>Full information sharing of the end demand along the chain. Base value: false.</summary>
    public bool InfoSharing { get; init; } = false;

    /// <summary>Estimate sigma-hat from the incoming orders under information sharing. Base value: false.</summary>
    public bool InfoSharingSigmaFromIncomingOrders { get; init; } = false;

    /// <summary>Lag probability mass function per stage. Base value: null, which means <see cref="SweepSettings.LagPmf"/> at every stage.</summary>
    public double[][]? LagPmfPerStage { get; init; } = null;

    /// <summary>Window of the sigma-hat estimator. Base value: null, which means the forecast window p.</summary>
    public int? SigmaWindow { get; init; } = null;

    /// <summary>Forecast window p. Base value: null, which means <see cref="SweepSettings.Window"/> (p = 8).</summary>
    public int? ForecastWindow { get; init; } = null;

    /// <summary>
    /// Per-period smoothing constant α of an exponential-smoothing forecast (<see cref="ForecastMethod.ExponentialSmoothing"/>).
    /// Base value: null, which means the moving average over the forecast window.
    /// </summary>
    public double? ForecastSmoothing { get; init; } = null;
}

/// <summary>
/// The sweep: for each K scale and each order interval R, optimise the safety factor z per stage on the training replications,
/// then measure the cost per week on fresh replications. Costs are paired by replication (common random numbers).
/// </summary>
public sealed class KSweepRunner
{
    private readonly SweepSettings _settings;
    private readonly ChainCostEvaluator _evaluator;
    private readonly SafetyFactorSearch _search;

    public KSweepRunner(SweepSettings settings)
    {
        _settings = settings;
        _evaluator = new ChainCostEvaluator(settings);
        _search = new SafetyFactorSearch(_evaluator, settings);
    }

    /// <summary>Runs the full sweep and reports each line through <paramref name="say"/>.</summary>
    public void Run(Action<string> say)
    {
        var costs = _settings.Costs;
        var lags = _evaluator.Lags;
        say($"Value per stage: {string.Join(", ", BaseCostModel.StageValues(costs).Select(F))}");
        say($"Shortage cost b: {BaseCostModel.ShortageCost(costs):F4}; E[L] = {lags.MeanLeadTime:F2}; " +
            $"lag CV(L) = {Math.Sqrt(lags.LagVariance) / lags.MeanLeadTime:F3}; {Report.TransitCv(lags)}");
        say("");
        foreach (double scale in _settings.Scales)
        {
            SweepScale(costs with { OrderCostScale = scale }, say);
        }
    }

    private void SweepScale(CostParameters costs, Action<string> say)
    {
        var k = BaseCostModel.OrderCost(costs);
        say($"K scale {costs.OrderCostScale:F2} (K = {string.Join(", ", k.Select(F))})");
        var means = new double[_settings.Intervals.Length];
        var tests = new double[_settings.Intervals.Length][];
        for (int i = 0; i < _settings.Intervals.Length; i++)
        {
            int r = _settings.Intervals[i];
            var z = _search.Optimize(costs, r, SafetyFactorSearch.Uniform(costs.Stages, 1.0), _settings.Passes);
            tests[i] = _evaluator.CostsPerRep(costs, r, z, _settings.TestFirst, _settings.TestReps);
            var (mean, half) = Report.Interval(tests[i], _settings.T975);
            means[i] = mean;
            string edge = Report.AtGridEdge(z, _settings.Grid) ? "  [z at grid edge]" : "";
            say($"  R = {r}: z = {Report.Vector(z)}, held-out cost/week = {F(mean)} ± {F(half)} (95 % CI){edge}");
        }

        ComparePairs(means, tests, say);
        say("");
    }

    private void ComparePairs(double[] means, double[][] tests, Action<string> say)
    {
        int best = Array.IndexOf(means, means.Min());
        say($"  lowest held-out cost: R = {_settings.Intervals[best]}");
        for (int i = 0; i < means.Length; i++)
        {
            if (i == best)
            {
                continue;
            }

            var (diff, half) = Report.Interval(Report.Differences(tests[i], tests[best]), _settings.T975);
            say($"    R = {_settings.Intervals[i]} minus R = {_settings.Intervals[best]}: {F(diff)} ± {F(half)} (paired 95 % CI)");
        }
    }

    private static string F(double x) => Report.F(x);
}

using System.Globalization;

namespace KSweep;

/// <summary>
/// Figure 3.3 export: one held-out replication of the base case (R = 4, z from the same search as base-kpi), the first
/// <c>weeks</c> weeks of the measurement window. Say receives a weekly CSV (customer demand and the order of each stage);
/// <paramref name="bucketPath"/> receives the same window as non-overlapping 4-week sums, the buckets of the BR4 measure.
/// </summary>
public static class OrderSeriesReport
{
    private const int R = 4;
    private const int Weeks = 52;

    public static void Run(SweepSettings s, int rep, string bucketPath, Action<string> say)
    {
        var evaluator = new ChainCostEvaluator(s);
        int n = s.Costs.Stages;
        var z = new SafetyFactorSearch(evaluator, s).Optimize(s.Costs, R, SafetyFactorSearch.Uniform(n, 1.0), s.Passes);
        var res = evaluator.Run(s.Costs, R, z, rep);
        var demand = evaluator.Demand(s.Costs, rep);
        int w = res.Warmup;
        var inv = CultureInfo.InvariantCulture;
        string Join(IEnumerable<double> v) => string.Join(",", v.Select(x => x.ToString("R", inv)));

        say("# replication " + rep + ", z = " + Report.Vector(z) + ", R = " + R + ", measurement window starts at absolute week " + w);
        say("week,demand," + string.Join(",", Enumerable.Range(1, n).Select(k => $"order_stage{k}")));
        var buckets = new List<string> { "# replication " + rep + ", 4-week sums, weeks 1.." + Weeks, "bucket,weeks,demand," + string.Join(",", Enumerable.Range(1, n).Select(k => $"order_stage{k}")) };
        for (int t = 0; t < Weeks; t++)
        {
            say($"{t + 1},{demand[w + t].ToString("R", inv)},{Join(Enumerable.Range(0, n).Select(k => res.Orders[k][w + t]))}");
        }

        for (int b = 0; b < Weeks / R; b++)
        {
            var range = Enumerable.Range(w + b * R, R);
            buckets.Add($"{b + 1},{b * R + 1}-{b * R + R},{Join(new[] { range.Sum(t => demand[t]) })},{Join(Enumerable.Range(0, n).Select(k => range.Sum(t => res.Orders[k][t])))}");
        }

        File.WriteAllLines(bucketPath, buckets);
    }
}

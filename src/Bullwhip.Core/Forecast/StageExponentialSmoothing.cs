namespace Bullwhip.Core.Forecast;

/// <summary>
/// Exponential-smoothing demand forecast per period, on R-period buckets that close at the stage's order times (plan R1).
/// With R = 1 this is μ̂_t = α·D_t + (1 − α)·μ̂_{t−1}.
/// </summary>
/// <remarks>
/// <para>
/// Source: Chen, Ryan &amp; Simchi-Levi (2000), NRL 47(4), p. 271: order-up-to with the exponentially smoothed mean
/// μ̂_t = α·D_t + (1 − α)·μ̂_{t−1}, α ∈ (0, 1].
/// </para>
/// <para>
/// R &gt; 1. The recursion runs once per order time on the bucket mean x̄_j = (bucket sum) / (real periods in the bucket):
/// μ̂_j = β·x̄_j + (1 − β)·μ̂_{j−1}. Per-period smoothing is not used, because an upstream stage's incoming demand is lumpy
/// (one order every R periods): smoothed per period and read right after a lump, μ̂ is biased by the phase
/// (iid lumps R·μ: μ̂ = α·R·μ / (1 − (1 − α)^R), +26 % at α = 0.154, R = 4). The bucket mean has no such bias, and it is the
/// same input the moving average uses (<see cref="StageForecast"/>).
/// </para>
/// <para>
/// β from the per-period α: β keeps the mean age of the data in μ̂, in periods. Per-period ES has mean age (1 − α)/α. Bucket
/// ES has mean age R·(1 − β)/β in buckets plus (R − 1)/2 within the bucket. Equal ages give
/// β = 2R / (2·(1 − α)/α + R + 1), which needs (1 − α)/α ≥ (R − 1)/2, i.e. α ≤ 2/(R + 1) (otherwise β &gt; 1).
/// R = 1: β = α. For α = 2/(p + 1) (mean age (p − 1)/2, that of MA(p)): β = 2R/(p + R) = 2/(p/R + 1), the same rule on the
/// p/R buckets of MA(p); for iid demand Var(μ̂) = β/(2 − β)·σ²/R = σ²/p, also as MA(p).
/// </para>
/// </remarks>
public sealed class StageExponentialSmoothing : IStageForecast
{
    private readonly int _r;
    private readonly double _bucketSmoothing;
    private double _level;
    private bool _hasLevel;
    private double _current;
    private int _currentPeriods; // periods in the open bucket (observations, plus the pre-start share after Prefill)

    /// <param name="smoothing">Per-period smoothing constant α ∈ (0, 2/(R + 1)].</param>
    /// <param name="r">Order interval R ≥ 1.</param>
    public StageExponentialSmoothing(double smoothing, int r)
    {
        if (r < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(r), r, "R must be at least 1.");
        }

        if (!(smoothing > 0.0 && smoothing <= MaxSmoothing(r)))
        {
            throw new ArgumentOutOfRangeException(nameof(smoothing), smoothing, "The smoothing constant α must be in (0, 2/(R + 1)].");
        }

        _r = r;
        _bucketSmoothing = BucketSmoothing(smoothing, r);
    }

    /// <summary>Largest per-period α that has a bucket constant β ≤ 1 at order interval R: 2/(R + 1).</summary>
    public static double MaxSmoothing(int r) => 2.0 / (r + 1);

    /// <summary>Smoothing constant β per bucket with the same mean age in periods as per-period α (class remarks).</summary>
    public static double BucketSmoothing(double smoothing, int r) => Math.Min(1.0, 2.0 * r / (2.0 * (1.0 - smoothing) / smoothing + r + 1));

    /// <summary>α = 2/(p + 1): the per-period smoothing constant with the mean age (p − 1)/2 of a moving average over p periods.</summary>
    public static double SmoothingForWindow(int window)
    {
        if (window < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(window));
        }

        return 2.0 / (window + 1);
    }

    /// <summary>Smoothing constant β applied per closed bucket.</summary>
    public double BucketSmoothingConstant => _bucketSmoothing;

    public void Observe(double x)
    {
        _current += x;
        _currentPeriods++;
    }

    /// <summary>
    /// Smooths the bucket mean into μ̂. Without a prefill the first bucket sets μ̂ (it may hold phase + 1 &lt; R periods, so
    /// the bucket mean divides by its real periods).
    /// </summary>
    public void CloseBucket()
    {
        if (_currentPeriods > 0)
        {
            double bucketMean = _current / _currentPeriods;
            _level = _hasLevel ? _bucketSmoothing * bucketMean + (1.0 - _bucketSmoothing) * _level : bucketMean;
            _hasLevel = true;
        }

        _current = 0.0;
        _currentPeriods = 0;
    }

    /// <summary>Smoothed per-period mean after the last closed bucket (0 before the first close without a prefill).</summary>
    public double Mean => _hasLevel ? _level : 0.0;

    /// <summary>
    /// Pre-fills the forecast at a constant per-period mean (plan S11), as <see cref="StageForecast.Prefill"/>: μ̂ before the
    /// first observation is mu, and the R − 1 − phase periods before t = 0 in the first bucket are history at mu, so the first
    /// close smooths a full R-period bucket.
    /// </summary>
    public void Prefill(double mu, int phase = 0)
    {
        _level = mu;
        _hasLevel = true;
        _current = mu * (_r - 1 - phase);
        _currentPeriods = _r - 1 - phase;
    }
}

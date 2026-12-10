namespace Bullwhip.Core.Forecast;

/// <summary>
/// Per-period demand forecast of one chain stage on R-period buckets that close at the stage's order times (plan R1).
/// Implemented by the moving average (<see cref="StageForecast"/>) and exponential smoothing
/// (<see cref="StageExponentialSmoothing"/>).
/// </summary>
public interface IStageForecast
{
    /// <summary>Adds one period's forecast input to the open bucket.</summary>
    void Observe(double x);

    /// <summary>Closes the open bucket at an order time; <see cref="Mean"/> then includes it.</summary>
    void CloseBucket();

    /// <summary>Per-period mean demand estimate μ̂ from the closed buckets (0 before the first close without a prefill).</summary>
    double Mean { get; }

    /// <summary>Starts the forecast at a constant per-period mean <paramref name="mu"/> for a stage with order phase <paramref name="phase"/> (plan S11).</summary>
    void Prefill(double mu, int phase = 0);
}

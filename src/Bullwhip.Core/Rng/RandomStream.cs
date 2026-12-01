using MathNet.Numerics.Distributions;
using MathNet.Numerics.Random;

namespace Bullwhip.Core.Rng;

/// <summary>
/// One seeded random stream: a MathNet.Numerics Mersenne Twister (MT19937) with MathNet's normal sampler. The same seed
/// gives the same numbers on every platform and .NET version, because the generator is MathNet's own and not
/// <see cref="System.Random"/>'s default algorithm.
/// </summary>
/// <remarks>
/// Streams per replication and stage come from <see cref="Derive"/>: a base seed and a stream index give the seed of an
/// independent stream, and a derived seed can be derived again (replication, then stage). The same (base seed, stream
/// index) gives the same stream in every study, so the studies share common random numbers. MT19937 is seeded with 32
/// bits; <see cref="Derive"/> returns 64 bits so that a derived seed can be passed on, and the constructor folds it to 32
/// bits (high XOR low word). The choice of MathNet.Numerics is DECISIONS C90.
/// </remarks>
public sealed class RandomStream
{
    /// <summary>Golden-ratio increment 2^64/φ: spreads consecutive stream indices over the seed space.</summary>
    private const ulong StreamIncrement = 0x9E3779B97F4A7C15UL;

    private readonly MersenneTwister _generator;

    public RandomStream(ulong seed)
    {
        _generator = new MersenneTwister(Fold(seed), threadSafe: false);
    }

    /// <summary>
    /// Seed of the independent stream <paramref name="stream"/> under <paramref name="baseSeed"/>: the first 64 bits of the
    /// MathNet Mersenne Twister seeded with baseSeed XOR stream·2^64/φ (folded to 32 bits).
    /// </summary>
    public static ulong Derive(ulong baseSeed, ulong stream)
    {
        var mixer = new MersenneTwister(Fold(baseSeed ^ (stream * StreamIncrement)), threadSafe: false);
        return unchecked((ulong)mixer.NextFullRangeInt64());
    }

    /// <summary>Uniform on [0, 1) (MathNet <see cref="MersenneTwister"/>, NextDouble).</summary>
    public double NextUniform()
    {
        return _generator.NextDouble();
    }

    /// <summary>Standard normal draw (MathNet <see cref="Normal.Sample(System.Random, double, double)"/>).</summary>
    public double NextStandardNormal()
    {
        return Normal.Sample(_generator, 0.0, 1.0);
    }

    private static int Fold(ulong seed)
    {
        return unchecked((int)(seed ^ (seed >> 32)));
    }
}

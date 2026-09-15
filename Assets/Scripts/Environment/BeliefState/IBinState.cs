using UnityEngine;

public interface IBinState
{
    double[] ProbabilityDistribution { get; }

    int BeliefBin { get; }

    int TrueBin { get; }
}

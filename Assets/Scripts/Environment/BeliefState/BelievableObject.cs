using System;
using System.Collections.Generic;
using UnityEngine;

public abstract class BelievableObject<TBeliefState> : MonoBehaviour, IBelievableObject
{
    private bool _isVisible;
    private Func<bool> _isVisibleProvider;

    public bool IsVisible
    {
        get
        {
            return _isVisibleProvider != null
                ? _isVisibleProvider()
                : _isVisible;
        }
        set
        {
            _isVisible = value;
        }
    }

    public void SetIsVisibleProvider(Func<bool> isVisibleProvider)
    {
        _isVisibleProvider = isVisibleProvider;
    }

    public bool IsVisibleProviderProvided()
    {
        return _isVisibleProvider != null;
    }

    public Vector3 EstimatedVelocity { get; protected set; } = Vector3.zero;

    public event Action<IBelievableObject> Destructed;

    public BelievableObjectConfig BelievableObjectConfig { get; protected set; }

    public abstract TBeliefState GetBeliefState();

    public abstract double GetProbabilityForTrueState();

    public abstract bool IsBeliefStateEqualToTrueState();

    public abstract float Entropy01 { get; }

    public abstract void UpdateBeliefState(float updateTime);

    public abstract void InitBeliefState(System.Random rand, BelievableObjectConfig believableObjectConfig);

    public abstract void ResetBeliefState();


    protected virtual void OnDestroy()
    {
        Destructed?.Invoke(this);
    }
}
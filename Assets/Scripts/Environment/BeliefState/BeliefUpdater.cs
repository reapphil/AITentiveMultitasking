using Parlot.Fluent;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR;

public class BeliefUpdater : MonoBehaviour
{
    [field: SerializeField, ProjectAssign]
    public BelievableObjectConfig BelievableObjectConfig { get; set; }

    public List<IBelievableObject> BelievableObjects { private set; get; }

    public event Action<IBelievableObject> ObjectAdded;


    private System.Random _rand;

    private Dictionary<IBelievableObject, float> _updateTimers;


    public TBelievableObject RegisterBelievableObject<TBelievableObject>(GameObject gameObject, BelievableObjectConfig believableObjectConfig = null) where TBelievableObject : MonoBehaviour, IBelievableObject
    {
        Initialize();
        TBelievableObject believableObject = gameObject.AddComponent<TBelievableObject>();
        BelievableObjects.Add(believableObject);
        believableObjectConfig = believableObjectConfig == null ? new(
            updatePeriod: BelievableObjectConfig.UpdatePeriod,
            numberOfSamples: BelievableObjectConfig.NumberOfSamples,
            sigma: BelievableObjectConfig.Sigma,
            sigmaMean: BelievableObjectConfig.SigmaMean,
            sigmaMeanDecayFactor: BelievableObjectConfig.SigmaMeanDecayFactor,
            useEstimatedVelocity: BelievableObjectConfig.UseEstimatedVelocity,
            useSampleVelocity: BelievableObjectConfig.UseSampleVelocity,
            observationProbability: BelievableObjectConfig.ObservationProbability,
            rangeMin: BelievableObjectConfig.RangeMin,
            rangeMax: BelievableObjectConfig.RangeMax,
            numberOfBins: BelievableObjectConfig.NumberOfBins) : believableObjectConfig;
        believableObject.Destructed += OnBelievableObjectDestructed;
        ObjectAdded?.Invoke(believableObject);
        _updateTimers.Add(believableObject, 0);

        believableObject.InitBeliefState(_rand, believableObjectConfig);

        return believableObject;
    }

    public void UnRegisterBelievableObject(GameObject gameObject)
    {
        IBelievableObject believableObject = gameObject.GetComponent<IBelievableObject>();
        BelievableObjects.Remove(believableObject);
    }

    public void UnRegisterBelievableObject(IBelievableObject believableObject)
    {
        BelievableObjects.Remove(believableObject);
    }

    public void ResetBeliefStates()
    {
        foreach(IBelievableObject believableObject in BelievableObjects)
        {
            believableObject.ResetBeliefState();
        }
    }


    private void UpdateBeliefState()
    {
        foreach (IBelievableObject key in _updateTimers.Keys.ToList())
        {
            _updateTimers[key] += Time.fixedDeltaTime;
        }

        foreach (IBelievableObject believableObject in BelievableObjects.ToArray())
        {
            float updateTime = _updateTimers[believableObject];

            if (believableObject.BelievableObjectConfig.UpdatePeriod < updateTime)
            {
                believableObject.UpdateBeliefState(updateTime);
                _updateTimers[believableObject] = 0;
            }
        }
    }

    private void FixedUpdate()
    {
        if (!BelievableObjects.IsNullOrEmpty()) 
        {
            UpdateBeliefState();
        }
    }

    private void Initialize()
    {
        _rand = _rand ?? new System.Random();
        BelievableObjects = BelievableObjects ?? new();
        _updateTimers = _updateTimers ?? new();
    }

    private void OnBelievableObjectDestructed(IBelievableObject believableObject)
    {
        UnRegisterBelievableObject(believableObject);
        believableObject.Destructed -= OnBelievableObjectDestructed;
    }
}

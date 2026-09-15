using System;
using Unity.MLAgents;
using UnityEngine;

public class ConfiguredAgent : Agent
{
    public IEnvironmentParameters EnvironmentParameters 
    {
        get
        {
            _environmentParameters = _environmentParameters ?? new EnvironmentParameters();

            return _environmentParameters;
        }

        set
        {
            _environmentParameters = value;
        } 
    }

    private IEnvironmentParameters _environmentParameters;


    public virtual void LoadEnvironmentVariables() { }
}


public interface IEnvironmentParameters
{
    float GetWithDefault(string key, float defaultValue);
}


public class EnvironmentParameters : IEnvironmentParameters
{
    public float GetWithDefault(string key, float defaultValue)
    {
        return Academy.Instance.EnvironmentParameters.GetWithDefault(key, defaultValue);
    }
}

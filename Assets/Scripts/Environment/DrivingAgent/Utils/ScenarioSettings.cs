using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using UnityEngine;
using Utils;

[CreateAssetMenu(fileName = "ScenarioSettings", menuName = "HighwayDrivingSimulator/Scenario", order = 1), Serializable, JsonObject]
public class ScenarioSettings : ScriptableObject 
{
    [field: SerializeField, Header("General")]
    public bool IsDeterministicScenario { get; set; } = false;


    [field: SerializeField, Header("Goal")]
    public float ScenarioDistance { get; set; } = 5000;

    [field: SerializeField, Enables(ComponentType = typeof(AttentionTimer))]
    public bool IsRandomScenario { get; set; } = false;

    [field: SerializeField, Tooltip("Min Speed on Sign"), Header("Speed Sign Settings"),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(IsRandomScenario))]
    public int MinSpeed { get; set; } = 100;
    
    [field: SerializeField, Tooltip("Max Speed on Sign"),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(IsRandomScenario))]
    public int MaxSpeed { get; set; } = 150;

    [field: SerializeField, Tooltip("Step size on sign"),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(IsRandomScenario))]
    public int Step { get; set; } = 10;

    [field: SerializeField, Tooltip("Speed limits order used, repeats after last one."),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(IsNotRandomScenario))]
    public List<int> Speeds { get; set; }

    [field: SerializeField, Tooltip("Target lanes order used, repeats after last one."),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(IsNotRandomScenario))]
    public List<Lane> TargetLanes { get; set; }
    

    [field: SerializeField, Header("Overhead Sign Settings")]
    public int SignEveryXRoad { get; set; } = 1;
    

    [field: SerializeField, Header("Self driving Cars")]
    public bool SpawnCars { get; set; } = true;

    [field: SerializeField,
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(SpawnCars))]
    public float TimeBetweenSpawns { get; set; } = 5f;

    [field: SerializeField,
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(SpawnCars))]
    public int MaxCars { get; set; } = 10;
    
    [field: SerializeField, Tooltip("Speed in correlation to the current target speed of the player"),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(SpawnCars))]
    public float FasterCarsSpeed { get; set; } = 10f;
    
    [field: SerializeField, Tooltip("Speed in correlation to the current target speed of the player"),
        ShowIf(ActionOnConditionFail.DontDraw, ConditionOperator.And, nameof(SpawnCars))]
    public float SlowerCarsSpeed { get; set; } = -10f;


    private bool IsNotRandomScenario()
    {
        return !IsRandomScenario;
    }
}
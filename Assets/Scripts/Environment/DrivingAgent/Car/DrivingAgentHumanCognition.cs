using Parlot.Fluent;
using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Collections;
using Unity.Jobs;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.UI;


public class DrivingAgentHumanCognition : DrivingAgentHumanCognitionBase<float>
{
    (int, float) _speedSignObservedRatio = (0, 0);
    (int, float) _targetLaneSignObservedRatio = (0, 0);


    public override void AddBeliefObservationsToSensor(VectorSensor sensor)
    {
        sensor.AddObservation(1-BelievableObject.Entropy01);
        sensor.AddObservation(new Vector3(BelievableObject.GetBeliefState(), transform.position.y, transform.position.z)); // needed to observe a potential crash
        sensor.AddObservation(BelievableObject.EstimatedVelocity);
        sensor.AddObservation(_observedTargetObjects[TargetVisualObjects.SpeedLimit]);
        sensor.AddObservation(_observedTargetObjects[TargetVisualObjects.Speed]);
        sensor.AddObservation(_observedTargetObjects[TargetVisualObjects.TargetLane]);
        sensor.AddObservation(GetSpeedometerFactor());
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        sensor.AddObservation(BelievableObject.EstimatedVelocity);
        sensor.AddObservation(new Vector3(GetProjectedCarPositionIn(ProjectionTravelTime).x, transform.position.y, transform.position.z));
        sensor.AddOneHotObservation((int)GameManager.CurrentObservedTargetLane, 3);
        sensor.AddObservation(GameManager.CurrentObservedDistanceToOverheadSign); //needed to decide when to change lanes (e.g. should lane be changed when distance is 100 units or only at 0 units)
        sensor.AddObservation(LastObservedSpeed);
        sensor.AddObservation(GameManager.CurrentObservedTargetSpeed);
        sensor.AddObservation(GameManager.CurrentObservedDistanceToSpeedSign); //needed to decide when to adapt speed (e.g. should speed already adapted when distance is 100 units or only at 0 units)
        sensor.AddObservation(1- BelievableObject.Entropy01);
        sensor.AddObservation(IsVisible);
        sensor.AddObservation(CarController.engineRPMRaw);

        UpdateTensorBoard();
        //Debug.Log($"Target Position: {(int)GameManager.GetClosestPointOnLineSegment(gameObject.transform.position).x}\t Target Lane: {(int)GameManager.CurrentObservedTargetPosition.x}\t Position: {(int)GetProjectedCarPositionIn(_projectionTravelTime).x}\t Target Speed: {(int)GameManager.CurrentObservedTargetSpeed}\t Speed: {(int)CarSpeed}\t Distance Overhead Sign:{GameManager.CurrentObservedDistanceToOverheadSign}\t Distance Speed Sign:{GameManager.CurrentObservedDistanceToSpeedSign}");
    }

    public override void OnEpisodeBegin()
    {
        base.OnEpisodeBegin();

        UpdateEnvironmentParameters();
        BeliefUpdater.ResetBeliefStates();
    }


    protected new void Awake()
    {
        base.Awake();
        InitDebugOverlay();
    }

    protected override void InitBelievableObject()
    {
        BelievableObject = BeliefUpdater.RegisterBelievableObject<AbsoluteBelievableObject1D>(gameObject, BelievableObjectConfig);
        BelievableObject.SetIsVisibleProvider(() => IsVisible);
    }

    protected override void SetRewards()
    {
        float reward = GetReward();
        float focusAgentReward = reward >= 0 ? reward * GetVisionFactor() : reward * (1 - GetVisionFactor());

        TaskRewardForFocusAgent.Enqueue((focusAgentReward, Priority));
        TaskRewardForSupervisorAgent.Enqueue((reward, Priority));
        SetReward(reward);
    }

    protected override void OnFixedUpdate()
    {
        base.OnFixedUpdate();

        UpdateBeliefStateVisualization();
    }

    protected override float GetDistanceBetweenTrueAndBeliefPosition()
    {
        return Math.Abs(BelievableObject.GetBeliefState() - transform.position.x);
    }


    private void UpdateBeliefStateVisualization()
    {
        BeliefCarPosition.transform.localPosition = new Vector3(BelievableObject.GetBeliefState(), transform.localPosition.y, transform.localPosition.z);

        if (ShowBeliefState)
        {
            SpeedText.text = GameManager.CurrentObservedTargetSpeed.ToString();
        }
    }

    private void UpdateTensorBoard()
    {
        int speedSignObserved = GameManager.WasNextTargetSpeedObserved || GameManager.WasCurrentTargetSpeedObserved ? 1 : 0;
        int targetLaneSignObserved = GameManager.WasNextTargetLaneObserved || GameManager.WasCurrentTargetLaneObserved ? 1 : 0;

        _targetLaneSignObservedRatio.Item1++;
        _targetLaneSignObservedRatio.Item2 += targetLaneSignObserved;

        _speedSignObservedRatio.Item1++;
        _speedSignObservedRatio.Item2 += speedSignObserved;

        StatsRecorder statsRecorder = Academy.Instance.StatsRecorder;
        statsRecorder.Add("Custom/BeliefEntropy", (float)BelievableObject.Entropy01);
        statsRecorder.Add("Custom/IsVisible", IsVisible ? 1f : 0f);
        statsRecorder.Add("Custom/VisionFactor", GetVisionFactor());
        statsRecorder.Add("Custom/SpeedSignObserved", speedSignObserved);
        statsRecorder.Add("Custom/TargetLaneSignObserved", targetLaneSignObserved);
        statsRecorder.Add("Custom/CarPositionProbability", (float)BelievableObject.GetProbabilityForTrueState());
        statsRecorder.Add("Custom/PositionAware", BelievableObject.IsBeliefStateEqualToTrueState() ? 1f : 0f);
        statsRecorder.Add("Custom/DistanceBetweenTrueAndBeliefPosition", GetDistanceBetweenTrueAndBeliefPosition());
        statsRecorder.Add("Custom/SpeedoMeterFactor", GetSpeedometerFactor());
        statsRecorder.Add("Curriculum/FullVision", FullVision ? 1f : 0f);
    }

    private void InitDebugOverlay()
    {
        ScreenDebugOverlay.SetValues(new Dictionary<string, Func<object>>
        {
            ["BeliefEntropy"] = () => BelievableObject.Entropy01,
            ["IsVisible"] = () => IsVisible ? 1f : 0f,
            ["SpeedSignObserved"] = () => GameManager.WasNextTargetSpeedObserved || GameManager.WasCurrentTargetSpeedObserved ? 1 : 0,
            ["TargetLaneSignObserved"] = () => GameManager.WasNextTargetLaneObserved || GameManager.WasCurrentTargetLaneObserved ? 1 : 0,
            ["CarPositionProbability"] = () => BelievableObject.GetProbabilityForTrueState(),
            ["PositionAware"] = () => BelievableObject.IsBeliefStateEqualToTrueState() ? 1f : 0f,
            ["DistanceBetweenTrueAndBeliefPosition"] = () => GetDistanceBetweenTrueAndBeliefPosition(),
            ["DistanceBetweenTrueAndTargetPosition"] = () => Math.Abs(GetProjectedCarPositionIn(ProjectionTravelTime).x - TargetPosition.x),
            ["RewardDrivingAgent"] = () => $"{_laneReward:F3} * {_speedReward:F3} = {GetReward():F3}",
            ["CumulativeRewardDrivingAgent"] = () => GetCumulativeReward(),
            ["VisionFactor"] = () => $"{TargetFactor:F3} * {ObservationFactor:F3} = {GetVisionFactor():F3}",
            ["RewardFocusAgent"] = () => 
            {
                float reward = GetReward();
                return reward >= 0 ? reward * GetVisionFactor() : reward * (1 - GetVisionFactor());
            },
            ["EstimatedVelocity"] = () => BelievableObject.EstimatedVelocity / BelievableObjectConfig.UpdatePeriod,
            ["TrueVelocity"] = () => GetComponent<Rigidbody>().linearVelocity.x,
            ["LastObservedSpeed"] = () => LastObservedSpeed,
            ["CurrentObservedTargetLane"] = () => GameManager.CurrentObservedTargetLane,
            ["CurrentObservedTargetSpeed"] = () => GameManager.CurrentObservedTargetSpeed,
            ["IsTargetSpeedObserved"] = () => _observedTargetObjects[TargetVisualObjects.SpeedLimit],
            ["IsSpeedObserved"] = () => _observedTargetObjects[TargetVisualObjects.Speed],
            ["IsTargetLaneObserved"] = () => _observedTargetObjects[TargetVisualObjects.TargetLane],
            ["IsPositionObserved"] = () => _observedTargetObjects[TargetVisualObjects.Position],
            ["ProjectedXPosition"] = () => GetProjectedCarPositionIn(ProjectionTravelTime).x,
            ["SpeedoMeterFactor"] = () => GetSpeedometerFactor(),
            ["SpeedSignObservedRatio"] = () => _speedSignObservedRatio.Item2 / _speedSignObservedRatio.Item1,
            ["TargetLaneSignObservedRatio"] = () => _targetLaneSignObservedRatio.Item2 / _targetLaneSignObservedRatio.Item1,
            ["Steps"] = () => _targetLaneSignObservedRatio.Item1
            //["CurrentObservedObjects"] = () => string.Join(", ", GetPixelVisionAgent().ObjectsAtGaze.Select(obj => obj.name))
        });
    }

    private void UpdateEnvironmentParameters()
    {
        FullVision = Academy.Instance.EnvironmentParameters.GetWithDefault("full_vision", FullVision ? 1 : 0) > 0.5f;
    }
}

using Supervisor;
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using UnityEngine;


public enum DisplayAlignment
{
    Vertical,
    Horizontal
}


public abstract class VisionAgent : ConfiguredAgent, IVisionAgent
{
    [field: SerializeField, Tooltip("Defines the reward function of the focus agent. \"r_{number}\" is interpreted as the values returned by " +
        "the \"GetTaskReward\" function of the specific tasks. {number} start with 0 and enumerates the tasks displayed from left to right. All " +
        "function of the Math library can be used (without Math. prefix)."), ProjectAssign]
    public string RewardFunction { get; set; } = "r_0";

    [field: SerializeField, Tooltip("Shows the current focused and encoded objects."), ProjectAssign]
    public bool ShowFocusedObject { get; set; } = false;

    [field: SerializeField, Tooltip("The distance between the task displays in CM."), ProjectAssign]
    public float DistanceBetweenTasksDisplays { get; set; } = 0;

    [field: SerializeField, Tooltip("Must be defined for the training. For all other modes, the size is determined by the provided model.")]
    public int VectorObservationSize { get; set; }

    [field: SerializeField]
    public GameObject[] TaskGameObjects { get; set; }

    [field: SerializeField]
    public GameObject[] TaskGameObjectsProjectSettingsOrdering { get; set; }

    [field: SerializeField, Tooltip("Used to determine the ppi of the screen needed to accurately calculate the distances of the eye movement."), ProjectAssign]
    public List<DisplayConfiguration> DisplayConfigurations { get; set; }

    [field: SerializeField, ProjectAssign]
    public DisplayAlignment DisplayAlignment { get; set; }

    [field: SerializeField, Tooltip("The supervisor agent decides which task should be observable. The actions to look at the POI of the visual state" +
    " space of the inactive task are masked."), ProjectAssign]
    public bool IsSupervisorGuided { get; set; } = false;

    [field: SerializeField]
    public bool MultiScreen { get; set; } = false;

    [field: SerializeField]
    public bool UseVisionAgentPerTask { get; set; } = false;

    public bool IsPaused { get; set; }

    public float NullObservationPenalty { get; set; } = 0;


    protected const float PREPERATIONTIME = 0.135f;
    protected const float EXECUTIONTIMEEMMA = 0.07f;
    protected const float SACCADETIMEEMMA = 0.002f;

    protected List<VisualStateSpace> FocusableObjects { get; set; }

    protected Supervisor.SupervisorAgent _supervisorAgent;

    protected int _numberOfFocusableObjects;

    protected int _currentTaskIndex { get; set; }


    private bool _isEndingEpisode;


    public ITask[] Tasks
    {
        get
        {
            return ITask.GetTasksFromGameObjects(TaskGameObjects);
        }
    }

    public ITask[] TasksProjectSettingsOrdering
    {
        get
        {
            return ITask.GetTasksFromGameObjects(TaskGameObjectsProjectSettingsOrdering);
        }
    }

    public override void WriteDiscreteActionMask(IDiscreteActionMask actionMask)
    {
        if (!UseVisionAgentPerTask)
        {
            if (CRUtil.IsSingleView(_supervisorAgent))
            {
                WriteDiscreteActionMaskSingleView(actionMask);
            }
            else
            {
                WriteDiscreteActionMaskMultiView(actionMask);
            }
        }
    }

    public override void Initialize()
    {
        _supervisorAgent = SupervisorAgent.GetSupervisor();

        FocusableObjects = CRUtil.GetFocusableGameObjectsOfTasks(Tasks.ToList()).Cast<VisualStateSpace>().ToList();

        _numberOfFocusableObjects = CRUtil.GetNumberFocusableObjects(_supervisorAgent, Tasks);
        //Debug.Log("_numberOfFocusableObjects: " + _numberOfFocusableObjects);
    }

    public override void OnEpisodeBegin()
    {
        _isEndingEpisode = false;

        base.OnEpisodeBegin();
    }


    protected abstract void WriteDiscreteActionMaskSingleView(IDiscreteActionMask actionMask);

    protected abstract void WriteDiscreteActionMaskMultiView(IDiscreteActionMask actionMask);

    protected override void OnEnable()
    {
        base.OnEnable();

        foreach (ITask task in Tasks)
        {
            task.OnTermination += CatchEndEpisode;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        foreach (ITask task in Tasks)
        {
            task.OnTermination -= CatchEndEpisode;
        }
    }

    protected virtual float GetReward()
    {
        Dictionary<string, object> parameters = new();

        for (int i = 0; i < Tasks.Length; i++)
        {
            parameters.Add($"r_{i}", TasksProjectSettingsOrdering[i] is ICRTask crTask && !crTask.TaskRewardForFocusAgent.IsNullOrEmpty() ? crTask.TaskRewardForFocusAgent.DequeueAll().Sum(x => x.Item1): 0);
        }

        float reward = (float)FunctionInterpreter.Interpret(RewardFunction, parameters);

        if (reward < 0)
        {
            Debug.LogWarning($"Negative Focus Reward: {reward}");
        }

        return reward;
    }

    protected float VisualDistance(float distance)
    {
        return 180 * (Mathf.Atan(distance / GetDisplayConfigurationForCurrentState().DistanceToUserMeter) / Mathf.PI);
    }

    protected float CalculateEMMAEncodingTime(float eccentricity, float frequency = 0.1f)
    {
        float K = 0.006f;
        float k = 0.4f;

        return K * -Mathf.Log(frequency) * Mathf.Exp(k * eccentricity);
    }

    protected DisplayConfiguration GetDisplayConfigurationForCurrentState()
    {
        return MultiScreen ? DisplayConfigurations[_currentTaskIndex] : DisplayConfigurations[0];
    }

    protected float CalculateDistanceBetweenPositions(int targetTaskIndex, Vector2Int sourcePosition, Vector2Int targetPosition)
    {
        if (!MultiScreen)
        {
            return Vector2Int.Distance(sourcePosition, targetPosition) + DistanceBetweenTasksDisplays * Mathf.Abs(_currentTaskIndex - targetTaskIndex);
        }

        return CRUtil.CalculateDistanceBetweenPositionsCM(_currentTaskIndex, targetTaskIndex, DistanceBetweenTasksDisplays, sourcePosition, targetPosition, DisplayAlignment, DisplayConfigurations);
    }


    private void CatchEndEpisode(ITask sender)
    {
        if (Tasks.Count() == 1)
        {
            CatchEndEpisodeForSingleTask(sender);
        }
        else
        {
            CatchEndEpisodeForMultipleTasks(sender);
        }
    }

    private void CatchEndEpisodeForSingleTask(ITask task)
    {
        SetRewardsForTask(task);

        EndEpisode();
    }

    private void CatchEndEpisodeForMultipleTasks(ITask sender)
    {
        if (!sender.IsTerminatingTask || _isEndingEpisode)
        {
            return;
        }

        _isEndingEpisode = true;

        foreach (ITask task in Tasks)
        {
            SetRewardsForTask(task);
        }

        EndEpisode();
    }

    private void SetRewardsForTask(ITask task)
    {
        if (task is ICRTask crTask)
        {
            while (crTask.TaskRewardForFocusAgent.Count > 0)
            {
                SetReward(crTask.TaskRewardForFocusAgent.DequeueAll().Sum(x => x.Item1));
            }
        }
    }
}

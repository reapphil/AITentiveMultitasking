using Newtonsoft.Json;
using Supervisor;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.SqlTypes;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using Component = UnityEngine.Component;

public static class ProjectSettingsMapper
{
    /// <summary>
    /// Contains settings whose explicitly assigned values must be preserved and therefore must not be overwritten by default values when subsequent configurations are loaded.
    /// </summary>
    public static Dictionary<Type, List<string>> DefaultExclusions {  get; set; }


    /// <summary>
    /// Assigns JSON configuration values to the corresponding components.
    /// </summary>
    /// <param name="settings">The JSON configuration settings.</param>
    /// <param name="projectSettings"></param>
    /// <param name="restrictions">
    /// Specifies the component types that must not be modified.
    /// For example, <c>GetManagedComponentsFor</c> may return all child classes of <c>SupervisorAgent</c>,
    /// which would cause default values to be assigned to inactive supervisors as well.
    /// By restricting the operation to the active <c>SupervisorAgent</c>, only that component is updated,
    /// while all other supervisors remain unchanged.
    /// </param>
    public static void JsonSettingsToProjectSettings(JsonSettings settings, IProjectSettings projectSettings, Dictionary<Type, Type> restrictions = null)
    {
        List<Component> managedComponents = projectSettings.GetManagedComponentsFor(settings.type);

        foreach (var member in settings.members)
        {
            MemberInfo memberInfo = settings.type.GetMember(member.Key.FirstCharToUpper()).FirstOrDefault();

            if (memberInfo != null)
            {
                var result = ConvertStringToObject(member.Value, memberInfo.GetUnderlyingType());

                foreach (Component managedComponent in managedComponents)
                {
                    if(restrictions == null || !restrictions.ContainsKey(settings.type) || restrictions[settings.type].IsInstanceOfType(managedComponent))
                    {
                        memberInfo.SetValue(managedComponent, result);

                        if (DefaultExclusions.ContainsKey(settings.type))
                        {
                            DefaultExclusions[settings.type].Add(member.Key.ToLower());
                        }
                        else
                        {
                            DefaultExclusions.Add(settings.type, new() { member.Key.ToLower() });
                        }
                    }
                }
            }
        }
    }

    public static void LoadVisionAgentPrefabIntoProjectSettings(Type type, IProjectSettings projectSettings)
    {
        if (type == null)
        {
            return;
        }

        projectSettings.VisionAgentType = type;
        projectSettings.VisionAgentPrefab = GetPrefabForNameSpace(type.FullName);
    }

    public static void BasicSettingsToProjectSettings(Dictionary<Type, ISettings> settings, IProjectSettings projectSettings)
    {
        Hyperparameters hyperparameters = (Hyperparameters)settings[typeof(Hyperparameters)];
        bool useDefault = hyperparameters.loadDefaultValuesForMissingProperties.GetValueOrDefault();

        hyperparameters.visualTaskQueueChoice.TryParseEnum(out VisualTaskQueueChoice visualTaskQueueChoice);
        projectSettings.VisualTaskQueueChoice = hyperparameters.visualTaskQueueChoice != null ? visualTaskQueueChoice : (useDefault ? default : projectSettings.VisualTaskQueueChoice);
        projectSettings.UseAttentionTimer = hyperparameters.useAttentionTimer ?? (useDefault ? default : projectSettings.UseAttentionTimer);
        projectSettings.UseVisibilityTimer = hyperparameters.useVisibilityTimer ?? (useDefault ? default : projectSettings.UseVisibilityTimer);

        projectSettings.TasksGameObjects = GetPrefabs(hyperparameters.tasks);
        projectSettings.VisionAgentChoice = GetVisonAgentChoice(hyperparameters);
        projectSettings.UseVisionAgentPerTask = hyperparameters.useVisionAgentPerTask.GetValueOrDefault();
        projectSettings.UseConstantAspectRatio = hyperparameters.useConstantAspectRatio.GetValueOrDefault();
        projectSettings.HeuristicModeForVisionAgent = hyperparameters.heuristicModeForVisionAgent ?? false; //If not specified, `ProjectSettings` uses its default logic to determine the `BehaviorType`. This applies only when `heuristicModeForVisionAgent` is set to `false`. 
    }

    public static void HyperparametersToProjectSettings(Dictionary<Type, ISettings> settings, IProjectSettings projectSettings)
    {
        Hyperparameters hyperparameters = (Hyperparameters)settings[typeof(Hyperparameters)];
        bool useDefault = hyperparameters.loadDefaultValuesForMissingProperties.GetValueOrDefault();
        PerformanceMeasurement performanceMeasurement = projectSettings.GetManagedComponentFor<PerformanceMeasurement>();
        SupervisorSettings supervisorSettings = ((SupervisorSettings)settings[typeof(SupervisorSettings)]);
        SupervisorAgent supervisorAgent = GetSupervisorAgent(projectSettings, supervisorSettings);
        supervisorAgent.TimeScale = hyperparameters.timeScale ?? (useDefault ? 1 : supervisorAgent.TimeScale);
        supervisorAgent.DifficultyIncrementInterval = 1;

        if (hyperparameters.tasks.Length > 1)
        {
            supervisorAgent.FocusActiveTask = hyperparameters.focusActiveTask ?? (useDefault ? default : supervisorAgent.FocusActiveTask);
            supervisorAgent.HideInactiveTasks = hyperparameters.hideInactiveTasks ?? (useDefault ? default : supervisorAgent.HideInactiveTasks);
        }

        performanceMeasurement.IsAbcSimulation = hyperparameters.abcSimulation ?? (useDefault ? default : performanceMeasurement.IsAbcSimulation);

        projectSettings.GetManagedComponentFor<BehaviorMeasurementBehavior>().SaveBehavioralData = hyperparameters.saveBehavioralData ?? (useDefault ? default : projectSettings.GetManagedComponentFor<BehaviorMeasurementBehavior>().SaveBehavioralData);

        AssignValuesToTasks(hyperparameters, projectSettings);
    }

    public static void SupervisorSettingsToProjectSettings(SupervisorSettings supervisorSettings, IProjectSettings projectSettings, ExperimentSettings experimentSettings = null)
    {
        //must be called separately, otherwise the SupervisorAgent (which is updated based on SupervisorChoice.Set) would not be updated according to the supervisorSettings.
        projectSettings.SupervisorChoice = GetSupervisorChoice(supervisorSettings);

        SupervisorAgent supervisorAgent = GetSupervisorAgent(projectSettings, supervisorSettings);

        projectSettings.Mode = supervisorAgent.Mode = GetSupervisorMode(supervisorSettings) ?? supervisorAgent.Mode;

        Assign(supervisorAgent, supervisorSettings, supervisorSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());

        if (projectSettings.SupervisorChoice == SupervisorChoice.SupervisorAgentRandom) ((SupervisorAgentRandom)supervisorAgent).DecisionRequestIntervalRangeInSeconds = supervisorSettings.decisionRequestIntervalRangeInSeconds ?? ((SupervisorAgentRandom)supervisorAgent).DecisionRequestIntervalRangeInSeconds;
    }

    public static void BalancingTaskSettingsToProjectSettings(BalancingTaskSettings balancingTaskSettings, IProjectSettings projectSettings)
    {
        List<Type> types = AppDomain.CurrentDomain
            .GetAssemblies()
            .SelectMany(a => a.GetTypes())
            .Where(t => t.Name == "BallAgent")
            .ToList();

        IBallAgent ballagent = (IBallAgent)projectSettings.GetManagedComponentFor(types.First(), types);
        Assign(ballagent, balancingTaskSettings, balancingTaskSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());

        ballagent.IsTerminatingTask = balancingTaskSettings.isTerminatingTask ?? true;
    }

    public static void Ball3DAgentHumanCognitionSettingsToProjectSettings(Ball3DAgentHumanCognitionSettings ball3DAgentHumanCognitionSettings, IProjectSettings projectSettings)
    {
        Ball3DAgentHumanCognition ball3DAgentHumanCognition = projectSettings.GetManagedComponentFor<Ball3DAgentHumanCognition>();
        Assign(ball3DAgentHumanCognition, ball3DAgentHumanCognitionSettings, ball3DAgentHumanCognitionSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());
    }

    public static void BehavioralDataCollectionSettingsToProjectSettings(BehavioralDataCollectionSettings behavioralDataCollectionSettings, IProjectSettings projectSettings, MeasurementSettings measurementSettings)
    {
        BehaviorMeasurementBehavior balancingTaskBehaviourMeasurement = projectSettings.GetManagedComponentFor<BehaviorMeasurementBehavior>();
        PerformanceMeasurement performanceMeasurement = projectSettings.GetManagedComponentFor<PerformanceMeasurement>();

        Assign(performanceMeasurement, behavioralDataCollectionSettings, behavioralDataCollectionSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());
        Assign(balancingTaskBehaviourMeasurement, behavioralDataCollectionSettings, behavioralDataCollectionSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());

        Ball3DAgentStateInformation ballStateInformation = (Ball3DAgentStateInformation)MeasurementSettings.Data[typeof(Ball3DAgentStateInformation)];

        Assign(ballStateInformation, behavioralDataCollectionSettings, behavioralDataCollectionSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());

        ballStateInformation.NumberOfAreaBinsPerDirection = behavioralDataCollectionSettings.numberOfAreaBins == null ? ballStateInformation.NumberOfAreaBinsPerDirection : Math.Sqrt(behavioralDataCollectionSettings.numberOfAreaBins.GetValueOrDefault()) % 1 == 0 ? ((int)Math.Sqrt(behavioralDataCollectionSettings.numberOfAreaBins.GetValueOrDefault())) : ((int)Math.Sqrt(behavioralDataCollectionSettings.numberOfAreaBins.GetValueOrDefault())) + 1;

        measurementSettings.WriteSettingsToDisk();
    }

    public static void PerformanceMeasurementSettingsToProjectSettings(PerformanceMeasurementSettings performanceMeasurementSettings, IProjectSettings projectSettings)
    {
        PerformanceMeasurement performanceMeasurement = projectSettings.GetManagedComponentFor<PerformanceMeasurement>();

        Assign(performanceMeasurement, performanceMeasurementSettings, performanceMeasurementSettings.loadDefaultValuesForMissingProperties.GetValueOrDefault());
        performanceMeasurement.FileNameForScores = performanceMeasurementSettings.fileNameForScores;
        performanceMeasurement.PlayerName = performanceMeasurementSettings.playerName;
    }

    public static void ExperimentSettingsToProjectSettings(ExperimentSettings experimentSettings, SupervisorSettings supervisorSettings, IProjectSettings projectSettings)
    {
        SupervisorAgent supervisorAgent = GetSupervisorAgent(projectSettings, supervisorSettings);
        projectSettings.GameMode = experimentSettings.gameMode.GetValueOrDefault();
        projectSettings.MultiScreen = experimentSettings.multiScreen.GetValueOrDefault();
        supervisorAgent.StartCountdownAt = experimentSettings.startCountdownAt ?? supervisorAgent.StartCountdownAt;
    }


    private static GameObject[] GetPrefabs(string[] names)
    {
        GameObject[] taskGameObjects = new GameObject[names.Length];

        for (int i = 0; i < names.Length; i++)
        {
            taskGameObjects[i] = Resources.Load<GameObject>(names[i]);
        }

        return taskGameObjects;
    }

    private static GameObject GetPrefabForNameSpace(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return null;

        var prefabs = Resources.LoadAll<GameObject>("");

        foreach (var prefab in prefabs)
        {
            var components = prefab.GetComponentsInChildren<MonoBehaviour>(true);

            foreach (var component in components)
            {
                if (component == null)
                    continue; // Missing script reference

                if (component.GetType().FullName == fullName)
                    return prefab;
            }
        }

        return null;
    }

    private static SupervisorAgent GetSupervisorAgent(IProjectSettings projectSettings, SupervisorSettings supervisorSettings)
    {
        string supervisorChoice = GetSupervisorChoice(supervisorSettings).ToString();

        Type type = Util.GetType(supervisorChoice);
        SupervisorAgent supervisorAgent;

        if (type == null)
        {
            supervisorAgent = supervisorSettings.randomSupervisor.GetValueOrDefault() ? projectSettings.GetManagedComponentFor<SupervisorAgentRandom>() : projectSettings.GetManagedComponentFor<SupervisorAgent>();
        }
        else
        {
            supervisorAgent = (SupervisorAgent)projectSettings.GetManagedComponentFor(type);
        }

        return supervisorAgent;
    }

    private static SupervisorChoice GetSupervisorChoice(SupervisorSettings supervisorSettings)
    {
        if (supervisorSettings.randomSupervisor.GetValueOrDefault())
        {
            return SupervisorChoice.SupervisorAgentRandom;
        }
        else if (supervisorSettings.supervisorChoice != null)
        {
            supervisorSettings.supervisorChoice.TryParseEnum(out SupervisorChoice supervisorChoice);
            return supervisorChoice;
        }
        else
        {
            return SupervisorChoice.SupervisorAgent;
        }
    }

    private static VisionAgentChoice GetVisonAgentChoice(Hyperparameters hyperparameters)
    {
        if (hyperparameters.visionAgentChoice != null)
        {
            hyperparameters.visionAgentChoice.TryParseEnum(out VisionAgentChoice visionAgentChoice);
            return visionAgentChoice;
        }
        else
        {
            return VisionAgentChoice.FocusAgent;
        }
    }

    private static Supervisor.Mode? GetSupervisorMode(SupervisorSettings supervisorSettings)
    {
        if (supervisorSettings.mode != null)
        {
            if (!supervisorSettings.mode.FirstCharToUpper().TryParseEnum(out Supervisor.Mode mode))
            {
                ("Supervisor." + supervisorSettings.mode.FirstCharToUpper()).TryParseEnum(out mode);
            }
            return mode;
        }

        return null;
    }

    private static void AssignValuesToTasks(Hyperparameters hyperparameters, IProjectSettings projectSettings)
    {
        foreach (ITask task in projectSettings.Tasks)
        {
            if (task.GetType().GetInterfaces().Contains(typeof(ICRTask)))
            {
                ((ICRTask)task).UseVisionAgent = hyperparameters.useFocusAgent ?? ((ICRTask)task).UseVisionAgent;
            }
            task.IsAutonomous = hyperparameters.autonomous ?? task.IsAutonomous;
        }
    }

    private static object ConvertStringToObject(string value, Type type)
    {
        var converter = TypeDescriptor.GetConverter(type);
        object result;

        try
        {
            return converter.ConvertFrom(null, CultureInfo.InvariantCulture, value);
        }
        catch (NotSupportedException)
        {
            if (IsScriptableObject(type))
            {
                return Resources.Load(value);
            }

            JsonSerializerSettings jsonSerializerSettings = new()
            {
                DefaultValueHandling = DefaultValueHandling.Populate,
                ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver
                {
                    NamingStrategy = new Newtonsoft.Json.Serialization.DefaultNamingStrategy()
                }
            };

            return JsonConvert.DeserializeObject(value, type, jsonSerializerSettings);
        }
    }

    private static bool IsScriptableObject(Type type)
    {
        return typeof(ScriptableObject).IsAssignableFrom(type) && !type.IsAbstract;
    }

    private static void Assign(object assignee, object assigner, bool loadDefaultValuesForMissingProperties = false)
    {
        const BindingFlags bindingFlags = BindingFlags.Public | BindingFlags.Instance;
        List<MemberInfo> assigneeMembers = assignee.GetType().GetMemberInfos(bindingFlags).ToList();

        foreach (MemberInfo assigneeMember in assigneeMembers)
        {
            MemberInfo assignerMember = assigner.GetType().GetMemberInfo(assigneeMember.Name.FirstCharToLower(), bindingFlags) ?? assigner.GetType().GetMemberInfo(assigneeMember.Name.FirstCharToUpper(), bindingFlags);

            if (assignerMember == null) continue;

            object value = assignerMember.GetValue(assigner);
            value ??= loadDefaultValuesForMissingProperties ? assigneeMember.GetDefaultValue() : assigneeMember.GetValue(assignee);

            if (!Equals(value, assigneeMember.GetDefaultValue()) || !DefaultExclusions.ContainsKey(assignee.GetType()) || !DefaultExclusions[assignee.GetType()].Contains(assigneeMember.Name.ToLower()))
            {
                assigneeMember.SetValue(assignee, value);
            }
        }
    }
}

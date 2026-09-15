using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.MLAgents;
using UnityEngine;

public class ConfigVersioning
{
    public static List<ISettings> UnifySettings(string json, Type type)
    {
        Type baseType = type.GetLowestBaseTypeInHierarchyOf(typeof(ISettings));

        JsonSerializerSettings jsonSerializerSettings = new()
        {
            DefaultValueHandling = DefaultValueHandling.Populate,
            ContractResolver = new Newtonsoft.Json.Serialization.DefaultContractResolver
            {
                NamingStrategy = new Newtonsoft.Json.Serialization.DefaultNamingStrategy()
            }
        };
        ISettings settings;

        try
        {
            settings = JsonConvert.DeserializeObject(json, baseType, jsonSerializerSettings) as ISettings;
        }
        catch (Exception)
        {
            Dictionary<string, string> members;

            try
            {
                members = JsonConvert.DeserializeObject<Dictionary<string, string>>(json);
            }
            catch (Exception)
            {
                members = FlattenJsonToStringDictionary(json);
            }
            
            settings = new JsonSettings(0, type, members);

            if (members.ContainsKey("decisionPeriod"))
            {
                settings = new JsonAgentSettings(0, type, members, int.Parse(members["decisionPeriod"]), typeof(Task));
            }

            return JsonSettingsToSettings((JsonSettings)settings);
        }

        switch (settings.version)
        {
            case 0:
                return V0ToCurrent(json, baseType);
            case 2:
                return new() { JsonConvert.DeserializeObject(json, type) as ISettings };
            default:
                throw new NotImplementedException(String.Format("Version {0} of type {1} not implemented.", settings.version, type));
        }
    }

    private static Dictionary<string, string> FlattenJsonToStringDictionary(string json)
    {
        var result = new Dictionary<string, string>();
        var jObject = JObject.Parse(json);

        foreach (var property in jObject.Properties())
        {
            result[property.Name] = property.Value.ToString();
        }

        return result;
    }

    private static List<ISettings> JsonSettingsToSettings(JsonSettings jsonSettings)
    {
        switch (jsonSettings.type)
        {
            case Type t when t == typeof(Supervisor.SupervisorAgent) || t.IsSubclassOf(typeof(Supervisor.SupervisorAgent)):
                return JsonSettingsToSupervisorSettings(jsonSettings);
            default:
                return new() { jsonSettings };
        }
    }

    private static List<ISettings> V0ToCurrent(string json, Type type)
    {
        switch (type)
        {
            case Type t when t == typeof(HyperparametersBase):
                return HyperparametersV0ToCurrent(json);
            case Type t when t == typeof(SupervisorSettingsBase):
                return SupervisorSettingsV0ToCurrent(json);
            case Type t when t == typeof(ExperimentSettingsBase):
                return ExperimentSettingsV0ToCurrent(json);
            case Type t when t == typeof(Ball3DAgentHumanCognitionSettings):
                return Ball3DAgentHumanCognitionSettingsV0ToCurrent(json);
            case Type t when t == typeof(BehavioralDataCollectionSettingsBase):
                return BehavioralDataCollectionSettingsV0ToCurrent(json);
            default:
                try
                {
                    return new() { JsonConvert.DeserializeObject(json, type) as ISettings };
                }
                catch (Exception e)
                {
                    Debug.Log(e);
                    throw new NotImplementedException(string.Format("V0 to current conversion not implemented for type {0}", type));
                }
        }
    }

    private static List<ISettings> SupervisorSettingsV0ToCurrent(string json)
    {
        SupervisorSettingsV0 supervisorSettingsV0 = JsonConvert.DeserializeObject<SupervisorSettingsV0>(json);

        SupervisorSettings supervisorSettings = SupervisorSettingsV0ToCurrent(supervisorSettingsV0);
        BalancingTaskSettings balancingTaskSettings = SupervisorSettingsV0ToBalancingTaskSettings(supervisorSettingsV0);

        return new() { supervisorSettings, balancingTaskSettings };
    }

    private static List<ISettings> ExperimentSettingsV0ToCurrent(string json)
    {
        ExperimentSettingsV0 experimentSettingsV0 = JsonConvert.DeserializeObject<ExperimentSettingsV0>(json);

        ExperimentSettings experimentSettings = ExperimentSettingsV0ToCurrent(experimentSettingsV0);
        SupervisorSettings supervisorSettings = ExperimentSettingsV0ToSupervisorSettings(experimentSettingsV0);

        return new() { experimentSettings, supervisorSettings };
    }

    private static List<ISettings> Ball3DAgentHumanCognitionSettingsV0ToCurrent(string json)
    {
        Ball3DAgentHumanCognitionSettingsV0 ball3DAgentHumanCognitionSettingsV0 = JsonConvert.DeserializeObject<Ball3DAgentHumanCognitionSettingsV0>(json);

        Ball3DAgentHumanCognitionSettings ball3DAgentHumanCognitionSettings = new Ball3DAgentHumanCognitionSettings(ball3DAgentHumanCognitionSettingsV0);
        Hyperparameters hyperparameters = new Hyperparameters()
        {
            useFocusAgent = ball3DAgentHumanCognitionSettingsV0.useFocusAgent
        };

        return new() { ball3DAgentHumanCognitionSettings, hyperparameters };
    }

    private static List<ISettings> BehavioralDataCollectionSettingsV0ToCurrent(string json)
    {
        BehavioralDataCollectionSettingsV0 behavioralDataCollectionSettingsV0 = JsonConvert.DeserializeObject<BehavioralDataCollectionSettingsV0>(json);

        BehavioralDataCollectionSettings behavioralDataCollectionSettings = new BehavioralDataCollectionSettings(behavioralDataCollectionSettingsV0);
        behavioralDataCollectionSettings.numberOfDistanceBins_ballPosition = behavioralDataCollectionSettingsV0.numberOfDistanceBins;
        behavioralDataCollectionSettings.numberOfBallVelocityBinsPerAxis = behavioralDataCollectionSettingsV0.numberOfBallVelocityBinsPerAxis_BehavioralData;
        behavioralDataCollectionSettings.numberOfAreaBins = behavioralDataCollectionSettingsV0.numberOfAreaBins_BehavioralData;

        return new() { behavioralDataCollectionSettings };
    }

    private static List<ISettings> HyperparametersV0ToCurrent(string json)
    {
        HyperparametersV0 hyperparametersV0 = JsonConvert.DeserializeObject<HyperparametersV0>(json);

        Hyperparameters hyperparameters = new Hyperparameters(hyperparametersV0);

        hyperparameters.taskModels = new Dictionary<string, string>();
        hyperparameters.tasks = new string[hyperparametersV0.numberOfPlatforms.GetValueOrDefault()];

        for (int i = 0; i < hyperparametersV0.numberOfPlatforms; i++)
        {
            hyperparameters.tasks[i] = hyperparametersV0.agentChoice;
        }

        if (!hyperparametersV0.trainBallAgent.GetValueOrDefault())
        {
            hyperparameters.taskModels["BallAgent"] = hyperparametersV0.ballAgentModelName;
        }

        hyperparameters.focusActiveTask = hyperparametersV0.focusActivePlatform;
        hyperparameters.hideInactiveTasks = hyperparametersV0.hideInactivePlatform;

        BalancingTaskSettings balancingTaskSettings = new BalancingTaskSettings()
        {
            resetPlatformToIdentity = hyperparametersV0.resetPlatformToIdentity,
            decisionPeriod = hyperparametersV0.decisionPeriod
        };

        return new() { hyperparameters, balancingTaskSettings };
    }

    private static SupervisorSettings SupervisorSettingsV0ToCurrent(SupervisorSettingsBase supervisorSettings)
    {
        return new SupervisorSettings(supervisorSettings);
    }

    private static ExperimentSettings ExperimentSettingsV0ToCurrent(ExperimentSettingsBase experimentSettings)
    {
        experimentSettings.gameMode = ((ExperimentSettingsV0)experimentSettings).gameMode == null ? ((ExperimentSettingsV0)experimentSettings).mode != null : ((ExperimentSettingsV0)experimentSettings).gameMode;

        return new ExperimentSettings(experimentSettings);
    }

    private static SupervisorSettings ExperimentSettingsV0ToSupervisorSettings(ExperimentSettingsV0 experimentSettingsV0)
    {
        switch (experimentSettingsV0.mode)
        {
            case "GameModeNoSupervisor":
                return new() { supervisorChoice = "No Support" };
            case "GameModeSupervisor":
                return new() { supervisorChoice = "SupervisorAgentCHI24", mode = "Force" };
            case "GameModeNotification":
                return new() { supervisorChoice = "SupervisorAgentCHI24", mode = "Notification" };
            default:
                return new() { supervisorChoice = null };
        }
    }

    private static BalancingTaskSettings SupervisorSettingsV0ToBalancingTaskSettings(SupervisorSettingsV0 supervisorSettingsV0)
    {
        BalancingTaskSettings balancingTaskSettings = new BalancingTaskSettings()
        {
            globalDrag = supervisorSettingsV0.globalDrag,
            useNegativeDragDifficulty = supervisorSettingsV0.useNegativeDragDifficulty,
            ballAgentDifficulty = supervisorSettingsV0.ballAgentDifficulty,
            ballAgentDifficultyDivisionFactor = supervisorSettingsV0.ballAgentDifficultyDivisionFactor,
            ballStartingRadius = supervisorSettingsV0.ballStartingRadius,
            resetSpeed = supervisorSettingsV0.resetSpeed,
            resetPlatformToIdentity = true,
            isTerminatingTask = true
        };

        return balancingTaskSettings;
    }

    /// <summary>
    /// Allows to define the supervisorChoice based on jsonSettings.type.Name.
    /// </summary>
    /// <param name="jsonSettings"></param>
    /// <returns></returns>
    private static List<ISettings> JsonSettingsToSupervisorSettings(JsonSettings jsonSettings)
    {
        SupervisorSettings supervisorSettings = new SupervisorSettings();
        supervisorSettings.vectorObservationSize = jsonSettings.members.ContainsKey("vectorObservationSize") ? int.Parse(jsonSettings.members["vectorObservationSize"]) : null;
        supervisorSettings.randomSupervisor = jsonSettings.type == typeof(Supervisor.SupervisorAgentRandom);
        supervisorSettings.advanceNoticeInSeconds = jsonSettings.members.ContainsKey("advanceNoticeInSeconds") ? float.Parse(jsonSettings.members["advanceNoticeInSeconds"]) : null;
        supervisorSettings.decisionRequestIntervalInSeconds = jsonSettings.members.ContainsKey("decisionRequestIntervalInSeconds") ? float.Parse(jsonSettings.members["decisionRequestIntervalInSeconds"]) : null;
        supervisorSettings.decisionRequestIntervalRangeInSeconds = jsonSettings.members.ContainsKey("decisionRequestIntervalRangeInSeconds") ? float.Parse(jsonSettings.members["decisionRequestIntervalRangeInSeconds"]) : null;
        supervisorSettings.mode = jsonSettings.members.ContainsKey("mode") ? jsonSettings.members["mode"] : null;
        supervisorSettings.decisionPeriod = jsonSettings.members.ContainsKey("decisionPeriod") ? int.Parse(jsonSettings.members["decisionPeriod"]) : null;
        supervisorSettings.difficultyIncrementInterval = jsonSettings.members.ContainsKey("difficultyIncrementInterval") ? int.Parse(jsonSettings.members["difficultyIncrementInterval"]) : null;
        supervisorSettings.setConstantDecisionRequestInterval = jsonSettings.members.ContainsKey("setConstantDecisionRequestInterval") ? bool.Parse(jsonSettings.members["setConstantDecisionRequestInterval"]) : null;
        supervisorSettings.advanceNoticeInSeconds = jsonSettings.members.ContainsKey("advanceNoticeInSeconds") ? float.Parse(jsonSettings.members["advanceNoticeInSeconds"]) : null;
        supervisorSettings.supervisorChoice = jsonSettings.type.Name;

        return new() { supervisorSettings, jsonSettings };
    }
}

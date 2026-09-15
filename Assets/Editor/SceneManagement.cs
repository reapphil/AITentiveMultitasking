using Supervisor;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.MLAgents;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneManagement
{
    public static IProjectSettings ProjectSettings { get; set; }


    public static string BackUpScene()
    {
        string backupPath = Path.Combine(UnityEngine.Application.dataPath, "Scenes", "SupervisorML_Backup.unity");

        File.Copy(Path.Combine(UnityEngine.Application.dataPath, "Scenes", "SupervisorML.unity"), backupPath, true);

        return backupPath;
    }

    public static void RestoreScene(string scenePath)
    {
        string path = Path.Combine("Assets", "Scenes", "SupervisorML.unity");
        var backupScene = EditorSceneManager.OpenScene(scenePath);
        EditorSceneManager.SaveScene(backupScene, path);
        EditorSceneManager.CloseScene(backupScene, true);
    }

    public static Scene GetScene()
    {
        return EditorSceneManager.OpenScene(Path.Combine(UnityEngine.Application.dataPath, "Scenes", "SupervisorML.unity"));
    }

    //NOTE: Not valid combinations (e.g. NumberOfTimeBins > 1 and supervisor is not random agent) are corrected in the projectSettings class and therefore, must not be considered here.
    public static string ConfigSceneWithBackUp(Dictionary<Type, ISettings> settings)
    {
        string backupPath = BackUpScene();
        var currentScene = EditorSceneManager.OpenScene(Path.Combine("Assets", "Scenes", "SupervisorML.unity"));

        ProjectSettings = global::ProjectManager.ProjectSettings;

        ConfigScene(settings);

        EditorSceneManager.SaveScene(currentScene);
        EditorSceneManager.CloseScene(currentScene, true);

        return backupPath;
    }

    public static void ConfigScene(Dictionary<Type, ISettings> settings)
    {
        ProjectSettings.GameMode = false;

        AssignProjectSettings(settings);

        LoadModelsInProjectSettings(settings);

        ProjectManager.EnableComponents();
        ProjectSettings.UpdateSettings(true);

        PersistProgrammaticChanges(ProjectSettings);
    }

    public static void ConfigIsRawDataCollected(bool isRawDataCollected)
    {
        var currentScene = EditorSceneManager.OpenScene(Path.Combine("Assets", "Scenes", "SupervisorML.unity"));
        ProjectSettings = global::ProjectManager.ProjectSettings;

        ProjectSettings.GetManagedComponentFor<BehaviorMeasurementBehavior>().IsRawDataCollected = isRawDataCollected;

        ProjectSettings.UpdateSettings(true);

        PersistProgrammaticChanges(ProjectSettings);

        EditorSceneManager.SaveScene(currentScene);
        EditorSceneManager.CloseScene(currentScene, true);
    }


    private static void AssignProjectSettings(Dictionary<Type, ISettings> settings)
    {
        ProjectSettingsMapper.DefaultExclusions = new();
        ProjectSettingsMapper.LoadVisionAgentPrefabIntoProjectSettings(GetNameSpaceForVisionAgent(settings), ProjectSettings);
        AssignBasicSettings(settings);
        AssignJsonSettingsToProjectSettings(settings); //direct after basic settings, so possible default values can be overwritten afterwards
        AssignExperimentSettingsToProjectSettings(settings);
        AssignHyperparametersToProjectSettings(settings);
        AssignPerformanceMeasurementSettingsToProjectSettings(settings);
        AssignSupervisorSettingsToProjectSettings(settings);
        AssignBehavioralDataCollectionSettingsToProjectSettings(settings);
        AssignBall3DAgentHumanCognitionSettingsToProjectSettings(settings);
        AssignBalancingTaskSettingsToProjectSettings(settings);
        ProjectSettingsMapper.DefaultExclusions.Clear();
    }

    private static Type GetNameSpaceForVisionAgent(Dictionary<Type, ISettings> settings)
    {
        foreach (var type in settings.Keys)
        {
            for (var baseType = type; baseType != null; baseType = baseType.BaseType)
            {
                if (baseType.Name == "VisionAgent" || (baseType.Name == "Agent" && type.Name == "FocusAgent"))
                {
                    return type;
                } 
            }
        }

        return null;
    }

    private static void AssignHyperparametersToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        Hyperparameters hyperparameters = settings[typeof(Hyperparameters)] as Hyperparameters;
        if (!Util.HasDefaultValuesForFields(hyperparameters)) { ProjectSettingsMapper.HyperparametersToProjectSettings(settings, ProjectSettings); }
    }

    private static void AssignBasicSettings(Dictionary<Type, ISettings> settings)
    {
        Hyperparameters hyperparameters = settings[typeof(Hyperparameters)] as Hyperparameters;
        if (!Util.HasDefaultValuesForFields(hyperparameters)) { ProjectSettingsMapper.BasicSettingsToProjectSettings(settings, ProjectSettings); }
    }

    private static void AssignJsonSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        Dictionary<Type, Type> restrictions = GetRestrictions(settings);

        foreach (var kvp in settings)
        {
            if (!kvp.Key.GetInterfaces().Contains(typeof(ISettings)))
            {
                JsonSettings jsonSettings = kvp.Value as JsonSettings;
                ProjectSettingsMapper.JsonSettingsToProjectSettings(jsonSettings, ProjectSettings, restrictions);
            }
        }
    }

    private static Dictionary<Type, Type> GetRestrictions(Dictionary<Type, ISettings> settings)
    {
        Dictionary<Type, Type> result = new();

        if (settings.ContainsKey(typeof(SupervisorSettings)))
        {
            Type type = Util.GetType(((SupervisorSettings)settings[typeof(SupervisorSettings)]).supervisorChoice);

            if(type != null)
            {
                result[typeof(SupervisorAgent)] = type;
                result[typeof(SupervisorAgent)] = ((SupervisorSettings)settings[typeof(SupervisorSettings)]).randomSupervisor.GetValueOrDefault() ? typeof(SupervisorAgentRandom) : result[typeof(SupervisorAgent)];
            }
        }

        return result;
    }

    private static void AssignExperimentSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        if (settings.ContainsKey(typeof(ExperimentSettings)) && settings.ContainsKey(typeof(SupervisorSettings)))
        {
            ExperimentSettings experimentSettings = settings[typeof(ExperimentSettings)] as ExperimentSettings;
            SupervisorSettings supervisorSettings = settings[typeof(SupervisorSettings)] as SupervisorSettings;

            ProjectSettingsMapper.ExperimentSettingsToProjectSettings(experimentSettings, supervisorSettings, ProjectSettings);
        }
    }

    private static void AssignPerformanceMeasurementSettingsToProjectSettings(IDictionary<Type, ISettings> settings)
    {
        if (settings.ContainsKey(typeof(PerformanceMeasurementSettings)))
        {
            PerformanceMeasurementSettings performanceMeasurementSettings = settings[typeof(PerformanceMeasurementSettings)] as PerformanceMeasurementSettings;
            if (!Util.HasDefaultValuesForFields(performanceMeasurementSettings)) { ProjectSettingsMapper.PerformanceMeasurementSettingsToProjectSettings(performanceMeasurementSettings, ProjectSettings); }
        }
    }

    private static void AssignSupervisorSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        if (settings.ContainsKey(typeof(SupervisorSettings)))
        {
            SupervisorSettings supervisorSettings = settings[typeof(SupervisorSettings)] as SupervisorSettings;
            ExperimentSettings experimentSettings = settings.ContainsKey(typeof(ExperimentSettings)) ? settings[typeof(ExperimentSettings)] as ExperimentSettings : null;
            if (!Util.HasDefaultValuesForFields(supervisorSettings)) { ProjectSettingsMapper.SupervisorSettingsToProjectSettings(supervisorSettings, ProjectSettings, experimentSettings); }
        }
    }

    private static void AssignBehavioralDataCollectionSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        if (settings.ContainsKey(typeof(BehavioralDataCollectionSettings)))
        {
            MeasurementSettings measurementSettings = ProjectSettings.MeasurementSettings;
            BehavioralDataCollectionSettings behavioralDataCollectionSettings = settings[typeof(BehavioralDataCollectionSettings)] as BehavioralDataCollectionSettings;
            if (!Util.HasDefaultValuesForFields(behavioralDataCollectionSettings)) { ProjectSettingsMapper.BehavioralDataCollectionSettingsToProjectSettings(behavioralDataCollectionSettings, ProjectSettings, measurementSettings); }
        }
    }

    private static void AssignBall3DAgentHumanCognitionSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        Hyperparameters hyperparameters = settings[typeof(Hyperparameters)] as Hyperparameters;

        if (settings.ContainsKey(typeof(Ball3DAgentHumanCognitionSettings)))
        {
            Ball3DAgentHumanCognitionSettings ball3DAgentHumanCognitionSettings = settings[typeof(Ball3DAgentHumanCognitionSettings)] as Ball3DAgentHumanCognitionSettings;
            if (hyperparameters.tasks.Contains("Ball3DAgentHumanCognition") || hyperparameters.tasks.Contains("Ball3DAgentHumanCognitionSingleProbabilityDistribution") && !Util.HasDefaultValuesForFields(ball3DAgentHumanCognitionSettings))
            {
                ProjectSettingsMapper.Ball3DAgentHumanCognitionSettingsToProjectSettings(ball3DAgentHumanCognitionSettings, ProjectSettings);
            }
        }
    }

    private static void AssignBalancingTaskSettingsToProjectSettings(Dictionary<Type, ISettings> settings)
    {
        if (settings.ContainsKey(typeof(BalancingTaskSettings)))
        {
            BalancingTaskSettings balancingTaskSettings = settings[typeof(BalancingTaskSettings)] as BalancingTaskSettings;
            if (!Util.HasDefaultValuesForFields(balancingTaskSettings)) { ProjectSettingsMapper.BalancingTaskSettingsToProjectSettings(balancingTaskSettings, ProjectSettings); }
        }
    }

    private static void LoadModelsInProjectSettings(Dictionary<Type, ISettings> settings)
    {
        SupervisorSettings supervisorSettings = null;

        if (settings.ContainsKey(typeof(SupervisorSettings)))
        {
            supervisorSettings = settings[typeof(SupervisorSettings)] as SupervisorSettings;
        }

        Hyperparameters hyperparameters = settings[typeof(Hyperparameters)] as Hyperparameters;
        Dictionary<string, string> models = hyperparameters.taskModels != null ? hyperparameters.taskModels : new();

        if (supervisorSettings == null || supervisorSettings.randomSupervisor.GetValueOrDefault() || hyperparameters.autonomous.GetValueOrDefault())
        {
            string dummyModel = "AUI.asset";
            models[typeof(Supervisor.SupervisorAgent).FullName] = dummyModel;
        }
        else if (hyperparameters.supervisorModelName != null && hyperparameters.supervisorModelName != "")
        {
            models[typeof(Supervisor.SupervisorAgent).FullName] = hyperparameters.supervisorModelName;
        }

        if (hyperparameters.useFocusAgent.GetValueOrDefault())
        {
            models[typeof(FocusAgent).Name] = hyperparameters.focusAgentModelName;
        }

        AddModelsToProjectsettings(models);
    }

    private static void AddModelsToProjectsettings(Dictionary<string, string> models)
    {
        ProjectSettings.AITentiveModels = new();

        foreach (var kvp in models)
        {
            if (kvp.Value != null && kvp.Value != "")
            {
                ProjectSettings.AITentiveModels = ProjectSettings.AITentiveModels.Concat(GetTaskModels(Path.Combine("Assets", "Models", kvp.Value), Util.GetType(kvp.Key))).ToList();
            }
        }
    }

    private static List<AITentiveModel> GetTaskModels(string path, Type type)
    {
        List<AITentiveModel> taskModels = new();

        if (File.GetAttributes(@path).HasFlag(FileAttributes.Directory))
        {
            var d = new DirectoryInfo(@path);
            foreach (FileInfo fi in d.GetFiles("*", SearchOption.AllDirectories))
            {
                AITentiveModel taskModel = GetTaskModel(fi.FullName.Substring(fi.FullName.IndexOf("Assets")));

                if (taskModel != null && taskModel.GetType() == type)
                {
                    taskModels.Add(taskModel);
                }
            }
        }
        else
        {
            if (Path.GetExtension(path) != ".asset")
            {
                Debug.LogWarning(string.Format("The file {0} is not a valid model file. Try to change it to .asset.", path));
                path = Path.ChangeExtension(path, ".asset");
            }

            taskModels.Add(GetTaskModel(path));
        }

        return taskModels;
    }

    private static AITentiveModel GetTaskModel(string path)
    {
        AITentiveModel taskModel = (AITentiveModel)AssetDatabase.LoadAssetAtPath(path, typeof(AITentiveModel));

        if (taskModel != null)
        {
            if (taskModel.Model == null)
            {
                Debug.LogError(string.Format("The AITentiveModel {0} does not contain a model.", path));
            }
            else if (taskModel.Type == null)
            {
                Debug.LogError(string.Format("The AITentiveModel {0} does not contain a type.", path));
            }
        }

        return taskModel;
    }

    //Unity does not realize that the object has been changed and does not properly re-serialize it. When an object is edited in the editor, the object
    //instance is not actually edited, but the serialized data instead. When objects are directly changed, Unity might just discard it and use its
    //old serialized data. Calling EditorUtility.SetDirty on the object let Unity know it was changed. Alternatively, the SerializedObject API could
    //be used to edit the object, which is what the inspector is using. This is in this case problematic since BehaviorParameters use getter and
    //setters for its fields which cannot be serialized.
    private static void PersistProgrammaticChanges(IProjectSettings projectSettings)
    {
        Agent[] agents = projectSettings.Agents;
        Supervisor.SupervisorAgent supervisorAgent2 = projectSettings.SupervisorAgent;

        for (int i = 0; i < agents.Length; i++)
        {
            EditorUtility.SetDirty(agents[i]);
            EditorUtility.SetDirty(agents[i].GetComponent<Unity.MLAgents.Policies.BehaviorParameters>());
        }

        if (supervisorAgent2 != null)
        {
            EditorUtility.SetDirty(supervisorAgent2);
        }
    }
}

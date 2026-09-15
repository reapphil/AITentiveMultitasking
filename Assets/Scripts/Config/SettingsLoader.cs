using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Supervisor;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;


public static class SettingsLoader
{
    public static Dictionary<Type, ISettings> LoadSettings(string path)
    {
        StreamReader reader = new StreamReader(path);
        string json = reader.ReadToEnd();
        reader.Close();

        var settingsDict = JsonConvert.DeserializeObject<Dictionary<string, JObject>>(json);
        var resultDict = new Dictionary<Type, ISettings>(new TypeEqualityComparer());

        if (settingsDict == null)
        {
            return resultDict;
        }

        foreach (var kvp in settingsDict)
        {
            string typeString = string.Join(".", kvp.Key.Split('.').Select(x => x.FirstCharToUpper()));
            Type type = Util.GetType(typeString);
            List<ISettings> settings = null;

            try
            {
                settings = ConfigVersioning.UnifySettings(kvp.Value.ToString(), type);
            }
            catch (NullReferenceException)
            {
                Debug.LogError($"Could not find Type {typeString}.");
                throw;
            }

            foreach (ISettings setting in settings)
            {
                if (setting.GetType().IsSubclassOf((typeof(JsonSettings))) || setting.GetType() == typeof(JsonSettings))
                {
                    resultDict[((JsonSettings)setting).type] = setting;
                }
                else if (resultDict.ContainsKey(setting.GetType()))
                {
                    resultDict[setting.GetType()] = MergeSettings(resultDict[setting.GetType()], setting);
                }
                else
                {
                    resultDict.Add(setting.GetType(), setting);
                }
            }
        }

        SetDefaultValuesForOverlappingSettings(resultDict);

        return resultDict;
    }

    public static void SaveSettings(Dictionary<Type, ISettings> settings, string path)
    {
        string json = JsonConvert.SerializeObject(settings, Formatting.Indented, new JsonSerializerSettings
        {
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore
        });

        StreamWriter writer = new StreamWriter(path);
        writer.Write(json);
        writer.Close();
    }


    private static ISettings MergeSettings(ISettings settings1, ISettings settings2)
    {
        Type type = settings1.GetType();

        const BindingFlags bindingFlags = BindingFlags.Public | BindingFlags.Instance;
        MemberInfo[] members = type.GetMemberInfos(bindingFlags);

        foreach (MemberInfo memberInfo in members)
        {
            object value2 = memberInfo.GetValue(settings2);
            object value1 = memberInfo.GetValue(settings1);
            bool value1IsDefault = value1 == null || value1.Equals(Util.GetDefault(value1.GetType()));
            bool value2IsDefault = value2 == null || value2.Equals(Util.GetDefault(value2.GetType()));

            if (value1IsDefault && !value2IsDefault || value1 == null)
            {
                memberInfo.SetValue(settings1, value2);
            }
        }

        return settings1;
    }

    private static void SetDefaultValuesForOverlappingSettings(Dictionary<Type, ISettings> resultDict)
    {
        CreateMissingDefaultSettings<SupervisorSettings, SupervisorAgent>(resultDict);
        CreateMissingDefaultSettings<PerformanceMeasurementSettings, PerformanceMeasurement>(resultDict);
        CreateMissingDefaultSettings<BehavioralDataCollectionSettings, BehaviorMeasurementBehavior>(resultDict);
        CreateMissingDefaultSettings<Ball3DAgentHumanCognitionSettings, BallAgent>(resultDict);
        CreateMissingDefaultSettings<BalancingTaskSettings, BallAgent>(resultDict);
    }

    /// <summary>
    /// Completes the settings of type <typeparamref name="T1"/> with missing properties from the
    /// corresponding settings of type <typeparamref name="T2"/> for the same component.
    /// Missing properties are initialized with their default values when
    /// <c>loadDefaultValuesForMissingProperties</c> is enabled for <typeparamref name="T1"/>.
    /// </summary>
    /// <typeparam name="T1">The settings type that may contain missing properties.</typeparam>
    /// <typeparam name="T2">The corresponding settings type for the same component used to determine missing properties.</typeparam>
    /// <param name="resultDict">The dictionary containing the loaded settings.</param>
    private static void CreateMissingDefaultSettings<T1, T2>(Dictionary<Type, ISettings> resultDict) where T2 : Component
    {
        if (!resultDict.ContainsKey(typeof(T1)) || !resultDict[typeof(T1)].loadDefaultValuesForMissingProperties.GetValueOrDefault())
        {
            return;
        }

        List<FieldInfo> fields = AttributeUtil.GetAttributeFieldsForProject<ProjectAssignAttribute, T2>().Select(x => x.Item2).ToList();

        Dictionary<string, string> fieldDefaults = fields.ToDictionary(
            field => field.GetFieldName(),
            field => field.FieldType.IsValueType
                ? Activator.CreateInstance(field.FieldType).ToString()
                : string.Empty);

        if (resultDict.ContainsKey(typeof(T2)))
        {
            Dictionary<string, string> mergedDict = new();
            JsonSettings settings = (JsonSettings)resultDict[typeof(T2)];

            foreach (KeyValuePair<string, string> kvp in fieldDefaults)
            {
                KeyValuePair<string, string> member = settings.members.FirstOrDefault(x => string.Equals(x.Key, kvp.Key, StringComparison.OrdinalIgnoreCase));

                if (member.Key == null)
                {
                    mergedDict[kvp.Key] = fieldDefaults[kvp.Key];
                }
                else
                {
                    mergedDict[kvp.Key] = member.Value;
                }
            }

            resultDict[typeof(T2)] = new JsonSettings(0, typeof(T2), mergedDict); 
        }
        else
        {
            resultDict[typeof(T2)] = new JsonSettings(0, typeof(T2), fieldDefaults);
        }
    }
}


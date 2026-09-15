using Newtonsoft.Json;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public class LogToFile : MonoBehaviour
{
    public static void Log(string logString, string stackTrace, LogType type)
    {
        try
        {
            string workingDirectory = Application.dataPath;
            workingDirectory = workingDirectory.Replace("Assets", ".");
            string filename = Path.Combine(workingDirectory, "Logs", "LogFile.txt");

            TextWriter tw = new StreamWriter(filename, true);

            tw.WriteLine("[" + System.DateTime.Now + "]" + logString);
            tw.WriteLine(stackTrace);

            tw.Close();

            if (type == LogType.Exception || type == LogType.Error)
            {
                Core.Exit();
            }
        }
        catch (IOException){}
    }

    public static void LogPropertiesFieldsOfObject(object obj)
    {
        const BindingFlags bindingFlags =
            BindingFlags.Instance |
            BindingFlags.Public |
            BindingFlags.NonPublic |
            BindingFlags.Static;

        var str = new StringBuilder(
            $"\nComponent {obj.GetType()} has the following parameters:\n");

        AppendPropertiesFields(obj, bindingFlags, str, 1);

        Debug.Log(str.ToString());
    }

    private static void AppendPropertiesFields(object obj, BindingFlags bindingFlags, StringBuilder str, int indentation)
    {
        MemberInfo[] members = obj.GetType().GetMemberInfos(bindingFlags);
        string indent = new string('\t', indentation);

        foreach (var member in members)
        {
            try
            {
                Type memberType = member.GetUnderlyingType();

                if (memberType != typeof(char))
                {
                    var value = member.GetValue(obj);

                    if (value is IEnumerable enumerable &&
                        value is not string &&
                        enumerable.Cast<object>().Count() < 4)
                    {
                        var items = enumerable.Cast<object>().Select(x => x?.ToString());
                        str.AppendLine($"{indent}{member.Name} = [{string.Join(", ", items)}]");
                    }
                    else
                    {
                        str.AppendLine($"{indent}{member.Name} = {value}");
                    }

                    if (memberType.IsDefined(typeof(SerializableAttribute), false) &&
                        memberType.IsDefined(typeof(JsonObjectAttribute), false))
                    {
                        AppendPropertiesFields(value, bindingFlags, str, indentation + 1);
                    }
                }
            }
            catch (Exception e)
            {
                var inner = e.InnerException;

                if (inner is not NotImplementedException &&
                    inner is not NotSupportedException)
                {
                    Debug.LogWarning(
                        $"{obj}, {member.Name}: {inner?.Message ?? e.Message}");
                }
            }
        }
    }

    //Prefix must contain placeholder for index {0} and value {1}
    public static void LogArray<T>(T[] array, string prefix = "")
    {
        string arrayString = "";

        if (prefix == "")
        {
            for (int i = 0; i < array.Length; i++)
            {
                arrayString = arrayString + string.Format("{0} ", array[i]);
            }
        }
        else
        {
            for (int i = 0; i < array.Length; i++)
            {
                arrayString = arrayString + string.Format(prefix, i, array[i]);
            }
        }

        Debug.Log(arrayString);
    }


    private void OnEnable()
    {
        Application.logMessageReceived += Log;
    }

    private void OnDisable()
    {
        Application.logMessageReceived -= Log;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class AttributeUtil
{
    public static List<(Component, FieldInfo)> GetAttributeFieldsForProject<T1, T2>() 
        where T1 : Attribute
        where T2 : Component
    {
        List<Component> components = GameObject.FindObjectsByType<T2>(FindObjectsSortMode.None).Cast<Component>().ToList();

        return AttributeUtil.GetAttributeFieldsFor<T1>(components);
    }

    public static List<(Component, FieldInfo)> GetAttributeFieldsForProject<T>() where T : Attribute
    {
        List<GameObject> allObjects = GameObject.FindObjectsByType<GameObject>(FindObjectsSortMode.None).ToList();

        return AttributeUtil.GetAttributeFieldsFor<T>(allObjects);
    }


    public static List<(Component, FieldInfo)> GetAttributeFieldsFor<T>(List<GameObject> allObjects) where T : Attribute
    {
        List<(Component, FieldInfo)> projectAssignFields = new();

        foreach (GameObject go in allObjects)
        {
            foreach (Component component in go.GetComponents(typeof(Component)))
            {
                projectAssignFields = GetAttributeFieldsFor<T>(component, projectAssignFields);
            }
        }

        return projectAssignFields;
    }

    public static List<(Component, FieldInfo)> GetAttributeFieldsFor<T>(List<Component> components) where T : Attribute
    {
        List<(Component, FieldInfo)> projectAssignFields = new();

        foreach (Component component in components)
        {
            projectAssignFields = AttributeUtil.GetAttributeFieldsFor<T>(component, projectAssignFields);
        }

        return projectAssignFields;
    }

    public static List<(Component, FieldInfo)> GetAttributeFieldsFor<T>(Component component, List<(Component, FieldInfo)> fieldsWithAttribute = null) where T : Attribute
    {
        if (fieldsWithAttribute == null)
        {
            fieldsWithAttribute = new();
        }

        BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        List<Type> types = new();
        Behaviour behaviour = component as Behaviour;

        if (component != null && behaviour != null && behaviour.enabled && behaviour.gameObject.activeSelf)
        {
            types = component.GetType().GetParentTypes().ToList();
            types.Add(component.GetType());
        }

        foreach (Type t in types)
        {
            foreach (var field in t.GetFields(flags))
            {
                if (Attribute.IsDefined(field, typeof(T)))
                {
                    //The following if condition prevents that the same field of the same type is added multiple times to the list
                    if (!fieldsWithAttribute.ConvertAll(x => (x.Item1.GetType().GetLowestBaseTypeInHierarchyOf(typeof(Task)), x.Item2)).ToList().Contains((component.GetType().GetLowestBaseTypeInHierarchyOf(typeof(Task)), field)))
                    {
                        fieldsWithAttribute.Add((component, field));
                    }
                }
            }
        }

        return fieldsWithAttribute;
    }
}

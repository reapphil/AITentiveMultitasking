#if UNITY_EDITOR

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Unity Editor tool for migrating copied/snapshotted prefab trees to a namespaced
/// set of MonoBehaviour scripts while preserving serialized data and references.
///
/// For every selected prefab asset, the tool:
///
/// 1. Determines the nearest containing "Resources" folder and treats it as a strict
///    write boundary. No prefab asset outside that folder is saved or recursively
///    modified.
///
/// 2. Remaps nested prefab instances that still point outside the local Resources
///    folder to the corresponding copied prefab inside the local Resources folder.
///    It first tries the same path relative to "Resources"; if that does not exist,
///    it requires exactly one prefab with the same filename.
///
/// 3. Scans serialized object-reference fields on components owned directly by the
///    prefab. If such a field references a prefab asset outside the local Resources
///    folder (for example RoadManager.RoadPrefab), it is replaced with the
///    corresponding prefab inside the local Resources folder.
///
/// 4. Recursively processes all local prefab dependencies discovered through either
///    nested prefab instances or serialized prefab-asset fields.
///
/// 5. Replaces directly-owned MonoBehaviour components with matching namespaced
///    types. Examples:
///        DrivingAgent -> AutoUI26.DrivingAgent
///        Utils.Helper -> AutoUI26.Utils.Helper
///
/// 6. Before changing m_Script, caches serialized component references and the sizes
///    of Lists/arrays containing them. After all script swaps are complete, list/array
///    sizes are restored first and then their component references are reconnected.
///
/// 7. Preserves references from parent-prefab components to replaceable components
///    inside local nested prefab instances by caching stable hierarchy/component
///    addresses before recursive processing and restoring them afterwards.
///
/// Preview performs discovery and reports intended changes without saving.
/// Always inspect Preview before using Replace on a new snapshot.
/// </summary>
public sealed class ComponentNamespaceReplacer : EditorWindow
{
    private string namespacePrefix = "AutoUI26";
    private bool includeChildren = true;
    private bool remapPrefabReferences = true;

    private Vector2 scrollPosition;
    private string report = "";

    [MenuItem("Tools/Component Namespace Replacer")]
    private static void Open()
    {
        GetWindow<ComponentNamespaceReplacer>("Namespace Replacer");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField(
            "Component Namespace Replacer",
            EditorStyles.boldLabel);

        EditorGUILayout.Space();

        namespacePrefix = EditorGUILayout.TextField(
            new GUIContent(
                "Namespace Prefix",
                "Example: AutoUI26. DrivingAgent becomes AutoUI26.DrivingAgent."),
            namespacePrefix);

        includeChildren = EditorGUILayout.Toggle(
            new GUIContent(
                "Include Children",
                "Process components below the selected prefab root."),
            includeChildren);

        remapPrefabReferences = EditorGUILayout.Toggle(
            new GUIContent(
                "Remap Prefab References",
                "Remap both nested prefab instances and serialized prefab-asset fields that point outside the local Resources folder."),
            remapPrefabReferences);

        EditorGUILayout.Space();

        EditorGUILayout.HelpBox(
            "SAFETY RULE\n\n" +
            "The selected prefab's containing Resources folder is the strict write boundary. " +
            "The tool will not save or recursively modify prefab assets outside that folder.",
            MessageType.Info);

        if (remapPrefabReferences)
        {
            EditorGUILayout.HelpBox(
                "Preview first. Every remap should point FROM an original/external Resources tree TO the selected snapshot's Resources tree.",
                MessageType.Warning);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Preview", GUILayout.Height(28)))
                Run(false);

            GUI.enabled = IsValidNamespace(namespacePrefix);

            if (GUILayout.Button("Replace", GUILayout.Height(28)))
                Run(true);

            GUI.enabled = true;
        }

        if (!IsValidNamespace(namespacePrefix))
        {
            EditorGUILayout.HelpBox(
                "Enter a valid C# namespace.",
                MessageType.Warning);
        }

        EditorGUILayout.Space();

        if (!string.IsNullOrEmpty(report))
        {
            EditorGUILayout.LabelField("Report", EditorStyles.boldLabel);
            scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
            EditorGUILayout.TextArea(report, GUILayout.ExpandHeight(true));
            EditorGUILayout.EndScrollView();
        }
    }

    private void Run(bool applyChanges)
    {
        string prefix = namespacePrefix.Trim().TrimEnd('.');

        if (!IsValidNamespace(prefix))
        {
            report = "Invalid namespace.";
            return;
        }

        GameObject[] selection = Selection.gameObjects;

        if (selection == null || selection.Length == 0)
        {
            report =
                "Nothing selected. Select one or more prefab assets in the Project window.";
            return;
        }

        TypeLookup typeLookup = BuildTypeLookup();
        Dictionary<Type, MonoScript> scriptLookup = BuildMonoScriptLookup();

        var lines = new List<string>();
        var stats = new Stats();

        var processedPrefabPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (GameObject selected in selection)
        {
            if (selected == null)
                continue;

            string assetPath =
                NormalizeAssetPath(AssetDatabase.GetAssetPath(selected));

            bool isPrefabAsset =
                !string.IsNullOrEmpty(assetPath) &&
                PrefabUtility.GetPrefabAssetType(selected) !=
                    PrefabAssetType.NotAPrefab;

            if (!isPrefabAsset)
            {
                lines.Add(
                    $"SKIP SELECTION '{selected.name}': select a prefab asset in the Project window.");
                continue;
            }

            string resourcesRoot = GetResourcesRoot(assetPath);

            if (string.IsNullOrEmpty(resourcesRoot))
            {
                stats.NoResourcesRoot++;

                lines.Add(
                    $"SKIP PREFAB '{assetPath}': it is not inside a Resources folder.");

                continue;
            }

            lines.Add("");
            lines.Add($"ROOT PREFAB: {assetPath}");
            lines.Add($"WRITE SCOPE: {resourcesRoot}/");

            ProcessPrefabAssetRecursive(
                assetPath,
                resourcesRoot,
                prefix,
                applyChanges,
                typeLookup,
                scriptLookup,
                processedPrefabPaths,
                lines,
                stats);
        }

        if (applyChanges)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        lines.Insert(
            0,
            (applyChanges ? "REPLACEMENT COMPLETE" : "PREVIEW") +
            Environment.NewLine +
            $"Prefab assets visited:          {stats.PrefabAssetsVisited}" + Environment.NewLine +
            $"Nested prefab remaps:           {stats.NestedPrefabRemaps}" + Environment.NewLine +
            $"Serialized prefab ref remaps:   {stats.SerializedPrefabReferenceRemaps}" + Environment.NewLine +
            $"External prefab refs unresolved:{stats.UnresolvedExternalPrefabs}" + Environment.NewLine +
            $"Blocked outside write scope:    {stats.BlockedOutsideScope}" + Environment.NewLine +
            $"Replaceable components:         {stats.Replaceable}" + Environment.NewLine +
            $"Replaced components:            {stats.Replaced}" + Environment.NewLine +
            $"References cached:              {stats.ReferencesCached}" + Environment.NewLine +
            $"References restored:            {stats.ReferencesRestored}" + Environment.NewLine +
            $"List/array sizes cached:        {stats.ArraySizesCached}" + Environment.NewLine +
            $"List/array sizes restored:      {stats.ArraySizesRestored}" + Environment.NewLine +
            $"Reference failures:             {stats.ReferenceFailures}" + Environment.NewLine +
            $"Already namespaced:             {stats.AlreadyNamespaced}" + Environment.NewLine +
            $"Missing target type:            {stats.MissingTarget}" + Environment.NewLine +
            $"Ambiguous target type:          {stats.AmbiguousTarget}" + Environment.NewLine +
            $"Missing MonoScript:             {stats.MissingScript}" + Environment.NewLine +
            $"Missing components:             {stats.MissingComponents}" + Environment.NewLine +
            $"No Resources root:              {stats.NoResourcesRoot}" +
            Environment.NewLine);

        report = string.Join(Environment.NewLine, lines);
        Debug.Log(report);
    }

    private void ProcessPrefabAssetRecursive(
        string assetPath,
        string resourcesRoot,
        string prefix,
        bool applyChanges,
        TypeLookup typeLookup,
        Dictionary<Type, MonoScript> scriptLookup,
        HashSet<string> processedPrefabPaths,
        List<string> lines,
        Stats stats)
    {
        assetPath = NormalizeAssetPath(assetPath);
        resourcesRoot = NormalizeAssetPath(resourcesRoot).TrimEnd('/');

        // Hard safety barrier.
        if (!IsPathInside(assetPath, resourcesRoot))
        {
            stats.BlockedOutsideScope++;

            lines.Add(
                $"BLOCKED: '{assetPath}' is outside write scope '{resourcesRoot}/'. It was NOT modified.");

            return;
        }

        if (!processedPrefabPaths.Add(assetPath))
            return;

        stats.PrefabAssetsVisited++;
        lines.Add($"PREFAB: {assetPath}");

        var localDependencyPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        StableReferenceState crossBoundaryReferences =
            new StableReferenceState();

        // ------------------------------------------------------------
        // PASS 1
        // Remap prefab references while this prefab is loaded.
        // This includes:
        //   a) nested prefab instances
        //   b) serialized prefab asset fields, e.g. RoadManager.RoadPrefab
        // ------------------------------------------------------------
        GameObject prefabRoot = null;
        bool prefabChanged = false;

        try
        {
            prefabRoot = PrefabUtility.LoadPrefabContents(assetPath);

            if (remapPrefabReferences)
            {
                prefabChanged |=
                    RemapNestedPrefabInstances(
                        prefabRoot,
                        resourcesRoot,
                        applyChanges,
                        localDependencyPaths,
                        lines,
                        stats);

                prefabChanged |=
                    RemapSerializedPrefabReferences(
                        prefabRoot,
                        resourcesRoot,
                        applyChanges,
                        localDependencyPaths,
                        lines,
                        stats);
            }
            else
            {
                CollectAlreadyLocalPrefabDependencies(
                    prefabRoot,
                    resourcesRoot,
                    localDependencyPaths);
            }

            if (applyChanges && prefabChanged)
            {
                SavePrefabInsideScope(
                    prefabRoot,
                    assetPath,
                    resourcesRoot);

                // Reload after reference remapping so all object instances and
                // nested prefab sources represent the saved state.
                PrefabUtility.UnloadPrefabContents(prefabRoot);
                prefabRoot = null;

                prefabRoot =
                    PrefabUtility.LoadPrefabContents(assetPath);
            }

            if (applyChanges)
            {
                crossBoundaryReferences =
                    CacheReferencesFromOwnedToNestedReplaceables(
                        prefabRoot,
                        resourcesRoot,
                        prefix,
                        typeLookup,
                        lines,
                        stats);
            }
        }
        catch (Exception ex)
        {
            lines.Add(
                $"ERROR while remapping prefab references in '{assetPath}':" +
                Environment.NewLine +
                ex);
        }
        finally
        {
            if (prefabRoot != null)
                PrefabUtility.UnloadPrefabContents(prefabRoot);
        }

        // ------------------------------------------------------------
        // PASS 2
        // Recursively process only dependencies inside the local Resources tree.
        // ------------------------------------------------------------
        foreach (string dependencyPath in localDependencyPaths)
        {
            if (string.Equals(
                    dependencyPath,
                    assetPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ProcessPrefabAssetRecursive(
                dependencyPath,
                resourcesRoot,
                prefix,
                applyChanges,
                typeLookup,
                scriptLookup,
                processedPrefabPaths,
                lines,
                stats);
        }

        // ------------------------------------------------------------
        // PASS 3
        // Replace components owned directly by this prefab asset.
        // ------------------------------------------------------------
        prefabRoot = null;

        try
        {
            prefabRoot =
                PrefabUtility.LoadPrefabContents(assetPath);

            List<GameObject> ownedGameObjects =
                GetOwnedGameObjects(prefabRoot);

            ProcessComponentBatch(
                ownedGameObjects,
                prefix,
                applyChanges,
                typeLookup,
                scriptLookup,
                lines,
                stats);

            if (applyChanges &&
                (crossBoundaryReferences.References.Count > 0 ||
                 crossBoundaryReferences.ArraySizes.Count > 0))
            {
                RestoreStableReferences(
                    prefabRoot,
                    crossBoundaryReferences,
                    lines,
                    stats);
            }

            if (applyChanges)
            {
                SavePrefabInsideScope(
                    prefabRoot,
                    assetPath,
                    resourcesRoot);

                lines.Add($"SAVED PREFAB: {assetPath}");
            }
        }
        catch (Exception ex)
        {
            lines.Add(
                $"ERROR processing components in '{assetPath}':" +
                Environment.NewLine +
                ex);
        }
        finally
        {
            if (prefabRoot != null)
                PrefabUtility.UnloadPrefabContents(prefabRoot);
        }
    }

    private bool RemapNestedPrefabInstances(
        GameObject prefabRoot,
        string resourcesRoot,
        bool applyChanges,
        HashSet<string> localDependencyPaths,
        List<string> lines,
        Stats stats)
    {
        bool changed = false;

        List<NestedPrefabInfo> nestedInfos =
            FindDirectNestedPrefabInfos(prefabRoot);

        foreach (NestedPrefabInfo info in nestedInfos)
        {
            string sourcePath =
                NormalizeAssetPath(info.SourceAssetPath);

            string targetPath = sourcePath;

            if (!IsPathInside(sourcePath, resourcesRoot))
            {
                LocalPrefabResolution resolution =
                    ResolveLocalPrefab(
                        sourcePath,
                        resourcesRoot);

                if (!resolution.Success)
                {
                    stats.UnresolvedExternalPrefabs++;

                    lines.Add(
                        $"UNRESOLVED NESTED PREFAB: {info.ObjectPath}" +
                        Environment.NewLine +
                        $"  current: {sourcePath}" +
                        Environment.NewLine +
                        $"  reason:  {resolution.Message}" +
                        Environment.NewLine +
                        "  external prefab was NOT modified.");

                    continue;
                }

                targetPath = resolution.AssetPath;

                lines.Add(
                    $"{(applyChanges ? "REMAP" : "WOULD REMAP")} NESTED PREFAB: {info.ObjectPath}" +
                    Environment.NewLine +
                    $"  from: {sourcePath}" +
                    Environment.NewLine +
                    $"  to:   {targetPath}" +
                    Environment.NewLine +
                    $"  via:  {resolution.Message}");

                stats.NestedPrefabRemaps++;

                if (applyChanges)
                {
                    GameObject nestedRoot =
                        ResolveGameObject(
                            prefabRoot,
                            info.Address);

                    if (nestedRoot == null)
                    {
                        stats.UnresolvedExternalPrefabs++;

                        lines.Add(
                            $"ERROR: could not resolve nested prefab root '{info.ObjectPath}'.");

                        continue;
                    }

                    GameObject replacementPrefab =
                        AssetDatabase.LoadAssetAtPath<GameObject>(
                            targetPath);

                    if (replacementPrefab == null)
                    {
                        stats.UnresolvedExternalPrefabs++;

                        lines.Add(
                            $"ERROR: could not load local prefab '{targetPath}'.");

                        continue;
                    }

                    var settings =
                        new PrefabReplacingSettings
                        {
                            objectMatchMode =
                                ObjectMatchMode.ByHierarchy,
                            changeRootNameToAssetName =
                                false,
                            logInfo =
                                false
                        };

                    PrefabUtility.ReplacePrefabAssetOfPrefabInstance(
                        nestedRoot,
                        replacementPrefab,
                        settings,
                        InteractionMode.AutomatedAction);

                    changed = true;
                }
            }

            if (IsPathInside(targetPath, resourcesRoot))
                localDependencyPaths.Add(targetPath);
        }

        return changed;
    }

    private bool RemapSerializedPrefabReferences(
        GameObject prefabRoot,
        string resourcesRoot,
        bool applyChanges,
        HashSet<string> localDependencyPaths,
        List<string> lines,
        Stats stats)
    {
        bool changedAny = false;

        // Only inspect components owned by this prefab.
        // Fields on nested prefab instances belong to their own prefab assets and
        // will be processed recursively at that asset boundary.
        List<GameObject> ownedObjects =
            GetOwnedGameObjects(prefabRoot);

        foreach (GameObject go in ownedObjects)
        {
            Component[] components =
                go.GetComponents<Component>();

            foreach (Component component in components)
            {
                if (component == null)
                    continue;

                try
                {
                    SerializedObject serialized =
                        new SerializedObject(component);

                    serialized.Update();

                    SerializedProperty iterator =
                        serialized.GetIterator();

                    bool enterChildren = true;
                    bool componentChanged = false;
                    bool undoRegistered = false;

                    while (iterator.Next(enterChildren))
                    {
                        enterChildren = true;

                        if (iterator.propertyType !=
                            SerializedPropertyType.ObjectReference)
                        {
                            continue;
                        }

                        UnityEngine.Object referenced =
                            iterator.objectReferenceValue;

                        if (!(referenced is GameObject referencedGameObject))
                            continue;

                        if (!PrefabUtility.IsPartOfPrefabAsset(referencedGameObject))
                            continue;

                        string sourcePath =
                            NormalizeAssetPath(
                                AssetDatabase.GetAssetPath(
                                    referencedGameObject));

                        if (string.IsNullOrEmpty(sourcePath))
                            continue;

                        // Only remap references to the prefab's root asset.
                        // Replacing a reference to a child GameObject/sub-object
                        // with the root would be incorrect.
                        GameObject sourceRoot =
                            AssetDatabase.LoadAssetAtPath<GameObject>(
                                sourcePath);

                        if (sourceRoot == null ||
                            referencedGameObject != sourceRoot)
                        {
                            lines.Add(
                                $"SKIP PREFAB SUB-OBJECT REFERENCE: {GetObjectPath(go)} " +
                                $"[{component.GetType().Name}.{iterator.propertyPath}] -> {sourcePath}");

                            continue;
                        }

                        string targetPath = sourcePath;

                        if (!IsPathInside(sourcePath, resourcesRoot))
                        {
                            LocalPrefabResolution resolution =
                                ResolveLocalPrefab(
                                    sourcePath,
                                    resourcesRoot);

                            if (!resolution.Success)
                            {
                                stats.UnresolvedExternalPrefabs++;

                                lines.Add(
                                    $"UNRESOLVED PREFAB FIELD: {GetObjectPath(go)} " +
                                    $"[{component.GetType().Name}.{iterator.propertyPath}]" +
                                    Environment.NewLine +
                                    $"  current: {sourcePath}" +
                                    Environment.NewLine +
                                    $"  reason:  {resolution.Message}");

                                continue;
                            }

                            targetPath = resolution.AssetPath;

                            lines.Add(
                                $"{(applyChanges ? "REMAP" : "WOULD REMAP")} PREFAB FIELD: " +
                                $"{GetObjectPath(go)} [{component.GetType().Name}.{iterator.propertyPath}]" +
                                Environment.NewLine +
                                $"  from: {sourcePath}" +
                                Environment.NewLine +
                                $"  to:   {targetPath}" +
                                Environment.NewLine +
                                $"  via:  {resolution.Message}");

                            stats.SerializedPrefabReferenceRemaps++;

                            if (applyChanges)
                            {
                                GameObject replacementPrefab =
                                    AssetDatabase.LoadAssetAtPath<GameObject>(
                                        targetPath);

                                if (replacementPrefab == null)
                                {
                                    stats.UnresolvedExternalPrefabs++;

                                    lines.Add(
                                        $"ERROR: could not load local prefab '{targetPath}'.");

                                    continue;
                                }

                                if (!undoRegistered)
                                {
                                    Undo.RegisterCompleteObjectUndo(
                                        component,
                                        "Remap Prefab Reference");

                                    undoRegistered = true;
                                }

                                iterator.objectReferenceValue =
                                    replacementPrefab;

                                componentChanged = true;
                            }
                        }

                        if (IsPathInside(targetPath, resourcesRoot))
                            localDependencyPaths.Add(targetPath);
                    }

                    if (applyChanges && componentChanged)
                    {
                        serialized.ApplyModifiedProperties();
                        EditorUtility.SetDirty(component);
                        changedAny = true;
                    }
                }
                catch (Exception ex)
                {
                    lines.Add(
                        $"WARN: could not inspect prefab fields on " +
                        $"{GetObjectPath(go)}/{component.GetType().FullName}: {ex.Message}");
                }
            }
        }

        return changedAny;
    }

    private void CollectAlreadyLocalPrefabDependencies(
        GameObject prefabRoot,
        string resourcesRoot,
        HashSet<string> localDependencyPaths)
    {
        foreach (NestedPrefabInfo info in
                 FindDirectNestedPrefabInfos(prefabRoot))
        {
            string path =
                NormalizeAssetPath(info.SourceAssetPath);

            if (IsPathInside(path, resourcesRoot))
                localDependencyPaths.Add(path);
        }

        foreach (GameObject go in GetOwnedGameObjects(prefabRoot))
        {
            foreach (Component component in go.GetComponents<Component>())
            {
                if (component == null)
                    continue;

                try
                {
                    SerializedObject serialized =
                        new SerializedObject(component);

                    SerializedProperty iterator =
                        serialized.GetIterator();

                    bool enterChildren = true;

                    while (iterator.Next(enterChildren))
                    {
                        enterChildren = true;

                        if (iterator.propertyType !=
                            SerializedPropertyType.ObjectReference)
                        {
                            continue;
                        }

                        if (!(iterator.objectReferenceValue is GameObject referenced))
                            continue;

                        if (!PrefabUtility.IsPartOfPrefabAsset(referenced))
                            continue;

                        string path =
                            NormalizeAssetPath(
                                AssetDatabase.GetAssetPath(referenced));

                        if (IsPathInside(path, resourcesRoot))
                            localDependencyPaths.Add(path);
                    }
                }
                catch
                {
                    // Discovery-only helper; failures are handled elsewhere.
                }
            }
        }
    }

    private LocalPrefabResolution ResolveLocalPrefab(
        string externalPrefabPath,
        string resourcesRoot)
    {
        externalPrefabPath =
            NormalizeAssetPath(externalPrefabPath);

        resourcesRoot =
            NormalizeAssetPath(resourcesRoot).TrimEnd('/');

        // Preferred: same path relative to Resources.
        string relativeToResources =
            GetPathRelativeToResources(externalPrefabPath);

        if (!string.IsNullOrEmpty(relativeToResources))
        {
            string exactCandidate =
                NormalizeAssetPath(
                    resourcesRoot +
                    "/" +
                    relativeToResources);

            GameObject exactPrefab =
                AssetDatabase.LoadAssetAtPath<GameObject>(
                    exactCandidate);

            if (exactPrefab != null &&
                PrefabUtility.GetPrefabAssetType(exactPrefab) !=
                    PrefabAssetType.NotAPrefab)
            {
                return LocalPrefabResolution.Found(
                    exactCandidate,
                    "same relative path below Resources");
            }
        }

        // Fallback: unique same filename below the local Resources root.
        string fileName =
            Path.GetFileName(externalPrefabPath);

        string fileNameWithoutExtension =
            Path.GetFileNameWithoutExtension(
                externalPrefabPath);

        string[] guids =
            AssetDatabase.FindAssets(
                $"{fileNameWithoutExtension} t:Prefab",
                new[] { resourcesRoot });

        List<string> matches =
            guids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(NormalizeAssetPath)
                .Where(
                    p =>
                        IsPathInside(p, resourcesRoot) &&
                        string.Equals(
                            Path.GetFileName(p),
                            fileName,
                            StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        if (matches.Count == 1)
        {
            return LocalPrefabResolution.Found(
                matches[0],
                "unique matching prefab filename inside local Resources");
        }

        if (matches.Count == 0)
        {
            return LocalPrefabResolution.Failed(
                $"no prefab named '{fileName}' was found under '{resourcesRoot}/'");
        }

        return LocalPrefabResolution.Failed(
            $"multiple prefabs named '{fileName}' exist under '{resourcesRoot}/': " +
            string.Join(", ", matches));
    }

    private void ProcessComponentBatch(
        List<GameObject> gameObjects,
        string prefix,
        bool applyChanges,
        TypeLookup typeLookup,
        Dictionary<Type, MonoScript> scriptLookup,
        List<string> lines,
        Stats stats)
    {
        foreach (GameObject go in gameObjects)
        {
            int missing =
                GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);

            if (missing > 0)
            {
                stats.MissingComponents += missing;

                lines.Add(
                    $"{GetObjectPath(go)}: contains {missing} missing script component(s).");
            }
        }

        List<ReplacementPlan> plans =
            BuildReplacementPlans(
                gameObjects,
                prefix,
                typeLookup,
                scriptLookup,
                lines,
                stats);

        if (plans.Count == 0)
            return;

        // Cache all component-to-component references within this prefab-owned
        // hierarchy, not only references whose target is itself being replaced.
        //
        // This matters when a holder component changes script type while the
        // referenced component is already namespaced or is a Unity component.
        ReferenceState referenceState =
            CacheReferences(
                gameObjects,
                lines,
                stats);

        if (!applyChanges)
        {
            foreach (ReplacementPlan plan in plans)
            {
                lines.Add(
                    $"WOULD {plan.ObjectPath}: " +
                    $"{plan.SourceFullName} -> {plan.TargetFullName}");
            }

            return;
        }

        foreach (ReplacementPlan plan in plans)
            ReplaceOne(plan, lines, stats);

        // Restoring list/array sizes must happen before restoring element
        // references. Unity can reset List<T> to size 0 when m_Script changes.
        RestoreArraySizes(
            referenceState.ArraySizes,
            lines,
            stats);

        RestoreReferences(
            referenceState.References,
            lines,
            stats);

        foreach (GameObject go in gameObjects)
        {
            if (go != null)
                EditorUtility.SetDirty(go);
        }
    }

    private List<ReplacementPlan> BuildReplacementPlans(
        List<GameObject> gameObjects,
        string prefix,
        TypeLookup typeLookup,
        Dictionary<Type, MonoScript> scriptLookup,
        List<string> lines,
        Stats stats)
    {
        var plans =
            new List<ReplacementPlan>();

        foreach (GameObject go in gameObjects)
        {
            Component[] components =
                go.GetComponents<Component>();

            for (int componentIndex = 0;
                 componentIndex < components.Length;
                 componentIndex++)
            {
                Component component =
                    components[componentIndex];

                if (!(component is MonoBehaviour))
                    continue;

                Type sourceType =
                    component.GetType();

                string sourceFullName =
                    sourceType.FullName;

                if (string.IsNullOrEmpty(sourceFullName))
                    continue;

                if (sourceFullName == prefix ||
                    sourceFullName.StartsWith(
                        prefix + ".",
                        StringComparison.Ordinal))
                {
                    stats.AlreadyNamespaced++;
                    continue;
                }

                string targetFullName =
                    prefix + "." + sourceFullName;

                IReadOnlyList<Type> candidates =
                    typeLookup.Get(targetFullName);

                if (candidates.Count == 0)
                {
                    stats.MissingTarget++;

                    lines.Add(
                        $"SKIP  {GetObjectPath(go)}: " +
                        $"{sourceFullName} -> {targetFullName} " +
                        "(target type not found)");

                    continue;
                }

                if (candidates.Count > 1)
                {
                    stats.AmbiguousTarget++;

                    string assemblies =
                        string.Join(
                            ", ",
                            candidates.Select(
                                t => t.Assembly.GetName().Name));

                    lines.Add(
                        $"SKIP  {GetObjectPath(go)}: " +
                        $"{sourceFullName} -> {targetFullName} " +
                        $"(ambiguous; assemblies: {assemblies})");

                    continue;
                }

                Type targetType =
                    candidates[0];

                if (!scriptLookup.TryGetValue(
                        targetType,
                        out MonoScript targetScript) ||
                    targetScript == null)
                {
                    stats.MissingScript++;

                    lines.Add(
                        $"SKIP  {GetObjectPath(go)}: " +
                        $"{targetFullName} exists, but no MonoScript asset was found.");

                    continue;
                }

                plans.Add(
                    new ReplacementPlan
                    {
                        Address =
                            new ComponentAddress
                            {
                                GameObject = go,
                                ComponentIndex = componentIndex
                            },
                        ObjectPath = GetObjectPath(go),
                        SourceFullName = sourceFullName,
                        TargetFullName = targetFullName,
                        TargetType = targetType,
                        TargetScript = targetScript
                    });

                stats.Replaceable++;
            }
        }

        return plans;
    }

    private ReferenceState CacheReferences(
        List<GameObject> gameObjects,
        List<string> lines,
        Stats stats)
    {
        var state =
            new ReferenceState();

        // Stable addresses for every component owned directly by this prefab.
        // These remain valid across an m_Script swap because the component slot
        // on the GameObject does not change.
        var addressByInstanceId =
            new Dictionary<int, ComponentAddress>();

        foreach (GameObject go in gameObjects)
        {
            Component[] components =
                go.GetComponents<Component>();

            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];

                if (component == null)
                    continue;

                addressByInstanceId[component.GetInstanceID()] =
                    new ComponentAddress
                    {
                        GameObject = go,
                        ComponentIndex = i
                    };
            }
        }

        var cachedArrayKeys =
            new HashSet<string>(StringComparer.Ordinal);

        foreach (GameObject go in gameObjects)
        {
            Component[] components =
                go.GetComponents<Component>();

            for (int holderIndex = 0;
                 holderIndex < components.Length;
                 holderIndex++)
            {
                Component holder =
                    components[holderIndex];

                if (holder == null)
                    continue;

                try
                {
                    SerializedObject serialized =
                        new SerializedObject(holder);

                    SerializedProperty property =
                        serialized.GetIterator();

                    bool enterChildren = true;

                    while (property.Next(enterChildren))
                    {
                        enterChildren = true;

                        if (property.propertyType !=
                            SerializedPropertyType.ObjectReference)
                        {
                            continue;
                        }

                        if (!(property.objectReferenceValue is
                              Component referencedComponent))
                        {
                            continue;
                        }

                        if (!addressByInstanceId.TryGetValue(
                                referencedComponent.GetInstanceID(),
                                out ComponentAddress targetAddress))
                        {
                            // References into nested prefab instances are handled
                            // by the stable cross-boundary cache.
                            continue;
                        }

                        var holderAddress =
                            new ComponentAddress
                            {
                                GameObject = go,
                                ComponentIndex = holderIndex
                            };

                        state.References.Add(
                            new ReferenceRecord
                            {
                                Holder = holderAddress,
                                PropertyPath = property.propertyPath,
                                Target = targetAddress,
                                HolderPath = GetObjectPath(go),
                                TargetPath =
                                    GetObjectPath(targetAddress.GameObject)
                            });

                        CacheArrayAncestors(
                            serialized,
                            property.propertyPath,
                            holderAddress,
                            GetObjectPath(go),
                            state.ArraySizes,
                            cachedArrayKeys);

                        stats.ReferencesCached++;
                    }
                }
                catch (Exception ex)
                {
                    lines.Add(
                        $"WARN: could not inspect references on " +
                        $"{GetObjectPath(go)}/{holder.GetType().FullName}: {ex.Message}");
                }
            }
        }

        stats.ArraySizesCached +=
            state.ArraySizes.Count;

        return state;
    }

    private static void CacheArrayAncestors(
        SerializedObject serialized,
        string propertyPath,
        ComponentAddress holder,
        string holderPath,
        List<ArraySizeRecord> output,
        HashSet<string> cachedKeys)
    {
        foreach (string arrayPath in GetArrayAncestorPaths(propertyPath))
        {
            string key =
                holder.GameObject.GetInstanceID() +
                ":" +
                holder.ComponentIndex +
                ":" +
                arrayPath;

            if (!cachedKeys.Add(key))
                continue;

            SerializedProperty arrayProperty =
                serialized.FindProperty(arrayPath);

            if (arrayProperty == null ||
                !arrayProperty.isArray ||
                arrayProperty.propertyType ==
                    SerializedPropertyType.String)
            {
                continue;
            }

            output.Add(
                new ArraySizeRecord
                {
                    Holder = holder,
                    PropertyPath = arrayPath,
                    Size = arrayProperty.arraySize,
                    HolderPath = holderPath
                });
        }
    }

    private static void CacheStableArrayAncestors(
        SerializedObject serialized,
        string propertyPath,
        StableComponentAddress holder,
        string holderPath,
        List<StableArraySizeRecord> output,
        HashSet<string> cachedKeys)
    {
        foreach (string arrayPath in GetArrayAncestorPaths(propertyPath))
        {
            string hierarchyKey =
                holder.Hierarchy.SiblingIndices == null
                    ? ""
                    : string.Join(
                        ".",
                        holder.Hierarchy.SiblingIndices);

            string key =
                hierarchyKey +
                ":" +
                holder.ComponentIndex +
                ":" +
                arrayPath;

            if (!cachedKeys.Add(key))
                continue;

            SerializedProperty arrayProperty =
                serialized.FindProperty(arrayPath);

            if (arrayProperty == null ||
                !arrayProperty.isArray ||
                arrayProperty.propertyType ==
                    SerializedPropertyType.String)
            {
                continue;
            }

            output.Add(
                new StableArraySizeRecord
                {
                    Holder = holder,
                    PropertyPath = arrayPath,
                    Size = arrayProperty.arraySize,
                    HolderPath = holderPath
                });
        }
    }

    private static List<string> GetArrayAncestorPaths(
        string propertyPath)
    {
        var result =
            new List<string>();

        const string marker =
            ".Array.data[";

        int searchIndex = 0;

        while (true)
        {
            int markerIndex =
                propertyPath.IndexOf(
                    marker,
                    searchIndex,
                    StringComparison.Ordinal);

            if (markerIndex < 0)
                break;

            string arrayPath =
                propertyPath.Substring(
                    0,
                    markerIndex);

            if (!result.Contains(arrayPath))
                result.Add(arrayPath);

            int closingBracket =
                propertyPath.IndexOf(
                    ']',
                    markerIndex + marker.Length);

            if (closingBracket < 0)
                break;

            searchIndex =
                closingBracket + 1;
        }

        return result;
    }

    private static int GetArrayNestingDepth(
        string propertyPath)
    {
        int depth = 0;
        int index = 0;

        const string marker =
            ".Array.data[";

        while (true)
        {
            index =
                propertyPath.IndexOf(
                    marker,
                    index,
                    StringComparison.Ordinal);

            if (index < 0)
                return depth;

            depth++;
            index += marker.Length;
        }
    }

    private void RestoreArraySizes(
        List<ArraySizeRecord> arrays,
        List<string> lines,
        Stats stats)
    {
        foreach (ArraySizeRecord record in
                 arrays.OrderBy(
                     r => GetArrayNestingDepth(
                         r.PropertyPath)))
        {
            Component holder =
                GetComponentAt(
                    record.Holder.GameObject,
                    record.Holder.ComponentIndex);

            if (holder == null)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                    "holder could not be resolved.");

                continue;
            }

            try
            {
                SerializedObject serialized =
                    new SerializedObject(holder);

                serialized.Update();

                SerializedProperty property =
                    serialized.FindProperty(
                        record.PropertyPath);

                if (property == null ||
                    !property.isArray ||
                    property.propertyType ==
                        SerializedPropertyType.String)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                        "list/array property no longer exists.");

                    continue;
                }

                property.arraySize = record.Size;
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(holder);
                stats.ArraySizesRestored++;
            }
            catch (Exception ex)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                    $"{ex.Message}");
            }
        }
    }

    private void RestoreStableArraySizes(
        GameObject prefabRoot,
        List<StableArraySizeRecord> arrays,
        List<string> lines,
        Stats stats)
    {
        foreach (StableArraySizeRecord record in
                 arrays.OrderBy(
                     r => GetArrayNestingDepth(
                         r.PropertyPath)))
        {
            Component holder =
                ResolveComponent(
                    prefabRoot,
                    record.Holder);

            if (holder == null)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                    "holder could not be resolved after nested prefab processing.");

                continue;
            }

            try
            {
                SerializedObject serialized =
                    new SerializedObject(holder);

                serialized.Update();

                SerializedProperty property =
                    serialized.FindProperty(
                        record.PropertyPath);

                if (property == null ||
                    !property.isArray ||
                    property.propertyType ==
                        SerializedPropertyType.String)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                        "list/array property no longer exists.");

                    continue;
                }

                property.arraySize = record.Size;
                serialized.ApplyModifiedProperties();
                EditorUtility.SetDirty(holder);
                stats.ArraySizesRestored++;
            }
            catch (Exception ex)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"ARRAY ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                    $"{ex.Message}");
            }
        }
    }

    private void ReplaceOne(
        ReplacementPlan plan,
        List<string> lines,
        Stats stats)
    {
        Component component =
            GetComponentAt(
                plan.Address.GameObject,
                plan.Address.ComponentIndex);

        if (component == null)
        {
            lines.Add(
                $"ERROR {plan.ObjectPath}: source component no longer exists.");
            return;
        }

        try
        {
            SerializedObject serializedObject =
                new SerializedObject(component);

            serializedObject.Update();

            SerializedProperty scriptProperty =
                serializedObject.FindProperty("m_Script");

            if (scriptProperty == null)
            {
                lines.Add(
                    $"ERROR {plan.ObjectPath}: Could not find m_Script on {plan.SourceFullName}.");
                return;
            }

            // IMPORTANT:
            // Changing m_Script changes the object's serialized type tree.
            // Unity explicitly requires a complete-object undo snapshot here.
            Undo.RegisterCompleteObjectUndo(
                component,
                "Replace Component Script");

            scriptProperty.objectReferenceValue =
                plan.TargetScript;

            // After this call the old managed MonoBehaviour wrapper may be
            // destroyed/invalidated. Never access 'component' again.
            bool changed =
                serializedObject.ApplyModifiedProperties();

            if (!changed)
            {
                lines.Add(
                    $"WARN  {plan.ObjectPath}: " +
                    $"{plan.SourceFullName} -> {plan.TargetFullName} produced no serialized change.");
                return;
            }

            Component newComponent =
                GetComponentAt(
                    plan.Address.GameObject,
                    plan.Address.ComponentIndex);

            if (newComponent == null ||
                newComponent.GetType() != plan.TargetType)
            {
                lines.Add(
                    $"ERROR {plan.ObjectPath}: changed m_Script to {plan.TargetFullName}, " +
                    "but Unity did not expose the expected new component at the same slot.");
                return;
            }

            EditorUtility.SetDirty(newComponent);
            stats.Replaced++;

            lines.Add(
                $"DONE  {plan.ObjectPath}: " +
                $"{plan.SourceFullName} -> {plan.TargetFullName}");
        }
        catch (Exception ex)
        {
            lines.Add(
                $"ERROR replacing {plan.ObjectPath}: " +
                $"{plan.SourceFullName} -> {plan.TargetFullName}" +
                Environment.NewLine +
                ex);
        }
    }

    private void RestoreReferences(
        List<ReferenceRecord> references,
        List<string> lines,
        Stats stats)
    {
        foreach (ReferenceRecord reference in references)
        {
            Component holder =
                GetComponentAt(
                    reference.Holder.GameObject,
                    reference.Holder.ComponentIndex);

            Component target =
                GetComponentAt(
                    reference.Target.GameObject,
                    reference.Target.ComponentIndex);

            if (holder == null || target == null)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"REF ERROR {reference.HolderPath} [{reference.PropertyPath}]: " +
                    "holder or target could not be resolved.");

                continue;
            }

            try
            {
                SerializedObject serialized =
                    new SerializedObject(holder);

                serialized.Update();

                SerializedProperty property =
                    serialized.FindProperty(
                        reference.PropertyPath);

                if (property == null ||
                    property.propertyType !=
                        SerializedPropertyType.ObjectReference)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"REF ERROR {reference.HolderPath} [{reference.PropertyPath}]: " +
                        "property no longer exists as an object reference.");

                    continue;
                }

                property.objectReferenceValue = target;
                bool changed =
                    serialized.ApplyModifiedProperties();

                serialized.Update();

                SerializedProperty verify =
                    serialized.FindProperty(
                        reference.PropertyPath);

                bool success =
                    verify != null &&
                    verify.propertyType ==
                        SerializedPropertyType.ObjectReference &&
                    verify.objectReferenceValue == target;

                if (!success)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"REF ERROR {reference.HolderPath} [{reference.PropertyPath}] -> " +
                        $"{reference.TargetPath}: Unity rejected type '{target.GetType().FullName}'.");

                    continue;
                }

                if (changed)
                    EditorUtility.SetDirty(holder);

                stats.ReferencesRestored++;
            }
            catch (Exception ex)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"REF ERROR {reference.HolderPath} [{reference.PropertyPath}] -> " +
                    $"{reference.TargetPath}: {ex.Message}");
            }
        }
    }

    private StableReferenceState
        CacheReferencesFromOwnedToNestedReplaceables(
            GameObject prefabRoot,
            string resourcesRoot,
            string prefix,
            TypeLookup typeLookup,
            List<string> lines,
            Stats stats)
    {
        var state =
            new StableReferenceState();

        List<GameObject> ownedObjects =
            GetOwnedGameObjects(prefabRoot);

        var cachedArrayKeys =
            new HashSet<string>(StringComparer.Ordinal);

        foreach (GameObject holderGo in ownedObjects)
        {
            Component[] holders =
                holderGo.GetComponents<Component>();

            for (int holderComponentIndex = 0;
                 holderComponentIndex < holders.Length;
                 holderComponentIndex++)
            {
                Component holder =
                    holders[holderComponentIndex];

                if (holder == null)
                    continue;

                try
                {
                    SerializedObject serialized =
                        new SerializedObject(holder);

                    SerializedProperty property =
                        serialized.GetIterator();

                    bool enterChildren = true;

                    while (property.Next(enterChildren))
                    {
                        enterChildren = true;

                        if (property.propertyType !=
                            SerializedPropertyType.ObjectReference)
                        {
                            continue;
                        }

                        if (!(property.objectReferenceValue is Component target))
                            continue;

                        if (!IsDescendantOrSelf(
                                prefabRoot.transform,
                                target.transform))
                        {
                            continue;
                        }

                        GameObject nearestInstanceRoot =
                            PrefabUtility.GetNearestPrefabInstanceRoot(
                                target.gameObject);

                        if (nearestInstanceRoot == null ||
                            nearestInstanceRoot == prefabRoot)
                        {
                            continue;
                        }

                        string nestedAssetPath =
                            NormalizeAssetPath(
                                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                                    target.gameObject));

                        if (!IsPathInside(
                                nestedAssetPath,
                                resourcesRoot))
                        {
                            continue;
                        }

                        int targetComponentIndex =
                            GetComponentIndex(target);

                        if (targetComponentIndex < 0)
                            continue;

                        StableComponentAddress holderAddress =
                            CreateStableAddress(
                                prefabRoot,
                                holderGo,
                                holderComponentIndex);

                        state.References.Add(
                            new StableReferenceRecord
                            {
                                Holder = holderAddress,
                                PropertyPath = property.propertyPath,
                                Target =
                                    CreateStableAddress(
                                        prefabRoot,
                                        target.gameObject,
                                        targetComponentIndex),
                                HolderPath = GetObjectPath(holderGo),
                                TargetPath =
                                    GetObjectPath(target.gameObject)
                            });

                        CacheStableArrayAncestors(
                            serialized,
                            property.propertyPath,
                            holderAddress,
                            GetObjectPath(holderGo),
                            state.ArraySizes,
                            cachedArrayKeys);

                        stats.ReferencesCached++;
                    }
                }
                catch (Exception ex)
                {
                    lines.Add(
                        $"WARN: could not cache parent-to-nested references on " +
                        $"{GetObjectPath(holderGo)}/{holder.GetType().FullName}: " +
                        $"{ex.Message}");
                }
            }
        }

        stats.ArraySizesCached +=
            state.ArraySizes.Count;

        return state;
    }

    private void RestoreStableReferences(
        GameObject prefabRoot,
        StableReferenceState state,
        List<string> lines,
        Stats stats)
    {
        RestoreStableArraySizes(
            prefabRoot,
            state.ArraySizes,
            lines,
            stats);

        foreach (StableReferenceRecord record in state.References)
        {
            Component holder =
                ResolveComponent(
                    prefabRoot,
                    record.Holder);

            Component target =
                ResolveComponent(
                    prefabRoot,
                    record.Target);

            if (holder == null || target == null)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"REF ERROR {record.HolderPath} [{record.PropertyPath}] -> " +
                    $"{record.TargetPath}: holder or target could not be resolved after nested prefab processing.");

                continue;
            }

            try
            {
                SerializedObject serialized =
                    new SerializedObject(holder);

                serialized.Update();

                SerializedProperty property =
                    serialized.FindProperty(
                        record.PropertyPath);

                if (property == null ||
                    property.propertyType !=
                        SerializedPropertyType.ObjectReference)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"REF ERROR {record.HolderPath} [{record.PropertyPath}]: " +
                        "property no longer exists as an object reference.");

                    continue;
                }

                property.objectReferenceValue = target;
                serialized.ApplyModifiedProperties();
                serialized.Update();

                SerializedProperty verify =
                    serialized.FindProperty(
                        record.PropertyPath);

                if (verify == null ||
                    verify.objectReferenceValue != target)
                {
                    stats.ReferenceFailures++;

                    lines.Add(
                        $"REF ERROR {record.HolderPath} [{record.PropertyPath}] -> " +
                        $"{record.TargetPath}: Unity rejected type '{target.GetType().FullName}'.");

                    continue;
                }

                EditorUtility.SetDirty(holder);
                stats.ReferencesRestored++;
            }
            catch (Exception ex)
            {
                stats.ReferenceFailures++;

                lines.Add(
                    $"REF ERROR {record.HolderPath} [{record.PropertyPath}] -> " +
                    $"{record.TargetPath}: {ex.Message}");
            }
        }
    }

    private List<NestedPrefabInfo> FindDirectNestedPrefabInfos(
        GameObject prefabRoot)
    {
        var result =
            new List<NestedPrefabInfo>();

        CollectDirectNestedPrefabInfos(
            prefabRoot,
            prefabRoot.transform,
            true,
            result);

        return result;
    }

    private void CollectDirectNestedPrefabInfos(
        GameObject prefabRoot,
        Transform current,
        bool isRoot,
        List<NestedPrefabInfo> result)
    {
        GameObject go =
            current.gameObject;

        if (!isRoot &&
            PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        {
            result.Add(
                new NestedPrefabInfo
                {
                    Address =
                        CreateHierarchyAddress(
                            prefabRoot.transform,
                            current),
                    ObjectPath = GetObjectPath(go),
                    SourceAssetPath =
                        NormalizeAssetPath(
                            PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(
                                go))
                });

            return;
        }

        if (!includeChildren)
            return;

        for (int i = 0; i < current.childCount; i++)
        {
            CollectDirectNestedPrefabInfos(
                prefabRoot,
                current.GetChild(i),
                false,
                result);
        }
    }

    private List<GameObject> GetOwnedGameObjects(
        GameObject prefabRoot)
    {
        var result =
            new List<GameObject>();

        CollectOwnedGameObjects(
            prefabRoot.transform,
            true,
            result);

        return result;
    }

    private void CollectOwnedGameObjects(
        Transform current,
        bool isRoot,
        List<GameObject> result)
    {
        if (!isRoot &&
            PrefabUtility.IsOutermostPrefabInstanceRoot(
                current.gameObject))
        {
            return;
        }

        result.Add(current.gameObject);

        if (!includeChildren)
            return;

        for (int i = 0; i < current.childCount; i++)
        {
            CollectOwnedGameObjects(
                current.GetChild(i),
                false,
                result);
        }
    }

    private static StableComponentAddress CreateStableAddress(
        GameObject prefabRoot,
        GameObject target,
        int componentIndex)
    {
        return new StableComponentAddress
        {
            Hierarchy =
                CreateHierarchyAddress(
                    prefabRoot.transform,
                    target.transform),
            ComponentIndex = componentIndex
        };
    }

    private static HierarchyAddress CreateHierarchyAddress(
        Transform root,
        Transform target)
    {
        if (!IsDescendantOrSelf(root, target))
        {
            throw new InvalidOperationException(
                $"'{target.name}' is not below prefab root '{root.name}'.");
        }

        var reversed =
            new List<int>();

        Transform current =
            target;

        while (current != root)
        {
            reversed.Add(current.GetSiblingIndex());
            current = current.parent;
        }

        reversed.Reverse();

        return new HierarchyAddress
        {
            SiblingIndices = reversed.ToArray()
        };
    }

    private static GameObject ResolveGameObject(
        GameObject prefabRoot,
        HierarchyAddress address)
    {
        if (prefabRoot == null ||
            address.SiblingIndices == null)
        {
            return null;
        }

        Transform current =
            prefabRoot.transform;

        foreach (int siblingIndex in address.SiblingIndices)
        {
            if (siblingIndex < 0 ||
                siblingIndex >= current.childCount)
            {
                return null;
            }

            current =
                current.GetChild(siblingIndex);
        }

        return current.gameObject;
    }

    private static Component ResolveComponent(
        GameObject prefabRoot,
        StableComponentAddress address)
    {
        GameObject go =
            ResolveGameObject(
                prefabRoot,
                address.Hierarchy);

        if (go == null)
            return null;

        return GetComponentAt(
            go,
            address.ComponentIndex);
    }

    private static bool IsDescendantOrSelf(
        Transform root,
        Transform target)
    {
        Transform current =
            target;

        while (current != null)
        {
            if (current == root)
                return true;

            current = current.parent;
        }

        return false;
    }

    private static int GetComponentIndex(
        Component component)
    {
        if (component == null)
            return -1;

        Component[] components =
            component.gameObject.GetComponents<Component>();

        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] == component)
                return i;
        }

        return -1;
    }

    private static void SavePrefabInsideScope(
        GameObject prefabRoot,
        string assetPath,
        string resourcesRoot)
    {
        assetPath =
            NormalizeAssetPath(assetPath);

        resourcesRoot =
            NormalizeAssetPath(resourcesRoot).TrimEnd('/');

        if (!IsPathInside(assetPath, resourcesRoot))
        {
            throw new InvalidOperationException(
                $"SAFETY STOP: refusing to save '{assetPath}' because it is outside '{resourcesRoot}/'.");
        }

        PrefabUtility.SaveAsPrefabAsset(
            prefabRoot,
            assetPath);
    }

    private static string GetResourcesRoot(
        string assetPath)
    {
        assetPath =
            NormalizeAssetPath(assetPath);

        const string marker =
            "/Resources/";

        int index =
            assetPath.LastIndexOf(
                marker,
                StringComparison.OrdinalIgnoreCase);

        if (index < 0)
            return null;

        return assetPath.Substring(
            0,
            index + "/Resources".Length);
    }

    private static string GetPathRelativeToResources(
        string assetPath)
    {
        assetPath =
            NormalizeAssetPath(assetPath);

        const string marker =
            "/Resources/";

        int index =
            assetPath.LastIndexOf(
                marker,
                StringComparison.OrdinalIgnoreCase);

        if (index < 0)
            return null;

        return assetPath.Substring(
            index + marker.Length);
    }

    private static bool IsPathInside(
        string assetPath,
        string root)
    {
        assetPath =
            NormalizeAssetPath(assetPath);

        root =
            NormalizeAssetPath(root).TrimEnd('/');

        return
            string.Equals(
                assetPath,
                root,
                StringComparison.OrdinalIgnoreCase) ||
            assetPath.StartsWith(
                root + "/",
                StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAssetPath(
        string path)
    {
        return string.IsNullOrEmpty(path)
            ? path
            : path.Replace('\\', '/');
    }

    private static Component GetComponentAt(
        GameObject gameObject,
        int componentIndex)
    {
        if (gameObject == null)
            return null;

        Component[] components =
            gameObject.GetComponents<Component>();

        if (componentIndex < 0 ||
            componentIndex >= components.Length)
        {
            return null;
        }

        return components[componentIndex];
    }

    private static string GetObjectPath(
        GameObject gameObject)
    {
        var names =
            new Stack<string>();

        Transform current =
            gameObject.transform;

        while (current != null)
        {
            names.Push(current.name);
            current = current.parent;
        }

        return string.Join("/", names);
    }

    private static bool IsValidNamespace(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        string[] parts =
            value.Trim().TrimEnd('.').Split('.');

        foreach (string part in parts)
        {
            if (string.IsNullOrEmpty(part))
                return false;

            if (!(char.IsLetter(part[0]) ||
                  part[0] == '_'))
            {
                return false;
            }

            for (int i = 1; i < part.Length; i++)
            {
                char c = part[i];

                if (!(char.IsLetterOrDigit(c) ||
                      c == '_'))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static TypeLookup BuildTypeLookup()
    {
        var lookup =
            new TypeLookup();

        foreach (
            Type type in
            TypeCache.GetTypesDerivedFrom<MonoBehaviour>())
        {
            if (type == null ||
                type.IsAbstract ||
                type.IsGenericTypeDefinition ||
                string.IsNullOrEmpty(type.FullName))
            {
                continue;
            }

            lookup.Add(
                type.FullName,
                type);
        }

        return lookup;
    }

    private static Dictionary<Type, MonoScript>
        BuildMonoScriptLookup()
    {
        var result =
            new Dictionary<Type, MonoScript>();

        foreach (
            string guid in
            AssetDatabase.FindAssets("t:MonoScript"))
        {
            string path =
                AssetDatabase.GUIDToAssetPath(guid);

            MonoScript script =
                AssetDatabase.LoadAssetAtPath<MonoScript>(
                    path);

            if (script == null)
                continue;

            Type type =
                script.GetClass();

            if (type == null ||
                !typeof(MonoBehaviour).IsAssignableFrom(type))
            {
                continue;
            }

            if (!result.ContainsKey(type))
            {
                result.Add(type, script);
            }
        }

        return result;
    }

    private sealed class TypeLookup
    {
        private readonly Dictionary<string, List<Type>> types =
            new Dictionary<string, List<Type>>(
                StringComparer.Ordinal);

        public void Add(
            string fullName,
            Type type)
        {
            if (!types.TryGetValue(
                    fullName,
                    out List<Type> list))
            {
                list = new List<Type>();
                types.Add(fullName, list);
            }

            list.Add(type);
        }

        public IReadOnlyList<Type> Get(
            string fullName)
        {
            return types.TryGetValue(
                    fullName,
                    out List<Type> list)
                ? list
                : Array.Empty<Type>();
        }
    }

    private sealed class ReplacementPlan
    {
        public ComponentAddress Address;
        public string ObjectPath;
        public string SourceFullName;
        public string TargetFullName;
        public Type TargetType;
        public MonoScript TargetScript;
    }

    private struct ComponentAddress
    {
        public GameObject GameObject;
        public int ComponentIndex;
    }

    private sealed class ReferenceRecord
    {
        public ComponentAddress Holder;
        public string PropertyPath;
        public ComponentAddress Target;
        public string HolderPath;
        public string TargetPath;
    }

    private sealed class ReferenceState
    {
        public readonly List<ReferenceRecord> References =
            new List<ReferenceRecord>();

        public readonly List<ArraySizeRecord> ArraySizes =
            new List<ArraySizeRecord>();
    }

    private sealed class ArraySizeRecord
    {
        public ComponentAddress Holder;
        public string PropertyPath;
        public int Size;
        public string HolderPath;
    }

    private sealed class StableReferenceState
    {
        public readonly List<StableReferenceRecord> References =
            new List<StableReferenceRecord>();

        public readonly List<StableArraySizeRecord> ArraySizes =
            new List<StableArraySizeRecord>();
    }

    private sealed class StableArraySizeRecord
    {
        public StableComponentAddress Holder;
        public string PropertyPath;
        public int Size;
        public string HolderPath;
    }

    private struct HierarchyAddress
    {
        public int[] SiblingIndices;
    }

    private struct StableComponentAddress
    {
        public HierarchyAddress Hierarchy;
        public int ComponentIndex;
    }

    private sealed class StableReferenceRecord
    {
        public StableComponentAddress Holder;
        public string PropertyPath;
        public StableComponentAddress Target;
        public string HolderPath;
        public string TargetPath;
    }

    private sealed class NestedPrefabInfo
    {
        public HierarchyAddress Address;
        public string ObjectPath;
        public string SourceAssetPath;
    }

    private readonly struct LocalPrefabResolution
    {
        public bool Success { get; }
        public string AssetPath { get; }
        public string Message { get; }

        private LocalPrefabResolution(
            bool success,
            string assetPath,
            string message)
        {
            Success = success;
            AssetPath = assetPath;
            Message = message;
        }

        public static LocalPrefabResolution Found(
            string path,
            string message)
        {
            return new LocalPrefabResolution(
                true,
                NormalizeAssetPath(path),
                message);
        }

        public static LocalPrefabResolution Failed(
            string message)
        {
            return new LocalPrefabResolution(
                false,
                null,
                message);
        }
    }

    private sealed class Stats
    {
        public int PrefabAssetsVisited;
        public int NestedPrefabRemaps;
        public int SerializedPrefabReferenceRemaps;
        public int UnresolvedExternalPrefabs;
        public int BlockedOutsideScope;
        public int Replaceable;
        public int Replaced;
        public int ReferencesCached;
        public int ReferencesRestored;
        public int ArraySizesCached;
        public int ArraySizesRestored;
        public int ReferenceFailures;
        public int AlreadyNamespaced;
        public int MissingTarget;
        public int AmbiguousTarget;
        public int MissingScript;
        public int MissingComponents;
        public int NoResourcesRoot;
    }
}

#endif

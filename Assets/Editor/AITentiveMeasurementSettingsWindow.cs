using UnityEditor;
using UnityEngine;

public class AITentiveMeasurementSettingsWindow : EditorWindow
{
    private const float LeftIndent = 8f;
    private const float ScrollbarWidthAllowance = 18f;

    private MeasurementSettings _measurementSettings;
    private Editor _cachedEditor;
    private Vector2 _scrollPosition;

    [MenuItem("Tools/AITentive/Measurement Settings")]
    public static void Open()
    {
        GetWindow<AITentiveMeasurementSettingsWindow>("AITentive Measurement Settings");
    }

    private void OnEnable()
    {
        FindMeasurementSettings();
        EditorApplication.hierarchyChanged += OnHierarchyChanged;
    }

    private void OnDisable()
    {
        EditorApplication.hierarchyChanged -= OnHierarchyChanged;

        if (_cachedEditor != null)
        {
            DestroyImmediate(_cachedEditor);
            _cachedEditor = null;
        }
    }

    private void OnHierarchyChanged()
    {
        if (_measurementSettings == null)
        {
            FindMeasurementSettings();
        }

        Repaint();
    }

    private void FindMeasurementSettings()
    {
        _measurementSettings =
            Object.FindFirstObjectByType<MeasurementSettings>(FindObjectsInactive.Include);

        if (_cachedEditor != null)
        {
            DestroyImmediate(_cachedEditor);
            _cachedEditor = null;
        }
    }

    private void OnGUI()
    {
        if (_measurementSettings == null)
        {
            EditorGUILayout.HelpBox(
                "No MeasurementSettings component found in the loaded scene.",
                MessageType.Warning
            );

            if (GUILayout.Button("Search Again"))
            {
                FindMeasurementSettings();
            }

            return;
        }

        Editor.CreateCachedEditor(
            _measurementSettings,
            typeof(MeasurementSettingsInspector),
            ref _cachedEditor
        );

        _scrollPosition = EditorGUILayout.BeginScrollView(_scrollPosition);
        EditorGUILayout.BeginHorizontal();
        GUILayout.Space(LeftIndent);
        EditorGUILayout.BeginVertical();

        float previousLabelWidth = EditorGUIUtility.labelWidth;
        bool previousWideMode = EditorGUIUtility.wideMode;

        try
        {
            EditorGUIUtility.wideMode = true;

            float availableWidth =
                EditorGUIUtility.currentViewWidth
                - LeftIndent
                - ScrollbarWidthAllowance;

            EditorGUIUtility.labelWidth = Mathf.Clamp(
                availableWidth * 0.50f,
                220f,
                420f
            );

            _cachedEditor.OnInspectorGUI();
        }
        finally
        {
            EditorGUIUtility.labelWidth = previousLabelWidth;
            EditorGUIUtility.wideMode = previousWideMode;

            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndScrollView();
        }
    }
}
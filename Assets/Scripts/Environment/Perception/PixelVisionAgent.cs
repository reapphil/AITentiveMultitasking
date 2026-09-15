using Supervisor;
using System;
using System.ArrayExtensions;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using Unity.Jobs;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Policies;
using Unity.MLAgents.Sensors;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.UI;


[System.Serializable]
public class CameraCaptureInfo
{
    public Camera DisplayCamera;
    public Camera RenderCamera;
    public RenderTexture FoveatedRenderTexture;
    public RenderTexture RawRenderTexture;
    public FoveatedVisionEffect FoveatedVisionEffect;
}


[DefaultExecutionOrder(10000)]
public class PixelVisionAgent : VisionAgent, IPixelVisionAgent
{
    private class DetailedVisionColliderInfo
    {
        public Renderer Renderer;
        public MeshCollider Collider;
    }

    //[field: SerializeField]
    //public bool TrainingMode { get; set; } = false;

    [field: SerializeField]
    public GazeRecorder GazeRecorder { get; set; }

    [field: SerializeField, ProjectAssign]
    public bool UseMouseHeuristic { get; set; } = false;

    [field: SerializeField, Tooltip("Number of samples taken for detecting objects in the foveal area."), ProjectAssign]
    public int SampleCount { get; private set; } = 32;

    [field: SerializeField, Tooltip("Adds embeddings of the observed objects to observation space if true."), ProjectAssign]
    public bool UseEmbeddings { get; set; } = false;

    [field: SerializeField, Tooltip("When set to true, ((ICRTask)task).AddBeliefObservationsToSensor of all tasks are added to the state space."), ProjectAssign]
    public bool PixelOnlyMode { get; set; } = false;

    [field: SerializeField, Tooltip("When set to true, objects detected within the fovea will appear in yellow."), ProjectAssign]
    public bool ShowPerceivedObjects { get; set; } = false;

    [field: SerializeField, Tooltip("When set to true, gaze movement including task StateInformation will be saved to file."), ProjectAssign]
    public bool RecordGaze { get; set; } = false;

    [field: SerializeField, Tooltip("How often AddVisionColliders is executed in seconds."), ProjectAssign]
    public float VisionColliderRefreshInterval { get; set; } = 1f;

    [field: SerializeField, Tooltip("Determines if UI elements should be detected by the gaze."), ProjectAssign]
    public bool DetectUIObjectsInFovea { get; set; } = false;

    [field: SerializeField, Tooltip("Number of frames that will be stacked before being fed to the neural network."), ProjectAssign]
    public int ObservationStacks { get; set; } = 4;

    [field: SerializeField, Tooltip("Number of states that will be stacked before being fed to the neural network."), ProjectAssign]
    public int StackedVectors { get; set; } = 4;

    [field: SerializeField, Tooltip("Size (x) of the render texture in pixels."), ProjectAssign]
    public int RenderTextureSizeX { get; set; } = 160;

    [field: SerializeField, Tooltip("Size (y) of the render texture in pixels."), ProjectAssign]
    public int RenderTextureSizeY { get; set; } = 90;

    [field: SerializeField, Tooltip("Uses persistent task IDs to add stable task-type observations for transfer learning across different task configurations."), ProjectAssign]
    public bool UseTaskManager { get; set; } = false;

    public List<GameObject> ObjectsAtGaze { get; protected set; }

    public ITask FocusedTask
    {
        get
        {
            return TasksProjectSettingsOrdering[_currentTaskIndex];
        }
    }


    [field: SerializeField]
    protected RenderTextureSensorComponent[] _renderTextureSensors;

    [field: SerializeField]
    protected Shader _foveatedShader;

    [field: SerializeField]
    protected CameraCaptureInfo[] _cameraInfos;

    [field: SerializeField]
    protected List<RenderTexture> _foveatedRT;

    [field: SerializeField]
    protected List<RenderTexture> _rawRT;

    [SerializeField]
    protected int MaxPhysicsHitsPerGazeRay = 8;

    [SerializeField]
    protected int MinRaycastsPerJob = 4;


    protected Vector2Int _gazePixelPosition;

    protected Vector2 _currentInput;

    protected GameObject _dot;

    protected Canvas _overlayCanvas;

    protected GameObject _canvasGO;

    protected PointerEventData _pointerEventData;

    protected EventSystem _eventSystem;

    protected float _decisionRequestTime = 0.0f;

    protected float _decisionRequestTimer = 0.0f;

    protected bool _updateVision = false;

    protected const int VISIONLAYER = 31;


    private GazeMarkerManager _gazeMarkerManager;

    private float _visionColliderRefreshTimer = 0f;

    private NativeArray<RaycastCommand> _gazeRayCommands;
    private NativeArray<RaycastHit> _gazeRayResults;

    private readonly List<Vector2Int> _gazeSamplePositions = new();

    private readonly List<Renderer> _visionRenderers = new();

    private readonly List<DetailedVisionColliderInfo> _detailedVisionColliders = new();

    private readonly Dictionary<Collider, Renderer> _visionColliderRenderers = new();

    private Ray[] _gazeRays;

    HashSet<string> _transparentTags;

    protected PythonEmbeddingManager _pythonEmbeddingManager;

    private Material _foveatedMaterial;

    private Vector2 _targetGazeUV;

    private Vector2 _gazeUV;

    private Vector2Int _targetGazePixelPosition;

    private Vector2Int _previousTargetGazePixelPosition;

    private Transform _visionCollidersRoot;


    public void OnMove(InputValue value)
    {
        _currentInput = value.Get<Vector2>();
    }

    public override void Initialize()
    {
        ObjectsAtGaze = new();
        _transparentTags = GetTransparentVisionTags();

        //InitCameras();
        base.Initialize(); // let ML-Agents discover them
        FocusableObjects = CRUtil.GetFocusableGameObjectsOfTasks(TasksProjectSettingsOrdering.ToList()).Cast<VisualStateSpace>().ToList(); //override task ordering of VisionAgent
        _pythonEmbeddingManager = GetComponent<PythonEmbeddingManager>();
    }


    public override void CollectObservations(VectorSensor sensor)
    {
        if (UseTaskManager)
        {
            int index = TaskManager.Instance.GetTaskIndex(FocusedTask.GetType().Name);
            int maxTasks = TaskManager.Instance.MaxTasks;

            sensor.AddOneHotObservation(index, maxTasks);
        }

        if (!PixelOnlyMode)
        {
            foreach (ITask task in Tasks)
            {
                try
                {
                    if (task.GetType().GetInterfaces().Contains(typeof(ICRTask)))
                    {
                        ((ICRTask)task).AddBeliefObservationsToSensor(sensor);
                    }
                    else
                    {
                        task.AddTrueObservationsToSensor(sensor);
                    }
                }
                catch (NullReferenceException e)
                {
                    Debug.Log($"Task {task}: {e.Message}");
                }
            }
        }

        if (UseEmbeddings)
        {
            CollectEmbeddings(sensor);
        }

        sensor.AddObservation(_targetGazePixelPosition);
    }

    public override void OnActionReceived(ActionBuffers actionBuffers)
    {
        float rawX = actionBuffers.ContinuousActions[0];
        float rawY = actionBuffers.ContinuousActions[1];

        int targetTextureIndex = actionBuffers.DiscreteActions[0];
        Vector2 absoluteGaze = IsHeuristicMode() ? new(rawX, rawY) : new(Mathf.Clamp01((rawX + 1f) / 2f), Mathf.Clamp01((rawY + 1f) / 2f));
        (float encodingTime, float saccadeTime) = CaclulateEncodingTimes(targetTextureIndex, absoluteGaze);
        _decisionRequestTime = Mathf.Max(encodingTime, saccadeTime);

        _currentTaskIndex = actionBuffers.DiscreteActions[0];
        _targetGazePixelPosition = GetGazePixelOffset(absoluteGaze);
        //Debug.Log("_gazePixelPosition: " + _gazePixelPosition + "; _previousGazePixelPosition" + _previousGazePixelPosition + "; absoluteGaze: " + absoluteGaze);
        _targetGazeUV = absoluteGaze;

        if (_previousTargetGazePixelPosition == _targetGazePixelPosition)
        {
            return;
        }

        _previousTargetGazePixelPosition = _targetGazePixelPosition;
        //Debug.Log($"GameObject at gaze position {_gazePixelPosition} ({absoluteGaze}) after moving for {_decisionRequestTime} s: {string.Join(", ", GetGameObjectsInFovealArea().Select(go => go.name))}");
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        if (UseMouseHeuristic)
        {
            MouseHeuristic(actionsOut);
        }
        else
        {
            KeyboardHeuristic(actionsOut);
        }
    }

    public List<GameObject> GetGameObjectsInFovealArea()
    {
        HashSet<GameObject> objectsInFovea = new();

        List<GraphicRaycaster> raycasters = GameObject
            .FindObjectsByType<GraphicRaycaster>(FindObjectsSortMode.None)
            .Where(x =>
                x.isActiveAndEnabled &&
                x.GetComponent<Canvas>() != null)
            .ToList();

        BuildGazeSamplePositions();

        AddPhysicsObjectsInFoveaBatched(objectsInFovea);

        // UI raycasts cannot use RaycastCommand, so keep them on the main thread.
        if (DetectUIObjectsInFovea)
        {
            AddUIObjectsInFovea(objectsInFovea, raycasters);
        }

        return objectsInFovea.ToList();
    }

    public List<Vector2Int> GenerateFovealSamplePositions(Vector2 center, int sampleCount, float radius)
    {
        List<Vector2Int> samples = new();

        float goldenAngle = Mathf.PI * (3 - Mathf.Sqrt(5)); // ~2.39996

        for (int i = 0; i < sampleCount; i++)
        {
            float r = radius * Mathf.Sqrt((float)i / sampleCount);
            float theta = i * goldenAngle;

            float x = center.x + r * Mathf.Cos(theta);
            float y = center.y + r * Mathf.Sin(theta);

            samples.Add(Vector2Int.RoundToInt(new Vector2(x, y)));
        }

        return samples;
    }

    public void InitCameras()
    {
        _cameraInfos = new CameraCaptureInfo[transform.childCount];

        for (int i = 0; i < Tasks.Length; i++)
        {
            int RenderTextureIndex = UseVisionAgentPerTask ? transform.GetSiblingIndex() : i;

            Camera originalCamera = transform.GetChild(i).GetChildInHierarchyByName($"Camera").GetComponent<Camera>();

            //The cloned camera renders its output to _rawRT, which is then processed with the foveated effect. The resulting image is stored in
            //_foveatedRT.
            RenderTexture foveatedRT = CreateRenderTexture(RenderTextureIndex, _foveatedRT, "FoveatedRT");
            RenderTexture rawRT = CreateRenderTexture(RenderTextureIndex, _rawRT, "RawRT");
            Camera clonedCamera = CloneCamera(originalCamera, TasksProjectSettingsOrdering[i], rawRT);
            CreateRenderTextureSensor(foveatedRT, i);
            CreatePreview(foveatedRT, _renderTextureSensors[i].SensorName);

            _cameraInfos[i] = new()
            {
                DisplayCamera = originalCamera,
                RenderCamera = clonedCamera,
                FoveatedRenderTexture = foveatedRT,
                RawRenderTexture = rawRT,
                FoveatedVisionEffect = clonedCamera.GetComponent<FoveatedVisionEffect>()
            };

            if (_cameraInfos[i] == null)
            {
                Debug.LogError($"Child {i} does not have a Camera component.");
            }
        }
    }

    public void UpdateCameras()
    {
        Vector2Int renderTextureSize = new(RenderTextureSizeX, RenderTextureSizeY);

        for (int i = 0; i < _cameraInfos.Length; i++)
        {
            Debug.Log($"UpdateCameras: {_cameraInfos[i].RawRenderTexture}; {_cameraInfos[i].FoveatedRenderTexture}; {_renderTextureSensors[i]}");
            ResizeRenderTexture(_cameraInfos[i].RawRenderTexture, renderTextureSize);
            ResizeRenderTexture(_cameraInfos[i].FoveatedRenderTexture, renderTextureSize);
            _renderTextureSensors[i].ObservationStacks = ObservationStacks;
        }
    }

    public void DisposeSpawnedCameras()
    {
        if (_cameraInfos.IsNullOrEmpty()) { return; }

        // Destroy cloned cameras
        foreach (var info in _cameraInfos)
        {
            if (info?.RenderCamera != null)
            {
                if (info.RenderCamera.targetTexture != null)
                {
                    info.RenderCamera.targetTexture.Release();
                    DestroyImmediate(info.RenderCamera.targetTexture);
                }

                DestroyImmediate(info.RenderCamera.gameObject);
            }
        }

        // Destroy dynamically added sensor components
        var sensors = GetComponents<RenderTextureSensorComponent>();
        foreach (var sensor in sensors)
        {
            DestroyImmediate(sensor);
        }

        // Destroy preview objects you created
        for (int i = transform.parent.childCount - 1; i >= 0; i--)
        {
            Transform t = transform.parent.GetChild(i);
            if (t.name.Contains("Vision Agent Observation Space"))
            {
                DestroyImmediate(t.gameObject);
            }
        }
    }

    public override void LoadEnvironmentVariables()
    {
        ObservationStacks = Mathf.RoundToInt(EnvironmentParameters.GetWithDefault("pixel_observation_stacks", ObservationStacks));
        StackedVectors = Mathf.RoundToInt(EnvironmentParameters.GetWithDefault("pixel_stacked_vectors", StackedVectors));
        RenderTextureSizeX = Mathf.RoundToInt(EnvironmentParameters.GetWithDefault("pixel_render_texture_size_x", RenderTextureSizeX));
        RenderTextureSizeY = Mathf.RoundToInt(EnvironmentParameters.GetWithDefault("pixel_render_texture_size_y", RenderTextureSizeY));
    }


    //TODO: Not tested for different agents
    protected override void WriteDiscreteActionMaskSingleView(IDiscreteActionMask actionMask)
    {
        for (int i = 0; i < TasksProjectSettingsOrdering.Count(); i++)
        {
            ITask task = TasksProjectSettingsOrdering[i];
            actionMask.SetActionEnabled(branch: 0, actionIndex: i, isEnabled: Tasks.Where(x => x.GetType() == task.GetType()).Any(x => !x.IsIdle));
        }

        //At least one action must be enabled
        if (Tasks.All(x => x.IsIdle)) { actionMask.SetActionEnabled(branch: 0, actionIndex: 0, isEnabled: true); }
    }

    protected override void WriteDiscreteActionMaskMultiView(IDiscreteActionMask actionMask)
    {
        for (int i = 0; i < TasksProjectSettingsOrdering.Count(); i++)
        {
            bool isEnabled = IsSupervisorGuided ? TasksProjectSettingsOrdering[i].IsActive : !TasksProjectSettingsOrdering[i].IsIdle;
            actionMask.SetActionEnabled(branch: 0, actionIndex: i, isEnabled: isEnabled);
        }

        //At least one action must be enabled
        if (Tasks.All(x => x.IsIdle)) { actionMask.SetActionEnabled(branch: 0, actionIndex: 0, isEnabled: true); }
    }

    protected virtual bool IsHeuristicMode()
    {
        return gameObject.GetComponent<BehaviorParameters>().BehaviorType == BehaviorType.HeuristicOnly;
    }

    protected override float GetReward()
    {
        float reward = base.GetReward();
        reward -= ObjectsAtGaze.IsNullOrEmpty() ? NullObservationPenalty : 0;

        return reward;
    }


    private RenderTexture CreateRenderTexture(int index, List<RenderTexture> renderTextures, string name)
    {
        Vector2Int renderTextureSize = new(RenderTextureSizeX, RenderTextureSizeY);

        if (index < renderTextures.Count)
        {
            ResizeRenderTexture(renderTextures[index], renderTextureSize);
            return renderTextures[index];
        }

        string rtName = $"{name}_{index}";
        string assetPath = $"Assets/Resources/{rtName}.renderTexture";

        // 1. Try loading from Resources
        RenderTexture existingRT = Resources.Load<RenderTexture>(rtName);
        if (existingRT != null)
        {
            renderTextures.Add(existingRT);
            ResizeRenderTexture(existingRT, renderTextureSize);
            return existingRT;
        }

#if UNITY_EDITOR

        // 2. Clone base RenderTexture
        RenderTexture baseRT = renderTextures[0];
        RenderTexture newRT = new RenderTexture(baseRT)
        {
            name = rtName
        };

        // 3. Save as asset
        AssetDatabase.CreateAsset(newRT, assetPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // 4. Load it properly from Resources and add it
        RenderTexture loadedRT = Resources.Load<RenderTexture>(rtName);
        ResizeRenderTexture(loadedRT, renderTextureSize);
        renderTextures.Add(loadedRT);

        return loadedRT;
#else
        return null;
#endif
    }

    private void ResizeRenderTexture(RenderTexture rt, Vector2Int size)
    {
        rt.Release();

        rt.width = size.x;
        rt.height = size.y;

        rt.Create();
    }

    private Tuple<float, float> CaclulateEncodingTimes(int targetTextureIndex, Vector2 absoluteGaze)
    {
        float distance = CalculateDistanceBetweenPositions(targetTextureIndex, _targetGazePixelPosition, GetGazePixelOffset(absoluteGaze));

        float eccentricity = VisualDistance(distance);
        float encodingTime = CalculateEMMAEncodingTime(eccentricity);

        float executionTime = EXECUTIONTIMEEMMA + SACCADETIMEEMMA * eccentricity;
        float saccadeTime = PREPERATIONTIME + executionTime;

        if (encodingTime < PREPERATIONTIME)
        {
            return new Tuple<float, float>(encodingTime, 0);
        }

        if (encodingTime > saccadeTime)
        {
            float remainingEncodingTime = CalculateEMMAEncodingTime(0);
            encodingTime = (1 - (saccadeTime / encodingTime)) * remainingEncodingTime;
        }

        //Debug.Log("indexSource: " + indexSource + "; indexTaget: " + indexTaget + "; distance: " + distance + "encodingTime: " + encodingTime);

        return new Tuple<float, float>(encodingTime, saccadeTime);
    }

    private Vector2 GetGazeViewport(Vector2Int gazePixelPosition)
    {
        DisplayConfiguration config = GetDisplayConfigurationForCurrentState();

        Vector2 viewport = new Vector2(
            (config.WidthPixel / 2 + (float)gazePixelPosition.x) / config.WidthPixel,
            (config.HeightPixel / 2 + (float)gazePixelPosition.y) / config.HeightPixel
        );

        return viewport;
    }

    private Vector2Int GetGazePixelOffset(Vector2 viewport)
    {
        DisplayConfiguration config = GetDisplayConfigurationForCurrentState();

        float pixelX = (viewport.x * config.WidthPixel) - (config.WidthPixel / 2f);
        float pixelY = (viewport.y * config.HeightPixel) - (config.HeightPixel / 2f);

        return Vector2Int.RoundToInt(new Vector2(pixelX, pixelY));
    }

    private void BuildGazeSamplePositions()
    {
        _gazeSamplePositions.Clear();

        // Center point first.
        _gazeSamplePositions.Add(_targetGazePixelPosition);

        int fovealRadiusPixels = (int)GetFovealRadiusPixel(1);
        List<Vector2Int> spiralSamples = GenerateFovealSamplePositions(
            _targetGazePixelPosition,
            SampleCount,
            fovealRadiusPixels
        );

        _gazeSamplePositions.AddRange(spiralSamples);
    }

    private void AddUIObjectsInFovea(HashSet<GameObject> objectsInFovea, List<GraphicRaycaster> raycasters)
    {
        Camera displayCam = _cameraInfos[_currentTaskIndex].DisplayCamera;

        for (int i = 0; i < _gazeSamplePositions.Count; i++)
        {
            Vector2 viewport = GetGazeViewport(_gazeSamplePositions[i]);
            Vector3 screenPos = displayCam.ViewportToScreenPoint(viewport);

            objectsInFovea.UnionWith(
                GetUIElementsAtGaze(raycasters, screenPos, displayCam)
            );
        }
    }

    private void AddPhysicsObjectsInFoveaBatched(HashSet<GameObject> objectsInFovea)
    {
        int rayCount = _gazeSamplePositions.Count;
        if (rayCount == 0)
        {
            return;
        }

        PrepareGazeRaycasts(rayCount);
        ExecuteGazeRaycasts();

        for (int rayIndex = 0; rayIndex < rayCount; rayIndex++)
        {
            ProcessGazeRay(rayIndex, objectsInFovea);
        }
    }

    private void PrepareGazeRaycasts(int rayCount)
    {
        EnsureRaycastBuffers(rayCount);
        EnsureGazeRayBuffer(rayCount);

        // DetailedVisionMesh colliders are separate collider proxies,
        // so update them before performing the raycasts.
        SyncDetailedVisionColliders();

        Camera displayCam = _cameraInfos[_currentTaskIndex].DisplayCamera;

        QueryParameters queryParameters = new QueryParameters(
            layerMask: 1 << VISIONLAYER,
            hitMultipleFaces: false,
            hitTriggers: QueryTriggerInteraction.Collide,
            hitBackfaces: true
        );

        for (int i = 0; i < rayCount; i++)
        {
            Vector2 viewport = GetGazeViewport(_gazeSamplePositions[i]);
            Ray ray = displayCam.ViewportPointToRay(viewport);

            // Store the ray because we need the same ray later
            // for Renderer.bounds.IntersectRay().
            _gazeRays[i] = ray;

            _gazeRayCommands[i] = new RaycastCommand(
                from: ray.origin,
                direction: ray.direction,
                queryParameters: queryParameters,
                distance: 1000f
            );
        }
    }

    private void ExecuteGazeRaycasts()
    {
        JobHandle handle = RaycastCommand.ScheduleBatch(
            _gazeRayCommands,
            _gazeRayResults,
            MinRaycastsPerJob,
            MaxPhysicsHitsPerGazeRay,
            default
        );

        handle.Complete();
    }

    private HashSet<string> GetTransparentVisionTags()
    {
        return Tasks
            .DistinctBy(x => x.GetType())
            .OfType<ICRTask>()
            .SelectMany(x => x.TransparentTagsForVision)
            .ToHashSet();
    }

    private void ProcessGazeRay(int rayIndex, HashSet<GameObject> objectsInFovea)
    {
        Ray ray = _gazeRays[rayIndex];

        GameObject closestOpaqueObject = null;
        float closestOpaqueDistance = float.MaxValue;

        List<(GameObject gameObject, float distance)> transparentHits = new();

        FindPhysicsHits(
            rayIndex,
            transparentHits,
            ref closestOpaqueObject,
            ref closestOpaqueDistance
        );

        FindRendererHits(
            ray,
            transparentHits,
            ref closestOpaqueObject,
            ref closestOpaqueDistance
        );

        AddVisibleHits(
            objectsInFovea,
            transparentHits,
            closestOpaqueObject,
            closestOpaqueDistance
        );
    }

    private void FindPhysicsHits(int rayIndex, List<(GameObject gameObject, float distance)> transparentHits, ref GameObject closestOpaqueObject, ref float closestOpaqueDistance)
    {
        int resultStart = rayIndex * MaxPhysicsHitsPerGazeRay;

        for (int hitIndex = 0; hitIndex < MaxPhysicsHitsPerGazeRay; hitIndex++)
        {
            RaycastHit hit = _gazeRayResults[resultStart + hitIndex];

            if (hit.collider == null)
            {
                break;
            }

            GameObject hitObject = GetVisionObjectForCollider(hit.collider);
            if (hitObject == null)
            {
                continue;
            }

            AddHit(hitObject, hit.distance, transparentHits, ref closestOpaqueObject, ref closestOpaqueDistance);
        }
    }

    private void FindRendererHits( Ray ray, List<(GameObject gameObject, float distance)> transparentHits, ref GameObject closestOpaqueObject, ref float closestOpaqueDistance)
    {
        for (int i = 0; i < _visionRenderers.Count; i++)
        {
            Renderer rend = _visionRenderers[i];

            if (rend == null ||
                !rend.enabled ||
                !rend.gameObject.activeInHierarchy)
            {
                continue;
            }

            // Detailed meshes are already handled by their accurate MeshCollider.
            if (rend.CompareTag("DetailedVisionMesh"))
            {
                continue;
            }

            if (!rend.bounds.IntersectRay(ray, out float distance))
            {
                continue;
            }

            AddHit(rend.gameObject, distance, transparentHits, ref closestOpaqueObject, ref closestOpaqueDistance);
        }
    }

    private void AddHit(GameObject hitObject, float distance, List<(GameObject gameObject, float distance)> transparentHits, ref GameObject closestOpaqueObject, ref float closestOpaqueDistance)
    {
        if (_transparentTags.Contains(hitObject.tag))
        {
            transparentHits.Add((hitObject, distance));
            return;
        }

        if (distance < closestOpaqueDistance)
        {
            closestOpaqueDistance = distance;
            closestOpaqueObject = hitObject;
        }
    }

    private void AddVisibleHits(HashSet<GameObject> objectsInFovea, List<(GameObject gameObject, float distance)> transparentHits, GameObject closestOpaqueObject, float closestOpaqueDistance)
    {
        foreach ((GameObject gameObject, float distance) in transparentHits)
        {
            if (distance <= closestOpaqueDistance)
            {
                AddObservedObject(objectsInFovea, gameObject);
            }
        }

        if (closestOpaqueObject != null)
        {
            AddObservedObject(objectsInFovea, closestOpaqueObject);
        }
    }

    private void EnsureGazeRayBuffer(int rayCount)
    {
        if (_gazeRays == null || _gazeRays.Length != rayCount)
        {
            _gazeRays = new Ray[rayCount];
        }
    }

    private void AddObservedObject(HashSet<GameObject> objectsInFovea, GameObject gameObject)
    {
        objectsInFovea.Add(gameObject);
        objectsInFovea.UnionWith(gameObject.GetAllParents("SpawnContainer"));
    }

    private GameObject GetVisionObjectForCollider(Collider collider)
    {
        if (_visionColliderRenderers.TryGetValue(collider, out Renderer renderer) && renderer != null)
        {
            return renderer.gameObject;
        }

        return collider.gameObject;
    }

    private void SyncDetailedVisionColliders()
    {
        for (int i = _detailedVisionColliders.Count - 1; i >= 0; i--)
        {
            DetailedVisionColliderInfo info = _detailedVisionColliders[i];

            if (info.Renderer == null || info.Collider == null)
            {
                if (info.Collider != null)
                {
                    _visionColliderRenderers.Remove(info.Collider);
                }

                _detailedVisionColliders.RemoveAt(i);
                continue;
            }

            Transform source = info.Renderer.transform;
            Transform target = info.Collider.transform;

            target.SetPositionAndRotation(source.position, source.rotation);
            target.localScale = source.lossyScale;
        }

        // The detailed colliders are separate from the moving Rigidbody hierarchy,
        // so synchronize their current transforms immediately before the raycast.
        Physics.SyncTransforms();
    }

    private void EnsureRaycastBuffers(int rayCount)
    {
        int resultCount = rayCount * MaxPhysicsHitsPerGazeRay;

        if (!_gazeRayCommands.IsCreated || _gazeRayCommands.Length != rayCount)
        {
            if (_gazeRayCommands.IsCreated)
            {
                _gazeRayCommands.Dispose();
            }

            _gazeRayCommands = new NativeArray<RaycastCommand>(
                rayCount,
                Allocator.Persistent,
                NativeArrayOptions.UninitializedMemory
            );
        }

        if (!_gazeRayResults.IsCreated || _gazeRayResults.Length != resultCount)
        {
            if (_gazeRayResults.IsCreated)
            {
                _gazeRayResults.Dispose();
            }

            _gazeRayResults = new NativeArray<RaycastHit>(
                resultCount,
                Allocator.Persistent,
                NativeArrayOptions.ClearMemory
            );
        }
    }

    private void Start()
    {
        //base.Start();

        for (int i = 0; i < 32; i++)
        {
            Physics.IgnoreLayerCollision(VISIONLAYER, i, true);
        }

        RenderTexture current = _cameraInfos[0].FoveatedRenderTexture;
        _targetGazePixelPosition = _previousTargetGazePixelPosition = _gazePixelPosition = new Vector2Int(0, 0);
        //CreateGazeCanvas();
        CreateGazeOverlay();
        _supervisorAgent = SupervisorAgent.GetSupervisor();

        // Build the initial renderer cache and detailed occlusion meshes immediately.
        AddVisionColliders();
    }

    private void FixedUpdate()
    {
        if (IsPaused)
        {
            ObjectsAtGaze.Clear();
            return;
        }

        if (RecordGaze) GazeRecorder.RecordGaze(_gazeUV, TasksProjectSettingsOrdering.Select(x => x.StateInformation).ToList());

        _visionColliderRefreshTimer += Time.fixedDeltaTime;
        if (_visionColliderRefreshTimer >= VisionColliderRefreshInterval)
        {
            AddVisionColliders();
            _visionColliderRefreshTimer = 0f;
        }

        _decisionRequestTimer = IsTaskVisible() ? _decisionRequestTimer + Time.fixedDeltaTime : 0;

        if (_decisionRequestTimer > _decisionRequestTime)
        {
            _updateVision = true;
        }
    }

    private void LateUpdate()
    {
        if (IsPaused)
        {
            return;
        }

        if (ShowFocusedObject)
        {
            UpdateDotPosition();

            if (ShowPerceivedObjects)
            {
                UpdateTargetMarkers();
            }
            else
            {
                _gazeMarkerManager.HideMarkers();
            }
        }

        if (!_updateVision)
        {
            return;
        }

        _gazePixelPosition = _targetGazePixelPosition;
        _gazeUV = _targetGazeUV;
        // Keep perception and visualization on the same current camera/transform state.
        ObjectsAtGaze = GetGameObjectsInFovealArea();

        EncodeLegacy();
        SetReward(GetReward());
        UpdateFoveatedBlur();

        RequestDecision();
        _decisionRequestTimer = IsHeuristicMode() ? _decisionRequestTimer : 0;
        _updateVision = false;
    }

    private void UpdateFoveatedBlur()
    {
        for (int i = 0; i < _cameraInfos.Count(); i++)
        {
            var info = _cameraInfos[i];

            if (i == _currentTaskIndex)
            {
                ApplyFoveatedVisionEffect(info, GetFovealRadiusViewPort(2.5f));
            }
            else
            {
                ApplyFoveatedVisionEffect(info, 0);
            }
        }
    }

    private void ApplyFoveatedVisionEffect(CameraCaptureInfo info, float radius)
    {
        info.FoveatedVisionEffect.GazeUV = GetGazeViewport(_targetGazePixelPosition);
        info.FoveatedVisionEffect.FovealRadius = radius;

        RenderTexture rawRT = info.RawRenderTexture;
        RenderTexture foveatedRT = info.FoveatedRenderTexture;

        info.FoveatedVisionEffect.Apply(rawRT, foveatedRT);
    }

    private void UpdateDotPosition()
    {
        // Ensure overlay uses current display camera
        _overlayCanvas.worldCamera = _cameraInfos[_currentTaskIndex].DisplayCamera;

        DisplayConfiguration config = GetDisplayConfigurationForCurrentState();

        float x = (float)_gazePixelPosition.x / config.WidthPixel * _overlayCanvas.pixelRect.width;
        float y = (float)_gazePixelPosition.y / config.HeightPixel * _overlayCanvas.pixelRect.height;

        _dot.transform.localPosition = new Vector3(x, y, 0f);
        //_dot.GetComponent<RectTransform>().anchoredPosition = new Vector3(x, y, 0);
    }

    private void UpdateTargetMarkers()
    {
        Camera camera = _cameraInfos[_currentTaskIndex].DisplayCamera;

        _gazeMarkerManager.UpdateMarkers(
            ObjectsAtGaze,
            camera
        );
    }

    /// <summary>
    /// Refreshes renderers used for gaze detection and creates accurate
    /// MeshColliders for objects tagged as DetailedVisionMesh.
    /// </summary>
    private void AddVisionColliders()
    {
        List<string> ignoreTags = Tasks
            .DistinctBy(x => x.GetType())
            .OfType<ICRTask>()
            .SelectMany(x => x.IgnoredTagsForVision)
            .ToList();

        List<Renderer> renderers = GameObject
            .FindObjectsByType<Renderer>(FindObjectsSortMode.None)
            .Where(r =>
                r.enabled &&
                r.gameObject.activeInHierarchy &&
                !ignoreTags.Contains(r.tag) &&
                r.sharedMaterial != null &&
                (!r.sharedMaterial.HasProperty("_Color") || r.sharedMaterial.color.a > 0 || r.CompareTag("Observable")))
            .ToList();

        // Renderer bounds are the primary representation for gaze detection.
        _visionRenderers.Clear();
        _visionRenderers.AddRange(renderers);

        HashSet<Renderer> currentDetailedRenderers = new HashSet<Renderer>(
            renderers.Where(r => r.CompareTag("DetailedVisionMesh"))
        );

        // Remove detailed colliders whose source renderer no longer exists or is no longer eligible.
        for (int i = _detailedVisionColliders.Count - 1; i >= 0; i--)
        {
            DetailedVisionColliderInfo info = _detailedVisionColliders[i];

            if (info.Renderer != null && currentDetailedRenderers.Contains(info.Renderer))
            {
                continue;
            }

            if (info.Collider != null)
            {
                _visionColliderRenderers.Remove(info.Collider);
                Destroy(info.Collider.gameObject);
            }

            _detailedVisionColliders.RemoveAt(i);
        }

        // Only DetailedVisionMesh objects get physics colliders.
        // The colliders live outside the moving Rigidbody hierarchy and are synchronized
        // immediately before each gaze raycast.
        foreach (Renderer rend in currentDetailedRenderers)
        {
            if (_detailedVisionColliders.Any(x => x.Renderer == rend))
            {
                continue;
            }

            MeshFilter mf = rend.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null)
            {
                continue;
            }

            GameObject visionGO = new GameObject($"VisionCollider ({rend.name})");
            visionGO.transform.SetParent(GetVisionCollidersRoot(), true);
            visionGO.layer = VISIONLAYER;
            visionGO.tag = rend.tag;
            visionGO.transform.SetPositionAndRotation(rend.transform.position, rend.transform.rotation);
            visionGO.transform.localScale = rend.transform.lossyScale;

            MeshCollider mc = visionGO.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;

            DetailedVisionColliderInfo info = new DetailedVisionColliderInfo
            {
                Renderer = rend,
                Collider = mc
            };

            _detailedVisionColliders.Add(info);
            _visionColliderRenderers[mc] = rend;
        }
    }

    private Transform GetVisionCollidersRoot()
    {
        if (_visionCollidersRoot != null)
        {
            return _visionCollidersRoot;
        }

        GameObject root = new GameObject("VisionColliders");

        _visionCollidersRoot = root.transform;
        return _visionCollidersRoot;
    }

    private void CollectEmbeddings(VectorSensor sensor)
    {
        int count = Mathf.Min(SampleCount / 2, ObjectsAtGaze.Count);

        // Extract names to embed
        string[] names = new string[count];
        for (int i = 0; i < count; i++)
        {
            names[i] = ObjectsAtGaze[i].name.ToLower();
        }

        names = names.Distinct().ToArray();

        // Get batched embeddings
        float[][] embeddings = _pythonEmbeddingManager.GetEmbeddings(names);

        // Add to sensor
        for (int i = 0; i < SampleCount / 2; i++)
        {
            if (i < names.Length)
            {
                float[] emb = embeddings[i];
                //Debug.Log("emb[0]: " + emb[0]);

                sensor.AddObservation(emb);
            }
            else
            {
                sensor.AddObservation(new float[PythonEmbeddingManager.EmbeddingSize]);
            }
        }
    }

    private List<GameObject> GetUIElementsAtGaze(List<GraphicRaycaster> raycasters, Vector2 screenPosition, Camera camera)
    {
        _pointerEventData = new PointerEventData(_eventSystem);
        _pointerEventData.position = screenPosition;

        List<RaycastResult> results = new List<RaycastResult>();
        List<GraphicRaycaster> rayCasters = GetRaycastersAtScreenPosition(raycasters, screenPosition, camera);

        foreach (GraphicRaycaster rayCaster in rayCasters)
        {
            rayCaster.Raycast(_pointerEventData, results);
        }

        return results.Select(x => x.gameObject).ToList();
    }

    private void CreateGazeOverlay()
    {
        _canvasGO = new GameObject("GazeOverlayCanvas");
        _overlayCanvas = _canvasGO.AddComponent<Canvas>();
        _overlayCanvas.renderMode = RenderMode.ScreenSpaceCamera;
        _overlayCanvas.worldCamera = _cameraInfos[_currentTaskIndex].DisplayCamera;
        _overlayCanvas.planeDistance = 0.1f;
        _overlayCanvas.sortingOrder = 1;

        //_canvasGO.AddComponent<GraphicRaycaster>();

        _dot = new GameObject("GazeDot");
        _dot.transform.SetParent(_canvasGO.transform);
        Image redImage = _dot.AddComponent<Image>();
        redImage.color = Color.red;
        redImage.raycastTarget = false;

        int dotFactor = Screen.width/640;
        _dot.transform.localScale = new Vector3(2 * dotFactor, 2 * dotFactor, 1f);


        RectTransform rt = redImage.rectTransform;
        rt.sizeDelta = new Vector2(5, 5);

        _gazeMarkerManager = new GazeMarkerManager(_overlayCanvas);

        AssignEventSystem();
    }

    private void AssignEventSystem()
    {
        _eventSystem = EventSystem.current;
        if (_eventSystem == null)
        {
            GameObject esGO = new GameObject("EventSystem");
            _eventSystem = esGO.AddComponent<EventSystem>();
            esGO.AddComponent<StandaloneInputModule>();
        }
    }

    List<GraphicRaycaster> GetRaycastersAtScreenPosition(List<GraphicRaycaster> rayCasters, Vector2 screenPos, Camera cam)
    {
        List<GraphicRaycaster> result = new();

        foreach (var rayCaster in rayCasters)
        {
            if (rayCaster == null || !rayCaster.isActiveAndEnabled)
                continue;

            Canvas canvas = rayCaster.GetComponent<Canvas>();

            if (canvas == null || canvas.GetComponent<RectTransform>() == null)
                continue;

            // Check if the screen position overlaps this canvas
            if (RectTransformUtility.RectangleContainsScreenPoint(canvas.GetComponent<RectTransform>(), screenPos, cam))
            {
                result.Add(rayCaster);
            }
        }

        return result;
    }

    private Vector3 PixelToWorld(Vector2Int pixel, int camIndex)
    {
        Camera cam = _cameraInfos[camIndex].RenderCamera;
        RenderTexture rt = _cameraInfos[camIndex].FoveatedRenderTexture;

        Vector2 viewport = new Vector2(
            (float)pixel.x / rt.width,
            (float)pixel.y / rt.height
        );

        return cam.ViewportToWorldPoint(new Vector3(viewport.x, viewport.y, cam.nearClipPlane + 11f)); // just in front of camera
    }

    private Vector2 ConvertPixelRadiusToViewportRadius(float pixelRadius, Camera camera)
    {
        RenderTexture rt = camera.targetTexture;

        // Viewport is normalized: (0..1) range
        float viewportRadiusX = pixelRadius / rt.width;
        float viewportRadiusY = pixelRadius / rt.height;

        return new Vector2(viewportRadiusX, viewportRadiusY);
    }

    private float ConvertPixelRadiusToViewport(float pixelRadius)
    {
        DisplayConfiguration config = GetDisplayConfigurationForCurrentState();

        // Normalize using the smaller of width or height to maintain circular shape
        float minDimension = Mathf.Min(config.WidthPixel, config.HeightPixel);
        return pixelRadius / minDimension;
    }

    private Tuple<int, Vector2> ApplyGazeAction(Vector2Int delta)
    {
        if (DisplayAlignment == DisplayAlignment.Horizontal)
        {
            return ApplyHorizontalGazeAction(delta);
        }
        else
        {
            return ApplyVerticalGazeAction(delta);
        }
    }

    private Tuple<int, Vector2> ApplyHorizontalGazeAction(Vector2Int delta)
    {
        DisplayConfiguration config = GetDisplayConfigurationForCurrentState();
        Vector2Int newGaze = _targetGazePixelPosition + delta;
        int index = _currentTaskIndex;

        if (newGaze.x >= config.WidthPixel / 2 && _currentTaskIndex < _cameraInfos.Length - 1)
        {
            index++;
            newGaze.x = newGaze.x - config.WidthPixel;
        }
        else if (newGaze.x < -config.WidthPixel / 2 && _currentTaskIndex > 0)
        {
            index--;
            newGaze.x = config.WidthPixel + newGaze.x;
        }

        //Debug.Log($"_currentTextureIndex: {_currentTextureIndex}; _gazePixelPosition: {_gazePixelPosition}: currentTex.width: {currentTex.width}");

        return new(index, GetGazeViewport(newGaze));
    }

    private Tuple<int, Vector2> ApplyVerticalGazeAction(Vector2Int delta)
    {
        RenderTexture currentTex = _cameraInfos[_currentTaskIndex].FoveatedRenderTexture;
        Vector2Int newGaze = _targetGazePixelPosition + delta;
        int index = _currentTaskIndex;

        if (newGaze.y >= currentTex.height / 2 && _currentTaskIndex < _cameraInfos.Length - 1)
        {
            index++;
            newGaze.y = newGaze.y - currentTex.height;
        }
        else if (newGaze.y < -currentTex.height / 2 && _currentTaskIndex > 0)
        {
            index--;
            RenderTexture prev = _cameraInfos[_currentTaskIndex].FoveatedRenderTexture;
            newGaze.y = prev.height + newGaze.y;
        }

        return new(index, GetGazeViewport(newGaze));
    }

    private void CreatePreview(RenderTexture renderTexture, string name)
    {
        GameObject preview = new GameObject($"Vision Agent Observation Space {name} Preview");

        preview.transform.SetParent(gameObject.transform.parent);

        RawImage rawImage = preview.AddComponent<RawImage>();
        rawImage.texture = renderTexture;

        RectTransform rectTransform = rawImage.rectTransform;
        rectTransform.sizeDelta = new Vector2(
            renderTexture.width,
            renderTexture.height
        );
    }

    private void CreateRenderTextureSensor(RenderTexture renderTexture, int index)
    {
        if (_renderTextureSensors == null || _renderTextureSensors.Length != Tasks.Length)
        {
            _renderTextureSensors = new RenderTextureSensorComponent[Tasks.Length];
        }

        _renderTextureSensors[index] = gameObject.AddComponent<RenderTextureSensorComponent>();
        _renderTextureSensors[index].RenderTexture = renderTexture;
        _renderTextureSensors[index].ObservationStacks = ObservationStacks;
        _renderTextureSensors[index].SensorName = $"{TasksProjectSettingsOrdering[index].GetType().Name}_{index}";
        //_renderTextureSensors[index].CompressionType = SensorCompressionType.None;
    }

    private Camera CloneCamera(Camera originalCamera, ITask task, RenderTexture renderTexture)
    {
        //Camera targetCamera = TrainingMode ? originalCamera : Instantiate(originalCamera, task.GetGameObject().transform.parent.GetChildInHierarchyByName("SpawnContainer"));
        Camera targetCamera = Instantiate(originalCamera, task.GetGameObject().transform.parent.GetChildInHierarchyByName("SpawnContainer"));

        targetCamera.rect = MultiScreen ? targetCamera.rect : new Rect(0, 0, 1, 1);
        targetCamera.targetTexture = renderTexture;
        FoveatedVisionEffect foveatedVisionEffect = targetCamera.gameObject.AddComponent<FoveatedVisionEffect>();
        foveatedVisionEffect.FovealRadius = ConvertPixelRadiusToViewport(GetFovealRadiusPixel()); ;
        foveatedVisionEffect.FoveatedShader = _foveatedShader;

        return targetCamera;
    }

    private void SaveTextureToPNG(Texture2D tex, string filename)
    {
        byte[] bytes = tex.EncodeToPNG();
        string path = Path.Combine(Application.persistentDataPath, filename);
        File.WriteAllBytes(path, bytes);
        Debug.Log($"Saved PNG to: {path}");
    }

    private bool IsTaskVisible()
    {
        if (CRUtil.IsSingleView(_supervisorAgent))
        {
            return Tasks[_currentTaskIndex].IsActive;
        }

        return true;
    }

    protected RenderTexture GetRenderTextureForCurrentState()
    {
        return UseVisionAgentPerTask ? _foveatedRT[1] : _foveatedRT[_currentTaskIndex];
    }

    private float GetFovealRadiusViewPort(float visualAngleDegrees = 2.5f)
    {
        return ConvertPixelRadiusToViewport(GetFovealRadiusPixel(visualAngleDegrees));
    }

    private float GetFovealRadiusPixel(float visualAngleDegrees = 2.5f)
    {
        return CRUtil.CMToPixel(CRUtil.GetFovealRadiusInCM(GetDisplayConfigurationForCurrentState().DistanceToUserMeter, visualAngleDegrees), GetDisplayConfigurationForCurrentState()); // / GetDisplayRenderTextureRatioForCurrentState();
    }

    /// <summary>
    /// Legacy function to encode the visual state space for the old version of the agent.
    /// </summary>
    private void EncodeLegacy()
    {
        FocusableObjects.Where(x => x != null).ToList().ForEach(x => x.DeactivateAllElements());

        foreach (GameObject gameObject in ObjectsAtGaze)
        {
            if (!FocusableObjects.IsNullOrEmpty() && FocusableObjects[_currentTaskIndex] != null)
            {
                FocusableObjects[_currentTaskIndex].ActivateElement(gameObject);
            }
        }
    }

    private void OnDestroy()
    {
        DisposeRaycastBuffers();

        foreach (DetailedVisionColliderInfo info in _detailedVisionColliders)
        {
            if (info?.Collider != null)
            {
                Destroy(info.Collider.gameObject);
            }
        }

        _detailedVisionColliders.Clear();
        _visionColliderRenderers.Clear();
    }

    private void DisposeRaycastBuffers()
    {
        if (_gazeRayCommands.IsCreated)
        {
            _gazeRayCommands.Dispose();
        }

        if (_gazeRayResults.IsCreated)
        {
            _gazeRayResults.Dispose();
        }
    }

    private void KeyboardHeuristic(in ActionBuffers actionsOut)
    {
        Tuple<int, Vector2> result = ApplyGazeAction(new Vector2Int((int)_currentInput.x * GetDisplayConfigurationForCurrentState().WidthPixel / 50, (int)_currentInput.y * GetDisplayConfigurationForCurrentState().HeightPixel / 50));

        var continuousActionsOut = actionsOut.ContinuousActions;
        var discreteActionsOut = actionsOut.DiscreteActions;

        continuousActionsOut[0] = result.Item2.x;
        continuousActionsOut[1] = result.Item2.y;
        discreteActionsOut[0] = result.Item1;
    }

    //Currently only works for single task
    private void MouseHeuristic(in ActionBuffers actionsOut)
    {
        var continuousActionsOut = actionsOut.ContinuousActions;
        var discreteActionsOut = actionsOut.DiscreteActions;

        Vector2 mousePosition = Mouse.current.position.ReadValue();
        Vector2Int mousePositionNorm = new Vector2Int((int)((mousePosition.x / Screen.width) * GetDisplayConfigurationForCurrentState().WidthPixel), (int)((mousePosition.y / Screen.height) * GetDisplayConfigurationForCurrentState().HeightPixel));
        Vector2 viewportPosition = GetGazeViewport(mousePositionNorm);

        continuousActionsOut[0] = viewportPosition.x - 0.5f;
        continuousActionsOut[1] = viewportPosition.y - 0.5f;
        discreteActionsOut[0] = 0; //change logic
    }
}
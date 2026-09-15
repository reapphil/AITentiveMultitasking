using UnityEngine;

public class SimulationSpeedMonitor : MonoBehaviour
{
    [field: SerializeField, ProjectAssign]
    [field: Tooltip("Enable or disable simulation speed logging.")]
    public bool LogSimulationSpeed { get; set; } = false;

    [field: SerializeField, ProjectAssign]
    [field: Tooltip("Log speed every LogEveryNFrames frames.")]
    public int LogEveryNFrames { get; set; } = 500;

    private double startRealTime;
    private double startGameTime;
    private double startUnscaledTime;

    private int startFrameCount;
    private long fixedUpdateCount;

    private double lastLogRealTime;
    private int lastLogFrameCount;
    private long lastLogFixedUpdateCount;

    private void Start()
    {
        startRealTime = Time.realtimeSinceStartupAsDouble;
        startGameTime = Time.timeAsDouble;
        startUnscaledTime = Time.unscaledTimeAsDouble;

        startFrameCount = Time.frameCount;

        lastLogRealTime = startRealTime;
        lastLogFrameCount = startFrameCount;

        Debug.Log(
            $"[Simulation Speed Monitor Started]\n" +
            $"Time.timeScale: {Time.timeScale}\n" +
            $"Time.captureFramerate: {Time.captureFramerate}\n" +
            $"Time.captureDeltaTime: {Time.captureDeltaTime}\n" +
            $"Time.fixedDeltaTime: {Time.fixedDeltaTime}\n" +
            $"Time.maximumDeltaTime: {Time.maximumDeltaTime}\n" +
            $"Application.targetFrameRate: {Application.targetFrameRate}"
        );
    }

    private void FixedUpdate()
    {
        fixedUpdateCount++;
    }

    private void Update()
    {
        if (!LogSimulationSpeed)
        {
            return;
        }

        if (LogEveryNFrames <= 0)
        {
            return;
        }

        if (Time.frameCount % LogEveryNFrames != 0)
        {
            return;
        }

        double currentRealTime = Time.realtimeSinceStartupAsDouble;

        // ---------------------------------------------------------------------
        // Elapsed times
        // ---------------------------------------------------------------------

        double realElapsed =
            currentRealTime - startRealTime;

        double gameElapsed =
            Time.timeAsDouble - startGameTime;

        double unscaledElapsed =
            Time.unscaledTimeAsDouble - startUnscaledTime;

        // ---------------------------------------------------------------------
        // Simulation speed
        // ---------------------------------------------------------------------

        double gameVsRealRatio =
            realElapsed > 0.0
                ? gameElapsed / realElapsed
                : 0.0;

        double unscaledVsRealRatio =
            realElapsed > 0.0
                ? unscaledElapsed / realElapsed
                : 0.0;

        // ---------------------------------------------------------------------
        // Frame rate
        // ---------------------------------------------------------------------

        int totalFrames =
            Time.frameCount - startFrameCount;

        double averageFrameRate =
            realElapsed > 0.0
                ? totalFrames / realElapsed
                : 0.0;

        double instantaneousFrameRate =
            Time.unscaledDeltaTime > 0.0f
                ? 1.0 / Time.unscaledDeltaTime
                : 0.0;

        // Average FPS since the previous log.
        double intervalRealElapsed =
            currentRealTime - lastLogRealTime;

        int intervalFrames =
            Time.frameCount - lastLogFrameCount;

        double intervalFrameRate =
            intervalRealElapsed > 0.0
                ? intervalFrames / intervalRealElapsed
                : 0.0;

        // ---------------------------------------------------------------------
        // Physics / FixedUpdate rate
        // ---------------------------------------------------------------------

        double averageFixedUpdatesPerRealSecond =
            realElapsed > 0.0
                ? fixedUpdateCount / realElapsed
                : 0.0;

        long intervalFixedUpdates =
            fixedUpdateCount - lastLogFixedUpdateCount;

        double intervalFixedUpdatesPerRealSecond =
            intervalRealElapsed > 0.0
                ? intervalFixedUpdates / intervalRealElapsed
                : 0.0;

        // ---------------------------------------------------------------------
        // Log
        // ---------------------------------------------------------------------

        Debug.Log(
            $"[Simulation Speed]\n" +
            $"\n" +
            $"--- Time ---\n" +
            $"Real elapsed:                {realElapsed:F3}s\n" +
            $"Unscaled elapsed:            {unscaledElapsed:F3}s\n" +
            $"Game elapsed:                {gameElapsed:F3}s\n" +
            $"Game / Real:                 {gameVsRealRatio:F3}x\n" +
            $"Unscaled / Real:             {unscaledVsRealRatio:F3}x\n" +
            $"\n" +
            $"--- Frame Rate ---\n" +
            $"Current FPS:                 {instantaneousFrameRate:F1}\n" +
            $"Average FPS:                 {averageFrameRate:F1}\n" +
            $"Interval average FPS:        {intervalFrameRate:F1}\n" +
            $"Total frames:                {totalFrames}\n" +
            $"\n" +
            $"--- Physics ---\n" +
            $"FixedUpdates total:          {fixedUpdateCount}\n" +
            $"FixedUpdates / real second:  {averageFixedUpdatesPerRealSecond:F1}\n" +
            $"FixedUpdates / sec interval: {intervalFixedUpdatesPerRealSecond:F1}\n" +
            $"\n" +
            $"--- Unity Time Settings ---\n" +
            $"Time.timeScale:              {Time.timeScale}\n" +
            $"Time.deltaTime:              {Time.deltaTime:F6}\n" +
            $"Time.unscaledDeltaTime:      {Time.unscaledDeltaTime:F6}\n" +
            $"Time.fixedDeltaTime:         {Time.fixedDeltaTime:F6}\n" +
            $"Time.maximumDeltaTime:       {Time.maximumDeltaTime:F6}\n" +
            $"Time.captureFramerate:       {Time.captureFramerate}\n" +
            $"Time.captureDeltaTime:       {Time.captureDeltaTime:F6}\n" +
            $"Application.targetFrameRate: {Application.targetFrameRate}"
        );

        // ---------------------------------------------------------------------
        // Update interval measurements
        // ---------------------------------------------------------------------

        lastLogRealTime = currentRealTime;
        lastLogFrameCount = Time.frameCount;
        lastLogFixedUpdateCount = fixedUpdateCount;
    }
}
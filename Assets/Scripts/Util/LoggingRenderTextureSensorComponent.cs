using UnityEngine;
using Unity.MLAgents.Sensors;

public class LoggingRenderTextureSensorComponent
    : RenderTextureSensorComponent
{
    [SerializeField]
    private int logEveryNSteps = 100;

    public override ISensor[] CreateSensors()
    {
        ISensor[] sensors = base.CreateSensors();

        for (int i = 0; i < sensors.Length; i++)
        {
            sensors[i] = new LoggingSensor(
                sensors[i],
                logEveryNSteps
            );
        }

        return sensors;
    }


    private class LoggingSensor : ISensor
    {
        private readonly ISensor innerSensor;
        private readonly int logEveryNSteps;

        private int step = 0;
        private int lastLoggedStep = -1;

        public LoggingSensor(
            ISensor innerSensor,
            int logEveryNSteps)
        {
            this.innerSensor = innerSensor;
            this.logEveryNSteps =
                Mathf.Max(1, logEveryNSteps);
        }


        public ObservationSpec GetObservationSpec()
        {
            return innerSensor.GetObservationSpec();
        }


        public string GetName()
        {
            return innerSensor.GetName();
        }


        public CompressionSpec GetCompressionSpec()
        {
            return innerSensor.GetCompressionSpec();
        }


        public void Update()
        {
            innerSensor.Update();
            step++;
        }


        public void Reset()
        {
            innerSensor.Reset();
            step = 0;
            lastLoggedStep = -1;
        }


        public int Write(ObservationWriter writer)
        {
            int elements = innerSensor.Write(writer);

            if (ShouldLog())
            {
                long bytes =
                    (long)elements * sizeof(float);

                Debug.Log(
                    $"[ML-OBS] Sensor={GetName()} | " +
                    $"Step={step} | " +
                    $"Mode=UNCOMPRESSED | " +
                    $"Elements={elements:N0} | " +
                    $"Bytes={bytes:N0} | " +
                    $"KiB={bytes / 1024.0:F2} | " +
                    $"MiB={bytes / (1024.0 * 1024.0):F3}"
                );

                lastLoggedStep = step;
            }

            return elements;
        }


        public byte[] GetCompressedObservation()
        {
            byte[] data =
                innerSensor.GetCompressedObservation();

            if (ShouldLog())
            {
                long bytes = data?.LongLength ?? 0;

                Debug.Log(
                    $"[ML-OBS] Sensor={GetName()} | " +
                    $"Step={step} | " +
                    $"Mode=COMPRESSED | " +
                    $"Bytes={bytes:N0} | " +
                    $"KiB={bytes / 1024.0:F2} | " +
                    $"MiB={bytes / (1024.0 * 1024.0):F3}"
                );

                lastLoggedStep = step;
            }

            return data;
        }


        private bool ShouldLog()
        {
            return
                step % logEveryNSteps == 0 &&
                lastLoggedStep != step;
        }
    }
}
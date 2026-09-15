using System.Collections.Generic;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.InputSystem;

public interface IVisionAgent
{
    GameObject gameObject { get; }

    bool MultiScreen { get; set; }

    bool UseVisionAgentPerTask { get; set; }

    GameObject[] TaskGameObjects { get; set; }

    GameObject[] TaskGameObjectsProjectSettingsOrdering { get; set; }

    List<DisplayConfiguration> DisplayConfigurations { get; set; }

    bool IsPaused { get; set; }

    int VectorObservationSize { get; set; }
}
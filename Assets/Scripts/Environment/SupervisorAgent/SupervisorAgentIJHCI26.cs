using System.Collections;
using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;
using TMPro;
using Unity.MLAgents.Policies;
using UnityEngine.InputSystem;
using System.Linq;
using System;
using UnityEngine.Rendering.Universal;


namespace Supervisor
{
    public class SupervisorAgentIJHCI26 : SupervisorAgent
    {
        public override void CollectObservations(VectorSensor sensor)
        {
            foreach (ITask task in Tasks)
            {
                task.AddTrueObservationsToSensor(sensor);
                sensor.AddObservation(task.Priority);
            }

            sensor.AddOneHotObservation(GetActiveTaskNumber(), TaskGameObjects.Length);
            sensor.AddObservation(_switchCount);
            sensor.AddObservation(TimeSinceLastSwitch);
        }
    }
}
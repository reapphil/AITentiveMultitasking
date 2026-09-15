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

    public class SupervisorAgentHHAI25 : SupervisorAgent
    {
        public override void CollectObservations(VectorSensor sensor)
        {
            foreach (ITask task in Tasks)
            {
                task.AddTrueObservationsToSensor(sensor);
            }

            sensor.AddObservation(_switchCount);
        }

        protected override float PeekLastRewards()
        {
            float reward = (float)((DecisionRequestIntervalInSeconds / (1 + Math.Exp(-(Math.Exp(2) * (TimeSinceLastSwitch - 0.5))))));
            return reward;
        }
    }


}
using System;
using System.Collections.Generic;
using Unity.MLAgents.Sensors;


public interface ICRTask : ITask
{
    /// <summary>
    /// Adds observations that are perceived by the agent (e.g. the belief state) to the sensor of the vision agent. This should reflect the agent's
    /// uncertainty about the environment and the task.
    /// </summary>
    /// <param name="sensor"> Sensor of the vision agent or any other agent working with the belief state of the tasks </param>
    void AddBeliefObservationsToSensor(VectorSensor sensor)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Indicates whether the task agent perceives the environment, resulting in a corresponding update to its belief state.
    /// </summary>
    bool IsVisible { get; set; }

    /// <summary>
    /// Returns the reward of the task that should be used to calculate the reward of the focus agent and its associated priority.
    /// </summary>
    /// <returns> Reward </returns>
    Queue<(float, int)> TaskRewardForFocusAgent { get; }

    /// <summary>
    /// The PixelVisionAgent ignores all objects with the tags defined in this list.
    /// </summary>
    List<string> IgnoredTagsForVision
    {
        get
        {
            return new();
        }
    }

    /// <summary>
    /// The PixelVisionAgent also returns objects located behind GameObjects whose tags are included in TransparentTagsForVision.
    /// </summary>
    List<string> TransparentTagsForVision
    {
        get
        {
            return new();
        }
    }

    /// <summary>
    /// Is only relevant if the Task implements concepts of CR. If true, the task does consider the focus agent to update its visibility state and 
    /// effect therefore how the belief state is updated.
    /// </summary>
    bool UseVisionAgent { get; set; }

    /// <summary>
    /// Is only relevant if the Task implements concepts of CR. Specifies the elements of a task that the focus agent can concentrate on. These 
    /// elements should be defined within the editor. If there are no visual elements and the task's general focus needs to be determined, add the 
    /// agent game object as a single entry to the FocusStateSpace. The task's belief state should then be updated accordingly.
    /// </summary>
    IVisualStateSpace FocusStateSpace { get; set; }
}

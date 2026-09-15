# Adding a Custom Task and Computationally Rational Model

The following steps are required to add a task to the AITentive environment:

1. Create a prefab variant of the `Task` prefab containing the 3D objects, scripts, and other components that define the task.
2. Add an agent script that defines the Markov decision process (MDP) for the task. The agent must implement `ITask` to communicate with the supervisor.
3. To model human perception and uncertainty, additionally implement `ICRTask` and connect the task to the generic vision and belief-state components described below.
4. Optionally implement `IStateInformation` to use the standardized behavior, reaction-time, and switching measurements.

A task does not need to use the supervisor to benefit from the toolkit. The main computational rationality (CR) components can also be used to build a standalone human-behavior model in which an agent acts on an internal, uncertain representation of the environment. The supervisor is an additional task-independent agent for applications such as Attention Management Systems, where attention must be coordinated across multiple tasks.

## Architecture

<p align="center">
    <img src="figures/architecture_2026.png" alt="Internal architecture, training and evaluation pipelines, and computational rationality tools of the toolkit." width="1200">
</p>

The architecture consists of three connected parts:

1. **Internal task environment:** Defines the tasks, task agents, optional supervisor, project configuration, and measurements.
2. **External training and evaluation:** Builds configured Unity player instances, trains models, and evaluates their behavior against target data.
3. **Computational rationality tools:** Provide generic vision and belief-state components for agents that act under partial observability.

### Internal Task Environment

Tasks extend the common `Task` prefab and implement `ITask`. The task agent can be controlled by a learned Unity ML-Agents policy or by human input. Tasks and their components are configured through `ProjectSettings`, either directly in Unity or through configuration files.

The supervisor is a task-independent agent that can coordinate several tasks. It observes the states supplied by all tasks, selects the currently active task, and receives task-specific rewards. This directly supports reinforcement learning-based Attention Management Systems, but the supervisor is optional when developing a CR model for a single task.

A CR task additionally implements `ICRTask`. This enables a task-independent vision agent to select relevant visual information and allows the task agent to act on an internal belief state instead of the complete true state.

The toolkit also contains standardized performance, behavior, reaction-time, and switching measurements. These measurements are described later on this page.

### External Training and Evaluation

The training and evaluation pipelines create Unity player instances from configuration files. During training, multiple player instances can run concurrently and communicate with Unity ML-Agents trainers or another external algorithm through the Python API.

The evaluation pipeline executes configured models or human-controlled tasks for a predefined number of actions or episodes. It records performance and behavior measurements as JSON or CSV files. The resulting behavior can be compared with a target, such as human data, using the toolkit's distance library.

### Computational Rationality Tools

Computationally rational agents should not necessarily act on the complete state of the Unity scene. Instead, they operate on an **internal environment** containing observations, memories, estimates, and probability distributions. The toolkit provides two generic building blocks for this purpose:

- a task-independent `PixelVisionAgent` that allocates gaze over a pixel stream and reports the objects currently visible at its gaze position; and
- a generic belief-state system based on `BeliefUpdater` and `BelievableObject<TBeliefState>`.

The driving example in the architecture figure illustrates their interaction. The vision agent observes the rendered scene. Its gaze determines which road elements and vehicles are visible. Visible information updates the internal environment, while uncertainty increases for objects that are not observed. The CR driving agent then chooses steering and acceleration actions from this internal state rather than from unrestricted access to the true environment.

## Creation of a Task Prefab Variant

<p align="center">
    <img src="figures/prefab.png" alt="Creation of a prefab variant." width="1200">
</p>

Tasks are defined as [prefabs](https://docs.unity3d.com/Manual/Prefabs.html), which are reusable asset containers acting as templates. Prefabs can be instantiated in a scene, and variants can add, remove, or modify elements of a base prefab. Changes to the base prefab are also applied to its variants unless they are overridden.

The project contains a base prefab under `Assets/Prefabs/Tasks` that defines the common building blocks of a task. Every task must therefore be a variant of this `Task` prefab.

To create a task prefab variant:

1. Right-click the `Task` prefab (**1**).
2. Navigate to **Create** (**2**).
3. Select **Prefab Variant** (**3**).
4. Create a directory named after the task.
5. Inside this directory, create a `Resources` directory and place the prefab variant there so that Unity can locate it at runtime.

The `Task` prefab contains the following parts:

- **Camera:** Provides a predefined camera that can be repositioned. Its post-processing components allow the supervisor to display inactive tasks in black and white and indicate an upcoming switch by coloring the target task white. The child object `Eye_Canvas` indicates whether a vision or focus agent currently attends to the task.
- **Agent:** An empty GameObject to which the task agent and its ML-Agents `Behavior Parameters` component are added.
- **Spawn Container:** An empty GameObject under which dynamically created task objects should be placed to keep the hierarchy organized.

## Task and CR Interfaces

A task agent communicates with the generic toolkit components through the following interfaces.

### `ITask`

`ITask` defines the communication between a task and the supervisor. The supervisor can activate or deactivate a task through `IsActive`. In the other direction, the task supplies its true state through:

```csharp
AddTrueObservationsToSensor(VectorSensor sensor)
```

The supervisor combines the observations of all tasks into its state. Together with the task-specific rewards placed in the `TaskRewardForSupervisorAgent` queue, it can learn which task should be active and when a switch should occur.

A task may implement `ITask` without using human constraints. This is useful for a fully observable baseline model, a task-solving agent, or a task controlled directly by a human.

### `ICRTask`

`ICRTask` defines the additional communication required by a computationally rational task. The task supplies belief-state information and other task-specific observations to the vision agent through:

```csharp
AddBeliefObservationsToSensor(VectorSensor sensor)
```

These observations complement the vision agent's pixel stream and represent information that cannot or should not be derived directly from the image input.

The `IsVisible` property indicates whether the task agent currently perceives the environment. This value can be used to control when the task's belief state is updated.


## Building an Internal Environment

The following components provide the generic belief-state functionality shown on the right side of the architecture figure.

### `BelievableObject<TBeliefState>`

A believable object represents an object whose true state is not always directly available to the CR agent. Instead, it maintains an internal belief state of type `TBeliefState`.

Concrete implementations provide methods to:

- initialize and reset the probability distribution;
- update the belief state over time;
- return the current estimated state;
- expose the normalized entropy of the belief distribution;
- return the probability assigned to the true state; and
- determine whether the believed state equals the true state.

Every believable object also has an `IsVisible` property. When the object is visible, the belief can be corrected using the true observation. When it is not visible, the state is propagated using the configured transition uncertainty. `IsVisible` can be set directly or supplied through a function using `SetIsVisibleProvider(...)`.

### `BeliefUpdater`

`BeliefUpdater` manages all believable objects in a task. It initializes them, updates each object according to its configured update period, resets their belief states at the beginning of an episode, and removes destroyed objects.

Objects are registered with:

```csharp
TBelievableObject RegisterBelievableObject<TBelievableObject>(
    GameObject gameObject,
    BelievableObjectConfig believableObjectConfig = null)
```

For example, a one-dimensional belief state can be added to an existing object as follows:

```csharp
BelievableObject = BeliefUpdater
    .RegisterBelievableObject<AbsoluteBelievableObject1D>(gameObject);
```

A specific `BelievableObjectConfig` can be passed for an individual object. Otherwise, the default configuration assigned to the `BeliefUpdater` is copied. The configuration includes the update period, number of samples, transition noise, noise decay, observation probability, represented range, and number of bins.

`BeliefUpdater.ObjectAdded` is raised whenever an object is registered. Other components can use this event to configure the object's visibility source or attach task-specific behavior.

### Included Believable-Object Types

The toolkit currently contains, among others, the following implementations:

- **`AbsoluteBelievableObject1D`:** Represents an object's absolute position along its local x-axis as a discretized probability distribution. It exposes the distribution, true and believed bins, normalized entropy, and the probability assigned to the true state.
- **`RelativeBelievableObject2DSparse`:** Represents the relative x/z position of an object based on its last observed position and estimated motion. It is useful for dynamic objects whose position should be represented relative to an observer, such as surrounding traffic.

Both implementations increase uncertainty when an object is not visible and correct their internal estimate when it becomes visible again.

The underlying discretized probability distributions are updated at runtime. The Unity Job System and Burst Compiler can be used by the belief-state implementations to parallelize these updates without precomputing all transition probabilities.

### Connecting Visibility to the Pixel Vision Agent

`VisibleProviderRegistrar` connects newly registered believable objects to the task-independent `PixelVisionAgent`. It subscribes to `BeliefUpdater.ObjectAdded` and assigns a visibility provider that checks whether the object is contained in the vision agent's `ObjectsAtGaze` collection:

```csharp
believableObject.SetIsVisibleProvider(
    () => pixelVisionAgent.ObjectsAtGaze.Contains(believableObject.gameObject));
```

This connection is what turns gaze into an observation. Looking at an object marks it as visible and allows its belief state to be corrected. Looking elsewhere causes its uncertainty to evolve according to its transition model.

To use this mechanism:

1. Add a `BeliefUpdater` to the task or task agent.
2. Configure its default `BelievableObjectConfig`.
3. Add or enable a `PixelVisionAgent` in the surrounding CR environment.
4. Add `VisibleProviderRegistrar` and assign the task's `BeliefUpdater`.
5. Register each static or dynamically spawned object that should have an internal belief representation.
6. Use the returned belief states, rather than the unrestricted true states, in the CR task agent's observations and decisions.

### Registering Dynamically Spawned Objects

Believable objects can be registered at runtime. In the driving example, the `GameManager` registers spawned traffic vehicles as relative 2D believable objects:

```csharp
BeliefUpdater.RegisterBelievableObject<RelativeBelievableObject2DSparse>(car);
```

The `VisibleProviderRegistrar` then automatically connects the newly added vehicle to the pixel vision agent. This allows the same generic belief-state pipeline to support a changing number of objects without defining them in advance.

### Driving-Task Example

The CR driving model demonstrates how the components can be combined:

- `PixelVisionAgent` receives a foveated pixel stream and allocates gaze.
- Objects at the gaze position update observed traffic signs, speed information, road position, and believable objects.
- The driving agent maintains an internal representation of its projected lateral position using an `AbsoluteBelievableObject1D`.
- Dynamically spawned traffic is represented using `RelativeBelievableObject2DSparse`.
- The CR driving agent uses belief-state observations to steer, accelerate, and brake.
- Reward components can account for driving performance and the quality of the acquired visual information.

This separation keeps the vision agent and belief updater task-independent. A new task mainly needs to define which scene objects are believable, what their state representation means, and how the task agent uses those beliefs.

## Reward Signal Aggregation

A reward function expressed as a string can be supplied to both the vision and supervisor agents. This makes it possible to test different reward formulations without modifying source code.

The notation `r_{number}` refers to values returned by `TaskRewardForSupervisorAgent` or `TaskRewardForFocusAgent`, where `{number}` starts at `0` and corresponds to the tasks arranged from left to right. All functions from the C# `Math` library are available without the `Math.` prefix.

The following additional variables are available:

- `t_s`: time since the last task switch;
- `t_d`: decision-request interval in seconds.

## `ProjectAssign` Attribute

As described in the [AITentive Project Overview](AITentive-Project-Overview.md), task and agent settings are displayed in the AITentive Project Settings window when the corresponding fields or properties are annotated with `ProjectAssign`.

Headers can be used to group related settings. A `Tooltip` attribute is also displayed when hovering over the field in the settings window. Values changed in the window are propagated to the corresponding components and can also be assigned through configuration files.

This mechanism can be used for task settings, CR-agent parameters, and `BelievableObjectConfig` values that should be varied between training or evaluation runs.

## Behavioral Measurement
The toolkit provides a standardized method for measuring human performance and reaction times. Its behavior measurement module stores the average performed actions and reaction times for each discretized state. The interface `IStateInformation` must be implemented to define this discretization process. The variables controlling the discretization should be marked with the `ProjectAssign` attribute, making them configurable through both the editor (see point “L” in the [AITentive Project Overview](AITentive-Project-Overview.md)) and configuration scripts. Since reaction times are influenced by two distinct tasks, the discretization should account for the state differences at task-switching points (e.g., how dissimilar the current states are when a switch occurs). The methods `int[] GetRelationalDimensions(Type type, int numberOfTimeBins = 1)` (reaction time measurement) and `int[] BehaviorDimensions` (behavior measurement) must return the values marked with `ProjectAssign`. Additionally, `int[] GetDiscretizedStateInformation()` (behavior measurement) and `int[] GetDiscretizedRelationalStateInformation(IStateInformation sourceTaskState, int timeBin = 0)` (reaction time measurement) should return the discretized bins representing the current environment state. The toolkit then saves the actions and reaction times according to these discretized values. Finally, a JSON file is generated, enabling comparison across different models. For more details, see the interface documentation.


## Switching Measurement
The state information class implementing the `IStateInformation` interface is required to define variables that need to be tracked on switching level. A task that implements the `ITask` interface will return an `IStateInformation` object, which contains these variables via the property `IStateInformation StateInformation { get; set; }`. Variables that should be tracked must be annotated with the `Measure` attribute, ensuring that their values are saved to a CSV file. For further details, refer to the interface documentation or the `BallAgent` class as an example implementation.


## Performance Measurement
The performance measurement component saves the accomplished performance at the end of an episode to a CSV file. For instance, the duration of an episode will be saved here. If your task has specific performance measures that should be tracked, provide them via the ` Dictionary<string, double> Performance { get; }` property of the `ITask` interface. For more details look at the interface.

## Next Step

After integrating the task agent and, where applicable, its vision and belief-state components, train and evaluate the task agent before training a supervisor on top of it. Detailed instructions for the existing build, training, and evaluation pipelines are available on the [Model Training and Evaluation](Model-Training-and-Evaluation.md) page.

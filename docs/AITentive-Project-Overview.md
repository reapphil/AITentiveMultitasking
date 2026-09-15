# Project Settings
In Unity, open the **AITentive Project Settings** and **AITentive Measurement Settings** windows from `AITentive > Project Settings` and `AITentive > Measurement Settings`, respectively. 

<p align="center">
    <img src="figures/projectsettings_general.png" alt="Elements of the ProjectSettings game object." width="1200">
</p>

The project consists of many game objects (**A**) containing 3D objects and attached scripts (called components) defining their behavior. The values of the game objects respectively their scripts can be changed in the _AITentive Project Settings_ window (**B**). To simplify the configuration of the RL environment, the project contains a central game object that is responsible for managing the configurations of the involved game objects using reflection called. The changed values are directly propagated to their respective components. For instance by changing the Supervisor Choice from _Supervisor Agent V1_ to _Supervisor Agent Random_ the corresponding scripts are enabled/disabled in the supervisor game object (**C**). After changing the configuration, the environment can be started by pressing the play button (**D**).


## Configuration Elements
- **(E)** General Settings
  - Mode - Specifies the conditions applied during the user study.
    - Force - The AMS controls the switches, and the user must follow the changes.
    - Notification - Switches are suggested by the supervisor model, but require user confirmation.
    - Suggestion - Switches are recommended by the supervisor model, though the user retains control over the active task.
  - Supervisor Choice - Defines what kind of supervisor/AMS should be used.
    - Supervisor Agent - Latest supervisor script allowing to add new custom tasks (generic implementation).
    - Supervisor Agent V1 - Legacy supervisor script that was used during the user study with a tight coupling to the balancing task. Therefore, it does not work if any other task than the balancing task is added and only remains in the project to run the legacy models of the user study.
    - Supervisor Agent Random - Supervisor that works without any model and randomly switches between the tasks. Was e.g. used for the evaluation of the cognitive models.
    - No Support - The user has to decide by themself when to switch (e.g. by pressing the shoulder buttons when using a game-pad or by pressing the tabulator button using a keyboard).
  - VisualTaskQueueChoice - Only the active task and a queue of the inactive tasks is shown. Idle tasks are hidden.
    - None - No use of a task queue.
    - Dynamic - Only active tasks are shown; idle tasks are hidden.
    - Static - All tasks remain visible; idle tasks have priority 0, while active tasks may change position.
  - Use Attention Timer - Marks tasks as inactive according to a specified file. This can be used to model inactivity caused by switching to a task outside the scope of this environment, such as walking.
  - Use Visibility Timer - Marks tasks as invisible according to a specified file.
  - Game Mode - The tasks are solved by the user if true, otherwise by the task-agent. 
  - Multi Screen - The different tasks are shown on separate displays.
- **(F)** Task Game Objects - Define the tasks of the environment. The tasks can be changed here and they are instantly loaded into the environment (e.g. by adding a fourth chess task):

<p align="center">
    <img src="figures/adding_task.gif" alt="Environment after adding a typing task." width="1000">
</p>

- **(G)** AITentive Models - Defines the model to use based on an _AITentiveModel_ scriptable object that not only contains the model but also the corresponding agent class (see [Model Training and Evaluation](Model-Training-and-Evaluation.md) for more details). The project automatically assigns the model to the right agent script. This list could contain a supervisor model, the task models (e.g. for evaluation or training purpose of the supervisor) or a focus model.
- **(H)** Inputs - Actions assigned to designate the type of control for a specific task. Custom input actions can be created and tailored to meet the task's requirements.
- **(I)** Component Details - This section shows several drop down menus to configure the parameters of the involved game objects. Hover over the different variables of the components to see their description. The displayed dropdowns reflect the elements of the environment. For instance, after changing one _DrivingAgentHumanCognition_ to _RLDrivingExercise_, the dropdown menus update to the new selection which then can be adapted to the needs of the experiment:

<p align="center">
    <img src="figures/components_config.png" alt="Configuration of the involved components." width="1000">
</p>

- **(J)** Load Experiment Settings - Allows to load settings with the help of a _JSON_ file. You can find some experiment settings under `config/experiment_config`. For instance, this directory contains the used settings for the 4 different conditions of the user study of the CHI paper (e.g. `config/experiment_confi/experiment_kw26_supervisorConstraints.json`).

- **(K)** Measurement Settings - The dimension to measure the human behavior and reaction times of the tasks can defined here after implementing the IStateInformation interface (for details see [Adding a Custom Task](Adding-a-Custom-Task.md)):

<p align="center">
    <img src="figures/measurement_settings.png" alt="Configuration of the measurement dimensions." width="1000">
</p>


## Next Steps
Now you know how you can configure the existing implementation. Page [Adding a Custom Task](Adding-a-Custom-Task.md) explains how you can add an own task and defines the interfaces which must be implemented so that the supervisor can manage your task. Furthermore, this page describes how the _ProjectSettings_ game object can automatically detect and display the variables of the tasks involved based on a custom attribute.
You could adapt the settings (e.g. by adding more tasks) and conduct your own experiment. To do so, you need a new supervisor model which can deal with more than two tasks. Page [Model Training and Evaluation](Model-Training-and-Evaluation.md) describes how you can train and evaluate a new model with the help of the building pipelines included into this project.
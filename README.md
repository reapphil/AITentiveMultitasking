![Teaser of the AITentive Toolkit.](docs/figures/teaser_v3.gif)

This repository contains the **AITentive toolkit** and the Unity environments, computational models, reinforcement learning agents, configurations, and evaluation utilities developed throughout the AITentive project.

AITentive is a Unity-based toolkit for developing **computationally rational models of human behavior**. Its main purpose is to support models that learn human-like behavior under perceptual, cognitive, and motor constraints. The toolkit provides reusable components for constructing task environments, maintaining uncertain internal representations of the environment, modeling visual information acquisition, training agents with Unity ML-Agents, and evaluating simulated behavior against human data.

Central components include a task-independent **pixel-based vision agent**, reusable **belief-state tools**, and a **supervisor architecture**. The vision and belief-state components support models in which agents perceive only selected parts of the environment and act according to uncertain internal representations rather than unrestricted true-state information. The supervisor coordinates tasks and agents and directly supports reinforcement learning-based Attention Management Systems that decide when users or simulated agents should switch between tasks. Attention management is one application area of the toolkit, while the underlying components can also be used for computationally rational models involving perception, action, uncertainty, multitasking, and human–AI cooperation.

The paper *AITentive: A Toolkit to Develop Reinforcement Learning-Based Attention Management Systems* describes the initial public version of the toolkit. Since that publication, the repository has expanded to support additional models, tasks, and research workflows. The repository will continue to be updated as new components and research implementations are developed.

## Implemented Research
This repository contains implementations associated with the following publications.

### AITentive Toolkit
**[AITentive: A Toolkit to Develop Reinforcement Learning-Based Attention Management Systems](https://doi.org/10.1145/3672539.3686314)**  
*UIST Adjunct 2024*

This paper introduces the initial toolkit architecture. It describes the interfaces for adding custom tasks and user models, configuring experiments, training agents, collecting measurements, and evaluating simulated behavior against human data.

The repository has evolved substantially since the toolkit paper was published and is continuously updated with new components, models, environments, and research workflows.


### Task Switching in a Dual-Task Environment
**[Supporting Task Switching with Reinforcement Learning](https://doi.org/10.1145/3613904.3642063)** - 🔗 [Project Page](docs/research/Supporting-Task-Switching.md)  
*CHI 2024*

This implementation introduces an RL-based Attention Management System that automatically switches between two dynamic balancing tasks. The supervisor is trained using a computationally rational user model that represents human limitations such as imperfect visual perception, uncertainty about unattended tasks, and reaction time.

A user study showed that the learned switching policy improved participants' performance compared with self-managed task switching while producing a lower subjective workload.


### Multitasking Conditions and Monitoring Demands
**[Evaluating the Effect of Different Multitasking Conditions in AI-Supported Attention Management Systems](https://doi.org/10.3233/FAIA250655)** - 🔗 [Project Page](docs/research/Multitasking-Conditions.md)  
*HHAI 2025*

This work extends the balancing environment to investigate how attention-management support changes under different multitasking conditions. It includes:

- a three-platform environment with a higher number of concurrent tasks; and
- an occlusion environment in which only the currently active task is visible.

The study demonstrates that the effectiveness of an Attention Management System depends on characteristics such as the number of tasks, task visibility, monitoring demands, and switching pace.


### Mobile Multitasking with Dynamic Priorities
**[Enhancing Mobile Multitasking with Reinforcement Learning-Based Attention Management](https://doi.org/10.1080/10447318.2026.2688492)** - 🔗 [Project Page](docs/research/Mobile-Multitasking.md)  
*International Journal of Human–Computer Interaction, 2026*

This implementation applies AITentive to a mobile text-entry environment containing multiple concurrent requests with dynamically changing priorities.

The environment combines a supervisor agent with computationally rational typing and vision agents. The models represent touchscreen motor control, visual attention, proofreading, and uncertainty about internally represented task states. The resulting attention-management policy was evaluated in stationary and walking scenarios.


### Driving and Visual Perception
**[Modeling Driving and Visual Perception through Computational Rationality](https://doi.org/10.1145/3828157.3828783)** - 🔗 [Project Page](docs/research/Driving-and-Visual-Perception.md)  
*AutomotiveUI 2026*

This implementation introduces a highway-driving environment and a coupled computationally rational model consisting of:

- a driving agent responsible for steering, acceleration, and braking; and
- a vision agent responsible for allocating gaze and updating the driving agent's belief state.

The model uses AITentive's reusable pixel-based vision and belief-state components to represent foveated and peripheral vision, biologically grounded eye-movement timing, uncertainty about the vehicle's projected position, and configurable lane- and speed-change tasks. Agent behavior was evaluated against human driving and eye-tracking data.


## Features

AITentive provides:

- A modular Unity architecture for building custom computationally rational task environments.
- A task-independent pixel-based vision agent with support for foveated and peripheral perception.
- Reusable belief-state components for representing and updating uncertainty under partial observability.
- A supervisor architecture for coordinating tasks and developing reinforcement learning-based Attention Management Systems.
- Integrated training, evaluation, measurement, and hyperparameter-optimization workflows using Unity ML-Agents and Ray Tune.


## Getting Started
This section describes how to run the toolkit locally. The setup requires Unity and an Anaconda environment containing the Python dependencies used by Unity ML-Agents.


### Prerequisites
Install Anaconda from <https://www.anaconda.com/>.

Install the Unity Hub from <https://unity.com/download> and use it to install Unity Editor version `6000.0.23f1`.


### Installation
Clone the repository:

```bash
git clone https://github.com/reapphil/AITentiveMultitasking.git
cd AITentiveMultitasking
```

The repository includes an Anaconda environment file containing the required Python libraries and dependencies. Create the environment with:

```bash
conda env create -f config/AITentive.yaml
```

Activate the environment:

```bash
conda activate AITentive
```

Next, add the project to the Unity Hub:

1. Select **Add**.
2. Select **Add project from disk**.
3. Choose the directory of the cloned repository.

<img src="docs/figures/add_project.png" alt="Adding the AITentive project to the Unity Hub." width="800">

Open the project from the Unity Hub.

Finally, install the Unity ML-Agents package by following the instructions in the ML-Agents documentation:

<https://github.com/Unity-Technologies/ml-agents/blob/release_19_docs/docs/Installation.md#install-the-comunityml-agents-unity-package>


## Documentation
The following pages provide more detailed instructions for using and extending the toolkit:

1. [AITentive Project Overview](docs/AITentive-Project-Overview.md)  
   Overview of the project architecture and instructions for configuring and running an environment.

2. [Adding a Custom Task](docs/Adding-a-Custom-Task.md)  
   Instructions for integrating a custom task into the toolkit.

3. [Model Training and Evaluation](docs/Model-Training-and-Evaluation.md)  
   Instructions for training computational models and supervisor agents and evaluating learned policies.

4. [Ray Tune: Hyperparameter Optimization](docs/Ray-Tune-HPO.md)  
   Instructions for running hyperparameter optimization with Ray Tune.


## Additional Research from the AITentive Project

The following publications were developed as part of the AITentive research project but do not use the AITentive toolkit.

### Interruptibility and Behavioral Recovery

**[From Activity to Recovery: Behavioral Factors Shaping Interruptibility](https://doi.org/10.1145/3808045.3808048)**  
*CHIWORK 2026*

This work investigates how perceived interruptibility relates to behavioral disruption and recovery in knowledge-work tasks. It examines how activity context, temporal factors, and individual differences influence users' responses to interruptions.


### LLM-Based Notification Timing

**[Using LLMs to Model Notification Timing from Context-Sensitive Features](https://doi.org/10.1145/3795011.3795067)**  
*Augmented Humans 2026*

This work investigates the use of large language models to estimate user interruptibility and schedule notifications in office environments based on visual context and interaction information.


## Contributors
The research implementations in this repository were developed through contributions from:

- Alexander Lingler
- Dinara Talypova
- Martin Lorenz
- Arezoo Sedghi
- Leopold Boess
- Nadezhda Murziakova
- Bernd Resch
- Nelson J. S. Silva
- Jussi P. P. Jokinen
- Antti Oulasvirta
- Helena Anna Frijns
- Patrick Ebel
- Philipp Wintersberger

See the individual publications for the authors and contributions associated with each implementation.


## Acknowledgments
The AITentive project is supported by the Austrian Science Fund (FWF) under grant number **P35976-N**.

Please refer to the individual publications for study- and implementation-specific acknowledgments.
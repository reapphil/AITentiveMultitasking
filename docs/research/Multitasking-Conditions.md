# Evaluating the Effect of Different Multitasking Conditions in AI-Supported Attention Management Systems

This page provides an overview of the implementation and experiment associated with **[Evaluating the Effect of Different Multitasking Conditions in AI-Supported Attention Management Systems](https://doi.org/10.3233/FAIA250655)**, published at HHAI 2025.

The study extends the balancing task from [Supporting Task Switching with Reinforcement Learning](Supporting-Task-Switching.md) by varying the number and visibility of concurrent tasks. The supervisor was trained using the same computationally rational model as in the CHI 2024 study. For details on the model parameters and training procedure, see the [Supporting Task Switching project page](Supporting-Task-Switching.md).

## Trained Models

The supervisor models used in the experiment are stored in:

```text
Assets/Models/Papers/HHAI25/3Platforms
Assets/Models/Papers/HHAI25/2Platforms
```

Only the supervisor models are stored here, as the balancing models from the CHI 2024 study were reused. The corresponding models are loaded by the experiment configuration files listed below.


## User Study

The experiment evaluated two multitasking scenarios, each with and without supervisor support. A total of 26 participants completed the study. The scenarios and conditions were counterbalanced, and the first five episodes lasting longer than five seconds were recorded for each condition.

### Three-Platform Scenario

Participants balanced three balls on three visible platforms. Only one platform could be controlled at a time.

The experiment configurations can be loaded from:

```text
Supervisor:
config/experiment_config/HHAI25/experiment_kw14_3P_supervisorConstraints.json

No Supervisor:
config/experiment_config/HHAI25/experiment_kw14_3P_NoSupervisor.json
```

### Occlusion Scenario

Participants balanced two balls while only the currently active platform was visible. The inactive half of the screen was occluded.

The experiment configurations can be loaded from:

```text
Supervisor:
config/experiment_config/HHAI25/experiment_kw14_HideInactive_supervisorConstraints.json

No Supervisor:
config/experiment_config/HHAI25/experiment_kw14_HideInactive_NoSupervisor.json
```

### Training Condition

Before the experimental conditions, participants completed a one-minute single-platform training.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/HHAI25/experiment_kw14_Single.json
```

For further details on the experimental procedure and measurements, refer to the paper.

## Results

The main user-study analyses are available in:

```text
Scores/Result_experimentKW14_3P.ipynb
Scores/Result_experimentKW14_hide.ipynb
```

The reaction-time analyses are available in:

```text
Scores/ReactionTime_Analysis_KW14_3P.ipynb
Scores/ReactionTime_Analysis_KW14_Hide.ipynb
```
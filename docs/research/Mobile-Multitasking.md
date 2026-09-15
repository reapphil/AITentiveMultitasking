# Enhancing Mobile Multitasking with Reinforcement Learning-Based Attention Management

This page provides an overview of the implementation, training setup, and experiments associated with **[Enhancing Mobile Multitasking with Reinforcement Learning-Based Attention Management](https://doi.org/10.1080/10447318.2026.2688492)**, published in the *International Journal of Human–Computer Interaction* in 2026.

The study applies AITentive to a mobile text-entry environment with multiple concurrent requests and dynamically changing priorities. An RL-based Attention Management System (AMS) was trained using computationally rational typing and vision models and evaluated in stationary and walking scenarios.

## Trained Models

The trained models used in the experiments are stored in:

```text
Assets/Models/Papers/IJHCI26/Force
Assets/Models/Papers/IJHCI26/ForceInterruption
Assets/Models/Papers/IJHCI26/Suggestion
```

`Force` contains the supervisor model for forced task switching as well as the typing and vision models used for training the AMS. `ForceInterruption` and `Suggestion` contain the supervisor models for the corresponding conditions. The appropriate models are loaded by the experiment configuration files listed below.

To preview, the typing model, including its corresponding focus model, can also be loaded using:

```text
config/experiment_config/IJHCI26/TaskQueue_Typing_AV.json
```

## User Study

The AMS was evaluated in two user studies: a stationary mobile multitasking study and a walking study.

### Study 1: Mobile Multitasking While Sitting

Participants completed the text-entry task while seated under three attention-management conditions:

- **Force:** The AMS automatically switched between requests.
- **Suggestion:** The AMS suggested which request to switch to while leaving the decision to the participant.
- **No Supervisor:** Participants managed task switching themselves.

The experiment configurations can be loaded from:

```text
Force:
config/experiment_config/IJHCI26/experiment_kw50_messaging_ams_force.json

Suggestion:
config/experiment_config/IJHCI26/experiment_kw50_messaging_ams_suggestion.json

No Supervisor:
config/experiment_config/IJHCI26/experiment_kw50_messaging_ams_noSupport.json
```

### Study 2: Mobile Multitasking While Walking

Participants completed the same text-entry task while walking. The study compared the original forced AMS with a second supervisor trained with additional interruption periods intended to represent shifts of attention away from the mobile device.

The **Force** and **No Supervisor** conditions use the corresponding configurations from Study 1. The additional **Force Interruption** condition can be loaded from:

```text
config/experiment_config/IJHCI26/experiment_kw50_messaging_ams_force_int.json
```

## Results

The data supporting the experiments and analyses are available in the accompanying **[OSF repository](https://doi.org/10.17605/OSF.IO/8TM6K)**. It contains the research materials associated with the user studies and simulation-based evaluation described in the paper.


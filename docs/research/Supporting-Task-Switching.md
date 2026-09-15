# Supporting Task Switching with Reinforcement Learning

This page provides an overview of the implementation, training procedure, and experiments associated with the paper **[Supporting Task Switching with Reinforcement Learning](https://doi.org/10.1145/3613904.3642063)**, published at CHI 2024.

The project investigates whether a reinforcement learning-based Attention Management System (AMS) can improve performance in a dynamic dual-task setting. Participants balance two balls on separate platforms, while only one platform can be controlled at a time. The AMS observes both task states and decides when the active platform should be switched.

The experimental workflow consisted of three stages:

1. Inferring parameters for a computationally rational balancing agent from human behavior.
2. Training the supervisor with the resulting user model.
3. Evaluating the trained supervisor in a human-participant study.

## Training and Parameter Inference

The AMS was trained with a computationally rational balancing agent whose parameters model human perceptual and behavioral constraints. These parameters were determined through inverse modeling by comparing simulated behavior with behavioral data collected from a human participant.

The participant reported average gaming experience, with a rating of 4 on a scale from 1 (*I do not play at all*) to 7 (*professional level*). The participant played the balancing game for 500,000 actions with:

* a random supervisor using switching intervals of at least 0.2 seconds; and
* a constant difficulty level with a fixed ball-drag value of 0.8.

A total of 2,000 parameter configurations were evaluated. Each configuration was compared with the participant's behavior using a distance function. The configuration producing the smallest behavioral distance was selected for training the supervisor:

* Standard deviation: $\sigma_P = 0.01$
* Mean standard deviation: $\sigma_{\text{mean}} = 0.2$
* Belief-state update period: $u = 0.4$
* Observation probability: $o_p = 0.4$
* Previous-distribution persistence time: $d_t = 0.1$

The balancing agent was trained for 10 million steps, while the supervisor was trained for 5 million steps. A step corresponds to one agent decision. Both training processes converged within these training durations.

The trained balancing and supervisor models used in the experiment are stored in:

```text
Assets/Models/Papers/CHI24/NoConstraints/
Assets/Models/Papers/CHI24/Constraints/
```

The corresponding models are loaded by the experiment configuration files listed in the user study section below.
Further technical details about parameter inference and training are available in the paper and its supplementary material.

The parameter-inference results can be reproduced with:

```text
Scores/EvaluationSession19.ipynb
```

The notebook uses the evaluation and distance functions provided in:

```text
evaluation.py
distances.py
```


### CR Showcase Configurations

The final trained setups can also be loaded directly to inspect the resulting behavior of the AMS together with the balancing model used during training:

Computationally rational balancing model:
```text
config/experiment_config/CHI24/model_supervisorConstraints_show_case.json
```

Unconstrained balancing model:
```text
config/experiment_config/CHI24/model_supervisorNoConstraints_show_case.json
```


## Main User Study

The trained AMS prototypes were evaluated in a controlled laboratory study. The main research question was whether participants supported by the AMS would perform better than participants who decided independently when to switch between tasks.

The study additionally investigated:

* whether a supervisor trained with a computationally rational user model performs better than one trained with an unconstrained model; and
* whether the supervisor remains useful when switches are suggested rather than enforced.

The experiment used a quasi-randomized within-subjects design with four conditions.

### Cognitive Model

Participants played with the supervisor trained using the computationally rational balancing agent. The supervisor automatically switched between the platforms according to its learned policy.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/CHI24/experiment_kw26_supervisorConstraints.json
```

### Unconstrained Model

Participants played with a supervisor trained using an unconstrained balancing agent. As in the cognitive-model condition, platform switches were performed automatically.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/CHI24/experiment_kw26_supervisorNoConstraints.json
```

### Notification

The supervisor used the policy trained with the computationally rational model, but task switches were initially presented as notifications. Participants could confirm the suggested switch by pressing a button. When no confirmation was provided within one second, the switch was performed automatically.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/CHI24/experiment_kw26_notification.json
```

### No Supervisor

No AMS was active. Participants decided independently when to switch between platforms. This condition served as the baseline for the main hypothesis.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/CHI24/experiment_kw26_NoSupervisor.json
```

Loading these configuration files through AITentive's experiment configuration workflow reproduces the respective study setup.

## Results

The main user-study analysis is available in:

```text
Scores/Result_experimentKW26.ipynb
```

The task-switching behavior analysis is available in:

```text
Scores/ReactionTime_Analysis.ipynb
```

## Monotask Follow-Up Study

To compare dual-task performance with a single-task baseline, we conducted a small follow-up study using a monotask version of the balancing game.

In the monotask version, only one platform was active. Participants balanced its ball until it fell from the platform. The game became progressively more difficult over time, as in the dual-task experiment. All other game properties, including ball behavior and user input, remained unchanged.

The study included 12 participants:

* 10 male and 2 female;
* mean age: 22 years;
* age standard deviation: 1.68 years;
* mainly bachelor's students;
* mean weekly gaming time: 5.08 hours; and
* gaming-time standard deviation: 5.05 hours.

Participants played until they completed two episodes lasting longer than five seconds. The five-second threshold was retained from the main study to exclude episodes with disadvantageous initial conditions. Only two qualifying episodes were collected because the monotask condition was less engaging and generally produced longer playing times.

The corresponding experiment configuration can be loaded from:

```text
config/experiment_config/CHI24/experiment_baseline.json
```

The follow-up analysis is available in:

```text
Scores/Result_experimentKW26_baseline.ipynb
```

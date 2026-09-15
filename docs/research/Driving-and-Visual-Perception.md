# Modeling Driving and Visual Perception through Computational Rationality

This page provides an overview of the implementation, training setup, and evaluation associated with **[Modeling Driving and Visual Perception through Computational Rationality](https://doi.org/10.1145/3828157.3828783)**, published at AutomotiveUI 2026.

The study introduces a computationally rational dual-agent model for highway driving. A pixel-based vision agent controls gaze and updates the driver's internal belief state, while a driving agent uses this information to control steering, acceleration, and braking.

## Training and Models

The vision and driving agents were trained with PPO using Unity ML-Agents. Hyperparameter optimization was performed with Ray Tune before training the final coupled model.

The trained pixel-vision and driving models are loaded through the experiment configuration described below.

## Evaluation

The evaluation compares the behavior of the computationally rational agents with human driving and eye-tracking data in the same highway-driving environment.

The corresponding experiment configuration is located in:

```text
config/experiment_config/AutoUI26/
```

The configuration loads the trained pixel-vision and driving models together with the environment used to evaluate the computationally rational agent.

## Results

The data collected during the model evaluation are stored in:

```text
Scores/AutoUI26/
```

The main analysis is available in:

```text
Scores/AutoUI26/AutoUI26_Final.ipynb
```

The notebook contains the analyses used to compare agent and human driving and gaze behavior. For further details on the model architecture, training procedure, measurements, and evaluation, refer to the paper.
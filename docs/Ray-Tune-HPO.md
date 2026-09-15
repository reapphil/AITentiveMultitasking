# Hyperparameter Optimization (HPO)

This repository supports **hyperparameter optimization** using [Ray Tune](https://docs.ray.io/en/latest/tune/index.html) integrated with Unity ML-Agents.
It allows running multiple ML-Agents trainings in parallel with different hyperparameter and environment configurations, automatically tracking metrics, managing early stopping, and selecting the best-performing configuration.
This page describes the HPO workflow using one example configuration; however, the same approach can be applied to any other compatible training and environment configuration.

## Usage

To start the hyperparameter optimization, change to the `config` directory and run:

```bash
python train.py hpo_config/hpo_H0_TypingAgentPixel.yaml session_config/H0_2025_TypingAgent_single.json HPO_Session
```

Each Ray Tune trial launches its own Unity ML-Agents training instance.
The optimization progress and intermediate results are reported to both the **Ray dashboard** and **TensorBoard**.

## Configuration Files

Two configuration files are involved in the HPO process:

1. **PPO Template YAML** – defines the base ML-Agents configuration with placeholders for tunable parameters.
2. **HPO Configuration YAML** – defines the hyperparameter search space, optimization settings, and experiment metadata.

### PPO Template Example

File: `hpo_config/ppo_H0_TypingAgentPixel.yaml`

This file defines all agent behaviors and tunable placeholders (marked with `__PLACEHOLDER__`), which will be replaced by sampled values during optimization.

```yaml
behaviors:
  Focus:
    trainer_type: ppo
    hyperparameters:
      batch_size: __FOCUS_BATCH_SIZE__
      buffer_size: __FOCUS_BUFFER_SIZE__
      learning_rate: __FOCUS_LR__
      beta: __FOCUS_BETA__
      epsilon: __FOCUS_EPSILON__
      lambd: __FOCUS_LAMBD__
      num_epoch: 3
      learning_rate_schedule: __FOCUS_LR_SCHEDULE__
    network_settings:
      normalize: true
      hidden_units: __FOCUS_HIDDEN_UNITS__
      num_layers: __FOCUS_NUM_LAYERS__
      vis_encode_type: nature_cnn
    reward_signals:
      extrinsic:
        gamma: __FOCUS_GAMMA__
        strength: 1.0
    keep_checkpoints: 5
    max_steps: __MAX_STEPS__
    time_horizon: __FOCUS_TIME_HORIZON__
    summary_freq: 2000

  TypingAgent:
    trainer_type: ppo
    hyperparameters:
      batch_size: __TYP_BATCH_SIZE__
      buffer_size: __TYP_BUFFER_SIZE__
      learning_rate: __TYP_LR__
      beta: __TYP_BETA__
      epsilon: __TYP_EPSILON__
      lambd: __TYP_LAMBD__
      num_epoch: 3
      learning_rate_schedule: __TYP_LR_SCHEDULE__
    network_settings:
      normalize: false
      hidden_units: __TYP_HIDDEN_UNITS__
      num_layers: __TYP_NUM_LAYERS__
    reward_signals:
      extrinsic:
        gamma: __TYP_GAMMA__
        strength: 1.0
    keep_checkpoints: 5
    max_steps: __MAX_STEPS__
    time_horizon: __TYP_TIME_HORIZON__
    summary_freq: 100

environment_parameters:
  FullVision:
    curriculum:
      - name: Lesson0
        completion_criteria:
          measure: reward
          behavior: TypingAgent
          threshold: 0.8
          min_lesson_length: 12000
        value: 1
      - name: Lesson1
        completion_criteria:
          measure: reward
          behavior: TypingAgent
          threshold: 2.5
          min_lesson_length: 12000
        value: 1
      - name: Lesson2
        completion_criteria:
          measure: reward
          behavior: TypingAgent
          threshold: 10
          min_lesson_length: 12000
        value: 1
      - name: Lesson3
        completion_criteria:
          measure: reward
          behavior: TypingAgent
          threshold: 32.5
          min_lesson_length: 12000
        value: 0
      - name: Lesson4
        completion_criteria:
          measure: reward
          behavior: TypingAgent
          threshold: 115
          min_lesson_length: 12000
        value: 0
      - name: Lesson5
        value: 0

environment_parameters:
  pixel_observation_stacks: __PIXEL_OBSERVATION_STACKS__
  pixel_stacked_vectors: __PIXEL_STACKED_VECTORS__
  pixel_render_texture_size_x: __PIXEL_RENDER_TEXTURE_SIZE_X__
  pixel_render_texture_size_y: __PIXEL_RENDER_TEXTURE_SIZE_Y__
```

### Optimizing Environment Parameters

Environment parameters can also be optimized via HPO by defining placeholders inside the ML-Agents `environment_parameters` section:

```yaml
environment_parameters:
  pixel_observation_stacks: __PIXEL_OBSERVATION_STACKS__
  pixel_stacked_vectors: __PIXEL_STACKED_VECTORS__
  pixel_render_texture_size_x: __PIXEL_RENDER_TEXTURE_SIZE_X__
  pixel_render_texture_size_y: __PIXEL_RENDER_TEXTURE_SIZE_Y__
```

The corresponding Unity agent must load these values from ML-Agents.
For agents derived from `ConfiguredAgent`, implement `LoadEnvironmentVariables()` accordingly:

```csharp
public override void LoadEnvironmentVariables()
{
    ObservationStacks = Mathf.RoundToInt(
        EnvironmentParameters.GetWithDefault(
            "pixel_observation_stacks",
            ObservationStacks
        )
    );

    StackedVectors = Mathf.RoundToInt(
        EnvironmentParameters.GetWithDefault(
            "pixel_stacked_vectors",
            StackedVectors
        )
    );

    RenderTextureSizeX = Mathf.RoundToInt(
        EnvironmentParameters.GetWithDefault(
            "pixel_render_texture_size_x",
            RenderTextureSizeX
        )
    );

    RenderTextureSizeY = Mathf.RoundToInt(
        EnvironmentParameters.GetWithDefault(
            "pixel_render_texture_size_y",
            RenderTextureSizeY
        )
    );
}
```

The parameter names used in `LoadEnvironmentVariables()` must match the names defined under `environment_parameters` in the PPO template.

### HPO Configuration Example

File: `hpo_config/hpo_H0_TypingAgentPixel.yaml`

This file defines how Ray Tune explores the hyperparameter space.
Each key under `search_space` corresponds either to a placeholder in the PPO template or, for `coupled_choice`, to multiple output placeholders.

```yaml
hpo:
  template_yaml: "hpo_config/ppo_H0_TypingAgentPixel.yaml"

  metric_tag: "TypingAgent/Environment/Cumulative Reward"
  direction: "maximize"

  num_samples: 40

  sampler: "optuna"
  scheduler: "asha"
  grace_iter: 3

  run_name: "hpo_focus_typing"
  local_dir: "ray_results"

  time_scale: 20
  max_steps_per_trial: 3000000
  per_trial_num_envs: 1

  search_space:
    FOCUS_BATCH_SIZE:
      type: choice
      values: [512, 1024, 2048, 4096]
    FOCUS_BUFFER_SIZE:
      type: choice
      values: [65536, 131072, 262144]
    FOCUS_LR:
      type: loguniform
      low: 1e-5
      high: 3e-3
    FOCUS_BETA:
      type: loguniform
      low: 1e-4
      high: 1e-2
    FOCUS_EPSILON:
      type: uniform
      low: 0.05
      high: 0.3
    FOCUS_LAMBD:
      type: uniform
      low: 0.85
      high: 0.99
    FOCUS_HIDDEN_UNITS:
      type: choice
      values: [128, 256, 512]
    FOCUS_NUM_LAYERS:
      type: choice
      values: [2, 3, 4]
    FOCUS_GAMMA:
      type: uniform
      low: 0.95
      high: 0.999
    FOCUS_TIME_HORIZON:
      type: choice
      values: [128, 256, 512]
    FOCUS_LR_SCHEDULE:
      type: choice
      values: ["constant", "linear"]

    TYP_BATCH_SIZE:
      type: choice
      values: [512, 1024, 2048, 4096]
    TYP_BUFFER_SIZE:
      type: choice
      values: [65536, 131072, 262144]
    TYP_LR:
      type: loguniform
      low: 1e-5
      high: 3e-3
    TYP_BETA:
      type: loguniform
      low: 1e-4
      high: 1e-2
    TYP_EPSILON:
      type: uniform
      low: 0.05
      high: 0.3
    TYP_LAMBD:
      type: uniform
      low: 0.85
      high: 0.99
    TYP_HIDDEN_UNITS:
      type: choice
      values: [64, 128, 256, 512]
    TYP_NUM_LAYERS:
      type: choice
      values: [2, 3, 4]
    TYP_GAMMA:
      type: uniform
      low: 0.95
      high: 0.999
    TYP_TIME_HORIZON:
      type: choice
      values: [128, 256, 512]
    TYP_LR_SCHEDULE:
      type: choice
      values: ["constant", "linear"]

    PIXEL_OBSERVATION_STACKS:
      type: choice
      values: [1, 2, 3, 4, 6]

    PIXEL_STACKED_VECTORS:
      type: choice
      values: [1, 2, 3, 4, 6]

    PIXEL_RENDER_TEXTURE_SIZE:
      type: coupled_choice
      outputs:
        - PIXEL_RENDER_TEXTURE_SIZE_X
        - PIXEL_RENDER_TEXTURE_SIZE_Y
      values:
        - [128, 72]
        - [160, 90]
        - [256, 144]
        - [320, 180]
```

## Search Space Types

The following `type` values can be used inside `search_space`:

### `choice`

Selects one value from a fixed list.

```yaml
FOCUS_BATCH_SIZE:
  type: choice
  values: [512, 1024, 2048]
```

### `randint`

Samples an integer between `low` and `high`.

```yaml
SOME_PARAMETER:
  type: randint
  low: 1
  high: 10
```

### `uniform`

Samples a floating-point value uniformly between `low` and `high`.

```yaml
FOCUS_EPSILON:
  type: uniform
  low: 0.05
  high: 0.3
```

### `loguniform`

Samples a floating-point value on a logarithmic scale.

```yaml
FOCUS_LR:
  type: loguniform
  low: 1e-5
  high: 3e-3
```

### `coupled_choice`

Selects one predefined combination of values and maps it to multiple placeholders.
This is useful when parameters depend on each other, such as render texture width and height.

```yaml
PIXEL_RENDER_TEXTURE_SIZE:
  type: coupled_choice
  outputs:
    - PIXEL_RENDER_TEXTURE_SIZE_X
    - PIXEL_RENDER_TEXTURE_SIZE_Y
  values:
    - [128, 72]
    - [160, 90]
    - [256, 144]
    - [320, 180]
```

For example, selecting `[160, 90]` results in:

```yaml
pixel_render_texture_size_x: 160
pixel_render_texture_size_y: 90
```

## Monitoring Progress

During execution, progress can be tracked in real time via:

**Ray Dashboard**

```text
http://127.0.0.1:8265
```

**TensorBoard**

```bash
tensorboard --logdir C:\Users\<USER>\AppData\Local\Temp\ray
```

Each trial corresponds to a separate ML-Agents training run with its own parameter combination.
The temporary results and logs are stored under:

```text
C:\Users\<USER>\AppData\Local\Temp\ray
```

## Example Output

```text
Trial __trainable_78e7f5bf completed after 3 iterations
Best trial found for metric 'reward':
  reward: 2.317
  config: {'TYP_LR': 0.0001, 'TYP_HIDDEN_UNITS': 256, ...}
```

## Notes

* The `metric_tag` must correspond to a valid TensorBoard scalar (e.g., `"TypingAgent/Environment/Cumulative Reward"`).
* All placeholders defined by the HPO search space must exist in the PPO template. For `coupled_choice`, all entries under `outputs` must exist as placeholders.
* Environment parameters optimized via HPO must be loaded by the corresponding `ConfiguredAgent` implementation through `LoadEnvironmentVariables()`.
* All intermediate files and trial outputs are stored under the system temp directory.
* You can disable early stopping by setting:

  ```yaml
  scheduler: none
  ```
* To inspect rewards and learning curves, open TensorBoard and select the relevant trial tags.

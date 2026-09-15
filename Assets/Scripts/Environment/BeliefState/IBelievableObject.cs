using System;
using System.Collections.Generic;
using UnityEngine;

public interface IBelievableObject
{
    bool IsVisible { get; set; }

    BelievableObjectConfig BelievableObjectConfig { get; }

    GameObject gameObject { get; }

    void UpdateBeliefState(float updateTime);

    event Action<IBelievableObject> Destructed;

    void SetIsVisibleProvider(Func<bool> isVisibleProvider);

    void InitBeliefState(System.Random rand, BelievableObjectConfig believableObjectConfig);

    void ResetBeliefState();
}
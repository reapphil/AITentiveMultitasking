using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

public interface IVisualStateSpace
{
    List<float> Encoding {  get; }

    List<GameObject> VisualElements { get; set; }

    bool IsActiveElement(GameObject gameObject);

    int NumberOfVisualObjects { get; }

    public ITask Task { get; }
}

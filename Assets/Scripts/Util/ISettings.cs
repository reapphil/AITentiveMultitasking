using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface ISettings
{
    public int version { get; set; }

    public bool? loadDefaultValuesForMissingProperties { get; set; }
}

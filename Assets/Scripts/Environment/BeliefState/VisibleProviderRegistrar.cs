using UnityEngine;

public class VisibleProviderRegistrar : MonoBehaviour
{
    [field: SerializeField]
    public BeliefUpdater BeliefUpdater { get; set; }

    private PixelVisionAgent _pixelVisionAgent;


    private void Awake()
    {
        VisionAgent visionAgent = gameObject.GetFirstParentWithEnabledComponent<VisionAgent>();

        if (visionAgent is PixelVisionAgent agent)
        {
            _pixelVisionAgent = agent;
        }
        else
        {
            enabled = false;
        }
    }

    private void OnEnable()
    {
        BeliefUpdater.ObjectAdded += RegisterVisibleProvider;
    }

    private void OnDisable()
    {
        BeliefUpdater.ObjectAdded -= RegisterVisibleProvider;
    }

    private void RegisterVisibleProvider(IBelievableObject believableObject)
    {
        believableObject.SetIsVisibleProvider(() => _pixelVisionAgent.ObjectsAtGaze.Contains(believableObject.gameObject));
    }
}

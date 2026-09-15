using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class GazeMarkerManager
{
    private readonly Canvas _overlayCanvas;
    private readonly RectTransform _overlayRect;

    private readonly Dictionary<GameObject, RectTransform> _markers = new();

    public GazeMarkerManager(Canvas overlayCanvas)
    {
        _overlayCanvas = overlayCanvas;
        _overlayRect = overlayCanvas.GetComponent<RectTransform>();
    }

    public void UpdateMarkers(IEnumerable<GameObject> targets, Camera camera)
    {
        HideMarkers();

        foreach (GameObject target in targets.Where(x => x != null).Distinct())
        {
            if (!TryGetTargetRect(
                    target,
                    camera,
                    out Vector2 position,
                    out Vector2 size))
            {
                continue;
            }

            RectTransform marker = GetOrCreateMarker(target);

            marker.anchoredPosition = position;
            marker.sizeDelta = size;
            marker.gameObject.SetActive(true);
        }
    }

    public void HideMarkers()
    {
        foreach (RectTransform marker in _markers.Values)
        {
            if (marker != null)
            {
                marker.gameObject.SetActive(false);
            }
        }
    }

    public void Clear()
    {
        foreach (RectTransform marker in _markers.Values)
        {
            if (marker != null)
            {
                Object.Destroy(marker.gameObject);
            }
        }

        _markers.Clear();
    }

    private bool TryGetTargetRect(
        GameObject target,
        Camera camera,
        out Vector2 position,
        out Vector2 size)
    {
        Renderer renderer = target.GetComponent<Renderer>();

        if (renderer != null)
        {
            return TryGetRendererRect(
                renderer,
                camera,
                out position,
                out size
            );
        }

        RectTransform rectTransform = target.GetComponent<RectTransform>();
        Graphic graphic = target.GetComponent<Graphic>();

        if (rectTransform != null && graphic != null)
        {
            return TryGetUIRect(
                rectTransform,
                camera,
                out position,
                out size
            );
        }

        position = default;
        size = default;
        return false;
    }

    private bool TryGetRendererRect(
        Renderer renderer,
        Camera camera,
        out Vector2 position,
        out Vector2 size)
    {
        Bounds bounds = renderer.bounds;
        Vector3 center = bounds.center;
        Vector3 extents = bounds.extents;

        Vector3[] corners =
        {
            center + new Vector3(-extents.x, -extents.y, -extents.z),
            center + new Vector3(-extents.x, -extents.y,  extents.z),
            center + new Vector3(-extents.x,  extents.y, -extents.z),
            center + new Vector3(-extents.x,  extents.y,  extents.z),
            center + new Vector3( extents.x, -extents.y, -extents.z),
            center + new Vector3( extents.x, -extents.y,  extents.z),
            center + new Vector3( extents.x,  extents.y, -extents.z),
            center + new Vector3( extents.x,  extents.y,  extents.z)
        };

        Vector2 min = new(float.MaxValue, float.MaxValue);
        Vector2 max = new(float.MinValue, float.MinValue);
        bool found = false;

        foreach (Vector3 corner in corners)
        {
            Vector3 viewportPoint = camera.WorldToViewportPoint(corner);

            if (viewportPoint.z <= 0f)
            {
                continue;
            }

            min = Vector2.Min(min, viewportPoint);
            max = Vector2.Max(max, viewportPoint);
            found = true;
        }

        if (!found)
        {
            position = default;
            size = default;
            return false;
        }

        return ViewportRectToCanvasRect(min, max, out position, out size);
    }

    private bool TryGetUIRect(
        RectTransform target,
        Camera camera,
        out Vector2 position,
        out Vector2 size)
    {
        Vector3[] corners = new Vector3[4];
        target.GetWorldCorners(corners);

        Canvas targetCanvas = target.GetComponentInParent<Canvas>();

        Camera targetCamera =
            targetCanvas != null &&
            targetCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? targetCanvas.worldCamera
                : null;

        Vector2 min = new(float.MaxValue, float.MaxValue);
        Vector2 max = new(float.MinValue, float.MinValue);

        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 screenPoint =
                RectTransformUtility.WorldToScreenPoint(
                    targetCamera,
                    corners[i]
                );

            Vector2 viewportPoint =
                camera.ScreenToViewportPoint(screenPoint);

            min = Vector2.Min(min, viewportPoint);
            max = Vector2.Max(max, viewportPoint);
        }

        return ViewportRectToCanvasRect(min, max, out position, out size);
    }

    private bool ViewportRectToCanvasRect(
        Vector2 min,
        Vector2 max,
        out Vector2 position,
        out Vector2 size)
    {
        Vector2 center = (min + max) * 0.5f;
        Vector2 viewportSize = max - min;

        position = new Vector2(
            Mathf.Lerp(_overlayRect.rect.xMin, _overlayRect.rect.xMax, center.x),
            Mathf.Lerp(_overlayRect.rect.yMin, _overlayRect.rect.yMax, center.y)
        );

        size = new Vector2(
            viewportSize.x * _overlayRect.rect.width,
            viewportSize.y * _overlayRect.rect.height
        );

        return true;
    }

    private RectTransform GetOrCreateMarker(GameObject target)
    {
        if (_markers.TryGetValue(target, out RectTransform marker))
        {
            return marker;
        }

        GameObject markerObject =
            new GameObject($"GazeTargetMarker ({target.name})");

        markerObject.transform.SetParent(_overlayCanvas.transform, false);

        Image image = markerObject.AddComponent<Image>();
        image.color = new Color(1f, 1f, 0f, 0.3f);
        image.raycastTarget = false;

        marker = image.rectTransform;
        marker.localScale = Vector3.one;

        _markers.Add(target, marker);

        return marker;
    }
}
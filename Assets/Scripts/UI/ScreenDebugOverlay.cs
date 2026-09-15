using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

public class ScreenDebugOverlay : MonoBehaviour
{
    [field: SerializeField, ProjectAssign]
    [field: Tooltip("Enable or disable the on-screen debug overlay.")]
    public bool Show { get; set; } = true;

    [field: SerializeField, ProjectAssign]
    [field: Tooltip("Fraction of the screen used by the debug overlay. X controls width, Y controls height. For example, (0.25, 0.5) uses 1/4 of the screen width and 1/2 of the screen height, which is 1/8 of the total screen area.")]
    public Vector2 ScreenFraction { get; set; } = new Vector2(0.25f, 0.25f);

    private const float Margin = 10f;
    private const int Padding = 8;
    private const int MinFontSize = 6;
    private const int MaxFontSize = 80;

    [field: SerializeField, ProjectAssign]
    [field: Tooltip("Number of overlay updates per second.")]
    public float RefreshRate { get; set; } = 1;

    private string _cachedText = string.Empty;
    private int _cachedFontSize = MinFontSize;
    private float _nextRefreshTime;

    private static Dictionary<string, Func<object>> _values;

    private readonly StringBuilder _builder = new StringBuilder(512);
    private GUIStyle _textAreaStyle;

    public static void SetValues(Dictionary<string, Func<object>> values)
    {
        _values = values;
    }

    public static void Clear()
    {
        _values = null;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void OnGUI()
    {
        if (!Show || _values == null)
            return;

        EnsureStyle();

        Rect windowRect = new Rect(
            Margin,
            Margin,
            Screen.width * ScreenFraction.x,
            Screen.height * ScreenFraction.y
        );

        if (Time.unscaledTime >= _nextRefreshTime)
        {
            _nextRefreshTime = Time.unscaledTime + 1f / Mathf.Max(RefreshRate, 0.1f);

            _cachedText = BuildDebugText();
            _cachedFontSize = GetBestFittingFontSize(_cachedText, windowRect);
        }

        _textAreaStyle.fontSize = _cachedFontSize;
        _textAreaStyle.padding = new RectOffset(Padding, Padding, Padding, Padding);
        _textAreaStyle.wordWrap = true;

        GUI.TextArea(windowRect, _cachedText, _textAreaStyle);
    }

    private string BuildDebugText()
    {
        _builder.Clear();

        foreach (var entry in _values)
        {
            object value;

            try
            {
                value = entry.Value?.Invoke();
            }
            catch (Exception ex)
            {
                value = $"ERROR: {ex.Message}";
            }

            _builder.Append(entry.Key);
            _builder.Append(": ");

            if (value is float f)
                _builder.Append(f.ToString("0.000"));
            else if (value is double d)
                _builder.Append(d.ToString("0.000"));
            else
                _builder.Append(value);

            _builder.AppendLine();
        }

        return _builder.ToString();
    }

    private int GetBestFittingFontSize(string text, Rect windowRect)
    {
        GUIContent content = new GUIContent(text);

        float availableWidth = windowRect.width - Padding * 2f;
        float availableHeight = windowRect.height - Padding * 2f;

        for (int fontSize = MaxFontSize; fontSize >= MinFontSize; fontSize--)
        {
            _textAreaStyle.fontSize = fontSize;

            float requiredHeight = _textAreaStyle.CalcHeight(content, availableWidth);

            if (requiredHeight <= availableHeight)
                return fontSize;
        }

        return MinFontSize;
    }

    private void EnsureStyle()
    {
        if (_textAreaStyle != null)
            return;

        _textAreaStyle = new GUIStyle(GUI.skin.textArea)
        {
            richText = false,
            wordWrap = true
        };
    }
#endif
}
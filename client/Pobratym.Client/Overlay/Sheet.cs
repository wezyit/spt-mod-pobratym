using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Overlay;

/// <summary>
/// A sheet above the game's own screen, drawn with the game's interface library. Measures are those of a screen 1080 high,
/// from the top left corner. It doesn't use the game's click handling: the player's clicks are looked up here.
/// </summary>
internal sealed class Sheet : IDisposable
{
    public static readonly Color Ground = Hex(0x0C0C0B, 0.94f);
    public static readonly Color Card = Hex(0x1C1B18, 0.96f);
    public static readonly Color Line = Hex(0x2A2925);
    public static readonly Color Ink = Hex(0xC9C4B0);
    public static readonly Color Muted = Hex(0x8F8B7A);
    public static readonly Color Khaki = Hex(0xB8A374);
    public static readonly Color Good = Hex(0x869A66);
    public static readonly Color Bad = Hex(0xB0614A);

    private static TMP_FontAsset? _font;
    private readonly GameObject _root;
    private readonly List<Action> _bindings = [];
    private readonly List<(Rect Place, Action Click, Image Back, Color Color)> _buttons = [];

    public Sheet(string name, int order)
    {
        _root = new GameObject("Pobratym " + name);
        Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        // Wider screens get more room, not bigger letters
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
    }

    public static float Width => 1080f * Screen.width / Math.Max(1, Screen.height);

    /// <summary>False while the game has not loaded its letters yet.</summary>
    public static bool IsPossible
    {
        get
        {
            if (_font == null)
            {
                var fonts = Resources.FindObjectsOfTypeAll(Il2CppType.Of<TMP_FontAsset>()).Select(found => found.TryCast<TMP_FontAsset>()).OfType<TMP_FontAsset>().ToArray();
                // The game's own typeface, which also has Cyrillic
                _font = fonts.FirstOrDefault(font => font.name.Contains("bender", StringComparison.OrdinalIgnoreCase)) ?? TMP_Settings.defaultFontAsset ?? fonts.FirstOrDefault();
            }

            return _font != null;
        }
    }

    /// <summary>Where new things are put, when not straight on the sheet.</summary>
    public RectTransform? Into { get; set; }

    /// <summary>An area that hides whatever sticks out of it.</summary>
    public RectTransform Window(float x, float y, float width, float height)
    {
        var window = Place(new GameObject("window"), x, y, width, height);
        window.AddComponent<RectMask2D>();
        return window.GetComponent<RectTransform>();
    }

    public RawImage Picture(float x, float y, float width, float height, Texture? texture)
    {
        var picture = Place(new GameObject("picture"), x, y, width, height).AddComponent<RawImage>();
        picture.texture = texture;
        picture.raycastTarget = false;
        return picture;
    }

    /// <summary>The pointer in the measures of the sheet.</summary>
    public static Vector2 Pointer => new(Input.mousePosition.x * 1080f / Screen.height, (Screen.height - Input.mousePosition.y) * 1080f / Screen.height);

    public bool Visible
    {
        get => _root.activeSelf;
        set
        {
            if (_root.activeSelf != value)
            {
                _root.SetActive(value);
            }
        }
    }

    public Image Box(float x, float y, float width, float height, Color color)
    {
        var box = Place(new GameObject("box"), x, y, width, height).AddComponent<Image>();
        box.color = color;
        box.raycastTarget = false;
        return box;
    }

    public TextMeshProUGUI Text(float x, float y, float width, float height, string text, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left)
    {
        var label = Place(new GameObject("text"), x, y, width, height).AddComponent<TextMeshProUGUI>();
        label.font = _font;
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.textWrappingMode = height > size * 2f ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        // What people say must not turn into formatting
        label.richText = false;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    public Image Button(float x, float y, float width, float height, Color color, Action click)
    {
        var back = Box(x, y, width, height, color);
        _buttons.Add((new Rect(x, y, width, height), click, back, color));
        return back;
    }

    /// <summary>Something to refresh a few times a second.</summary>
    public void Bind(Action refresh)
    {
        _bindings.Add(refresh);
        refresh();
    }

    public void Refresh() => _bindings.ForEach(refresh => refresh());

    /// <summary>At every frame while the pointer is free.</summary>
    public void FollowPointer()
    {
        var pointer = Pointer;
        Action? click = null;
        foreach (var button in _buttons)
        {
            var over = button.Place.Contains(pointer);
            button.Back.color = over ? Color.Lerp(button.Color, Khaki, 0.35f) : button.Color;
            if (over && Input.GetMouseButtonDown(0))
            {
                click = button.Click;
            }
        }

        // Last: a click may throw this sheet away
        click?.Invoke();
    }

    public void Dispose()
    {
        if (_root != null)
        {
            Object.Destroy(_root);
        }
    }

    public static void Resize(Image box, float width, float height) => box.rectTransform.sizeDelta = new Vector2(width, height);

    private GameObject Place(GameObject what, float x, float y, float width, float height)
    {
        var place = what.AddComponent<RectTransform>();
        place.SetParent(Into != null ? Into : _root.transform, false);
        place.anchorMin = place.anchorMax = place.pivot = new Vector2(0f, 1f);
        place.anchoredPosition = new Vector2(x, -y);
        place.sizeDelta = new Vector2(width, height);
        return what;
    }

    private static Color Hex(int rgb, float alpha = 1f) => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, alpha);
}

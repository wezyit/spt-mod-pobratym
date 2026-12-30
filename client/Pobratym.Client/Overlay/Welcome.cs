using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Overlay;

/// <summary>
/// The first notice after the game starts, with the emblem. It is up in the corner, because at that moment the game writes
/// at the bottom of the screen what it is loading. Seen once, then thrown away.
/// </summary>
internal sealed class Welcome : IDisposable
{
    private const float Wide = 650f;
    private const float Narrow = 330f;
    private const float Height = 124f;
    private const float Margin = 40f;
    private const float EmblemHeight = 100f;

    private readonly Sheet _sheet = new("welcome", 30000);
    private readonly Texture2D _emblem;

    public Welcome(ChannelSign sign)
    {
        var width = sign.Note.Length == 0 && sign.Text.Length <= 14 ? Narrow : Wide;
        var x = Sheet.Width - width - Margin;
        const float y = Margin;
        var color = sign.State == SignState.Failed ? Sheet.Bad : Sheet.Khaki;
        _sheet.Box(x, y, width, Height, Sheet.Ground);
        _sheet.Box(x, y, 5f, Height, color);
        _emblem = Paint();
        _sheet.Picture(x + 20f, y + (Height - EmblemHeight) / 2f, EmblemHeight / Emblem.Ratio, EmblemHeight, _emblem);
        var left = x + 20f + EmblemHeight / Emblem.Ratio + 18f;
        var room = x + width - 18f - left;
        _sheet.Text(left, y + 14f, room, 26f, sign.Title, 20f, color);
        // Two lines, if there is no note under them
        _sheet.Text(left, y + 44f, room, sign.Note.Length > 0 ? 34f : 66f, sign.Text, 23f, Sheet.Ink, TextAlignmentOptions.TopLeft);
        _sheet.Text(left, y + 82f, room, 26f, sign.Note, 17f, Sheet.Muted);
    }

    public void Dispose()
    {
        _sheet.Dispose();
        Object.Destroy(_emblem);
    }

    private static Texture2D Paint()
    {
        // As many points as the screen has there
        var height = Math.Clamp((int)(EmblemHeight * Screen.height / 1080f), 64, 512);
        var width = (int)(height / Emblem.Ratio);
        var points = Emblem.Draw(width, height);
        var colors = new Color32[width * height];
        for (var i = 0; i < colors.Length; i++)
        {
            // The game counts the rows from the bottom
            var at = ((height - 1 - i / width) * width + i % width) * 4;
            colors[i] = new Color32(points[at], points[at + 1], points[at + 2], points[at + 3]);
        }

        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        texture.SetPixels32(colors);
        texture.Apply();
        return texture;
    }
}

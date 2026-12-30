using EFT;
using EFT.CameraControl;
using Pobratym.Client.Team;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pobratym.Client.Overlay;

/// <summary>Number and name above the head of the teammates the player looks at, so that nobody shoots a friend by mistake.</summary>
internal sealed class MateTags(Player player) : IDisposable
{
    private const float Farthest = 80f;
    private const float Height = 26f;
    private readonly Dictionary<string, Tag> _tags = [];
    private Sheet? _sheet;
    private float _nextTry;
    private bool _broken;

    private sealed class Tag(Image back, TextMeshProUGUI text)
    {
        public Image Back { get; } = back;
        public TextMeshProUGUI Text { get; } = text;
        public float Width { get; init; }
        public float NextLook { get; set; }
        public float SeenUntil { get; set; }
    }

    /// <summary>At every frame, or the names would trail behind the heads.</summary>
    public void Tick(IReadOnlyList<Mate> mates, bool wanted)
    {
        if (_broken)
        {
            return;
        }

        try
        {
            if (!wanted || mates.Count == 0 || player.HealthController is not { IsAlive: true } || CameraManager.Instance?.Camera is not { } camera || camera == null)
            {
                Hide();
                return;
            }

            Draw(mates, camera);
        }
        catch (Exception e)
        {
            // Once: the raid goes on without names
            _broken = true;
            Dispose();
            Plugin.Logger.LogError($"The names above the teammates can't be drawn: {e}");
        }
    }

    public void Dispose()
    {
        _sheet?.Dispose();
        _sheet = null;
        _tags.Clear();
    }

    private void Hide()
    {
        if (_sheet != null)
        {
            _sheet.Visible = false;
        }
    }

    private void Draw(IReadOnlyList<Mate> mates, Camera camera)
    {
        if (_sheet == null)
        {
            if (Time.unscaledTime < _nextTry)
            {
                return;
            }

            _nextTry = Time.unscaledTime + 2f;
            if (!Sheet.IsPossible)
            {
                return;
            }

            _sheet = new Sheet("names", 29000);
        }

        _sheet.Visible = true;
        var eyes = camera.transform;
        var drawn = new HashSet<string>();
        foreach (var mate in mates)
        {
            var body = mate.Bot.GetPlayer;
            var head = body.PlayerBones?.Head?.Original is { } bone && bone != null ? bone.position : body.Position + Vector3.up * 1.6f;
            var tag = _tags.TryGetValue(mate.Info.Id, out var known) ? known : _tags[mate.Info.Id] = Make(mate.Info.Label);
            if (Time.time >= tag.NextLook)
            {
                tag.NextLook = Time.time + 0.1f;
                var chest = Vector3.Lerp(body.Position, head, 0.7f);
                if (Sight.LooksAt(Vector3.Angle(eyes.forward, chest - eyes.position), Vector3.Distance(eyes.position, chest), Farthest) && (IsClear(eyes.position, head) || IsClear(eyes.position, chest)))
                {
                    tag.SeenUntil = Time.time + 0.3f;
                }
            }

            // The part of the screen, not the pixel: with upscaling the camera draws fewer pixels than the screen has
            var place = camera.WorldToViewportPoint(head + Vector3.up * 0.32f);
            if (Time.time >= tag.SeenUntil || place.z <= 0f)
            {
                continue;
            }

            drawn.Add(mate.Info.Id);
            var x = place.x * Sheet.Width - tag.Width / 2f;
            var y = (1f - place.y) * 1080f - Height;
            tag.Back.rectTransform.anchoredPosition = new Vector2(x, -y);
            tag.Text.rectTransform.anchoredPosition = new Vector2(x, -y);
        }

        foreach (var (id, tag) in _tags)
        {
            var show = drawn.Contains(id);
            tag.Back.enabled = show;
            tag.Text.enabled = show;
        }
    }

    private Tag Make(string name)
    {
        var back = _sheet!.Box(0f, 0f, 10f, Height, new Color(0.05f, 0.05f, 0.04f, 0.55f));
        var text = _sheet.Text(0f, 0f, 400f, Height, name, 17f, Sheet.Khaki, TextAlignmentOptions.Center);
        var width = text.GetPreferredValues(name).x + 16f;
        text.rectTransform.sizeDelta = new Vector2(width, Height);
        Sheet.Resize(back, width, Height);
        return new Tag(back, text) { Width = width };
    }

    private static bool IsClear(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, LayerMask.GetMask("Terrain", "HighPolyCollider"));
}

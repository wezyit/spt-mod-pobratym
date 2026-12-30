using EFT;
using Pobratym.Client.Raid;
using Pobratym.Client.Talks;
using Pobratym.Client.Team;
using TMPro;
using UnityEngine;

namespace Pobratym.Client.Overlay;

/// <summary>The menu over the raid: teammates, orders by click, voices, and the switch of the whole mod.</summary>
internal sealed class RaidMenu(RaidSession raid, Action openMap) : IDisposable
{
    private const float MenuWidth = 560f;
    private const float Margin = 24f;

    private static readonly (string Name, Order Order)[] Orders =
    [
        ("SEGUIMI", Order.Follow), ("VENITE DA ME", Order.Come), ("FERMI QUI", Order.Hold),
        ("DOVE GUARDO", Order.Go), ("AL RIPARO", Order.Cover), ("AIUTO", Order.Help),
        ("NON SPARARE", Order.HoldFire), ("SPARATE ORA", Order.Fire), ("FUOCO LIBERO", Order.OpenFire),
        ("CONTATTO", Order.Contact), ("RAI", Order.Drill), ("AGGIRATE", Order.Flank),
        ("GRANATA", Order.Grenade), ("ZITTI", Order.Quiet), ("CURAMI", Order.Heal),
        ("COPRITEMI", Order.Guard), ("FORMAZIONE", Order.FormUp), ("COLONNA", Order.Column),
        ("LINEA", Order.Line), ("CUNEO", Order.Wedge), ("SCIOLTI", Order.Loose),
    ];

    /// <summary>On a page of their own: all together they no longer fit in the screen.</summary>
    private static readonly (string Name, Order Order)[] CloseQuarters =
    [
        ("RIPULITE", Order.Clear), ("ALLA PORTA", Order.Stack), ("ENTRATE", Order.Enter), ("COPRI DIETRO", Order.Rear),
        ("ATTRAVERSATE", Order.Cross), ("SCALE", Order.Stairs), ("SEGUIMI", Order.Follow),
    ];

    private Sheet? _sheet;
    private string? _chosen;
    private bool _closeQuarters;
    private string _shown = "";
    private float _nextRefresh;
    private readonly FreePointer _pointer = new();

    public bool IsOpen => _sheet != null;

    /// <summary>At every frame.</summary>
    public void Tick()
    {
        try
        {
            var pressed = Input.GetKeyDown(PanelSettings.MenuKey);
            if (!IsOpen)
            {
                // With the pointer free, one of the game's own screens is open
                if (pressed && !Cursor.visible)
                {
                    Open();
                }

                return;
            }

            if (pressed || Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            _pointer.Keep();
            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                if (_shown != Shape())
                {
                    Build();
                }

                _sheet!.Refresh();
            }

            _sheet!.FollowPointer();
        }
        catch (Exception e)
        {
            // Whatever happens, the player must have the controls back
            Plugin.Logger.LogError($"The menu can't go on: {e}");
            Close();
        }
    }

    public void Dispose() => Close();

    private void Open()
    {
        if (!Sheet.IsPossible)
        {
            Hud.Sign.Fail("Il menu non è ancora pronto.", Time.unscaledTime);
            return;
        }

        _chosen = null;
        _closeQuarters = false;
        Build();
        _pointer.Take();
    }

    private void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        try
        {
            _sheet!.Dispose();
        }
        finally
        {
            _sheet = null;
            _pointer.GiveBack();
        }
    }

    /// <summary>What decides which rows there are: when it changes, the menu is drawn again.</summary>
    private string Shape() => $"{Sheet.Width}|{string.Join(",", raid.Mates.Select(mate => mate.Info.Id).Order())}";

    private void Build()
    {
        _sheet?.Dispose();
        _sheet = new Sheet("menu", 30001);
        _shown = Shape();
        // Always the same place for everyone: the list of the squad follows the distance
        var mates = raid.Mates.OrderBy(mate => mate.Info.Id, StringComparer.Ordinal).ToArray();
        if (mates.All(mate => mate.Info.Name != _chosen))
        {
            _chosen = null;
        }

        var x = Sheet.Width - MenuWidth - 40f;
        var inner = x + Margin;
        var width = MenuWidth - Margin * 2f;
        // Without a medic nobody can treat the player
        var orders = (_closeQuarters ? CloseQuarters : Orders).Where(choice => choice.Order != Order.Heal || mates.Any(mate => mate.Info.Medic)).ToArray();
        var ordersHeight = (orders.Length + 1 + 3) / 4 * 46f + 22f;
        // Orders and settings side by side: one below the other they no longer fit in the 1080 of the screen
        var height = 176f + (mates.Length == 0 ? 46f : 46f + mates.Length * 66f + ordersHeight);
        const float SettingsHeight = 426f;
        var top = Math.Max(20f, (1080f - Math.Max(height, SettingsHeight)) / 2f);
        var y = top;
        _sheet.Box(x, y, MenuWidth, height, Sheet.Ground);
        _sheet.Box(x, y, MenuWidth, 4f, Sheet.Khaki);
        y += 20f;
        _sheet.Text(inner, y, 300f, 34f, "POBRATYM", 28f, Sheet.Ink);
        _sheet.Text(inner, y, width, 34f, $"{PanelSettings.MenuKey} o Esc per chiudere", 16f, Sheet.Muted, TextAlignmentOptions.Right);
        y += 50f;

        var half = (width - 8f) / 2f;
        Label(PanelSettings.MapKey == KeyCode.None ? "MAPPA" : $"MAPPA · {PanelSettings.MapKey}", inner, y, half, 44f, () =>
        {
            Close();
            openMap();
        });
        Label(PanelSettings.CopyWeaponKey == KeyCode.None ? "COPIA L'ARMA" : $"COPIA L'ARMA · {PanelSettings.CopyWeaponKey}", inner + half + 8f, y, half, 44f, () =>
        {
            Close();
            WeaponCopy.Start();
        });
        y += 56f;

        Heading("COMPAGNI", inner, width, ref y);
        if (mates.Length == 0)
        {
            _sheet.Text(inner, y, width, 28f, "Nessun compagno in raid.", 19f, Sheet.Muted);
            y += 46f;
        }
        else
        {
            Choice("TUTTI", null, inner, width, 38f, ref y);
            foreach (var mate in mates)
            {
                Choice((mate.Info.Nick.Length > 0 ? $"{mate.Info.Label} ({mate.Info.Nick})" : mate.Info.Label).ToUpperInvariant(), mate, inner, width, 58f, ref y);
            }

            var column = (width - 24f) / 4f;
            for (var i = 0; i < orders.Length; i++)
            {
                var (name, order) = orders[i];
                Label(name, inner + i % 4 * (column + 8f), y + i / 4 * 46f, column, 38f, () =>
                {
                    var who = _chosen;
                    // First give back the controls: the order may be about what the player is looking at
                    Close();
                    raid.CommandByRadio(who, order);
                }, 14f);
            }

            var last = orders.Length;
            Label(_closeQuarters ? "‹ ORDINI" : "CQB ›", inner + last % 4 * (column + 8f), y + last / 4 * 46f, column, 38f, () =>
            {
                _closeQuarters = !_closeQuarters;
                Build();
            }, 14f);

            y += ordersHeight - 8f;
        }

        x -= MenuWidth + 16f;
        inner = x + Margin;
        y = top;
        _sheet.Box(x, y, MenuWidth, SettingsHeight, Sheet.Ground);
        _sheet.Box(x, y, MenuWidth, 4f, Sheet.Khaki);
        y += 20f;
        Heading("VOCI", inner, width, ref y);
        var settings = Plugin.Settings;
        Switch("Voci dei personaggi", () => settings.Voices.Value, on => settings.Voices.Value = on, inner, width, ref y);
        Switch("Nostre voci al posto di quelle del gioco", () => PanelSettings.MuteGameVoices, on => PanelSettings.Change(new SettingsChange(MuteGameVoices: on)), inner, width, ref y);
        Switch("Sottotitoli", () => PanelSettings.Subtitles, on => PanelSettings.Change(new SettingsChange(Subtitles: on)), inner, width, ref y);
        Switch("Microfono sempre attivo", () => settings.OpenMic.Value, on => settings.OpenMic.Value = on, inner, width, ref y);
        Bars("Volume", 10, () => settings.VoiceVolume.Value, value => settings.VoiceVolume.Value = value, inner, width, ref y);
        var level = _sheet!.Text(inner, y, width, 26f, "", 17f, Sheet.Muted);
        _sheet.Bind(() => level.text = PanelSettings.Level.Length > 0 ? $"Livello di difficoltà: {PanelSettings.Level}" : "");
        y += 30f;
        Bars("Aggressività dei personaggi", 10, () => PanelSettings.Aggressiveness / 100f,
            value => PanelSettings.Change(new SettingsChange(Aggressiveness: Mathf.RoundToInt(value * 100f))), inner, width, ref y);
        y += 12f;
        Switch("Pobratym acceso", () => PanelSettings.Enabled, on => PanelSettings.Change(new SettingsChange(Enabled: on)), inner, width, ref y);
    }

    private void Heading(string text, float x, float width, ref float y)
    {
        _sheet!.Text(x, y, width, 24f, text, 17f, Sheet.Khaki);
        _sheet.Box(x, y + 27f, width, 1f, Sheet.Line);
        y += 38f;
    }

    private void Choice(string name, Mate? mate, float x, float width, float height, ref float y)
    {
        var sheet = _sheet!;
        var id = mate?.Info.Name;
        sheet.Button(x, y, width, height, Sheet.Card, () => _chosen = id);
        var mark = sheet.Box(x, y, 4f, height, Sheet.Khaki);
        sheet.Bind(() => mark.enabled = _chosen == id);
        sheet.Text(x + 16f, y + 6f, 220f, 26f, name, 20f, Sheet.Ink);
        if (mate != null)
        {
            var status = sheet.Text(x + 16f, y + 6f, width - 32f, 26f, "", 17f, Sheet.Muted, TextAlignmentOptions.Right);
            sheet.Box(x + 16f, y + 42f, width - 32f, 6f, Sheet.Line);
            var health = sheet.Box(x + 16f, y + 42f, width - 32f, 6f, Sheet.Good);
            sheet.Bind(() =>
            {
                if (!mate.IsAwake)
                {
                    return;
                }

                var left = Mathf.Clamp01(mate.Bot.GetPlayer.HealthController.GetBodyPartHealth(EBodyPart.Common, true).Normalized);
                status.text = MateLook.Describe(mate.Order, mate.Fighting, mate.HoldsFire, mate.IsQuiet, mate.FromPlayer);
                Sheet.Resize(health, (width - 32f) * left, 6f);
                health.color = left < 0.35f ? Sheet.Bad : left < 0.7f ? Sheet.Khaki : Sheet.Good;
            });
        }

        y += height + 8f;
    }

    private void Label(string text, float x, float y, float width, float height, Action click, float size = 18f)
    {
        _sheet!.Button(x, y, width, height, Sheet.Line, click);
        _sheet.Text(x, y, width, height, text, size, Sheet.Ink, TextAlignmentOptions.Center);
    }

    private void Switch(string name, Func<bool> value, Action<bool> change, float x, float width, ref float y)
    {
        var sheet = _sheet!;
        sheet.Button(x, y, width, 38f, Sheet.Card, () =>
        {
            change(!value());
            sheet.Refresh();
        });
        sheet.Text(x + 16f, y, width - 120f, 38f, name, 19f, Sheet.Ink);
        var state = sheet.Text(x + 16f, y, width - 32f, 38f, "", 17f, Sheet.Good, TextAlignmentOptions.Right);
        sheet.Bind(() =>
        {
            var on = value();
            state.text = on ? "ATTIVO" : "SPENTO";
            state.color = on ? Sheet.Good : Sheet.Muted;
        });
        y += 44f;
    }

    /// <summary>From nothing to everything, in steps.</summary>
    private void Bars(string name, int steps, Func<float> value, Action<float> change, float x, float width, ref float y)
    {
        var sheet = _sheet!;
        sheet.Box(x, y, width, 38f, Sheet.Card);
        sheet.Text(x + 16f, y, width - 280f, 38f, name, 19f, Sheet.Ink);
        var step = 24f;
        var start = x + width - 16f - steps * step;
        for (var i = 1; i <= steps; i++)
        {
            var level = i / (float)steps;
            var i0 = i;
            // Clicking the first one when it is the only one lit goes down to nothing
            sheet.Button(start + (i - 1) * step, y, step, 38f, Color.clear, () =>
            {
                change(Mathf.Approximately(value(), level) && i0 == 1 ? 0f : level);
                sheet.Refresh();
            });
            var bar = sheet.Box(start + (i - 1) * step + 3f, y + 11f, step - 6f, 16f, Sheet.Line);
            sheet.Bind(() => bar.color = value() >= level - 0.01f ? Sheet.Khaki : Sheet.Line);
        }

        y += 44f;
    }
}

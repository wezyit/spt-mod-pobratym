using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Pobratym.Client.Overlay;
using Pobratym.Client.Talks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Pobratym.Client.Map;

/// <summary>
/// The map of the raid. One key goes round: large, to look around with the mouse; small in a corner, to walk with it; closed.
/// </summary>
internal sealed class RaidMap(GameWorld world, Player player, Func<IEnumerable<(string Name, Vector3 Position)>> mates) : IDisposable
{
    private const float SmallSide = 380f;
    private const float SmallMetres = 170f;
    private const float ListWidth = 380f;
    private const float LegendHeight = 136f;
    // Brighter than anything on the ground
    private static readonly Color PlayerColor = new(1f, 0.87f, 0.2f);
    private static readonly Color MateColor = new(0.36f, 0.86f, 1f);
    private static readonly Color TraderColor = new(0.87f, 0.62f, 1f);
    private static readonly Color OpenColor = new(0.42f, 0.97f, 0.42f);
    private static readonly Color ClosedColor = new(1f, 0.66f, 0.24f);
    private static readonly Dictionary<MapIcon, Texture2D> Icons = [];

    private enum View { Closed, Large, Small }

    /// <summary>One thing drawn over the map, moved at every frame.</summary>
    private sealed record Marker(Func<Vector3?> Where, RectTransform? Icon, RectTransform? Name, float NameWidth, float NameHeight);

    private readonly FreePointer _pointer = new();
    private readonly MapWindow _window = new();
    private readonly List<Marker> _markers = [];
    private readonly NameRoom _room = new();
    private readonly float _bornAt = Time.time;
    private View _view;
    private MapSpots? _spots;
    private MapFrame? _frame;
    private MapScan? _scan;
    private FloorScan? _floorScan;
    private bool _paintingFloor;
    private MapFrame _floorFrame;
    private Texture2D? _ground;
    private Texture2D? _floor;
    private Sheet? _sheet;
    private RawImage? _groundPicture;
    private RawImage? _floorPicture;
    private RectTransform? _arrow;
    private TextMeshProUGUI? _status;
    private string _shown = "";
    private float _nextRefresh;
    private float _nextLook;
    private float _nextCount;
    private bool _indoors;
    private bool _wantsFloor = true;
    private bool _broken;
    private bool _disposed;
    private Vector2? _dragged;

    /// <summary>False when the difficulty wants the player to find out where they are by themselves.</summary>
    private static bool ShowsPositions => PanelSettings.Map == MapRule.Full;

    public bool IsLarge => _view == View.Large;

    /// <summary>For whoever speaks of where things are. Empty until the raid has them.</summary>
    public IReadOnlyList<Place> Places => _spots?.Places ?? [];

    /// <summary>At every frame.</summary>
    /// <param name="canOpen">False while something else has the screen.</param>
    public void Tick(bool canOpen)
    {
        if (_broken)
        {
            return;
        }

        try
        {
            Prepare();
            if (_view != View.Closed && (PanelSettings.Map == MapRule.None || (_view == View.Small && !ShowsPositions)))
            {
                // The level has just been changed from the panel. The small map would give away where the player is
                Show(View.Closed);
            }

            if (Input.GetKeyDown(PanelSettings.MapKey))
            {
                if (_view != View.Closed)
                {
                    Show(_view == View.Large && ShowsPositions ? View.Small : View.Closed);
                }
                else if (canOpen)
                {
                    OpenLarge();
                }
            }
            else if (_view == View.Large && Input.GetKeyDown(KeyCode.Escape))
            {
                Show(View.Closed);
            }

            if (_view != View.Closed)
            {
                Follow();
            }
        }
        catch (Exception e)
        {
            // Nothing else of the raid may stop for the map, and the player must have the controls back
            _broken = true;
            Plugin.Logger.LogError($"The map can't go on: {e}");
            Show(View.Closed);
            Hud.Sign.Fail("La mappa non funziona in questo raid. Il motivo è nel log.", Time.unscaledTime);
        }
    }

    public void OpenLarge()
    {
        if (_broken || !PanelSettings.Enabled)
        {
            return;
        }

        if (PanelSettings.Map == MapRule.None)
        {
            Hud.Sign.Fail($"Con il livello {PanelSettings.Level} la mappa non c'è.", Time.unscaledTime);
            return;
        }

        if (!Sheet.IsPossible || _frame == null)
        {
            Hud.Sign.Fail("La mappa non è ancora pronta: riprova tra qualche secondo.", Time.unscaledTime);
            return;
        }

        Show(View.Large);
    }

    public void Dispose()
    {
        _disposed = true;
        Show(View.Closed);
        Object.Destroy(_ground);
        Object.Destroy(_floor);
    }

    private void Show(View view)
    {
        if (view == _view)
        {
            return;
        }

        var was = _view;
        _view = view;
        if (was == View.Large)
        {
            _pointer.GiveBack();
        }

        _sheet?.Dispose();
        _sheet = null;
        _markers.Clear();
        _dragged = null;
        if (view == View.Closed)
        {
            return;
        }

        if (view == View.Large)
        {
            _pointer.Take();
            _window.Fit(LargeWidth, LargeHeight, _frame!.Value.Width, _frame.Value.Height);
        }
        else
        {
            _window.Resize(SmallSide, SmallSide, SmallMetres);
        }

        _nextRefresh = 0f;
        Build();
        Plugin.Logger.LogInfo($"The map is open, {view}: {(_ground != null ? "drawn" : _scan == null ? "being prepared" : $"measured up to {_scan.Progress * 100f:0}%")}");
    }

    private static float LargeWidth => Sheet.Width - 80f - ListWidth - 20f;
    private const float LargeHeight = 1080f - 130f - 40f;

    // ---- Getting the drawing ready ----

    private void Prepare()
    {
        // The raid is still putting its pieces in place at first
        if (Time.time - _bornAt < 5f)
        {
            return;
        }

        if (_spots == null)
        {
            _spots = new MapSpots(world, player);
            _spots.Refresh();
            var corners = _spots.Corners().ToArray();
            var level = Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<LevelSettings>()).Select(found => found.TryCast<LevelSettings>()).OfType<LevelSettings>()
                .FirstOrDefault(found => found.gameObject.scene.IsValid());
            var north = level != null ? level.NorthVector : Vector3.forward;
            var frame = MapFrame.Around(corners.Select(corner => (corner.x, corner.z)).ToArray(), north.x, north.z);
            _frame = frame;
            Plugin.Logger.LogInfo($"Map of {world.LocationId}: {frame.Width:0} x {frame.Height:0} m, a point every {frame.Cell:0.00} m, north along {frame.NorthX:0.00}, {frame.NorthZ:0.00}");
            LoadOrMeasure(frame, corners.Max(corner => corner.y), corners.Min(corner => corner.y));
        }

        if (Time.time >= _nextCount)
        {
            // The exits get their state only once the raid has begun, and the teammates speak of them even with the map closed
            _nextCount = Time.time + 5f;
            _spots.Refresh();
        }

        if (_scan is { Done: false } scan)
        {
            // Fast only for whoever is looking at it
            scan.Go(_view == View.Closed ? 1.2f : 5f);
            if (scan.Done)
            {
                Paint(scan.Grid, true);
            }
        }
    }

    private string CacheFile => Path.Combine(BepInEx.Paths.CachePath, "Pobratym", "mappe", string.Concat((world.LocationId ?? "mappa").Split(Path.GetInvalidFileNameChars())) + ".map");

    /// <summary>A place is measured once, and again only after a game update or when its limits change.</summary>
    private async void LoadOrMeasure(MapFrame frame, float highest, float lowest)
    {
        var file = CacheFile;
        var version = Application.version;
        var saved = await Task.Run(() =>
        {
            try
            {
                if (!File.Exists(file) || !File.Exists(file + ".txt") || File.ReadAllText(file + ".txt") != version)
                {
                    return null;
                }

                using var stream = File.OpenRead(file);
                return MapGrid.Load(stream, frame);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }).ConfigureAwait(false);
        MainThread.Run(() =>
        {
            if (_disposed)
            {
                return;
            }

            if (saved != null)
            {
                Paint(saved, false);
            }
            else
            {
                _scan = new MapScan(frame, highest, lowest);
            }
        });
    }

    private async void Paint(MapGrid grid, bool save)
    {
        var (file, version) = (CacheFile, Application.version);
        try
        {
            var colors = await Task.Run(() => Colors(MapPainter.Paint(grid))).ConfigureAwait(false);
            MainThread.Run(() =>
            {
                if (_disposed)
                {
                    return;
                }

                _ground = Texture(grid.Frame.Columns, grid.Frame.Rows, colors);
                Plugin.Logger.LogInfo($"The map is drawn, {Time.time - _bornAt:0} s into the raid, {(save ? "just measured" : "from the saved one")}, {grid.Trees.Count} trees");
                if (_groundPicture != null)
                {
                    _groundPicture.texture = _ground;
                    _groundPicture.color = Color.white;
                }
            });
            if (save)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await using (var stream = File.Create(file))
                {
                    grid.Save(stream);
                }

                await File.WriteAllTextAsync(file + ".txt", version).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The map was not drawn or saved: {e.Message}");
        }
    }

    private void FollowFloor()
    {
        if (Time.unscaledTime >= _nextLook)
        {
            _nextLook = Time.unscaledTime + 0.5f;
            _indoors = FloorScan.IsIndoors(player.Position);
            if (_indoors && _wantsFloor && !_paintingFloor && _floorScan?.Suits(player.Position) != true)
            {
                _floorScan = new FloorScan(_frame!.Value, player.Position);
            }
        }

        if (_floorScan is { Done: false } scan)
        {
            scan.Go(3f);
            if (scan.Done)
            {
                _paintingFloor = true;
                PaintFloor(scan);
            }
        }

        if (_floorPicture != null)
        {
            _floorPicture.enabled = _floor != null && _indoors && _wantsFloor;
        }
    }

    private async void PaintFloor(FloorScan scan)
    {
        Color32[]? colors = null;
        try
        {
            colors = await Task.Run(() => Colors(MapPainter.PaintFloor(scan.Frame.Columns, scan.Frame.Rows, scan.Floor, scan.Wall, scan.Middle.y))).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Plugin.Logger.LogWarning($"The floor was not drawn: {e.Message}");
        }

        MainThread.Run(() =>
        {
            _paintingFloor = false;
            if (_disposed || colors == null)
            {
                return;
            }

            Object.Destroy(_floor);
            _floor = Texture(scan.Frame.Columns, scan.Frame.Rows, colors);
            _floorFrame = scan.Frame;
            if (_floorPicture != null)
            {
                _floorPicture.texture = _floor;
            }
        });
    }

    private static Color32[] Colors(byte[] picture)
    {
        var colors = new Color32[picture.Length / 4];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new Color32(picture[i * 4], picture[i * 4 + 1], picture[i * 4 + 2], picture[i * 4 + 3]);
        }

        return colors;
    }

    private static Texture2D Texture(int width, int height, Color32[] colors)
    {
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            // The game throws away what nobody seems to use
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
        };
        texture.SetPixels32(new Il2CppStructArray<Color32>(colors));
        texture.Apply(false, true);
        return texture;
    }

    private static Texture2D Icon(MapIcon icon)
    {
        if (!Icons.TryGetValue(icon, out var texture) || texture == null)
        {
            Icons[icon] = texture = Texture(MapIcons.Size, MapIcons.Size, MapIcons.Draw(icon).Select(point => new Color32(point.Light, point.Light, point.Light, point.Alpha)).ToArray());
        }

        return texture;
    }

    // ---- On the screen ----

    /// <summary>What decides which things there are: when it changes, all is laid out again.</summary>
    private string Shape() => string.Join("|",
    [
        $"{Sheet.Width}{ShowsPositions}",
        .. _spots!.Exits.Concat(_spots.Traders).Select(spot => $"{spot.Name}{spot.Open}{spot.Note}"),
        .. Mates().Select(mate => mate.Name),
    ]);

    private IEnumerable<(string Name, Vector3 Position)> Mates() => ShowsPositions ? mates() : [];

    private void Follow()
    {
        if (_view == View.Large)
        {
            _pointer.Keep();
        }

        if (Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + 0.5f;
            _spots!.Refresh();
            if (_shown != Shape())
            {
                Build();
            }

            _sheet!.Refresh();
        }

        if (ShowsPositions)
        {
            // It draws the floor that the player is on
            FollowFloor();
        }
        else
        {
            _floorPicture!.enabled = false;
        }

        var frame = _frame!.Value;
        var here = frame.ToMap(player.Position.x, player.Position.z);
        if (_view == View.Small)
        {
            _window.LookAt(here.East, here.North);
        }
        else
        {
            Navigate(frame);
        }

        Lay(_groundPicture!.rectTransform, 0f, 0f, frame.Width, frame.Height);
        if (_floorPicture!.enabled)
        {
            var (east, north) = frame.ToMap(_floorFrame.OriginX, _floorFrame.OriginZ);
            Lay(_floorPicture.rectTransform, east, north, _floorFrame.Width, _floorFrame.Height);
        }

        _room.Clear();
        var (x, y) = _window.ToScreen(here.East, here.North);
        if (ShowsPositions)
        {
            // Nothing may cover the player
            _room.Take(x - 18f, y - 18f, 36f, 36f);
        }

        foreach (var marker in _markers)
        {
            Move(marker, frame);
        }

        _arrow!.gameObject.SetActive(ShowsPositions);
        Centre(_arrow, x, y);
        var look = player.LookDirection;
        _arrow.localEulerAngles = new Vector3(0f, 0f, -frame.Heading(look.x, look.z));
        if (_view == View.Large)
        {
            // Last: a click may throw this sheet away
            _sheet!.FollowPointer();
        }
    }

    private void Navigate(MapFrame frame)
    {
        var pointer = Sheet.Pointer - new Vector2(40f, 90f);
        var over = _window.Holds(pointer.x, pointer.y);
        var wheel = Input.mouseScrollDelta.y;
        if (over && wheel != 0f)
        {
            _window.Zoom(Mathf.Clamp(wheel, -3f, 3f), pointer.x, pointer.y, frame.Width, frame.Height);
        }

        if (!Input.GetMouseButton(0))
        {
            _dragged = null;
        }
        else if (_dragged is { } last)
        {
            _window.Drag(pointer.x - last.x, pointer.y - last.y);
            _dragged = pointer;
        }
        else if (over && Input.GetMouseButtonDown(0))
        {
            _dragged = pointer;
        }
    }

    private void Lay(RectTransform picture, float east, float north, float width, float height)
    {
        var (x, y) = _window.ToScreen(east, north + height);
        picture.anchoredPosition = new Vector2(x, -y);
        picture.sizeDelta = new Vector2(width * _window.Scale, height * _window.Scale);
    }

    private void Move(Marker marker, MapFrame frame)
    {
        var where = marker.Where();
        var (x, y) = where is { } point && frame.ToMap(point.x, point.z) is var (east, north) ? _window.ToScreen(east, north) : (-1000f, -1000f);
        var inside = _window.Holds(x, y, 20f);
        if (marker.Icon != null)
        {
            marker.Icon.gameObject.SetActive(inside);
            Centre(marker.Icon, x, y);
        }

        if (marker.Name != null)
        {
            var top = marker.Icon == null ? y - marker.NameHeight / 2f : y + 15f;
            var fits = inside && _room.Take(x - marker.NameWidth / 2f, top, marker.NameWidth, marker.NameHeight);
            marker.Name.gameObject.SetActive(fits);
            marker.Name.anchoredPosition = new Vector2(x - marker.Name.sizeDelta.x / 2f, -top);
        }
    }

    private static void Centre(RectTransform what, float x, float y) => what.anchoredPosition = new Vector2(x, -y);

    private void Build()
    {
        _sheet?.Dispose();
        _markers.Clear();
        _shown = Shape();
        var large = _view == View.Large;
        // Under the sign, which says who is speaking
        var sheet = _sheet = new Sheet("map", large ? 29999 : 29990);
        var (left, top) = large ? (40f, 90f) : (Sheet.Width - SmallSide - 30f, 70f);
        if (large)
        {
            _window.Resize(LargeWidth, LargeHeight, LargeWidth / _window.Scale);
            sheet.Box(0f, 0f, Sheet.Width, 1080f, Sheet.Ground);
            sheet.Text(left, 30f, 500f, 40f, $"MAPPA · {PlaceNames.Exit(world.LocationId, $"{world.LocationId} Name".Localized() is var name && name.EndsWith(" Name") ? null : name).ToUpperInvariant()}", 28f, Sheet.Ink);
            var key = PanelSettings.MapKey == KeyCode.None || !ShowsPositions ? "" : $"{PanelSettings.MapKey} per camminare con la mappa · ";
            sheet.Text(left, 30f, LargeWidth, 40f, $"{key}Esc per chiudere · il tasto si cambia nel pannello, pagina Tasti", 16f, Sheet.Muted, TextAlignmentOptions.Right);
        }
        else
        {
            sheet.Box(left - 3f, top - 3f, SmallSide + 6f, SmallSide + 6f, Sheet.Line);
        }

        sheet.Box(left, top, _window.Width, _window.Height, Sheet.Ground);
        sheet.Into = sheet.Window(left, top, _window.Width, _window.Height);
        _groundPicture = sheet.Picture(0f, 0f, 1f, 1f, _ground);
        _groundPicture.color = _ground == null ? Color.clear : Color.white;
        _floorPicture = sheet.Picture(0f, 0f, 1f, 1f, _floor);
        _floorPicture.enabled = false;

        // The most useful names first: the others give way
        foreach (var spot in _spots!.Traders)
        {
            var name = spot.Name;
            Mark(sheet, () => _spots.Traders.FirstOrDefault(trader => trader.Name == name)?.Position, spot.Icon, name, TraderColor, 15f);
        }

        foreach (var spot in _spots.Exits)
        {
            Mark(sheet, () => spot.Position, spot.Icon, spot.Name, ColorOf(spot), 15f);
        }

        foreach (var (name, _) in Mates())
        {
            Mark(sheet, () => Mates().Where(mate => mate.Name == name).Select(mate => (Vector3?)mate.Position).FirstOrDefault(), MapIcon.Mate, name, MateColor, 15f);
        }

        foreach (var area in _spots.Areas)
        {
            Mark(sheet, () => area.Position, null, area.Name.ToUpperInvariant(), Color.white, 14f);
        }

        _arrow = Symbol(sheet, MapIcon.Player, PlayerColor, 44f);
        sheet.Into = null;
        if (large)
        {
            BuildList(sheet);
        }

        _status = sheet.Text(left + 12f, top + _window.Height - 32f, _window.Width - 24f, 26f, "", 16f, Sheet.Ink);
        sheet.Bind(() => _status.text = _ground != null ? "" : _scan == null ? "Preparo la mappa…" : $"Disegno il terreno: {_scan.Progress * 100f:0}%");
    }

    private void BuildList(Sheet sheet)
    {
        var x = 40f + LargeWidth + 20f;
        var y = 90f;
        if (ShowsPositions)
        {
            Label(sheet, "CENTRA SU DI ME", x, ref y, () =>
            {
                var (east, north) = _frame!.Value.ToMap(player.Position.x, player.Position.z);
                _window.Resize(LargeWidth, LargeHeight, Math.Min(LargeWidth / _window.Scale, 400f));
                _window.LookAt(east, north);
            });
        }

        Label(sheet, "TUTTA LA MAPPA", x, ref y, () => _window.Fit(LargeWidth, LargeHeight, _frame!.Value.Width, _frame.Value.Height));
        if (ShowsPositions)
        {
            var floor = Label(sheet, "", x, ref y, () =>
            {
                _wantsFloor = !_wantsFloor;
                _nextRefresh = 0f;
            });
            sheet.Bind(() => floor.text = _wantsFloor ? "AL CHIUSO: MOSTRO IL PIANO" : "AL CHIUSO: MOSTRO IL TETTO");
        }
        else
        {
            sheet.Text(x, y, ListWidth, 44f, $"Livello {PanelSettings.Level}: la mappa non dice dove sei.", 16f, Sheet.Muted);
            y += 46f;
        }

        y += 12f;
        List(sheet, "USCITE", _spots!.Exits.Where(spot => spot.Icon == MapIcon.Exit), "Nessuna uscita nota.", x, ref y);
        List(sheet, "MERCANTI", _spots.Traders, "Nessun mercante in questa mappa.", x, ref y);
        List(sheet, "ALTRE MAPPE", _spots.Exits.Where(spot => spot.Icon == MapIcon.Passage), "Nessun passaggio.", x, ref y);
        var top = 90f + LargeHeight - LegendHeight + 16f;
        sheet.Text(x, top, ListWidth, 24f, "COLORI", 17f, Sheet.Khaki);
        for (var i = 0; i < MapPainter.Legend.Length; i++)
        {
            var (name, (red, green, blue)) = MapPainter.Legend[i];
            var (column, row) = (x + i % 2 * 190f, top + 30f + i / 2 * 23f);
            sheet.Box(column, row + 3f, 26f, 15f, new Color(red / 255f, green / 255f, blue / 255f));
            sheet.Text(column + 34f, row, 156f, 21f, name, 15f, Sheet.Ink);
        }
    }

    private void List(Sheet sheet, string title, IEnumerable<MapSpot> spots, string none, float x, ref float y)
    {
        // The same limit as the bottom of the map
        const float bottom = 90f + LargeHeight - LegendHeight;
        if (y + 70f > bottom)
        {
            return;
        }

        sheet.Text(x, y, ListWidth, 24f, title, 17f, Sheet.Khaki);
        sheet.Box(x, y + 27f, ListWidth, 1f, Sheet.Line);
        y += 34f;
        var rows = spots.OrderBy(spot => !spot.Open)
            .ThenBy(spot => ShowsPositions ? Vector3.Distance(spot.Position, player.Position) : 0f).ThenBy(spot => spot.Name, StringComparer.CurrentCulture).ToArray();
        if (rows.Length == 0)
        {
            sheet.Text(x, y, ListWidth, 26f, none, 17f, Sheet.Muted);
            y += 38f;
            return;
        }

        foreach (var spot in rows)
        {
            var height = spot.Note.Length > 0 ? 52f : 32f;
            if (y + height > bottom)
            {
                break;
            }

            sheet.Button(x, y, ListWidth, height, Sheet.Card, () =>
            {
                var (east, north) = _frame!.Value.ToMap(spot.Position.x, spot.Position.z);
                _window.LookAt(east, north);
            });
            sheet.Box(x, y, 4f, height, ColorOf(spot));
            sheet.Text(x + 14f, y + 2f, ListWidth - 90f, 28f, spot.Name, 18f, Sheet.Ink);
            if (ShowsPositions)
            {
                var far = sheet.Text(x + 14f, y + 2f, ListWidth - 26f, 28f, "", 17f, Sheet.Muted, TextAlignmentOptions.Right);
                sheet.Bind(() => far.text = $"{Vector3.Distance(spot.Position, player.Position):0} m");
            }

            if (spot.Note.Length > 0)
            {
                sheet.Text(x + 14f, y + 27f, ListWidth - 26f, 22f, spot.Note, 14f, Sheet.Muted);
            }

            y += height + 5f;
        }

        y += 12f;
    }

    private static TextMeshProUGUI Label(Sheet sheet, string text, float x, ref float y, Action click)
    {
        sheet.Button(x, y, ListWidth, 40f, Sheet.Line, click);
        var label = sheet.Text(x, y, ListWidth, 40f, text, 17f, Sheet.Ink, TextAlignmentOptions.Center);
        y += 46f;
        return label;
    }

    private static Color ColorOf(MapSpot spot) => spot.Icon switch
    {
        MapIcon.Trader => TraderColor,
        MapIcon.Passage => spot.Open ? Color.white : Sheet.Ink,
        _ => spot.Open ? OpenColor : ClosedColor,
    };

    private void Mark(Sheet sheet, Func<Vector3?> where, MapIcon? icon, string name, Color color, float size)
    {
        var picture = icon is { } shape ? Symbol(sheet, shape, color, shape == MapIcon.Mate ? 24f : 32f) : null;
        // On a dark plate, readable over any ground
        var plate = sheet.Box(0f, 0f, 260f, size + 7f, new Color(0.05f, 0.05f, 0.045f, icon == null ? 0.62f : 0.86f)).rectTransform;
        var outside = sheet.Into;
        sheet.Into = plate;
        var label = sheet.Text(0f, 0f, 260f, size + 7f, name, size, color, TextAlignmentOptions.Center);
        sheet.Into = outside;
        label.fontStyle = FontStyles.Bold;
        var width = Math.Min(260f, label.preferredWidth + 12f);
        plate.sizeDelta = new Vector2(width, size + 7f);
        label.rectTransform.sizeDelta = plate.sizeDelta;
        _markers.Add(new Marker(where, picture, plate, width, size + 7f));
    }

    private static RectTransform Symbol(Sheet sheet, MapIcon icon, Color color, float size)
    {
        var picture = sheet.Picture(0f, 0f, size, size, Icon(icon));
        picture.color = color;
        picture.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        return picture.rectTransform;
    }
}

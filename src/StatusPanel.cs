// The list of a Mercator's Hammerheads on its pilot's screen: each one's number and class, what it is doing, its weapons, its fuel
// and how far off it is; those being rearmed with the seconds left, and the class they get; under that what is aboard. It is part of the game's own HUD (gone when that is: in the outside
// views), at the upper right, where the game shows nothing. Over the open map, where that HUD is off, a shorter one stands beside the map, on the canvas of the orders' wheel. Since 0.35 that HUD is made of lines of light that hang in front of the pilot: there the list is one of them, written
// like the speed and the height beside it, in the colours of the game's theme. The old one, a flat picture, is still in the game, though nothing switches it on: there it is as that is, in its colour, on a dark plate.
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal sealed class StatusPanel : MonoBehaviour
    {
        private static StatusPanel? _panel;
        private Flight _flight = null!;
        private Deck? _deck;
        private TMP_Text _text = null!;
        /// <summary>The dark plate behind it, on the old HUD only.</summary>
        private RectTransform? _back;
        /// <summary>It hangs in the new HUD.</summary>
        private bool _light;
        /// <summary>It stands beside the open map.</summary>
        private bool _map;
        private string _warn = OldWarn;
        private float _next, _wide;
        private readonly StringBuilder _line = new StringBuilder(600);
        internal static string Shown => _panel != null && _panel.gameObject.activeInHierarchy ? _panel._shown : "";
        private string _shown = "";

        /// <summary>For a film: how much larger it is, and where its middle is (-1 to 1, from the middle of the screen); and as quick as the film.</summary>
        internal static (float large, Vector2 at)? Close;

        /// <summary>For the self-test: how it is drawn.</summary>
        internal static string Drawn => _panel == null ? "not there" : $"{(_panel._light ? "in the new HUD" : _panel._map ? "beside the map" : "on the old one")}, {_panel._text.font.name}, {_panel._text.fontSize:0.0}, #{ColorUtility.ToHtmlStringRGBA(_panel._text.color)}, at {_panel.transform.localPosition:0.0}, {_panel._text.preferredWidth:0.0} x {_panel._text.preferredHeight:0.0}";

        internal static void Show(Flight flight)
        {
            if (!Plugin.Status.Value) { if (_panel != null) Destroy(_panel.gameObject); return; }
            bool map = DynamicMap.mapMaximized, light = !map && New;
            if (_panel != null && (_panel._light != light || _panel._map != map)) { Destroy(_panel.gameObject); _panel = null; }       // (switched over)
            if (_panel == null)
            {
                if (SceneSingleton<FlightHud>.i == null || SceneSingleton<RadialMenuMain>.i == null) return;
                if (light) Hang(); else if (!map) Make(SceneSingleton<FlightHud>.i.transform); else if (Wheel.Canvas_ is Transform wheel) Make(wheel); else return;
                if (_panel == null) return;
                _panel._map = map;
            }
            if (_panel!._flight == flight) return;
            (_panel._flight, _panel._deck, _panel._next) = (flight, flight.GetComponent<Deck>(), 0f);
        }

        // (a game without the new HUD hasn't these classes: then nothing but the old one is asked for)
        private static bool _never;
        private static bool New { get { if (_never) return false; try { return Now(); } catch (TypeLoadException) { _never = true; return false; } } }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Now() => SceneSingleton<HUDModeManager>.i != null && SceneSingleton<HUDModeManager>.i.IsPhysical3D && SceneSingleton<PhysicalHUDRoot>.i != null && SceneSingleton<PhysicalHUDRoot>.i.HMDCenterController != null;

        /// <summary>
        /// In the new HUD, on the part of it that goes with the pilot's head. Made from one of the game's own readouts there, the heading, so that it has all that makes them
        /// look as they do: the typeface, the sharp lines and the glow, and the colour, also when the player picks another theme.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hang()
        {
            var visor = SceneSingleton<PhysicalHUDRoot>.i.HMDCenterController;
            if (!(AccessTools.Field(typeof(PhysicalHMDCenter), "bearingReadout")?.GetValue(visor) is TextMeshPro like)) { _never = true; return; }
            var go = Instantiate(like.gameObject, visor.transform, false);
            go.name = "Hammerhead status";
            foreach (Transform c in go.transform) Destroy(c.gameObject);
            (go.transform.localRotation, go.transform.localScale) = (Quaternion.identity, Vector3.one);
            var text = go.GetComponent<TextMeshPro>();
            text.text = "";
            (text.richText, text.alignment, text.overflowMode, text.textWrappingMode, text.enableAutoSizing, text.margin, text.enabled) = (true, TextAlignmentOptions.TopLeft, TextOverflowModes.Overflow, TextWrappingModes.NoWrap, false, Vector4.zero, true);
            (text.rectTransform.pivot, text.rectTransform.sizeDelta) = (new Vector2(0f, 1f), new Vector2(120f, 40f));
            go.SetActive(true);
            _panel = go.AddComponent<StatusPanel>();
            (_panel._text, _panel._light) = (text, true);
        }

        /// <summary>At the upper right of the screen, whatever shape that has; as large as the player wants the HUD's texts.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private void Place()
        {
            var root = SceneSingleton<PhysicalHUDRoot>.i;
            if (root == null) return;
            float half = root.CollimatedHalfHeight, dot = half / 540f;           // (so far from the middle of the screen to its upper edge; a dot of a screen 1080 high)
            _text.fontSize = Letters * PhysicalHUDScaling.TextFactor * (Close?.large ?? 1f);
            _warn = $"<color=#{ColorUtility.ToHtmlStringRGB(ThemeManager.Active != null && ThemeManager.Active.ColorTheme != null ? ThemeManager.Active.ColorTheme.Warning : new Color(1f, 0.7f, 0.24f))}>";
            _wide = _text.preferredWidth;
            transform.localPosition = new Vector3(half * Screen.width / Mathf.Max(Screen.height, 1) - 28f * dot - _wide, half - 62f * dot, 0f);
            if (Close is (float, Vector2) film) transform.localPosition = new Vector3(half * Screen.width / Mathf.Max(Screen.height, 1) * film.at.x - _wide / 2f, half * film.at.y + _text.preferredHeight / 2f, 0f);
        }
        private const float Letters = 14.5f;

        private static void Make(Transform canvas)
        {
            var go = new GameObject("Hammerhead status", typeof(RectTransform)) { layer = canvas.gameObject.layer };
            var at = (RectTransform)go.transform;
            at.SetParent(canvas, false);
            at.SetSiblingIndex(0);
            (at.anchorMin, at.anchorMax, at.pivot, at.anchoredPosition) = (Vector2.one, Vector2.one, Vector2.one, new Vector2(-18f, -56f));
            var back = go.AddComponent<Image>();
            (back.color, back.raycastTarget) = (new Color(0.02f, 0.045f, 0.07f, 0.5f), false);
            var words = new GameObject("Text", typeof(RectTransform)) { layer = go.layer };
            words.transform.SetParent(at, false);
            var text = words.AddComponent<TextMeshProUGUI>();
            var like = SceneSingleton<RadialMenuMain>.i.GetComponentInChildren<TMP_Text>(true);
            if (like != null) text.font = like.font;
            (text.raycastTarget, text.richText, text.alignment, text.overflowMode) = (false, true, TextAlignmentOptions.TopLeft, TextOverflowModes.Overflow);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            var place = text.rectTransform;
            (place.anchorMin, place.anchorMax, place.pivot, place.anchoredPosition, place.sizeDelta) = (new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(10f, -7f), new Vector2(600f, 30f));
            _panel = go.AddComponent<StatusPanel>();
            (_panel._text, _panel._back) = (text, at);
        }

        private void Update()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            if (_flight == null || _flight.Mother == null || hud == null || hud.aircraft != _flight.Mother) { Destroy(gameObject); return; }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + (Close == null ? 0.2f : 0.03f);
            if (!_light)
            {
                _text.fontSize = _map ? 12.5f : Mathf.Clamp(PlayerSettings.overlayTextSize * 0.85f, 12f, 30f);
                _text.color = new Color(PlayerSettings.hudColorR / 255f, PlayerSettings.hudColorG / 255f, PlayerSettings.hudColorB / 255f, 1f);
            }
            Write();
            string now = _line.ToString();
            if (now != _shown) _text.text = _shown = now;
            if (_light) Place();
            else if (_back != null) _back.sizeDelta = new Vector2(_text.preferredWidth + 20f, _text.preferredHeight + 14f);
        }

        private const string Dim = "<alpha=#90>", Full = "<alpha=#FF>", OldWarn = "<color=#FFB43C>", Same = "</color>";
        private string Warn => _warn;

        private void Write()
        {
            _line.Clear();
            int stock = _deck != null ? _deck.Supplies : 0;
            string score = _flight.Score > 0 ? $"KILLS {_flight.Score}" : "";
            _line.Append("HAMMERHEADS").Append(score.PadLeft(_map ? 14 : 16)).Append(' ', _map ? 9 : 18).Append(stock == 0 ? Warn : "").Append($"RELOADS {stock,2}").Append(stock == 0 ? Same : "");
            bool some = _flight.Pick != 0;
            var work = _flight.InWork.OrderBy(w => w.number).ToList();
            if (_deck != null) work = work.Concat(_deck.OnTheWay).OrderBy(w => w.number).ToList();
            void Aboard((int number, string kind, string next, float left, bool again) w)
            {
                bool picked = some && _flight.Picked(w.number, w.kind);
                _line.Append('\n').Append(some && !picked ? Dim : Full).Append(picked ? '>' : ' ').Append(w.number).Append(w.again && !_deck!.Once(w.number) ? '*' : ' ').Append(Fit(Hammerheads.ShortName(w.kind), 12)).Append(' ');
                _line.Append(Fit(w.left > 0f ? $"REARMING {Mathf.CeilToInt(w.left)}S" : _deck!.IsQueued(w.number) ? "TO BE LAUNCHED" : "GOES OUT AGAIN", Wide)).Append(' ').Append(w.next != "" ? "> " + Hammerheads.ShortName(w.next) : "");
                if (_flight.KillsOf(w.number) > 0) _line.Append(' ', Mathf.Max(1, 21 - (w.next != "" ? 2 + Hammerheads.ShortName(w.next).Length : 0))).Append(Kills(_flight.KillsOf(w.number)));
            }
            // shot down a moment ago: its row stays for a while
            _flight.Fallen.RemoveAll(o => Time.timeSinceLevelLoad > o.until || Time.timeSinceLevelLoad < o.until - 60f);
            var fallen = _flight.Fallen.OrderBy(o => o.number).ToList();
            void Gone((int number, string name, float until) o) => _line.Append('\n').Append(Full).Append(Warn).Append(' ').Append(o.number).Append(' ').Append(Fit(o.name, 12)).Append(" LOST").Append(Same);
            foreach (var d in _flight.Out.OrderBy(o => o.Number))
            {
                while (work.Count > 0 && work[0].number < d.Number) { Aboard(work[0]); work.RemoveAt(0); }
                while (fallen.Count > 0 && fallen[0].number < d.Number) { Gone(fallen[0]); fallen.RemoveAt(0); }
                if (d.Craft == null) continue;
                float far = Vector3.Distance(d.Craft.transform.position, _flight.Mother.transform.position);
                string doing = d.Now switch
                {
                    Doing.Launching => "LAUNCHING",
                    Doing.Attacking => "ATK " + (d.After != null ? Brief(Hammerheads.Called(d.After)) : ""),
                    Doing.Hunting => "HUNTING",
                    Doing.Escorting => far < 900f ? "ESCORTING" : "JOINING YOU",
                    Doing.Holding => "HOLDING",
                    Doing.Returning => d.Next != "" ? "HOME>" + Hammerheads.ShortName(d.Next) : "COMING HOME",
                    Doing.Approach => "ON APPROACH",
                    Doing.Waiting => "WAITING FOR YOU",
                    Doing.Patrolling => d.Kind == Hammerheads.Scout ? "SCOUTING" : d.Kind == Hammerheads.Decoy ? "OUT IN FRONT" : "HUNTING",
                    Doing.Searching => "SEARCHING",
                    Doing.StandingBy => far < 900f ? "READY FOR ORDERS" : "JOINING YOU",
                    _ => "LANDING AT BASE",
                };
                bool empty = d.Arms.Length > 0 && d.Arms.All(c => c == '0' || c == '+'), thirsty = d.Fuel < 0.25f;
                _line.Append('\n').Append(some && !_flight.Picked(d) ? Dim : Full);
                _line.Append(some && _flight.Picked(d) ? '>' : ' ').Append(d.Number).Append(d.Again ? '*' : ' ').Append(Fit(d.Name, 12)).Append(' ').Append(Fit(doing.ToUpperInvariant(), Wide)).Append(' ');
                _line.Append(empty ? Warn : "").Append($"{d.Arms,6}").Append(empty ? Same : "").Append(' ');
                _line.Append(thirsty ? Warn : "").Append($"{Mathf.RoundToInt(d.Fuel * 100f),3}%").Append(thirsty ? Same : "");
                if (_map) continue;                                             // (how far off it is, one sees there)
                _line.Append(' ').Append(Off(far));
                if (d.Kills > 0) _line.Append("  ").Append(Kills(d.Kills));
            }
            foreach (var w in work) Aboard(w);
            foreach (var o in fallen) Gone(o);
            if (_deck == null) return;
            int ready = _deck.Bays.Count(b => b.Usable && b.Loaded), held = _deck.Hold.Count(h => h.ReadyAt <= Time.timeSinceLevelLoad), spent = _deck.Bays.Count(b => b.Loading && float.IsInfinity(b.ReadyAt)) + _deck.Hold.Count(h => float.IsInfinity(h.ReadyAt));
            _line.Append('\n').Append(Dim).Append(" ABOARD: ").Append(ready).Append(" READY");
            if (held > 0) _line.Append(", ").Append(held).Append(" IN HOLD");
            if (spent > 0) _line.Append(", ").Append(spent).Append(" EMPTY");
            if (_flight.Out.Any(d => d.Again) || _flight.InWork.Concat(_deck.OnTheWay).Any(w => w.again && !_deck.Once(w.number))) _line.Append("   * NON-STOP");
            // why nobody comes aboard, or is launched
            if (_deck.Hint is string hint && hint != "") _line.Append('\n').Append(Full).Append(Warn).Append(' ').Append(hint).Append(Same);
        }

        private const int Wide = 20;                                            // letters for what it is doing
        private static string Kills(int n) => $"{n} KILL{(n == 1 ? "" : "S")}";
        /// <summary>In the units the player has chosen.</summary>
        private static string Off(float metres)
        {
            bool metric = PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric;
            float far = metres / (metric ? 1000f : 1852f);
            return $"{(far < 9.95f ? far.ToString("0.0") : far.ToString("0")),4}{(metric ? "km" : "nm")}";
        }
        /// <summary>A target's name in sixteen letters, so that two that differ only at the end can still be told apart.</summary>
        private static string Brief(string name)
        {
            const int n = Wide - 4;
            if (name.Length <= n) return name;
            foreach (var (longer, shorter) in new[] { (" Class", ""), ("Launcher", "LCHR"), ("Tractor", "TRAC"), ("Vehicle", "VEH"), ("Defense", "DEF"), ("Defence", "DEF"), ("Command", "CMD"), ("Station", "STN"), ("Destroyer", "DD"), ("Corvette", "CORV"), ("Frigate", "FF"), ("Carrier", "CV") })
            {
                name = name.Replace(longer, shorter);
                if (name.Length <= n) return name;
            }
            var words = name.Split(' ');
            string last = words[words.Length - 1];
            return words.Length > 1 && last.Length < n - 3 ? name.Substring(0, n - 1 - last.Length).TrimEnd() + " " + last : name;
        }

        private static string Fit(string s, int n) => s.Length > n ? s.Substring(0, n) : s.PadRight(n);

        private void OnDestroy() { if (_panel == this) _panel = null; }
    }
}

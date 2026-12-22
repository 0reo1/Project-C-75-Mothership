// The list of a Mercator's Hammerheads on its pilot's screen: each one's number and class, what it is doing, its weapons, its fuel
// and how far off it is; under that what is aboard. It is part of the game's own HUD canvas (gone when that is: in the outside
// views, behind the map), in its typeface, colour and text size, at the upper right, where the game shows nothing.
using System.Linq;
using System.Text;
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
        private TextMeshProUGUI _text = null!;
        private RectTransform _back = null!;
        private float _next;
        private readonly StringBuilder _line = new StringBuilder(600);
        internal static string Shown => _panel != null && _panel.gameObject.activeInHierarchy ? _panel._shown : "";
        private string _shown = "";

        internal static void Show(Flight flight)
        {
            if (!Plugin.Status.Value) { if (_panel != null) Destroy(_panel.gameObject); return; }
            if (_panel == null)
            {
                if (SceneSingleton<FlightHud>.i == null || SceneSingleton<RadialMenuMain>.i == null) return;
                Make(SceneSingleton<FlightHud>.i.transform);
            }
            if (_panel!._flight == flight) return;
            (_panel._flight, _panel._deck, _panel._next) = (flight, flight.GetComponent<Deck>(), 0f);
        }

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
            _next = Time.unscaledTime + 0.2f;
            _text.fontSize = Mathf.Clamp(PlayerSettings.overlayTextSize * 0.85f, 12f, 30f);
            _text.color = new Color(PlayerSettings.hudColorR / 255f, PlayerSettings.hudColorG / 255f, PlayerSettings.hudColorB / 255f, 1f);
            Write();
            string now = _line.ToString();
            if (now == _shown) return;
            _text.text = _shown = now;
            _back.sizeDelta = new Vector2(_text.preferredWidth + 20f, _text.preferredHeight + 14f);
        }

        private const string Dim = "<alpha=#90>", Full = "<alpha=#FF>", Warn = "<color=#FFB43C>", Same = "</color>";

        private void Write()
        {
            _line.Clear();
            int stock = _deck != null ? _deck.Supplies : 0;
            _line.Append("HAMMERHEADS").Append(' ', 31).Append(stock == 0 ? Warn : "").Append($"RELOADS {stock,2}").Append(stock == 0 ? Same : "");
            bool some = _flight.Pick != 0;
            foreach (var d in _flight.Out.OrderBy(o => o.Number))
            {
                if (d.Craft == null) continue;
                float far = Vector3.Distance(d.Craft.transform.position, _flight.Mother.transform.position);
                string doing = d.Now switch
                {
                    Doing.Launching => "LAUNCHING",
                    Doing.Attacking => "ATTACK " + (d.After != null ? Hammerheads.Called(d.After) : ""),
                    Doing.Hunting => "HUNTING",
                    Doing.Escorting => far < 900f ? "ESCORTING" : "JOINING YOU",
                    Doing.Holding => "HOLDING",
                    Doing.Returning => "COMING HOME",
                    Doing.Approach => "ON APPROACH",
                    Doing.Waiting => "WAITING FOR YOU",
                    Doing.Patrolling => "HUNTING",
                    Doing.Searching => "SEARCHING",
                    Doing.StandingBy => far < 900f ? "READY FOR ORDERS" : "JOINING YOU",
                    _ => "LANDING AT BASE",
                };
                bool empty = d.Arms.Length > 0 && d.Arms.All(c => c == '0' || c == '+'), thirsty = d.Fuel < 0.25f;
                _line.Append('\n').Append(some && !_flight.Picked(d) ? Dim : Full);
                _line.Append(some && _flight.Picked(d) ? '>' : ' ').Append(d.Number).Append(' ').Append(Fit(d.Name, 12)).Append(' ').Append(Fit(doing.ToUpperInvariant(), 17)).Append(' ');
                _line.Append(empty ? Warn : "").Append($"{d.Arms,6}").Append(empty ? Same : "").Append(' ');
                _line.Append(thirsty ? Warn : "").Append($"{Mathf.RoundToInt(d.Fuel * 100f),3}%").Append(thirsty ? Same : "").Append(' ').Append($"{(far < 9950f ? (far / 1000f).ToString("0.0") : (far / 1000f).ToString("0")),4}km");
            }
            if (_deck == null) return;
            int ready = _deck.Bays.Count(b => b.Usable && b.Loaded), held = _deck.Hold.Count, spent = _deck.Bays.Count(b => b.Loading && float.IsInfinity(b.ReadyAt));
            var busy = _deck.Bays.Where(b => b.Loading && !float.IsInfinity(b.ReadyAt)).ToList();
            _line.Append('\n').Append(Dim).Append(" ABOARD: ").Append(ready).Append(" READY");
            if (busy.Count > 0) _line.Append(", ").Append(busy.Count).Append(" REARMING ").Append(Mathf.Max(0, Mathf.CeilToInt(busy.Min(b => b.ReadyAt) - Time.timeSinceLevelLoad))).Append('s');
            if (held > 0) _line.Append(", ").Append(held).Append(" IN HOLD");
            if (spent > 0) _line.Append(", ").Append(spent).Append(" EMPTY");
            // why nobody comes aboard
            if (_flight.Out.Any(d => d.Now == Doing.Waiting || d.Now == Doing.Approach || (d.Now == Doing.Returning && d.Craft != null && Vector3.Distance(d.Craft.transform.position, _flight.Mother.transform.position) < 2500f)) && Deck.NotNow(_flight.Mother) is string not && not != "")
                _line.Append('\n').Append(Full).Append(Warn).Append(" TO TAKE THEM ABOARD ").Append(not).Append(Same);
        }

        private static string Fit(string s, int n) => s.Length > n ? s.Substring(0, n) : s.PadRight(n);

        private void OnDestroy() { if (_panel == this) _panel = null; }
    }
}

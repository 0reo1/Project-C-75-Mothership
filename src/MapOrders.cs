// A Mercator's drones on the game's map, while it is open: beside each one's icon its number and class, a line to what it is after or to
// where it holds, and the circle it flies there. A click on a drone (or the game's own button for it on a gamepad) picks it for the next
// order; one more, one more. With the wheel open over the map, "hold here" is "hold there" and "hunt freely" is "hunt there": where the
// cursor was when it was opened, and that is shown too.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal sealed class MapOrders : MonoBehaviour
    {
        private sealed class Mark { public GameObject Root = null!; public TextMeshProUGUI Text = null!; public Image Line = null!; public Circle Ring = null!; }
        private readonly Dictionary<int, Mark> _marks = new Dictionary<int, Mark>();
        private GameObject? _layer;
        private float _again; private int _pick;
        private Circle? _spot;
        private static Sprite? _plain;
        internal static string Shown = "";                                      // for the tests

        /// <summary>The self-test points at a place on the map.</summary>
        internal static GlobalPosition? TestSpot;

        private static DynamicMap? Map() { var m = SceneSingleton<DynamicMap>.i; return m != null && DynamicMap.mapMaximized ? m : null; }

        /// <summary>Where the cursor is on the open map; nothing if there is no map, or it isn't on it.</summary>
        internal static GlobalPosition? Spot()
        {
            if (!(Map() is DynamicMap map)) return null;
            if (TestSpot != null) return TestSpot;
            return Cursor.visible && Application.isFocused && map.TryGetCursorCoordinates(out var at) ? at : (GlobalPosition?)null;
        }

        private void LateUpdate()
        {
            var map = Map();
            var flight = map != null && GameManager.GetLocalAircraft(out var a) && a != null && !a.disabled ? Flight.Of(a) : null;
            if (map == null || flight == null) { if (_layer != null && _layer.activeSelf) _layer.SetActive(false); Shown = ""; return; }
            if (_layer == null) Lay(map);
            // (as often as the game moves its own icons; at once when the map opens, or somebody is picked, or the wheel is there)
            bool now = !_layer!.activeSelf || flight.Picks_ != _pick || Wheel.Where != null;
            if (!now && Time.unscaledTime < _again && Time.unscaledTime > _again - 1f) return;
            (_again, _pick) = (Time.unscaledTime + 0.08f, flight.Picks_);
            if (!_layer.activeSelf) _layer.SetActive(true);
            flight.KeepPick();
            float factor = map.mapDisplayFactor, small = 1f / Mathf.Max(0.01f, map.mapImage.transform.localScale.x);
            Vector2 On(GlobalPosition p) => new Vector2(p.x, p.z) * factor;
            var here = new HashSet<int>();
            var said = new List<string>();
            var labels = new List<Vector2>();                                    // where the others' names are: those of a flock go one under the other
            foreach (var d in flight.Out.OrderBy(o => o.Number))
            {
                if (d.Craft == null || d.Number <= 0) continue;
                here.Add(d.Number);
                if (!_marks.TryGetValue(d.Number, out var m) || m.Root == null) _marks[d.Number] = m = Make(map, d.Number);
                bool picked = flight.Pick != 0 && flight.Picked(d);
                var at = On(d.Craft.GlobalPosition());
                var color = picked ? Color.white : new Color(0.55f, 1f, 0.6f, 0.95f);
                m.Text.text = $"{(picked ? ">" : "")}{d.Number}{(d.Again ? "*" : "")} {d.Name}";
                m.Text.color = color;
                var beside = at + new Vector2(9f, 0f) * small;
                for (int tries = 0; tries < 12 && labels.Any(l => Mathf.Abs(l.x - beside.x) < 95f * small && Mathf.Abs(l.y - beside.y) < 12.5f * small); tries++) beside.y = labels.Where(l => Mathf.Abs(l.x - beside.x) < 95f * small).Min(l => l.y) - 13f * small;
                labels.Add(beside);
                m.Text.rectTransform.localPosition = beside;
                m.Text.rectTransform.localScale = Vector3.one * small;
                GlobalPosition? to = d.After != null && flight.Mother.NetworkHQ.TryGetKnownPosition(d.After, out var known) ? known : d.Standing == Order.Hold || d.Area ? d.Point : (GlobalPosition?)null;
                Draw(m.Line, at, to is GlobalPosition t ? On(t) : at, 1.4f * small, new Color(color.r, color.g, color.b, 0.45f));
                bool holds = d.Standing == Order.Hold || (d.Standing == Order.Hunt && d.Area);
                m.Ring.enabled = holds;
                if (holds) m.Ring.Show(On(d.Point), (d.Area ? Flight.AreaSize : EscortPilot.Radius) * factor, 1.6f * small, new Color(color.r, color.g, color.b, 0.6f));
                said.Add($"{m.Text.text}{(holds ? $" round {d.Point.x / 1000f:0.0},{d.Point.z / 1000f:0.0}" : "")}");
            }
            foreach (int n in _marks.Keys.Where(n => !here.Contains(n)).ToList()) { if (_marks[n].Root != null) Destroy(_marks[n].Root); _marks.Remove(n); }
            var spot = Wheel.Where;
            _spot!.enabled = spot != null;
            if (spot is GlobalPosition s) _spot.Show(On(s), Mathf.Max(EscortPilot.Radius * factor, 8f * small), 2f * small, new Color(1f, 1f, 1f, 0.9f));
            Shown = string.Join("; ", said);
        }

        private void Lay(DynamicMap map)
        {
            _marks.Clear();
            _layer = new GameObject("Hammerheads", typeof(RectTransform)) { layer = map.iconLayer.layer };
            _layer.transform.SetParent(map.iconLayer.transform, false);
            _spot = Circle.Make(_layer.transform);
        }

        private Mark Make(DynamicMap map, int number)
        {
            var m = new Mark { Root = new GameObject($"Hammerhead {number}", typeof(RectTransform)) { layer = _layer!.layer } };
            m.Root.transform.SetParent(_layer.transform, false);
            m.Line = Picture(m.Root.transform, Plain());
            m.Ring = Circle.Make(m.Root.transform);
            var words = new GameObject("Text", typeof(RectTransform)) { layer = _layer.layer };
            words.transform.SetParent(m.Root.transform, false);
            m.Text = words.AddComponent<TextMeshProUGUI>();
            var like = SceneSingleton<RadialMenuMain>.i != null ? SceneSingleton<RadialMenuMain>.i.GetComponentInChildren<TMP_Text>(true) : null;
            if (like != null) m.Text.font = like.font;
            (m.Text.fontSize, m.Text.raycastTarget, m.Text.alignment, m.Text.textWrappingMode, m.Text.overflowMode) = (13f, false, TextAlignmentOptions.Left, TextWrappingModes.NoWrap, TextOverflowModes.Overflow);
            (m.Text.rectTransform.pivot, m.Text.rectTransform.sizeDelta) = (new Vector2(0f, 0.5f), new Vector2(200f, 18f));
            return m;
        }

        private static Image Picture(Transform on, Sprite sprite)
        {
            var i = new GameObject("Picture", typeof(RectTransform)) { layer = on.gameObject.layer }.AddComponent<Image>();
            i.transform.SetParent(on, false);
            (i.sprite, i.raycastTarget) = (sprite, false);
            return i;
        }

        private static void Draw(Image i, Vector2 from, Vector2 to, float width, Color color)
        {
            var way = to - from;
            i.enabled = way.magnitude > width * 4f;
            if (!i.enabled) return;
            (i.rectTransform.localPosition, i.rectTransform.sizeDelta, i.color) = ((from + to) / 2f, new Vector2(way.magnitude, width), color);
            i.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
        }

        private static Sprite Plain()
        {
            if (_plain != null) return _plain;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels32(Enumerable.Repeat(new Color32(255, 255, 255, 255), 4).ToArray());
            t.Apply();
            return _plain = Sprite.Create(t, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
        }
    }

    /// <summary>A thin circle on the map with a dot in its middle, its line as wide as it is told, however large it is.</summary>
    internal sealed class Circle : MaskableGraphic
    {
        private const int Parts = 96;
        private float _radius, _wide;

        internal static Circle Make(Transform on)
        {
            var c = new GameObject("Circle", typeof(RectTransform)) { layer = on.gameObject.layer }.AddComponent<Circle>();
            c.transform.SetParent(on, false);
            c.raycastTarget = false;
            return c;
        }

        internal void Show(Vector2 at, float radius, float wide, Color of)
        {
            rectTransform.localPosition = at;
            if (color != of) color = of;
            if (Mathf.Approximately(radius, _radius) && Mathf.Approximately(wide, _wide)) return;
            (_radius, _wide) = (radius, wide);
            rectTransform.sizeDelta = Vector2.one * (radius * 2f + wide);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_radius <= 0f) return;
            Band(mesh, _radius - _wide / 2f, _radius + _wide / 2f, Parts);
            Band(mesh, 0f, _wide * 1.6f, 12);
        }

        private void Band(VertexHelper mesh, float inner, float outer, int parts)
        {
            int first = mesh.currentVertCount;
            for (int k = 0; k <= parts; k++)
            {
                float a = 2f * Mathf.PI * k / parts;
                var to = new Vector3(Mathf.Cos(a), Mathf.Sin(a));
                mesh.AddVert(to * inner, color, Vector2.zero);
                mesh.AddVert(to * outer, color, Vector2.zero);
                if (k == 0) continue;
                int n = first + k * 2;
                mesh.AddTriangle(n - 2, n - 1, n + 1);
                mesh.AddTriangle(n - 2, n + 1, n);
            }
        }
    }

    /// <summary>A click on one of its drones on the map picks it, instead of making it a target.</summary>
    [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
    internal static class MapClickPatch
    {
        private static bool Prefix(UnitMapIcon __instance)
        {
            if (!DynamicMap.mapMaximized || !(__instance.unit is Aircraft craft) || !GameManager.GetLocalAircraft(out var mine) || mine == null || !(Flight.Of(mine) is Flight flight)) return true;
            var d = flight.Out.FirstOrDefault(o => o.Craft == craft);
            if (d == null) return true;
            flight.Toggle(d.Number);
            return false;
        }
    }

    /// <summary>
    /// The same with a gamepad: its button takes the icon nearest to the cursor, which stays in the middle while the map moves under it. The
    /// game leaves out what the player's target filters leave out, and one's own side may be among that: not one's own drones.
    /// </summary>
    [HarmonyPatch(typeof(DynamicMap), "SelectFromMap")]
    internal static class MapButtonPatch
    {
        /// <summary>The self-test's cursor (pixels).</summary>
        internal static Vector3? TestCursor;
        private const float Near = 100f;                                        // pixels, as in the game

        private static bool Prefix(DynamicMap __instance)
        {
            if (!DynamicMap.mapMaximized || !GameManager.GetLocalAircraft(out var mine) || mine == null || !(Flight.Of(mine) is Flight flight)) return true;
            Vector3 cursor = TestCursor ?? Input.mousePosition;
            Drone? drone = null;
            float least = Near * Near;
            foreach (var d in flight.Out)
                if (d.Craft != null && __instance.TryGetIcon(d.Craft, out var icon) && icon != null && icon.gameObject.activeSelf && FastMath.SquareDistance(cursor, icon.transform.position) is float far && far < least) (least, drone) = (far, d);
            if (drone == null) return true;
            foreach (var other in __instance.mapIcons)
                if (other is UnitMapIcon u && u != null && u.unit != null && u.unit != mine && u.iconImage.raycastTarget && flight.Out.All(d => d.Craft != u.unit) && !SceneSingleton<TargetListSelector>.i.CheckExclusions(u.unit) && FastMath.SquareDistance(cursor, u.transform.position) < least) return true;
            flight.Toggle(drone.Number);
            return false;
        }
    }
}

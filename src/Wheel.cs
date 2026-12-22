// The wheel of orders. In a Mercator with Hammerheads the game's own radial menu has one entry more, "Hammerheads": resting on it
// opens this wheel, with an order in each of six sectors; let go on one to give it. On a keyboard, where the game has no key for its
// menu by default, holding a key of ours opens it straight away: choose with the mouse, or with 1 to 6.
//
// It has to answer whatever a player does:
//   * in every view. The game switches its HUD off in the outside views and behind the map, and its menu with it; this has a canvas of
//     its own, and there the menu's button opens it directly;
//   * with a stick, a hat, buttons or a mouse, as set for the game's menu. A stick need not come back to the middle first, and what it
//     pointed at stays chosen for a moment when it is let go: thumb and button never come off in the same instant;
//   * tapped instead of held. Then it stays open: the next tap gives the order, or a flick of the stick there and back.
// It is drawn with the menu's own parts and in its place.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal sealed class Wheel : MonoBehaviour
    {
        private enum How { Key, Pad }
        private const int Choose = 5;
        private const float Rest = 0.3f, Turn = 0.8f;                           // seconds on the entry until the wheel opens; on "choose" for each further one
        private const float Tap = 0.5f, Linger = 1.2f, Flick = 0.08f, Idle = 5f;       // held for less, it was tapped; ..; a tapped one goes away after so long without a move
        private static readonly (string name, Order order)[] Orders = { ("Attack my target", Order.Attack), ("Escort me", Order.Escort), ("Hold here", Order.Hold), ("Come home", Order.Home), ("Hunt freely", Order.Hunt) };

        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuMain.RadialMenuType> State = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuMain.RadialMenuType>("currentState");
        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuAction> Selected = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuAction>("selectedAction");
        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuAction[]> Main = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuAction[]>("actionsMain");
        private static readonly AccessTools.FieldRef<RadialMenuMain, List<RadialMenuAction>> Shown = AccessTools.FieldRefAccess<RadialMenuMain, List<RadialMenuAction>>("allowedActionsMain");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> Whole = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("menuObject");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> Sector = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("sectorObject");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> Icon = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("actionPrefab");
        private static readonly AccessTools.FieldRef<RadialMenuMain, CanvasGroup> Group = AccessTools.FieldRefAccess<RadialMenuMain, CanvasGroup>("canvasGroup");
        private static readonly AccessTools.FieldRef<RadialMenuMain, TMPro.TMP_Text> Middle = AccessTools.FieldRefAccess<RadialMenuMain, TMPro.TMP_Text>("selectedActionText");

        /// <summary>What the game writes in the middle of its own menu for our entry. Nine letters fit there in one line at full size.</summary>
        internal const string Entry = "<size=80%>Hammerheads</size>";
        /// <summary>Who the next order is for: long names smaller, so that they stay in one line too.</summary>
        internal static string To(string who) => $"ORDERS TO\n<size={(who.Length > 13 ? 58 : who.Length > 9 ? 70 : 100)}%>{who}</size>";
        private static RadialMenuAction? _entry;
        private static readonly List<RadialMenuAction> Actions = new List<RadialMenuAction>();
        private static Wheel? _wheel;
        private static float _rested;

        // what is on the screen
        private RadialMenuMain? _of;
        private GameObject? _root;
        private CanvasGroup _group = null!;
        private Image _sign = null!;
        private RectTransform _ring = null!;
        private TMPro.TMP_Text _middle = null!, _said = null!;
        private readonly List<Text> _numbers = new List<Text>();
        // how it is being used
        private bool _open, _tapped, _turned, _keyWas, _stuck;
        private How _how;
        private int _at = -1;                                                   // the sector chosen
        private Vector2? _from;                                                 // where the stick pointed when it opened: at the entry it came from
        private Vector2 _pointer;                                               // the mouse, in wheels
        private float _openedAt, _moved, _pushed = -1f, _let = -1f, _chosenFor, _saidUntil;

        /// <summary>The self-test holds the key, and moves the mouse.</summary>
        internal static bool TestHold;
        internal static Vector2? TestPoint;
        internal static bool TestNoArrow;                                       // the real one is wherever it is
        internal static bool IsOpen => _wheel != null && _wheel._open;
        /// <summary>What stands in the middle: of this wheel, or of the game's menu.</summary>
        internal static string Text => TextOf?.text ?? "";
        internal static TMPro.TMP_Text? TextOf => IsOpen ? _wheel!._middle : Menu() is RadialMenuMain m ? Middle(m) : null;
        internal static string Said => _wheel != null && _wheel._root != null ? _wheel._said.text : "";

        private void Awake() => _wheel = this;

        private static RadialMenuMain? Menu()
        {
            var i = SceneSingleton<RadialMenuMain>.i;
            return i != null ? i : null;
        }

        private static Flight? Mine() => GameManager.GetLocalAircraft(out var a) && a != null && !a.disabled && Allowed(a) ? Flight.Of(a) : null;
        internal static bool Allowed(Aircraft aircraft) => aircraft != null && aircraft.TryGetComponent<Deck>(out var deck) && deck.Bays.Count > 0;
        internal static bool Ours(RadialMenuAction action) => action == _entry || Actions.Contains(action);

        // ---------- the game's menu ----------

        /// <summary>Our entry in the menu's list, before it lays out its sectors.</summary>
        internal static void AddEntry(RadialMenuMain menu)
        {
            Entries(menu);
            var list = Main(menu);
            if (_entry != null && !list.Contains(_entry)) Main(menu) = list.Append(_entry).ToArray();
        }

        private static void Entries(RadialMenuMain menu)
        {
            if (_entry != null) return;
            var like = Main(menu).FirstOrDefault(a => a != null && !a.Caution && a.GetActionType() == RadialMenuAction.ActionType.Engine) ?? Main(menu).First(a => a != null && !a.Caution);
            var px = Picture.Read("wheel.png", out int w, out int h);
            var sheet = Picture.Make("Hammerhead orders", px, w, h, linear: false);
            RadialMenuAction Like(string name, Sprite icon)
            {
                var a = Instantiate(like);
                (a.name, a.DisplayName, a.hideFlags) = ("Hammerheads: " + name, name, HideFlags.HideAndDontSave);
                AccessTools.Field(typeof(RadialMenuAction), "iconSprite").SetValue(a, icon);
                return a;
            }
            Actions.Clear();
            var names = Orders.Select(o => o.name).Append("Choose drones").ToList();
            for (int i = 0; i < names.Count; i++) Actions.Add(Like(names[i], Sprite.Create(sheet, new Rect(i * h, 0f, h, h), new Vector2(0.5f, 0.5f))));
            _entry = Like(Entry, Encyclopedia.Lookup.TryGetValue(Plugin.DroneKey, out var drone) && drone.mapIcon != null ? drone.mapIcon : Sprite.Create(sheet, new Rect(h, 0f, h, h), new Vector2(0.5f, 0.5f)));
        }

        /// <summary>While the wheel is open the game's menu stays shut: the same button and stick would work it too, and it has "Eject" on it.</summary>
        internal static bool Before(RadialMenuMain menu)
        {
            if (!IsOpen) return true;
            var group = Group(menu);
            group.alpha = Mathf.MoveTowards(group.alpha, 0f, 5f * Time.unscaledDeltaTime);
            if (group.alpha <= 0f && Whole(menu).activeSelf) Whole(menu).SetActive(false);
            return false;
        }

        /// <summary>After the menu's own update: rested on our entry, it makes way for the wheel.</summary>
        internal static void After(RadialMenuMain menu)
        {
            bool on = !IsOpen && _entry != null && State(menu) == RadialMenuMain.RadialMenuType.Main && Selected(menu) == _entry;
            _rested = on ? _rested + Time.unscaledDeltaTime : 0f;
            if (_rested <= Rest || _wheel == null || Mine() == null) return;
            _rested = 0f;
            _entry!.UnHover();
            menu.CloseMenu();
            _wheel.Open(menu, How.Pad, From(menu), tapped: false);
        }

        /// <summary>Let go on the entry before that: then it opens too, and stays.</summary>
        internal static void Trigger(RadialMenuAction action)
        {
            if (action == _entry && _wheel != null && !IsOpen && Menu() is RadialMenuMain menu && Mine() != null) _wheel.Open(menu, How.Pad, From(menu), tapped: true);
        }

        /// <summary>The way to our entry from the middle of the game's menu.</summary>
        private static Vector2 From(RadialMenuMain menu)
        {
            var all = Shown(menu);
            float angle = Mathf.Max(0, all.IndexOf(_entry!)) * 360f / Mathf.Max(1, all.Count) * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }

        // ---------- the picture ----------

        private void Lay(RadialMenuMain menu)
        {
            if (_root != null && _of == menu) return;
            if (_root != null) Destroy(_root);
            Entries(menu);
            _of = menu;
            _root = new GameObject("Hammerhead orders") { layer = menu.gameObject.layer };
            var canvas = _root.AddComponent<Canvas>();
            (canvas.renderMode, canvas.sortingOrder) = (RenderMode.ScreenSpaceOverlay, 4);      // over the HUD and the map, under the menus
            var scaler = _root.AddComponent<CanvasScaler>();
            (scaler.uiScaleMode, scaler.referenceResolution, scaler.matchWidthOrHeight) = (CanvasScaler.ScaleMode.ScaleWithScreenSize, new Vector2(1920f, 1080f), 1f);
            _ring = (RectTransform)new GameObject("Wheel", typeof(RectTransform)) { layer = _root.layer }.transform;
            _ring.SetParent(_root.transform, false);
            _ring.anchoredPosition = ((RectTransform)menu.transform).anchoredPosition;
            _group = _ring.gameObject.AddComponent<CanvasGroup>();
            (_group.alpha, _group.blocksRaycasts, _group.interactable) = (0f, false, false);
            var back = Whole(menu).transform.Find("background");
            if (back != null) Instantiate(back.gameObject, _ring, false);
            _numbers.Clear();
            float each = 360f / Actions.Count;
            for (int i = 0; i < Actions.Count; i++)
            {
                var sector = Instantiate(Sector(menu), _ring);
                var ring = sector.GetComponent<Image>();
                ring.fillAmount = each / 360f;
                sector.transform.localEulerAngles = new Vector3(0f, 0f, -(i - 0.5f) * each);
                var icon = Instantiate(Icon(menu), _ring);
                var number = icon.transform.Find("Text").GetComponent<Text>();
                Actions[i].Setup(ring, icon.GetComponent<Image>(), number);
                icon.transform.localPosition = 90f * new Vector3(Mathf.Sin(i * each * Mathf.Deg2Rad), Mathf.Cos(i * each * Mathf.Deg2Rad), 0f);
                number.text = (i + 1).ToString();
                number.rectTransform.anchoredPosition = new Vector2(31f, 17f);          // beside the icon, not on it
                _numbers.Add(number);
            }
            _middle = Instantiate(Middle(menu).gameObject, _ring, false).GetComponent<TMPro.TMP_Text>();
            _middle.gameObject.SetActive(true);
            // what came of an order, where the game's own messages can't be seen
            _sign = new GameObject("Said", typeof(RectTransform)) { layer = _root.layer }.AddComponent<Image>();
            _sign.transform.SetParent(_root.transform, false);
            (_sign.color, _sign.raycastTarget, _sign.rectTransform.anchoredPosition) = (new Color(0.02f, 0.045f, 0.07f, 0.72f), false, _ring.anchoredPosition + new Vector2(0f, -185f));      // readable before clouds too
            _said = Instantiate(Middle(menu).gameObject, _sign.transform, false).GetComponent<TMPro.TMP_Text>();
            _said.gameObject.SetActive(true);
            (_said.rectTransform.sizeDelta, _said.alignment, _said.text) = (new Vector2(560f, 90f), TMPro.TextAlignmentOptions.Center, "");
            _sign.gameObject.SetActive(false);
        }

        private void Fade()
        {
            if (_root == null) return;
            _group.alpha = Mathf.MoveTowards(_group.alpha, _open ? 1f : 0f, (_open ? 12f : 5f) * Time.unscaledDeltaTime);
            if (_ring.gameObject.activeSelf != (_group.alpha > 0f || _open)) _ring.gameObject.SetActive(_group.alpha > 0f || _open);
            if (_said.text != "" && Time.unscaledTime > _saidUntil) _said.text = "";
            if (_sign.gameObject.activeSelf != (_said.text != "")) _sign.gameObject.SetActive(_said.text != "");
        }

        // ---------- open and shut ----------

        private static bool Typing => UnityEngine.EventSystems.EventSystem.current is { } e && e.currentSelectedGameObject != null && (e.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null || e.currentSelectedGameObject.GetComponent<InputField>() != null);
        /// <summary>One of the game's menus, its chat or a question is up. (The map isn't one: orders go well with it.)</summary>
        private static bool Busy => CursorManager.GetFlag(CursorFlags.GameMenu | CursorFlags.SelectionMenu | CursorFlags.Dialogue | CursorFlags.Chat | CursorFlags.NotInGame | CursorFlags.Loading | CursorFlags.EmptyScene);

        private void Open(RadialMenuMain menu, How how, Vector2? from, bool tapped)
        {
            Lay(menu);
            foreach (var a in Actions) a.UnHover();
            foreach (var n in _numbers) n.enabled = how == How.Key;
            (_open, _tapped, _turned, _stuck, _how, _at, _from, _pointer) = (true, tapped, false, false, how, -1, from, Vector2.zero);
            (_openedAt, _moved, _pushed, _let, _chosenFor, _said.text) = (Time.unscaledTime, Time.unscaledTime, -1f, -1f, 0f, "");
            _ring.gameObject.SetActive(true);
        }

        private void Shut()
        {
            _open = false;
            Select(-1);
        }

        private void Update()
        {
            var menu = Menu();
            var flight = menu != null ? Mine() : null;
            bool ours = Plugin.WheelKey.Value != KeyCode.None && !Typing, key = TestHold || (ours && Input.GetKey(Plugin.WheelKey.Value));
            bool down = (key && !_keyWas) || (ours && Input.GetKeyDown(Plugin.WheelKey.Value));      // (down and up again within one picture counts too)
            _keyWas = key;
            var pad = GameManager.playerInput;
            if (flight == null || pad == null || Busy) { if (_open) Shut(); Fade(); return; }
            if (_open) Run(flight, key, down, pad);
            else if (down) Open(menu!, How.Key, null, tapped: false);
            else if (!menu!.isActiveAndEnabled && pad.GetButtonTimedPressDown("Radial Menu", PlayerSettings.pressDelay)) Open(menu, How.Pad, null, tapped: false);
            if (_open) _middle.text = _at < 0 || _at == Choose ? To(flight.PickName) : Actions[_at].DisplayName + (!_tapped ? "" : _how == How.Key ? $"\n<size=60%>press {Plugin.WheelKey.Value}</size>" : "\n<size=60%>let go</size>");
            Fade();
        }

        // ---------- on it ----------

        private void Run(Flight flight, bool key, bool down, Rewired.Player pad)
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < Actions.Count; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                {
                    if (i != Choose) { Give(flight, i); return; }
                    if (_at == Choose || _turned) flight.PickNext(); else { Select(i); flight.PickNext(); }
                    (_turned, _chosenFor, _moved) = (true, 0f, now);
                }
            bool flicked = Point(pad, now);
            bool held = _how == How.Key ? key : pad.GetButton("Radial Menu");
            if (_tapped)
            {
                bool again = _how == How.Key ? down : !held && _stuck;             // pressed once more, and let go again
                _stuck = held;
                if (again || flicked) { if (_at >= 0) Give(flight, _at); else Shut(); return; }
                if (now - _moved > Idle) { Shut(); return; }
            }
            else if (!held)
            {
                if (_at >= 0) { Give(flight, _at); return; }
                if (now - _openedAt >= Tap) { Shut(); return; }
                _tapped = true;
            }
            _chosenFor = _at == Choose ? _chosenFor + Time.unscaledDeltaTime : 0f;
            if (_chosenFor > Turn) { (_chosenFor, _turned, _moved) = (_chosenFor - Turn, true, now); flight.PickNext(); }
        }

        /// <summary>What the player points at, with whatever he has. True when a stick was pushed to an order and let go.</summary>
        private bool Point(Rewired.Player pad, float now)
        {
            // a hat or buttons, step by step
            if (PlayerSettings.radialControl == 2)
            {
                var step = new Vector2((pad.GetButtonDown("Radial Menu Horizontal") ? 1f : 0f) - (pad.GetNegativeButtonDown("Radial Menu Horizontal") ? 1f : 0f), (pad.GetButtonDown("Radial Menu Vertical") ? 1f : 0f) - (pad.GetNegativeButtonDown("Radial Menu Vertical") ? 1f : 0f));
                if (step != Vector2.zero) { Select(Step(step)); _moved = now; }
            }
            // the mouse: by how far it went; or, when there is an arrow (over the map) and it is on the wheel, by where that is
            if (_how == How.Key || PlayerSettings.radialControl == 1)
            {
                Vector2 by = new Vector2(pad.GetAxis("Pan View"), -pad.GetAxis("Tilt View")) * 0.08f, raw = (Vector2)Input.mousePositionDelta / 130f;
                if (raw.sqrMagnitude > by.sqrMagnitude) by = raw;                // (the view need not be on the mouse)
                if (TestPoint is Vector2 test) (_pointer, by) = (test, test);
                else
                {
                    var arrow = ((Vector2)Input.mousePosition - (Vector2)_ring.position) / (110f * Mathf.Max(0.1f, _ring.lossyScale.x));
                    _pointer = Vector2.ClampMagnitude(Cursor.visible && Application.isFocused && !TestNoArrow && arrow.magnitude < 1.4f ? arrow : _pointer + by, 1f);
                }
                if (by.sqrMagnitude > 1e-6f && _pointer.magnitude > 0.35f) { Select(Towards(_pointer)); _moved = now; }
            }
            // a stick
            if (PlayerSettings.radialControl != 0 && _how != How.Key) return false;
            var stick = new Vector2(pad.GetAxis("Radial Menu Horizontal"), -pad.GetAxis("Radial Menu Vertical"));
            bool pushed = stick.sqrMagnitude > 0.1f;
            if (_from is Vector2 from) { if (!pushed || Vector2.Angle(stick, from) > 35f) _from = null; else return false; }     // still on the entry it came from
            if (pushed)
            {
                if (_pushed < 0f) _pushed = now;
                Select(Towards(stick));
                (_moved, _let) = (now, now);
                return false;
            }
            bool flick = _pushed >= 0f && now - _pushed > Flick && _at >= 0 && _at != Choose;
            _pushed = -1f;
            if (_let >= 0f && now - _let > Linger && _at >= 0) { Select(-1); _let = -1f; }
            return flick;
        }

        private static int Towards(Vector2 way)
        {
            float each = 360f / Actions.Count;
            return Mathf.Clamp((int)(Mathf.Repeat(-Vector2.SignedAngle(Vector2.up, way) + each * 0.5f, 360f) / each), 0, Actions.Count - 1);
        }

        /// <summary>From nothing to what lies that way; from a sector to the one beside it that lies further that way.</summary>
        private int Step(Vector2 way)
        {
            if (_at < 0) return Towards(way);
            float each = 360f / Actions.Count * Mathf.Deg2Rad;
            float Along(int i) => Vector2.Dot(new Vector2(Mathf.Sin(i * each), Mathf.Cos(i * each)), way.normalized);
            int next = (_at + 1) % Actions.Count, last = (_at + Actions.Count - 1) % Actions.Count, best = Along(next) >= Along(last) ? next : last;
            return Along(best) > Along(_at) - 0.01f ? best : _at;
        }

        private void Select(int i)
        {
            if (_at == i) return;
            if (_at >= 0) Actions[_at].UnHover();
            _at = i;
            if (_at >= 0) Actions[_at].Hover();
        }

        /// <summary>The order. Or who it is for: then the wheel stays, for the order itself.</summary>
        private void Give(Flight flight, int i)
        {
            if (i == Choose)
            {
                if (!_turned) flight.PickNext();
                (_tapped, _turned, _stuck, _moved, _pointer, _pushed) = (true, false, false, Time.unscaledTime, Vector2.zero, -1f);
                Select(-1);
                return;
            }
            string said = flight.Give(Orders[i].order);
            flight.Report(said);
            Plugin.Log.LogInfo($"Order: {said.Replace('\n', ';')}");
            Shut();
            if (_of != null && _of.isActiveAndEnabled) return;                  // the game says it
            (_said.text, _saidUntil) = (said, Time.unscaledTime + 4f);
            _sign.gameObject.SetActive(true);
            _sign.rectTransform.sizeDelta = _said.GetPreferredValues(said, 560f, 0f) + new Vector2(24f, 14f);
        }
    }

    [HarmonyPatch(typeof(RadialMenuMain), "SetupMain")]
    internal static class WheelActionsPatch { private static void Prefix(RadialMenuMain __instance) => Wheel.AddEntry(__instance); }

    [HarmonyPatch(typeof(RadialMenuAction), nameof(RadialMenuAction.AllowedOnAircraft))]
    internal static class WheelAllowedPatch
    {
        private static bool Prefix(RadialMenuAction __instance, Aircraft aircraft, ref bool __result)
        {
            if (!Wheel.Ours(__instance)) return true;
            __result = Wheel.Allowed(aircraft);
            return false;
        }
    }

    [HarmonyPatch(typeof(RadialMenuAction), nameof(RadialMenuAction.TriggerAction))]
    internal static class WheelTriggerPatch
    {
        private static bool Prefix(RadialMenuAction __instance)
        {
            if (!Wheel.Ours(__instance)) return true;
            Wheel.Trigger(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(RadialMenuMain), "Update")]
    internal static class WheelUpdatePatch
    {
        private static bool Prefix(RadialMenuMain __instance) => Wheel.Before(__instance);
        private static void Postfix(RadialMenuMain __instance) => Wheel.After(__instance);
    }

    /// <summary>While the wheel is open, stick and mouse are for that, not for the view or the aircraft.</summary>
    [HarmonyPatch(typeof(RadialMenuMain), nameof(RadialMenuMain.IsInUse))]
    internal static class WheelInUsePatch { private static void Postfix(ref bool __result) => __result |= Wheel.IsOpen; }

    /// <summary>The same outside, where the game doesn't ask.</summary>
    [HarmonyPatch(typeof(CameraOrbitState), "Inputs")]
    internal static class WheelViewPatch
    {
        private static void Prefix(float ___panView, float ___tiltView, out (float, float) __state) => __state = (___panView, ___tiltView);
        private static void Postfix(ref float ___panView, ref float ___tiltView, (float pan, float tilt) __state) { if (Wheel.IsOpen) (___panView, ___tiltView) = __state; }
    }
}

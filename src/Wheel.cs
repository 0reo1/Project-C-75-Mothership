// The wheel of orders. In a Mercator with Hammerheads the game's own radial menu has one entry more, "Hammerheads": resting on it
// opens this wheel, with an order in each of its sectors; let go on one to give it. On a keyboard, where the game has no key for its
// menu by default, holding a key of ours opens it straight away: choose with the mouse, or with 1 to 7.
//
// It has to answer whatever a player does:
//   * in every view. The game switches its HUD off in the outside views and behind the map, and its menu with it; this has a canvas of
//     its own, and there the menu's button opens it directly;
//   * with a stick, a hat, buttons or a mouse, as set for the game's menu. A stick need not come back to the middle first, and what it
//     pointed at stays chosen for a moment when it is let go: thumb and button never come off in the same instant;
//   * tapped instead of held. Then it stays open: the next tap gives the order, or a flick of the stick there and back.
// Resting on "Come home" turns it to a second page, with the classes: the drones come home and go out again as that one (Refit.cs). Whoever
// only held on longer loses nothing: with nothing chosen there it is "Come home" as ever. "Back" goes back, and orders nothing.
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
        private const int Homeward = 3, Choose = 5, Launch = 6;
        private const float Rest = 0.3f, Each = 0.8f;                           // seconds on the entry until the wheel opens; on "choose" for each further one
        private const float Tap = 0.5f, Linger = 1.2f, Flick = 0.08f, Idle = 5f;       // held for less, it was tapped; ..; a tapped one goes away after so long without a move
        private const float Lasting = 1.4f;                                     // on another order until it is one for good: non-stop
        private const float Stay = 1.1f, Return = 0.5f;                         // on "come home" until the classes come; on "back" until the orders are there again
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
        /// <summary>One ring of sectors: the orders, or the classes.</summary>
        private sealed class Page
        {
            public readonly List<RadialMenuAction> Actions = new List<RadialMenuAction>();
            public readonly List<Text> Numbers = new List<Text>();
            public List<string> Kinds = new List<string>();
            public GameObject? Ring;
            public float Zero;                                                  // where its first entry is (degrees from the top)
            public (float at, float wide)[]? Set;                               // where each is, if they aren't all the same
            public float At(int i) => Set != null ? Set[i].at : i * 360f / Actions.Count + Zero;
            public float Wide(int i) => Set != null ? Set[i].wide : 360f / Actions.Count;
        }
        // (the classes begin at the bottom, where "come home" is on the first page: there is the way back, and what still points there from
        // resting on "come home" points at nothing yet; the classes are on both sides of it)
        // ("Launch all" came later. Six orders are where they always were, a sixth of the ring each, as every hand knows them; it lies between the last two, which
        // are narrower for it, but still where they were)
        private static readonly Page Tasks = new Page { Set = new[] { (0f, 60f), (60f, 60f), (120f, 60f), (180f, 60f), (230f, 40f), (310f, 40f), (270f, 40f) } }, Classes = new Page { Zero = 180f };
        private static readonly string[] Tiles = { "back", Hammerheads.A2A, Hammerheads.A2G, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Jammer, Hammerheads.Guardian, Hammerheads.Hunter, Hammerheads.Ships, Hammerheads.Swarm, Hammerheads.Scout, Hammerheads.Interceptor, Hammerheads.Decoy, Hammerheads.Hive };
        private static RadialMenuAction _like = null!;
        private static Texture2D _sheet = null!;
        private static Wheel? _wheel;
        private static float _rested;

        // what is on the screen
        private RadialMenuMain? _of;
        private GameObject? _root;
        private CanvasGroup _group = null!;
        private Image _sign = null!;
        private RectTransform _ring = null!;
        private TMPro.TMP_Text _middle = null!, _said = null!;
        private Page _page = Tasks;
        // how it is being used
        private bool _open, _tapped, _turned, _keyWas, _stuck, _again;
        private How _how;
        private int _at = -1;                                                   // the sector chosen
        private Vector2? _from;                                                 // where the stick pointed when it opened: at the entry it came from
        private Vector2 _pointer;                                               // the mouse, in wheels
        private GlobalPosition? _there;                                         // the place on the map under the cursor when it was opened
        private int _openedOn;                                                  // the picture it opened in
        private Vector2? _anchor;                                               // where the arrow was when the page turned: until it moves it points at nothing
        private bool _arrow, _held;                                             // the pointer is where the arrow is; a stick turned the page
        private float _openedAt, _moved, _pushed = -1f, _let = -1f, _chosenFor, _stayed, _waited;

        /// <summary>The self-test holds the key, and moves the mouse.</summary>
        internal static bool TestHold;
        internal static Vector2? TestPoint;
        internal static bool TestNoArrow;                                       // the real one is wherever it is, and somebody may be moving it
        internal static float TestMoved;                                        // how far it went while a wheel was open, in pixels
        internal static bool IsOpen => _wheel != null && _wheel._open;
        /// <summary>The place an order given now would be for, on the map.</summary>
        internal static GlobalPosition? Where => IsOpen && _wheel!._page == Tasks ? _wheel._there : null;
        /// <summary>The classes in their order round the wheel, "" for "back"; nothing while the orders are shown.</summary>
        internal static List<string> Offers => IsOpen && _wheel!._page == Classes ? Classes.Kinds : new List<string>();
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
        internal static bool Ours(RadialMenuAction action) => action == _entry || Tasks.Actions.Contains(action) || Classes.Actions.Contains(action);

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
            _like = Main(menu).FirstOrDefault(a => a != null && !a.Caution && a.GetActionType() == RadialMenuAction.ActionType.Engine) ?? Main(menu).First(a => a != null && !a.Caution);
            var px = Picture.Read("wheel.png", out int w, out int h);
            _sheet = Picture.Make("Hammerhead orders", px, w, h, linear: false);
            Tasks.Actions.Clear();
            var names = Orders.Select(o => o.name).Append("Choose drones").ToList();
            for (int i = 0; i < names.Count; i++) Tasks.Actions.Add(Like(names[i], Tile(i)));
            Tasks.Actions.Add(Like("Launch all", Tile(Orders.Length + 1 + Tiles.Length)));
            _entry = Like(Entry, Encyclopedia.Lookup.TryGetValue(Plugin.DroneKey, out var drone) && drone.mapIcon != null ? drone.mapIcon : Tile(1));
        }

        private static Sprite Tile(int i) => Sprite.Create(_sheet, new Rect(i * _sheet.height, 0f, _sheet.height, _sheet.height), new Vector2(0.5f, 0.5f));

        private static RadialMenuAction Like(string name, Sprite icon)
        {
            var a = Instantiate(_like);
            (a.name, a.DisplayName, a.hideFlags) = ("Hammerheads: " + name, name, HideFlags.HideAndDontSave);
            AccessTools.Field(typeof(RadialMenuAction), "iconSprite").SetValue(a, icon);
            return a;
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

        /// <summary>
        /// The way to our entry from the middle of the game's menu. With a stick, where that really is: the entry is wide, and what lies beside it
        /// on the wheel (or on its edge) wasn't chosen by anybody.
        /// </summary>
        private static Vector2 From(RadialMenuMain menu)
        {
            if (PlayerSettings.radialControl == 0 && GameManager.playerInput is { } pad)
            {
                var stick = new Vector2(pad.GetAxis("Radial Menu Horizontal"), -pad.GetAxis("Radial Menu Vertical"));
                if (stick.sqrMagnitude > 0.1f) return stick.normalized;
            }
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
            Classes.Ring = null;
            Fill(Tasks, menu, first: 1);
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

        /// <summary>A page's sectors, each with its icon and its number.</summary>
        private void Fill(Page page, RadialMenuMain menu, int first)
        {
            if (page.Ring != null) Destroy(page.Ring);
            page.Ring = new GameObject("Page", typeof(RectTransform)) { layer = _root!.layer };
            page.Ring.transform.SetParent(_ring, false);
            if (_middle != null) page.Ring.transform.SetSiblingIndex(_middle.transform.GetSiblingIndex());
            page.Numbers.Clear();
            float size = page.Actions.Count > 11 ? 0.7f : page.Actions.Count > 8 ? 0.8f : 1f;
            for (int i = 0; i < page.Actions.Count; i++)
            {
                var sector = Instantiate(Sector(menu), page.Ring.transform);
                var ring = sector.GetComponent<Image>();
                ring.fillAmount = page.Wide(i) / 360f;
                sector.transform.localEulerAngles = new Vector3(0f, 0f, page.Wide(i) * 0.5f - page.At(i));
                var icon = Instantiate(Icon(menu), page.Ring.transform);
                icon.transform.localScale *= size;
                var number = icon.transform.Find("Text").GetComponent<Text>();
                page.Actions[i].Setup(ring, icon.GetComponent<Image>(), number);
                float at = page.At(i) * Mathf.Deg2Rad;
                icon.transform.localPosition = 90f * new Vector3(Mathf.Sin(at), Mathf.Cos(at), 0f);
                int n = i + first;
                number.text = n < 1 || n > 10 ? "" : (n % 10).ToString();
                number.rectTransform.anchoredPosition = new Vector2(31f, 17f) * (size < 1f ? 0.72f : 1f);      // beside the icon, not on it
                page.Numbers.Add(number);
            }
        }

        /// <summary>To the classes, or back to the orders. What pointed at the way there points at nothing yet.</summary>
        private void Turn(Page to)
        {
            int was = _at;
            float angle = was < 0 ? 0f : _page.At(was) * Mathf.Deg2Rad;
            Select(-1);
            if (to == Classes && _of != null && Mine() is Flight flight)
            {
                var kinds = Deck.Offered(flight.Mother).Prepend("").ToList();
                if (Classes.Ring == null || !kinds.SequenceEqual(Classes.Kinds))
                {
                    foreach (var a in Classes.Actions) Destroy(a);
                    Classes.Actions.Clear();
                    Classes.Kinds = kinds;
                    foreach (string k in kinds) { int tile = Array.IndexOf(Tiles, k == "" ? "back" : k); Classes.Actions.Add(Like(k == "" ? "Back" : Hammerheads.ShortName(k), Tile(tile < 0 ? Choose : Orders.Length + 1 + tile))); }
                    Fill(Classes, _of, first: 0);
                }
            }
            Show(to);
            Note(to == Classes ? "classes" : "orders");
            _held = _pushed >= 0f;
            (_from, _anchor, _pointer) = (_held ? new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) : (Vector2?)null, _arrow ? _pointer : (Vector2?)null, Vector2.zero);
            (_pushed, _let, _stayed, _waited, _chosenFor, _moved) = (-1f, -1f, 0f, 0f, 0f, Time.unscaledTime);
        }

        private void Show(Page page)
        {
            _page = page;
            foreach (var p in new[] { Tasks, Classes }) if (p.Ring != null) p.Ring.SetActive(p == page);
            foreach (var a in page.Actions) a.UnHover();
            foreach (var n in page.Numbers) n.enabled = _how == How.Key;
        }

        private bool ByStick => _how == How.Pad && PlayerSettings.radialControl == 0;

        private void Fade()
        {
            if (_root == null) return;
            _group.alpha = Mathf.MoveTowards(_group.alpha, _open ? 1f : 0f, (_open ? 12f : 5f) * Time.unscaledDeltaTime);
            if (_ring.gameObject.activeSelf != (_group.alpha > 0f || _open)) _ring.gameObject.SetActive(_group.alpha > 0f || _open);
            if (_lines.Count > 0 && (_lines.RemoveAll(l => Time.unscaledTime > l.until) > 0 || (Menu() is { } hud && hud.isActiveAndEnabled))) { if (Menu() is { } m && m.isActiveAndEnabled) _lines.Clear(); Written(); }     // (with the HUD back they are there)
        }

        // ---------- open and shut ----------

        internal static bool Typing => UnityEngine.EventSystems.EventSystem.current is { } e && e.currentSelectedGameObject != null && (e.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null || e.currentSelectedGameObject.GetComponent<InputField>() != null);
        /// <summary>One of the game's menus, its chat or a question is up. (The map isn't one: orders go well with it.)</summary>
        private static bool Busy => CursorManager.GetFlag(CursorFlags.GameMenu | CursorFlags.SelectionMenu | CursorFlags.Dialogue | CursorFlags.Chat | CursorFlags.NotInGame | CursorFlags.Loading | CursorFlags.EmptyScene);

        private void Open(RadialMenuMain menu, How how, Vector2? from, bool tapped)
        {
            Lay(menu);
            (_open, _tapped, _turned, _stuck, _how, _at, _from, _pointer) = (true, tapped, false, false, how, -1, from, Vector2.zero);
            (_openedAt, _moved, _pushed, _let, _chosenFor, _stayed, _waited) = (Time.unscaledTime, Time.unscaledTime, -1f, -1f, 0f, 0f, 0f);
            _lines.Clear(); Written();
            (_anchor, _arrow, _openedOn, _there) = (null, false, Time.frameCount, MapOrders.Spot());
            Show(Tasks);
            _ring.gameObject.SetActive(true);
        }

        /// <summary>For the tests: what happened to it, one after the other.</summary>
        internal static readonly List<string> Diary = new List<string>();
        private void Note(string what) { if (Diary.Count < 60) Diary.Add($"{what} {Time.unscaledTime - _openedAt:0.00} s"); }

        private void Shut()
        {
            Note("shut");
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
            if (_open) _middle.text = Says(flight);
            Fade();
        }

        private string Says(Flight flight)
        {
            if (_page == Classes) return _at < 0 ? "Come home\n<size=60%>same class</size>" : _at == 0 ? "Back" : As(_page.Actions[_at].DisplayName, flight.Costs(Classes.Kinds[_at]));
            if (_at < 0 || _at == Choose) return To(flight.PickName);
            if (_at == Launch) return $"Launch all\n<size=60%>{(flight.Ready > 0 ? flight.Ready + " ready" : "none ready")}</size>";
            string how = _at == Homeward ? flight.Refits ? "stay: new class" : "" : _again ? "non-stop" : !_tapped ? "stay: non-stop" : _how == How.Key ? $"press {Plugin.WheelKey.Value}" : "let go";
            string name = _there == null ? _page.Actions[_at].DisplayName : Orders[_at].order == Order.Hold ? "Hold there" : Orders[_at].order == Order.Hunt ? "Hunt there" : _page.Actions[_at].DisplayName;
            return name + (how == "" ? "" : $"\n<size=60%>{how}</size>");
        }
        internal static string As(string kind, string price = "") => $"REARM AS\n<size={(kind.Length > 9 ? 70 : 100)}%>{kind}</size>" + (price != "" ? $"\n<size=60%>{price}</size>" : "");

        // ---------- on it ----------

        private void Run(Flight flight, bool key, bool down, Rewired.Player pad)
        {
            float now = Time.unscaledTime;
            bool classes = _page == Classes;
            for (int k = 0, i = classes ? 1 : 0; i < _page.Actions.Count && k < 10; i++, k++)
                if (Input.GetKeyDown(k == 9 ? KeyCode.Alpha0 : KeyCode.Alpha1 + k) || Input.GetKeyDown(k == 9 ? KeyCode.Keypad0 : KeyCode.Keypad1 + k))
                {
                    if (classes || i != Choose) { Give(flight, i); return; }
                    if (_at == Choose || _turned) flight.PickNext(); else { Select(i); flight.PickNext(); }
                    (_turned, _chosenFor, _moved) = (true, 0f, now);
                }
            bool flicked = Point(pad, now);
            bool held = _how == How.Key ? key : pad.GetButton("Radial Menu");
            if (_tapped)
            {
                bool again = _how == How.Key ? down : !held && _stuck;             // pressed once more, and let go again
                _stuck = held;
                if (again || flicked) { if (_at >= 0 || classes) Give(flight, _at); else Shut(); return; }
                if (now - _moved > Idle) { Shut(); return; }
                // a stick that only stayed on "come home" and is let go now: that was the order
                _waited = classes && _held && _at < 0 && _from == null && _pushed < 0f ? _waited + Time.unscaledDeltaTime : 0f;
                if (_waited > Linger) { Give(flight, -1); return; }
            }
            else if (!held)
            {
                if (_at >= 0 || classes) { Give(flight, _at); return; }
                if (now - _openedAt >= Tap && Time.frameCount - _openedOn > 5) { Shut(); return; }       // (where a picture takes long, a short press is long too)
                _tapped = true;
                Note("tapped");
            }
            // resting on one of these turns the page (a stick has to be held there, not only to have been)
            bool rests = (classes ? _at == 0 : _at >= 0 && _at != Choose && _at != Launch && (_at != Homeward || flight.Refits)) && (!ByStick || _pushed >= 0f);
            _stayed = rests ? _stayed + Time.unscaledDeltaTime : 0f;
            if (!classes && _at != Homeward) _again |= _stayed > Lasting;
            else if (_stayed > (classes ? Return : Stay)) { Turn(classes ? Tasks : Classes); return; }
            _chosenFor = !classes && _at == Choose ? _chosenFor + Time.unscaledDeltaTime : 0f;
            if (_chosenFor > Each) { (_chosenFor, _turned, _moved) = (_chosenFor - Each, true, now); flight.PickNext(); }
        }

        /// <summary>What the player points at, with whatever they have. True when a stick was pushed to an order and let go.</summary>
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
                if (TestNoArrow) { TestMoved += raw.magnitude * 130f; raw = Vector2.zero; }
                if (raw.sqrMagnitude > by.sqrMagnitude) by = raw;                // (the view need not be on the mouse)
                if (TestPoint is Vector2 test) (_pointer, by, _arrow) = (test, test, true);
                else
                {
                    var arrow = ((Vector2)Input.mousePosition - (Vector2)_ring.position) / (110f * Mathf.Max(0.1f, _ring.lossyScale.x));
                    _arrow = Cursor.visible && Application.isFocused && !TestNoArrow && arrow.magnitude < 1.4f;
                    _pointer = Vector2.ClampMagnitude(_arrow ? arrow : _pointer + by, 1f);
                }
                if (_anchor is Vector2 anchor) { if (_arrow && ((_pointer - anchor).magnitude < 0.22f || (_page == Classes && Towards(_pointer) == 0))) by = Vector2.zero; else _anchor = null; }
                if (by.sqrMagnitude > 1e-6f && _pointer.magnitude > 0.35f) { Select(Towards(_pointer)); _moved = now; }
            }
            // a stick
            if (PlayerSettings.radialControl != 0 && _how != How.Key) return false;
            var stick = new Vector2(pad.GetAxis("Radial Menu Horizontal"), -pad.GetAxis("Radial Menu Vertical"));
            bool pushed = stick.sqrMagnitude > 0.1f;
            if (_from is Vector2 from) { if (!pushed || Vector2.Angle(stick, from) > _page.Wide(Towards(from)) * 0.5f + 5f) _from = null; else return false; }     // still on the entry it came from
            if (pushed)
            {
                if (_pushed < 0f) _pushed = now;
                Select(Towards(stick));
                (_moved, _let) = (now, now);
                return false;
            }
            bool flick = _pushed >= 0f && now - _pushed > Flick && _at >= 0 && (_page == Classes || _at != Choose);
            _pushed = -1f;
            if (_page != Classes && _let >= 0f && now - _let > Linger && _at >= 0) { Select(-1); _let = -1f; }
            return flick;
        }

        private int Towards(Vector2 way)
        {
            float angle = -Vector2.SignedAngle(Vector2.up, way);
            // (the one that began last, going round; right on the line between two it is the later one)
            return Enumerable.Range(0, _page.Actions.Count).OrderBy(i => Mathf.Repeat(angle + 0.01f - _page.At(i) + _page.Wide(i) * 0.5f, 360f)).First();
        }

        /// <summary>From nothing to what lies that way; from a sector to the one beside it that lies further that way.</summary>
        private int Step(Vector2 way)
        {
            // ("Launch all" only by going left from beside it: what one press, or two, came to before it was there they still come to)
            if (_at < 0) { int to = Towards(way); return _page == Tasks && to == Launch ? Choose : to; }
            bool past = _page == Tasks && _at != Launch && !(way.x < -0.5f && Mathf.Abs(way.y) < 0.5f);
            int all = _page.Actions.Count;
            float Along(int i) => Vector2.Dot(new Vector2(Mathf.Sin(_page.At(i) * Mathf.Deg2Rad), Mathf.Cos(_page.At(i) * Mathf.Deg2Rad)), way.normalized);
            var round = Enumerable.Range(0, all).Where(i => !past || i != Launch).OrderBy(i => Mathf.Repeat(_page.At(i) - _page.At(_at), 360f)).ToList();      // from there on, clockwise
            int next = round[1], last = round[round.Count - 1], best = Along(next) >= Along(last) ? next : last;
            return Along(best) > Along(_at) - 0.01f ? best : _at;
        }

        private void Select(int i)
        {
            if (_at == i) return;
            if (_at >= 0) _page.Actions[_at].UnHover();
            (_at, _again, _stayed) = (i, false, 0f);
            Note("at " + i);
            if (_at >= 0) _page.Actions[_at].Hover();
        }

        /// <summary>The order. Or who it is for: then the wheel stays, for the order itself.</summary>
        private void Give(Flight flight, int i)
        {
            bool classes = _page == Classes;
            if (classes && i == 0) { if (_tapped) Turn(Tasks); else Shut(); return; }
            if (!classes && i == Choose)
            {
                if (!_turned) flight.PickNext();
                (_tapped, _turned, _stuck, _moved, _pointer, _pushed) = (true, false, false, Time.unscaledTime, Vector2.zero, -1f);
                Select(-1);
                return;
            }
            string said = !classes && i == Launch ? flight.LaunchAll() : classes ? flight.Give(Order.Home, i < 0 ? "" : Classes.Kinds[i]) : flight.Give(Orders[i].order, again: _again && i == _at, there: _there);
            Plugin.Log.LogInfo($"Order: {said.Replace('\n', ';')}");
            Shut();
            flight.Report(said);
        }

        /// <summary>A message for the pilot, where the game's own can't be seen: over the map, and from outside. The last few, one under the other.</summary>
        internal static void Say(string text)
        {
            var menu = Menu();
            if (_wheel == null || menu == null || menu.isActiveAndEnabled || IsOpen || (CinemaProfile.On && !DynamicMap.mapMaximized)) return;
            _wheel.Lay(menu);
            var lines = _wheel._lines;
            lines.RemoveAll(l => l.text == text);
            lines.Add((text, Time.unscaledTime + 5f));
            if (lines.Count > 4) lines.RemoveAt(0);
            _wheel.Written();
        }
        private readonly List<(string text, float until)> _lines = new List<(string, float)>();
        private void Written()
        {
            _said.text = string.Join("\n", _lines.Select(l => l.text));
            _sign.gameObject.SetActive(_lines.Count > 0);
            var size = _said.GetPreferredValues(_said.text, 560f, 0f);
            _said.rectTransform.sizeDelta = new Vector2(560f, Mathf.Max(size.y, 20f));
            _sign.rectTransform.sizeDelta = size + new Vector2(24f, 14f);
            _sign.rectTransform.anchoredPosition = _ring.anchoredPosition + new Vector2(0f, -150f - size.y * 0.5f - 14f);      // from there down
        }
        /// <summary>What everything the wheel draws hangs on: there with the HUD and without it.</summary>
        internal static Transform? Canvas_ { get { var menu = Menu(); if (_wheel == null || menu == null) return null; _wheel.Lay(menu); return _wheel._root!.transform; } }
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

// The wheel of orders. In a Mercator with Hammerheads the game's own radial menu has one entry more, "Hammerheads": resting on it
// turns the wheel into this one, with an order in each of six sectors; let go on one to give it. It is drawn with the menu's own parts
// and, on a gamepad or a stick, steered by the menu's own code, so it follows the player's settings for that. On a keyboard, where the
// game has no key for its menu by default, holding a key of ours opens it straight away: choose with the mouse, or with 1 to 6.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace MercatorStealthPods
{
    internal static class Wheel
    {
        private const RadialMenuMain.RadialMenuType Open = (RadialMenuMain.RadialMenuType)7;      // a state the menu itself does nothing in
        private const int Choose = 5;
        private const float Rest = 0.3f, Turn = 0.8f;                           // seconds on the entry until the wheel opens; on "choose" for each further one
        private static readonly (string name, Order order)[] Orders = { ("Attack my target", Order.Attack), ("Escort me", Order.Escort), ("Hold here", Order.Hold), ("Come home", Order.Home), ("Hunt freely", Order.Hunt) };

        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuMain.RadialMenuType> State = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuMain.RadialMenuType>("currentState");
        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuAction> Selected = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuAction>("selectedAction");
        private static readonly AccessTools.FieldRef<RadialMenuMain, RadialMenuAction[]> Main = AccessTools.FieldRefAccess<RadialMenuMain, RadialMenuAction[]>("actionsMain");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> MainPart = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("actionsMainContainer");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> WeaponPart = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("actionsWeaponsContainer");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> Sector = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("sectorObject");
        private static readonly AccessTools.FieldRef<RadialMenuMain, GameObject> Icon = AccessTools.FieldRefAccess<RadialMenuMain, GameObject>("actionPrefab");
        private static readonly AccessTools.FieldRef<RadialMenuMain, TMPro.TMP_Text> Middle = AccessTools.FieldRefAccess<RadialMenuMain, TMPro.TMP_Text>("selectedActionText");
        private static readonly System.Reflection.MethodInfo Check = AccessTools.Method(typeof(RadialMenuMain), "CheckAction");

        private static RadialMenuAction? _entry;
        private static readonly List<RadialMenuAction> Actions = new List<RadialMenuAction>();
        private static readonly List<Text> Numbers = new List<Text>();
        private static GameObject? _part;                                       // our sectors, in the menu's place for them
        private static float _rested, _chosenFor;
        private static bool _byKey, _steering;                                  // opened by our key; the stick has been let go once since it opened
        private static Vector2 _pointer;
        /// <summary>The self-test holds the key, and points.</summary>
        internal static bool TestHold;
        internal static Vector2? TestPoint;
        internal static bool IsOpen => SceneSingleton<RadialMenuMain>.i != null && State(SceneSingleton<RadialMenuMain>.i) == Open;
        internal static string Text => SceneSingleton<RadialMenuMain>.i != null ? Middle(SceneSingleton<RadialMenuMain>.i).text : "";

        private static Flight? Mine()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            var a = hud != null ? hud.aircraft : null;
            return a != null && !a.disabled && a.TryGetComponent<Deck>(out var deck) && deck.Bays.Count > 0 ? Flight.Of(a) : null;
        }

        internal static bool Ours(RadialMenuAction action) => action == _entry || Actions.Contains(action);
        internal static bool Allowed(Aircraft aircraft) => aircraft != null && aircraft.TryGetComponent<Deck>(out var deck) && deck.Bays.Count > 0;

        /// <summary>Our entry in the menu's list, before it lays out its sectors.</summary>
        internal static void AddEntry(RadialMenuMain menu)
        {
            Make(menu);
            var list = Main(menu);
            if (_entry != null && !list.Contains(_entry)) Main(menu) = list.Append(_entry).ToArray();
        }

        private static void Make(RadialMenuMain menu)
        {
            if (_entry != null) return;
            var like = Main(menu).FirstOrDefault(a => a != null && !a.Caution && a.GetActionType() == RadialMenuAction.ActionType.Engine) ?? Main(menu).First(a => a != null && !a.Caution);
            var px = Picture.Read("wheel.png", out int w, out int h);
            var sheet = Picture.Make("Hammerhead orders", px, w, h, linear: false);
            RadialMenuAction Like(string name, Sprite icon)
            {
                var a = UnityEngine.Object.Instantiate(like);
                (a.name, a.DisplayName, a.hideFlags) = ("Hammerheads: " + name, name, HideFlags.HideAndDontSave);
                AccessTools.Field(typeof(RadialMenuAction), "iconSprite").SetValue(a, icon);
                return a;
            }
            Actions.Clear();
            var names = Orders.Select(o => o.name).Append("Choose drones").ToList();
            for (int i = 0; i < names.Count; i++) Actions.Add(Like(names[i], Sprite.Create(sheet, new Rect(i * h, 0f, h, h), new Vector2(0.5f, 0.5f))));
            _entry = Like("Hammerheads", Encyclopedia.Lookup.TryGetValue(Plugin.DroneKey, out var drone) && drone.mapIcon != null ? drone.mapIcon : Sprite.Create(sheet, new Rect(h, 0f, h, h), new Vector2(0.5f, 0.5f)));
        }

        /// <summary>The six sectors, made of the menu's own.</summary>
        private static void Lay(RadialMenuMain menu)
        {
            Make(menu);
            if (_part != null) return;
            _part = new GameObject("actionsHammerheads", typeof(RectTransform));
            _part.transform.SetParent(MainPart(menu).transform.parent, false);
            _part.transform.SetSiblingIndex(MainPart(menu).transform.GetSiblingIndex());
            Numbers.Clear();
            float each = 360f / Actions.Count;
            for (int i = 0; i < Actions.Count; i++)
            {
                var sector = UnityEngine.Object.Instantiate(Sector(menu), _part.transform);
                var ring = sector.GetComponent<Image>();
                ring.fillAmount = each / 360f;
                sector.transform.localEulerAngles = new Vector3(0f, 0f, -(i - 0.5f) * each);
                var icon = UnityEngine.Object.Instantiate(Icon(menu), _part.transform);
                var number = icon.transform.Find("Text").GetComponent<Text>();
                Actions[i].Setup(ring, icon.GetComponent<Image>(), number);
                icon.transform.localPosition = 90f * new Vector3(Mathf.Sin(i * each * Mathf.Deg2Rad), Mathf.Cos(i * each * Mathf.Deg2Rad), 0f);
                number.text = (i + 1).ToString();
                number.rectTransform.anchoredPosition = new Vector2(31f, 17f);          // beside the icon, not on it
                Numbers.Add(number);
            }
        }

        private static void Begin(RadialMenuMain menu, bool byKey)
        {
            Lay(menu);
            if (Selected(menu) != null) { Selected(menu).UnHover(); Selected(menu) = null!; }
            foreach (var a in Actions) a.UnHover();
            foreach (var n in Numbers) n.enabled = byKey;
            State(menu) = Open;
            (_byKey, _steering, _pointer, _chosenFor, _rested) = (byKey, byKey, Vector2.zero, 0f, 0f);
        }

        private static bool Held => TestHold || (Input.GetKey(Plugin.WheelKey.Value) && !Typing);
        private static bool Typing => UnityEngine.EventSystems.EventSystem.current is { } e && e.currentSelectedGameObject != null && (e.currentSelectedGameObject.GetComponent<TMPro.TMP_InputField>() != null || e.currentSelectedGameObject.GetComponent<InputField>() != null);

        /// <summary>Before the menu's own update: our key.</summary>
        internal static void Before(RadialMenuMain menu)
        {
            if (State(menu) != RadialMenuMain.RadialMenuType.Closed || Plugin.WheelKey.Value == KeyCode.None || Cursor.visible && !TestHold) return;
            if (!(TestHold || (Input.GetKeyDown(Plugin.WheelKey.Value) && !Typing)) || Mine() == null) return;
            menu.OpenMenu();
            Begin(menu, byKey: true);
        }

        /// <summary>After it: from the entry to our wheel, and what is done on ours.</summary>
        internal static void After(RadialMenuMain menu)
        {
            var state = State(menu);
            // gone when one of the menu's own wheels is up; closed, ours fades out with the rest of it
            if (_part != null && _part.activeSelf && state != Open && (state != RadialMenuMain.RadialMenuType.Closed || !_part.transform.parent.gameObject.activeSelf)) _part.SetActive(false);
            if (state == RadialMenuMain.RadialMenuType.Main)
            {
                _rested = _entry != null && Selected(menu) == _entry ? _rested + Time.unscaledDeltaTime : 0f;
                if (_rested > Rest && Mine() != null) Begin(menu, byKey: false);
                return;
            }
            if (state != Open) return;
            var flight = Mine();
            if (flight == null) { menu.CloseMenu(); return; }
            if (MainPart(menu).activeSelf) MainPart(menu).SetActive(false);
            if (WeaponPart(menu).activeSelf) WeaponPart(menu).SetActive(false);
            if (!_part!.activeSelf) _part.SetActive(true);
            if (_byKey) ByKey(menu);
            else
            {
                // the stick still points at the entry that was: it has to come back to the middle first
                var pad = GameManager.playerInput;
                if (!_steering && (PlayerSettings.radialControl != 0 ? (_rested += Time.unscaledDeltaTime) > 0.25f : new Vector2(pad.GetAxis("Radial Menu Horizontal"), pad.GetAxis("Radial Menu Vertical")).sqrMagnitude < 0.09f)) _steering = true;
                if (_steering) Check.Invoke(menu, new object[] { Actions, 360f / Actions.Count, "Radial Menu" });
                else if (!pad.GetButton("Radial Menu")) menu.CloseMenu();
            }
            if (State(menu) != Open) return;
            bool choosing = Selected(menu) == Actions[Choose];
            _chosenFor = choosing ? _chosenFor + Time.unscaledDeltaTime : 0f;
            if (_chosenFor > Turn) { _chosenFor -= Turn; _turned = true; flight.PickNext(); }
            if (!choosing) _turned = false;
            if (choosing || Selected(menu) == null)
            {
                string who = flight.PickName;
                Middle(menu).text = $"ORDERS TO\n<size={(who.Length > 13 ? 58 : who.Length > 9 ? 70 : 100)}%>{who}</size>";
            }
        }

        private static bool _turned;

        private static void ByKey(RadialMenuMain menu)
        {
            for (int i = 0; i < Actions.Count; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                {
                    if (i == Choose) { Point(menu, i); Mine()?.PickNext(); _turned = true; _chosenFor = 0f; return; }
                    Actions[i].TriggerAction(Mine()!.Mother);
                    menu.CloseMenu();
                    return;
                }
            if (!Held)
            {
                var chosen = Selected(menu);
                if (chosen != null) { chosen.UnHover(); chosen.TriggerAction(Mine()!.Mother); }
                menu.CloseMenu();
                return;
            }
            var pad = GameManager.playerInput;
            _pointer = TestPoint ?? Vector2.ClampMagnitude(_pointer + new Vector2(pad.GetAxis("Pan View"), -pad.GetAxis("Tilt View")) * 0.08f, 1f);
            if (_pointer.magnitude < 0.35f) return;
            float each = 360f / Actions.Count, angle = Mathf.Repeat(-Vector2.SignedAngle(Vector2.up, _pointer) + each * 0.5f, 360f);
            Point(menu, Mathf.Clamp((int)(angle / each), 0, Actions.Count - 1));
        }

        private static void Point(RadialMenuMain menu, int i)
        {
            if (Selected(menu) == Actions[i]) return;
            if (Selected(menu) != null) Selected(menu).UnHover();
            Selected(menu) = Actions[i];
            Actions[i].Hover();
            Middle(menu).text = Actions[i].DisplayName;
        }

        /// <summary>Let go on one of ours.</summary>
        internal static void Trigger(RadialMenuAction action, Aircraft aircraft)
        {
            var flight = Flight.Of(aircraft);
            if (flight == null) return;
            if (action == _entry) { flight.GetComponent<Deck>().Report("Hold it on Hammerheads for their orders"); return; }
            int i = Actions.IndexOf(action);
            if (i == Choose) { if (!_turned) flight.PickNext(); flight.GetComponent<Deck>().Report("Next order goes to: " + flight.PickName); return; }
            flight.GetComponent<Deck>().Report(flight.Give(Orders[i].order));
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
        private static bool Prefix(RadialMenuAction __instance, Aircraft aircraft)
        {
            if (!Wheel.Ours(__instance)) return true;
            Wheel.Trigger(__instance, aircraft);
            return false;
        }
    }

    [HarmonyPatch(typeof(RadialMenuMain), "Update")]
    internal static class WheelUpdatePatch
    {
        private static void Prefix(RadialMenuMain __instance) => Wheel.Before(__instance);
        private static void Postfix(RadialMenuMain __instance) => Wheel.After(__instance);
    }
}

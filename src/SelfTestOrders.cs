// The self-test's second half: what the drones are told, and whether they do it.
//   * wheel: the orders wheel as a player opens it, by our key and out of the game's own radial menu, and the list on the screen;
//   * escort: six drones beside the Mercator, straight on and in a turn, then on their circles;
//   * orders: one target picked among several: that one, and no other; then home.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>The game's encyclopedia, as a player opens it: through all its missiles, with a look at ours.</summary>
        private IEnumerator Browse()
        {
            _dir = Path.Combine(Paths.BepInExRootPath, "MercatorStealthPods-selftest");
            Directory.CreateDirectory(_dir);
            _now = this; _log = new StreamWriter(Path.Combine(_dir, "selftest.txt"), false) { AutoFlush = true };
            Plugin.SelfTestRun.Value = false;
            Application.logMessageReceived += Heard;
            FindFirstObjectByType<MainMenu>().SelectEncyclopedia();
            EncyclopediaBrowser? book = null;
            for (float end = Time.unscaledTime + 60f; book == null && Time.unscaledTime < end;) { yield return new WaitForSecondsRealtime(1f); book = SceneSingleton<EncyclopediaBrowser>.i; }
            if (book == null) { Fail("no encyclopedia"); Finish(); yield break; }
            yield return new WaitForSecondsRealtime(5f);
            book.SelectMissiles();
            yield return new WaitForSecondsRealtime(1f);
            var name = (TMPro.TMP_Text)AccessTools.Field(typeof(EncyclopediaBrowser), "unitName").GetValue(book);
            var list = (List<UnitDefinition>)AccessTools.Field(typeof(EncyclopediaBrowser), "browseList").GetValue(book);
            var seen = new List<string>();
            bool ours = false;
            for (int i = 0; i < list.Count; i++)
            {
                seen.Add(name.text);
                if (name.text.Contains("ARAD-58")) { ours = true; yield return new WaitForSecondsRealtime(1f); yield return Screen("encyclopedia"); }
                book.NextUnit(false);
                yield return new WaitForSecondsRealtime(0.35f);
            }
            Line($"Encyclopedia, {list.Count} missiles: {string.Join(", ", seen)}");
            if (!ours) Fail("the ARAD-58 isn't in the encyclopedia");
            if (_errors > 0) Fail($"{_errors} errors in the game's log, the first: {_error}");
            Verdict();
            Finish();
        }

        /// <summary>When the mod couldn't be added there is no mission to test in, only the message on the main menu: a picture of that.</summary>
        internal static IEnumerator Look(string what)
        {
            yield return new WaitForSecondsRealtime(1.5f);
            yield return new WaitForEndOfFrame();
            var dir = Path.Combine(Paths.BepInExRootPath, "MercatorStealthPods-selftest");
            Directory.CreateDirectory(dir);
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(dir, "missing.jpg"), tex.EncodeToJPG(85));
            File.WriteAllText(Path.Combine(dir, "selftest.txt"), what + "\nDONE\n");
            Plugin.SelfTestRun.Value = false;
            if (Plugin.SelfTestQuit.Value) Application.Quit();
        }

        /// <summary>One on its way home: how far off, how fast, and whether it has to wait for its turn.</summary>
        private static string Homing(Drone d, Flight f) => d.Craft?.pilots[0]?.currentState is RecoveryPilot r && f.Mother != null && f.Mother.TryGetComponent<Deck>(out var deck)
            ? $" ({Vector3.Distance(d.Craft.transform.position, f.Mother.transform.position) / 1000f:0.0} km off, {d.Craft.speed:0} m/s, {d.Craft.radarAlt:0} m up{(r.Guided ? ", guided" : deck.Waiting(r) ? ", waits for its turn" : "")})" : "";

        private static string List(Flight f) => string.Join("; ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Name} {d.Now}{Homing(d, f)}{(d.After != null ? " " + Hammerheads.Called(d.After) : "")} [{d.Craft.pilots[0]?.currentState?.GetType().Name}] {d.Arms} {d.Fuel * 100f:0}%"));

        /// <summary>Looks on from the first launch.</summary>
        private System.Func<Aircraft, IEnumerator>? _aloft;

        private IEnumerator Airborne(AircraftDefinition def, FactionHQ hq, Airbase? home, Loadout loadout, float up, System.Action<Aircraft, Flight, List<Aircraft>> then)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, loadout, x => a = x, new Vector3(0f, up, 0f));
            if (a == null) { Fail("no Mercator for the orders"); yield break; }
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(3f);
            var drones = new List<Aircraft>();
            if (_aloft != null) StartCoroutine(_aloft(a));
            yield return Out(a, drones);
            yield return new WaitForSeconds(3f);
            var f = Flight.Of(a);
            // (with many copies at once the last one can come out a moment after they were counted)
            drones.AddRange(FindObjectsByType<Aircraft>(FindObjectsSortMode.None).Where(x => !drones.Contains(x) && !x.disabled && x.definition.jsonKey == "UCAV1" && Flight.Find(x, out var its, out _) && its == f));
            if (drones.Count == 0) yield break;
            if (f == null) { Fail("the Mercator keeps no list of its drones"); yield break; }
            Line($"  {drones.Count} launched, on the list: {List(f)}");
            if (f.Out.Count != drones.Count) Fail($"{f.Out.Count} on the list, {drones.Count} launched");
            then(a, f, drones);
        }

        private int _homeSaid;
        private static PersistentID Unseen;
        private static bool Blind(PersistentID id) => !id.Equals(Unseen);

        /// <summary>Takes a missile out of the world, but not in the same moment: for up to a second the game's cockpit screen still looks at it.</summary>
        private static void Away(Missile m)
        {
            m.Networkdisabled = true;
            m.transform.position += Vector3.up * 9000f;
            if (m.rb != null) m.rb.position = m.transform.position;
            Destroy(m.gameObject, 2.5f);
        }

        // ---------- the wheel, and the list ----------

        /// <summary>The text in the middle of the wheel, line by line as the circle breaks it; and whether that is inside a word.</summary>
        private static string Lines(RadialMenuMain menu, out bool broken, string? instead = null)
        {
            var text = Wheel.TextOf ?? (TMPro.TMP_Text)AccessTools.Field(typeof(RadialMenuMain), "selectedActionText").GetValue(menu);
            string was = text.text;
            if (instead != null) text.text = instead;
            text.ForceMeshUpdate();
            var info = text.textInfo;
            var lines = Enumerable.Range(0, info.lineCount).Select(l => new string(Enumerable.Range(info.lineInfo[l].firstCharacterIndex, info.lineInfo[l].characterCount).Select(i => info.characterInfo[i].character).ToArray())).ToList();
            broken = lines.Zip(lines.Skip(1), (x, y) => x.Length > 0 && y.Length > 0 && char.IsLetterOrDigit(x[x.Length - 1]) && char.IsLetterOrDigit(y[0])).Any(b => b);
            if (instead != null) { text.text = was; text.ForceMeshUpdate(); }
            return string.Join(" / ", lines.Select(l => l.Trim()));
        }

        private IEnumerator WheelTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1200f, (x, y, _) => (a, f) = (x, y));
            if (f == null) yield break;
            var menu = SceneSingleton<RadialMenuMain>.i;
            if (menu == null) { Fail("no radial menu"); yield break; }
            // from the cockpit: in the outside views the game hides its HUD, and its menu with it
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            yield return new WaitForSecondsRealtime(1f);
            Line("The list on the screen:\n" + StatusPanel.Shown);
            if (!StatusPanel.Shown.Contains("HAMMERHEADS") || f.Out.Any(d => !StatusPanel.Shown.Contains($"{d.Number} {d.Name}"))) Fail("the list on the screen isn't right");
            yield return Screen("orders list");
            // our key must be one the game leaves free: what each key does there by default
            var keys = new List<(KeyCode key, string does)>();
            foreach (var category in Rewired.ReInput.mapping.MapCategories)
                foreach (var layout in Rewired.ReInput.mapping.KeyboardLayouts)
                    if (Rewired.ReInput.mapping.GetKeyboardMapInstance(category.id, layout.id) is Rewired.KeyboardMap map)
                        foreach (var e in map.AllMaps) keys.Add((e.keyCode, $"{(e.modifierKeyFlags != Rewired.ModifierKeyFlags.None ? e.modifierKeyFlags + "+" : "")}{Rewired.ReInput.mapping.GetAction(e.actionId)?.name}"));
            Line("Keys of the game: " + string.Join(", ", keys.GroupBy(k => k.key).OrderBy(g => g.Key.ToString()).Select(g => $"{g.Key} {string.Join("/", g.Select(k => k.does).Distinct())}")));
            var taken = keys.Where(k => k.key == (KeyCode)Plugin.WheelKey.DefaultValue).Select(k => k.does).Distinct().ToList();
            if (keys.Count == 0 || taken.Count > 0) Fail(keys.Count == 0 ? "the game's keys can't be read" : $"the key {Plugin.WheelKey.DefaultValue} is the game's own: {string.Join(", ", taken)}");
            // by our key: hold, point at "escort", let go
            Wheel.TestHold = true;
            yield return new WaitForSecondsRealtime(0.6f);
            if (!Wheel.IsOpen) Fail("the wheel didn't open by its key");
            Line($"Wheel open: {Wheel.IsOpen}, in the middle: {Wheel.Text.Replace('\n', ' ')}");
            Wheel.TestPoint = new Vector2(0.9f, 0.5f);
            yield return new WaitForSecondsRealtime(0.5f);
            Line($"  pointing right: {Wheel.Text}");
            if (!Wheel.Text.StartsWith("Escort me")) Fail($"pointing at \"Escort me\" shows \"{Wheel.Text}\"");
            yield return Screen("orders wheel by key");
            // every text it can show: no word may be broken in two by the circle
            var shown = new List<string>();
            void Read(string? instead = null) { string s = Lines(menu, out bool broken, instead); shown.Add(s); if (broken) Fail($"the wheel breaks a word: \"{s}\""); }
            Lines(menu, out bool sees, "HammerheadsHammerheads");
            if (!sees) Fail("the check for broken words sees none");
            for (int i = 0; i < 6; i++)
            {
                Wheel.TestPoint = new Vector2(Mathf.Sin(i * 60f * Mathf.Deg2Rad), Mathf.Cos(i * 60f * Mathf.Deg2Rad)) * 0.9f;
                yield return new WaitForSecondsRealtime(0.12f);
                Read();
            }
            Wheel.TestPoint = new Vector2(-0.9f, 0f); yield return new WaitForSecondsRealtime(0.12f); Read();
            int start = f.Pick;
            do { yield return null; yield return null; Read(); f.PickNext(); } while (f.Pick != start && shown.Count < 40);
            foreach (string key in new[] { Hammerheads.A2A, Hammerheads.A2G, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Jammer, Hammerheads.Guardian, Hammerheads.Hunter })
                foreach (string who in new[] { "", " x8", "8 " }) Read(Wheel.To(who == "8 " ? who + Hammerheads.ShortName(key) : Hammerheads.ShortName(key) + who));
            Read(Wheel.Entry);
            if (shown.Any(s => s.StartsWith("ORDERS TO") && s.Split('/').Length != 2) || shown.Last() != "Hammerheads") Fail("a name on the wheel takes more than one line");
            Line($"  its texts: {string.Join(" | ", shown.Distinct())}; the entry without its smaller letters: {Lines(menu, out _, "Hammerheads")}");
            Wheel.TestPoint = new Vector2(0.9f, 0.5f);
            yield return new WaitForSecondsRealtime(0.3f);
            Wheel.TestHold = false;
            yield return new WaitForSecondsRealtime(0.4f);
            Wheel.TestPoint = null;
            if (f.Out.Any(d => d.Standing != Order.Escort)) Fail("the order from the wheel wasn't given to all of them");
            // choosing: resting on it goes on through them; the order then is for that one only
            Wheel.TestHold = true;
            Wheel.TestPoint = new Vector2(-0.8f, 0.55f);
            yield return new WaitForSecondsRealtime(1.3f);
            Line($"  resting on \"choose\": {Wheel.Text.Replace('\n', ' ')}");
            yield return Screen("orders wheel choosing");
            int picked = f.Out.Count(f.Picked);
            Wheel.TestPoint = new Vector2(0f, -1f);
            yield return new WaitForSecondsRealtime(0.3f);
            string chosen = Wheel.Text;
            Wheel.TestHold = false;
            yield return new WaitForSecondsRealtime(0.4f);
            Wheel.TestPoint = null;
            int homeward = f.Out.Count(d => d.Homeward);
            Line($"  then \"{chosen}\" to {picked}: {homeward} were told");
            if (picked == f.Out.Count || homeward != picked) Fail("the order didn't go to the ones chosen");
            yield return WaysTest(a, f, menu, hq);
            Release();
        }

        /// <summary>A gamepad, a hat, a mouse that aren't there: what the game reads from them.</summary>
        private static class Pad
        {
            internal static bool Pressed, Held;
            internal static Vector2 Stick, Mouse;
            private static Vector2 _step; private static int _when = -1;
            /// <summary>A push of the hat: down in the next picture only.</summary>
            internal static void Step(Vector2 way) => (_step, _when) = (way, Time.frameCount + 1);
            private static bool Button(string actionName, ref bool __result) { if (actionName != "Radial Menu") return actionName != "Weapon Wheel"; __result = Held; return false; }
            private static bool Timed(string actionName, ref bool __result) { if (actionName != "Radial Menu") return actionName != "Weapon Wheel"; (__result, Pressed) = (Pressed, false); return false; }
            private static bool Axis(string actionName, ref float __result)
            {
                switch (actionName)
                {
                    case "Radial Menu Horizontal": __result = Stick.x; return false;
                    case "Radial Menu Vertical": __result = -Stick.y; return false;
                    case "Pan View": __result = Mouse.x * Time.unscaledDeltaTime * 60f; return false;             // as far as a hand moves it, however long the picture took
                    case "Tilt View": __result = -Mouse.y * Time.unscaledDeltaTime * 60f; return false;
                    default: return true;
                }
            }
            private static bool Down(string actionName, ref bool __result) => Push(actionName, 1f, ref __result);
            private static bool Back(string actionName, ref bool __result) => Push(actionName, -1f, ref __result);
            private static bool Push(string actionName, float side, ref bool result)
            {
                if (actionName != "Radial Menu Horizontal" && actionName != "Radial Menu Vertical") return true;
                result = Time.frameCount == _when && (actionName.EndsWith("Horizontal") ? _step.x : _step.y) * side > 0.5f;
                return false;
            }
            internal static void Plug(Harmony harmony)
            {
                HarmonyMethod By(string name) => new HarmonyMethod(AccessTools.Method(typeof(Pad), name));
                harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetButton", new[] { typeof(string) }), By(nameof(Button)));
                harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetButtonTimedPressDown", new[] { typeof(string), typeof(float) }), By(nameof(Timed)));
                harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetAxis", new[] { typeof(string) }), By(nameof(Axis)));
                harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetButtonDown", new[] { typeof(string) }), By(nameof(Down)));
                harmony.Patch(AccessTools.Method(typeof(Rewired.Player), "GetNegativeButtonDown", new[] { typeof(string) }), By(nameof(Back)));
            }
        }

        private static readonly List<Order> Given = new List<Order>();
        private static readonly List<string> GivenKinds = new List<string>();
        private static int Launches;
        private static void All_() => Launches++;
        private static void Give(Order order, string kind) { Given.Add(order); GivenKinds.Add(kind); }

        /// <summary>Every order, given in every way a player may do it, in the cockpit, from outside and over the map: it has to arrive each time.</summary>
        private IEnumerator WaysTest(Aircraft a, Flight f, RadialMenuMain menu, FactionHQ hq, bool classes = false)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            GroundVehicle? Truck() => new[] { 0f, 45f, -45f, 90f, -90f, 135f, -135f, 180f }.Select(b => Trucks(a, enemy, 1, out _, b).FirstOrDefault()).FirstOrDefault(t => t != null);
            var target = Truck();
            if (target == null) { Fail("no target for the orders"); yield break; }
            var harmony = new Harmony(Plugin.Guid + ".pad");
            Pad.Plug(harmony);
            harmony.Patch(AccessTools.Method(typeof(Flight), nameof(Flight.Give)), new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(Give))));
            harmony.Patch(AccessTools.Method(typeof(Flight), nameof(Flight.LaunchAll)), new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(All_))));
            Wheel.TestNoArrow = true;
            var cams = SceneSingleton<CameraStateManager>.i;
            var state = AccessTools.Field(typeof(RadialMenuMain), "currentState");
            int control = PlayerSettings.radialControl;
            // as long as that, and at least a few pictures: what nobody could see was never pressed
            IEnumerator For(float s) { float end = Time.unscaledTime + s; for (int k = 0; k < 3 || Time.unscaledTime < end; k++) yield return null; }
            Vector2 Way(float angle) => new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));
            // (the sixth is "launch all", between the last two)
            float Deg(int o) => o == 5 ? 270f : o * 60f;
            float entry = 0f;
            bool cockpit = true;
            IEnumerator Opened(float most) { for (float end = Time.unscaledTime + most; Time.unscaledTime < end && !Wheel.IsOpen;) yield return null; }

            IEnumerator Key(int o) { Wheel.TestHold = true; yield return For(0.08f); Wheel.TestPoint = Way(Deg(o)) * 0.8f; yield return For(0.5f); Wheel.TestHold = false; yield return For(0.05f); Wheel.TestPoint = null; }
            IEnumerator KeyTapped(int o) { Wheel.TestHold = true; yield return For(0.08f); Wheel.TestHold = false; yield return For(0.25f); Wheel.TestPoint = Way(Deg(o)) * 0.8f; yield return For(0.15f); Wheel.TestHold = true; yield return For(0.05f); Wheel.TestHold = false; Wheel.TestPoint = null; }
            // hold the button, rest on the entry until the wheel opens; outside it opens straight away
            IEnumerator Into()
            {
                (Pad.Pressed, Pad.Held) = (true, true);
                yield return For(0.08f);
                if (!cockpit) { yield return Opened(0.5f); yield break; }
                if (PlayerSettings.radialControl == 0) Pad.Stick = Way(entry) * 0.95f;
                else if (PlayerSettings.radialControl == 1) Pad.Mouse = Way(entry) * 0.5f;
                else { Pad.Step(Vector2.up); yield return For(0.06f); Pad.Step(Vector2.left); }
                yield return Opened(1.2f);
                if (!Wheel.IsOpen) Wheel.Diary.Add($"not opened: the game's menu {state.GetValue(menu)}, on {((RadialMenuAction)AccessTools.Field(typeof(RadialMenuMain), "selectedAction").GetValue(menu))?.DisplayName}, place {AccessTools.Field(typeof(RadialMenuMain), "currentIndex").GetValue(menu)}");
                Pad.Mouse = Vector2.zero;
            }
            IEnumerator Stick(int o) { yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(Deg(o)) * 0.95f; yield return For(0.1f); Pad.Held = false; yield return For(0.05f); Pad.Stick = Vector2.zero; }
            IEnumerator StickRound(int o)
            {
                yield return Into();                                            // never back in the middle: round along the edge
                if (cockpit) for (int k = 0; k <= 8; k++) { Pad.Stick = Way(entry + Mathf.DeltaAngle(entry, Deg(o)) * k / 8f) * 0.95f; yield return null; }
                Pad.Stick = Way(Deg(o)) * 0.95f; yield return For(0.1f); Pad.Held = false; yield return For(0.05f); Pad.Stick = Vector2.zero;
            }
            IEnumerator StickFirst(int o) { yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(Deg(o)) * 0.95f; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.5f); Pad.Held = false; }
            IEnumerator Tapped(int o)
            {
                (Pad.Pressed, Pad.Held) = (true, true); yield return For(0.06f);
                if (cockpit) Pad.Stick = Way(entry) * 0.95f;
                // (nobody lets go of an entry before it is there to be seen)
                if (cockpit) for (float end = Time.unscaledTime + 1f; Wheel.Text != Wheel.Entry && !Wheel.IsOpen && Time.unscaledTime < end;) yield return null; else yield return Opened(0.5f);
                Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.1f);
                Pad.Stick = Way(Deg(o)) * 0.95f; yield return For(0.2f); Pad.Stick = Vector2.zero;
            }
            IEnumerator Mouse(int o) { yield return Into(); yield return For(0.08f); Pad.Mouse = Way(Deg(o)) * 2f; yield return For(0.2f); Pad.Mouse = Vector2.zero; yield return For(0.3f); Pad.Held = false; }
            var pushes = new[] { new[] { Vector2.up }, new[] { Vector2.right, Vector2.up }, new[] { Vector2.right }, new[] { Vector2.down }, new[] { Vector2.left, Vector2.down }, new[] { Vector2.left, Vector2.left } };
            IEnumerator Hat(int o) { yield return Into(); foreach (var p in pushes[o]) { yield return For(0.06f); Pad.Step(p); } yield return For(0.5f); Pad.Held = false; }

            // ---- the classes: rest on "come home" until they come, then to one of them (that many degrees round), or let go
            IEnumerator Until(bool offers, float most) { for (float end = Time.unscaledTime + most; Time.unscaledTime < end && Wheel.Offers.Count > 0 != offers;) yield return null; }
            IEnumerator KeyC(float? to)
            {
                Wheel.TestHold = true; yield return For(0.08f); Wheel.TestPoint = Way(180f) * 0.8f; yield return Until(true, 2f); yield return For(0.25f);
                if (to != null) { Wheel.TestPoint = Way(to.Value) * 0.8f; yield return For(0.25f); }
                Wheel.TestHold = false; yield return For(0.05f); Wheel.TestPoint = null;
            }
            IEnumerator KeyTappedC(float? to)
            {
                Wheel.TestHold = true; yield return For(0.08f); Wheel.TestHold = false; yield return For(0.2f); Wheel.TestPoint = Way(180f) * 0.8f; yield return Until(true, 2f); yield return For(0.25f);
                if (to != null) { Wheel.TestPoint = Way(to.Value) * 0.8f; yield return For(0.25f); }
                Wheel.TestHold = true; yield return For(0.05f); Wheel.TestHold = false; Wheel.TestPoint = null;
            }
            IEnumerator StickC(float? to)
            {
                yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(180f) * 0.95f; yield return Until(true, 2f); yield return For(0.3f);
                Pad.Stick = Vector2.zero; yield return For(0.1f);
                if (to != null) { Pad.Stick = Way(to.Value) * 0.95f; yield return For(0.15f); }
                Pad.Held = false; yield return For(0.05f); Pad.Stick = Vector2.zero;
            }
            IEnumerator StickRoundC(float? to)
            {
                yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(180f) * 0.95f; yield return Until(true, 2f); yield return For(0.2f);
                if (to != null) { for (int k = 0; k <= 12; k++) { Pad.Stick = Way(180f + Mathf.DeltaAngle(180f, to.Value) * k / 12f) * 0.95f; yield return null; } yield return For(0.15f); }
                Pad.Held = false; yield return For(0.05f); Pad.Stick = Vector2.zero;
            }
            IEnumerator TappedC(float? to)
            {
                (Pad.Pressed, Pad.Held) = (true, true); yield return For(0.06f);
                if (cockpit) Pad.Stick = Way(entry) * 0.95f;
                if (cockpit) for (float end = Time.unscaledTime + 1f; Wheel.Text != Wheel.Entry && !Wheel.IsOpen && Time.unscaledTime < end;) yield return null; else yield return Opened(0.5f);
                Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.1f);
                Pad.Stick = Way(180f) * 0.95f; yield return Until(true, 2f); yield return For(0.2f); Pad.Stick = Vector2.zero; yield return For(0.15f);
                if (to == null) { yield return For(1.4f); yield break; }          // let go there: after a moment that is the order
                Pad.Stick = Way(to.Value) * 0.95f; yield return For(0.2f); Pad.Stick = Vector2.zero;
            }
            IEnumerator MouseC(float? to)
            {
                yield return Into(); yield return For(0.08f); Pad.Mouse = Way(180f) * 2f; yield return For(0.2f); Pad.Mouse = Vector2.zero; yield return Until(true, 2f); yield return For(0.2f);
                if (to != null) { Pad.Mouse = Way(to.Value) * 2f; yield return For(0.2f); Pad.Mouse = Vector2.zero; yield return For(0.2f); }
                Pad.Held = false;
            }
            IEnumerator HatC(float? to)
            {
                yield return Into(); yield return For(0.06f); Pad.Step(Vector2.down); yield return Until(true, 2f); yield return For(0.2f);
                if (to != null) { Pad.Step(Vector2.right); yield return For(0.2f); }
                Pad.Held = false;
            }

            var orders = new[] { Order.Attack, Order.Escort, Order.Hold, Order.Home, Order.Hunt };
            // (attacking, they may be through with it, or out of weapons, before anybody looks)
            bool Took(Drone d, Order o) => o switch { Order.Attack => true, Order.Home => d.Homeward, _ => d.Standing == o && d.Told && !d.Homeward && d.Targets.Count == 0 };
            // (nobody is aboard here: "launch all" comes to nothing, but it has to arrive, and nobody out there may take it for an order)
            int given = 0, came = 0;
            var views = new[] { "cockpit", "outside", "map" };
            var chosen_ = views.Where(v => Plugin.SelfTestParts.Value.Contains("view " + v)).ToArray();       // (one of them at a time takes less long)
            foreach (string view in chosen_.Length > 0 ? chosen_ : views)
            {
                cockpit = view == "cockpit";
                if (view == "map") { cams.SwitchState(cams.cockpitState); yield return For(0.3f); SceneSingleton<DynamicMap>.i.Maximize(); } else cams.SwitchState(cockpit ? (CameraBaseState)cams.cockpitState : cams.orbitState);
                yield return For(0.8f);
                menu.OpenMenu(); menu.CloseMenu();
                var entries = (List<RadialMenuAction>)AccessTools.Field(typeof(RadialMenuMain), "allowedActionsMain").GetValue(menu);
                int at = entries.FindIndex(e => e.DisplayName == Wheel.Entry);
                if (at < 0) { Fail("the radial menu has no entry for the Hammerheads"); yield break; }
                entry = at * 360f / entries.Count;
                Line($"Orders in every way, {view}: the game's menu is {(menu.isActiveAndEnabled ? "there" : "switched off")}{(cockpit ? $": {string.Join(", ", entries.Select(e => e.DisplayName))}; ours at {entry:0} degrees" : "")}");
                if (menu.isActiveAndEnabled != cockpit) Fail($"the game's menu isn't as expected ({view})");
                if (!cockpit)
                {
                    Wheel.TestHold = true; yield return For(0.3f); Wheel.TestPoint = Way(120f) * 0.8f; yield return For(0.4f);
                    yield return Screen($"orders wheel {view}");
                    Wheel.TestHold = false; yield return For(0.2f); Wheel.TestPoint = null;
                }
                if (classes)
                {
                    foreach (var (name, mode, way) in Plugin.SelfTestParts.Value.Contains("hat") ? new (string, int, System.Func<float?, IEnumerator>)[] { ("hat", 2, HatC), ("stick", 0, StickC), ("hat", 2, HatC) } : new (string, int, System.Func<float?, IEnumerator>)[] { ("key held, mouse", control, KeyC), ("key tapped", control, KeyTappedC), ("stick", 0, StickC), ("stick along the edge", 0, StickRoundC), ("tapped, then a flick", 0, TappedC), ("mouse mode", 1, MouseC), ("hat", 2, HatC) })
                    {
                        PlayerSettings.radialControl = mode;
                        var missed = new List<string>();
                        var offered = Deck.Offered(a).Prepend("").ToList();
                        float each = 360f / offered.Count;
                        foreach (string? want in name == "key held, mouse" || name == "stick along the edge" ? offered.Skip(1).Select(o => (string?)o).Prepend(null) : new[] { null, Hammerheads.Strike, Hammerheads.Hunter, Hammerheads.A2A })
                        {
                            if (name == "hat" && (want == Hammerheads.Strike || want == Hammerheads.Hunter)) continue;
                            string kind = want == null ? "" : name == "hat" ? offered[(int)(Mathf.Repeat(90f - 180f + each / 2f, 360f) / each)] : want;
                            (Pad.Pressed, Pad.Held, Pad.Stick, Pad.Mouse, Wheel.TestHold, Wheel.TestPoint) = (false, false, Vector2.zero, Vector2.zero, false, null);
                            foreach (var d in f.Out) f.Do(d, Order.Hold, new List<Unit>(), a.GlobalPosition());
                            Given.Clear(); GivenKinds.Clear(); Wheel.Diary.Clear();
                            yield return way(want == null ? (float?)null : 180f + offered.IndexOf(kind) * each);
                            yield return For(0.12f);
                            given++;
                            if (Given.Count == 1 && Given[0] == Order.Home && GivenKinds[0] == kind && f.Out.All(d => d.Homeward && d.Next == (d.Kind == kind ? "" : kind)) && !Wheel.IsOpen && (int)state.GetValue(menu) == 0) came++;
                            else missed.Add($"{(kind == "" ? "come home, nothing chosen" : Hammerheads.ShortName(kind))} (given: {string.Join("+", Given.Zip(GivenKinds, (g, k) => g + " " + k))}{(Wheel.IsOpen ? ", still open: " + Wheel.Text.Replace('\n', ' ') : "")}; {string.Join(", ", Wheel.Diary)})");
                            for (float end = Time.unscaledTime + 9f; Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
                        }
                        Line($"  {name}: {(missed.Count == 0 ? "all arrive" : "MISSED " + string.Join(", ", missed))}");
                    }
                    if (view == "map") SceneSingleton<DynamicMap>.i.Minimize();
                    continue;
                }
                foreach (var (name, mode, way) in new (string, int, System.Func<int, IEnumerator>)[] { ("key held, mouse", control, Key), ("key tapped", control, KeyTapped), ("stick", 0, Stick), ("stick along the edge", 0, StickRound), ("stick let go first", 0, StickFirst), ("tapped, then a flick", 0, Tapped), ("mouse mode", 1, Mouse), ("hat", 2, Hat) })
                {
                    PlayerSettings.radialControl = mode;
                    var missed = new List<string>();
                    for (int o = 0; o < 6; o++)
                    {
                        (Pad.Pressed, Pad.Held, Pad.Stick, Pad.Mouse, Wheel.TestHold, Wheel.TestPoint) = (false, false, Vector2.zero, Vector2.zero, false, null);
                        if (target == null || target.disabled) target = Truck();     // (they do attack it)
                        if (target == null) { Fail("no more targets for the orders"); yield break; }
                        hq.RpcUpdateTrackingInfo(target.persistentID);
                        a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(target);
                        foreach (var d in f.Out) f.Do(d, o < 5 && orders[o] == Order.Hold ? Order.Escort : Order.Hold, new List<Unit>(), a.GlobalPosition());
                        float stall = 0f; bool watching = true;
                        IEnumerator Stalls() { while (watching) { stall = Mathf.Max(stall, Time.unscaledDeltaTime); yield return null; } }
                        StartCoroutine(Stalls());
                        Given.Clear(); Launches = 0;
                        yield return way(o);
                        yield return For(0.12f);
                        watching = false;
                        given++;
                        if (o == 1 && name == "stick" && view != "cockpit") yield return Screen($"order given {view}");
                        if (o == 5)
                        {
                            if (Given.Count == 0 && Launches == 1 && f.Out.All(d => d.Standing == Order.Hold && !d.Homeward) && !Wheel.IsOpen) came++; else missed.Add($"launch all (given: {string.Join("+", Given)}; {Launches} times launch all)");
                        }
                        else if (f.Out.Count > 0 && Given.Count == 1 && Launches == 0 && Given[0] == orders[o] && f.Out.All(d => Took(d, orders[o])) && !Wheel.IsOpen && (int)state.GetValue(menu) == 0) came++;
                        else missed.Add($"{orders[o]} (given: {string.Join("+", Given)}; {f.Out.Count(d => Took(d, orders[o]))} of {f.Out.Count}{(Wheel.IsOpen ? ", still open" : "")}{((int)state.GetValue(menu) != 0 ? ", the game's menu is open" : "")}, longest picture {stall * 1000f:0} ms)");
                        for (float end = Time.unscaledTime + 9f; Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
                    }
                    Line($"  {name}: {(missed.Count == 0 ? "all six arrive" : "MISSED " + string.Join(", ", missed))}");
                }
                if (view == "map") SceneSingleton<DynamicMap>.i.Minimize();
            }
            PlayerSettings.radialControl = 0;
            if (classes)
            {
                // "back": to the orders again, and one of those; let go on it: nothing
                cockpit = true;
                cams.SwitchState(cams.cockpitState);
                yield return For(0.8f);
                foreach (var d in f.Out) f.Do(d, Order.Hold, new List<Unit>(), a.GlobalPosition());
                Given.Clear();
                yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(180f) * 0.95f; yield return Until(true, 2f); Pad.Stick = Vector2.zero; yield return For(0.1f);
                yield return Screen("orders wheel classes");
                Pad.Stick = Way(180f + 3f * 360f / Wheel.Offers.Count) * 0.95f; yield return For(0.3f); yield return Screen("orders wheel class chosen");
                string chosen = Wheel.Text.Replace('\n', ' ');
                Pad.Stick = Vector2.down * 0.95f; yield return Until(false, 2f); bool back = Wheel.IsOpen && Wheel.Offers.Count == 0;
                Pad.Stick = Vector2.zero; yield return For(0.1f); Pad.Stick = Way(60f) * 0.95f; yield return For(0.15f); Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.1f);
                bool escorts = Given.Count == 1 && Given[0] == Order.Escort;
                Given.Clear();
                yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(180f) * 0.95f; yield return Until(true, 2f); Pad.Stick = Vector2.zero; yield return For(0.1f);
                Pad.Stick = Vector2.down * 0.95f; yield return For(0.15f); Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.3f);
                bool none = Given.Count == 0 && !Wheel.IsOpen;
                Line($"  \"{chosen}\"; back to the orders: {back}, then the escort: {escorts}; let go on \"back\", nothing ordered: {none}");
                Line($"  {came} of {given} orders arrived; the real mouse, kept out of it, moved {Wheel.TestMoved:0} pixels meanwhile");
                if (!back || !escorts || !none) Fail("\"back\" on the page of classes doesn't work");
                if (came != given) Fail($"{given - came} of {given} orders with a class didn't arrive");
                harmony.UnpatchSelf();
                (PlayerSettings.radialControl, Wheel.TestNoArrow) = (control, false);
                Destroy(target!.gameObject);
                yield break;
            }
            // the stick on the edge of our entry in the game's menu, left there or let go: nobody has chosen what lies there on the wheel
            cockpit = true;
            cams.SwitchState(cams.cockpitState);
            yield return For(0.8f);
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            foreach (float off in new[] { -29f, -20f, 20f, 29f })
                foreach (bool tap in new[] { false, true })
                {
                    Given.Clear(); Launches = 0; Wheel.Diary.Clear();
                    float where = entry; entry += off;
                    if (tap)
                    {
                        (Pad.Pressed, Pad.Held) = (true, true); yield return For(0.06f); Pad.Stick = Way(entry) * 0.95f;
                        for (float end = Time.unscaledTime + 1f; Wheel.Text != Wheel.Entry && !Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
                        Pad.Held = false; yield return For(0.15f); Pad.Stick = Vector2.zero; yield return For(0.3f);
                    }
                    else { yield return Into(); yield return For(0.4f); Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.2f); }
                    entry = where;
                    bool opened = Wheel.IsOpen || Wheel.Diary.Count > 0;
                    if (Given.Count > 0 || Launches > 0 || !opened) Fail($"the stick {off:0} degrees beside the middle of our entry, {(tap ? "tapped" : "held")}: {(opened ? "" : "not opened; ")}ordered {string.Join("+", Given)}, {Launches} times launch all; {string.Join(", ", Wheel.Diary)}");
                    for (float end = Time.unscaledTime + 9f; Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
                }
            Line("  the stick left on the edges of our entry: looked at");
            // a hat's old ways: left is "choose", left and up "attack"
            PlayerSettings.radialControl = 2; Given.Clear(); Launches = 0;
            yield return Into(); yield return For(0.06f); Pad.Step(Vector2.left); yield return For(0.1f); string left_ = Wheel.Text.Split('\n')[0];
            Pad.Step(Vector2.up); yield return For(0.1f); string up_ = Wheel.Text.Split('\n')[0];
            Pad.Held = false; yield return For(0.2f);
            Line($"  hat: left \"{left_}\", then up \"{up_}\"");
            if (!left_.StartsWith("ORDERS TO") || !up_.StartsWith("Attack") || Launches > 0) Fail("the hat's old ways lead somewhere else");
            PlayerSettings.radialControl = 0;
            for (float end = Time.unscaledTime + 9f; Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
            // nothing chosen: nothing ordered; and the button pressed again over the open wheel must not open the game's own menu
            cockpit = true;
            cams.SwitchState(cams.cockpitState);
            yield return For(0.8f);
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.7f); Pad.Held = false; yield return For(0.2f);
            bool harmless = f.Out.All(d => d.Standing == Order.Escort && !d.Homeward) && !Wheel.IsOpen;
            Wheel.TestHold = true; yield return For(0.08f); Wheel.TestHold = false; yield return For(0.1f);
            bool stays = Wheel.IsOpen;
            (Pad.Pressed, Pad.Held) = (true, true); yield return For(0.4f);
            bool shut = (int)state.GetValue(menu) == 0;
            Pad.Held = false; yield return For(0.2f);
            // a class, then the order for it
            for (float end = Time.unscaledTime + 9f; Wheel.IsOpen && Time.unscaledTime < end;) yield return null;
            yield return Into(); Pad.Stick = Vector2.zero; yield return For(0.08f); Pad.Stick = Way(300f) * 0.95f; yield return For(1.0f);
            string who = Wheel.Text.Replace('\n', ' ');
            int picked = f.Out.Count(f.Picked);
            Pad.Held = false; yield return For(0.1f); Pad.Stick = Vector2.zero; yield return For(0.15f);                          // let go on it: it stays open for the order
            Pad.Stick = Way(120f) * 0.95f; yield return For(0.2f); Pad.Stick = Vector2.zero; yield return For(0.2f);
            int told = f.Out.Count(d => d.Standing == Order.Hold);
            Line($"  nothing chosen, nothing ordered: {harmless}; tapped it stays open: {stays}, with the game's menu shut: {shut}; {who}, then hold: {told} of {f.Out.Count} told");
            if (!harmless || !stays || !shut || picked == f.Out.Count || told != picked) Fail("the wheel doesn't do what it should with nothing, or with some chosen");
            Line($"  {came} of {given} orders arrived; the real mouse, kept out of it, moved {Wheel.TestMoved:0} pixels meanwhile");
            if (came != given) Fail($"{given - came} of {given} orders from the wheel didn't arrive");
            harmony.UnpatchSelf();
            PlayerSettings.radialControl = control;
            Wheel.TestNoArrow = false;
            if (target != null) Destroy(target.gameObject);
        }

        // ---------- beside the Mercator, and on the circle ----------

        private IEnumerator EscortTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line("Escort: " + f.Give(Order.Escort));
            Time.timeScale = 2.5f;
            float near = 9999f, apart = 9999f;
            string nearest = "";
            IEnumerator Watch(float seconds, bool measure)
            {
                (near, apart) = (9999f, 9999f);
                for (float t0 = Time.time, next = 0f; Time.time - t0 < seconds;)
                {
                    foreach (var d in f.Out)
                    {
                        float m = Vector3.Distance(d.Craft.transform.position, a.transform.position);
                        if (measure && Time.timeSinceLevelLoad - d.LaunchedAt > 14f && m < near) (near, nearest) = (m, $"{d.Number} {Rel(a, d.Craft)}");
                        foreach (var e in f.Out) if (e != d) apart = Mathf.Min(apart, Vector3.Distance(d.Craft.transform.position, e.Craft.transform.position));
                    }
                    if (Time.time - t0 > next) { next += 15f; Line($"  {Time.time - t0:0} s: {string.Join("; ", f.Out.Select(d => $"{d.Number} {Rel(a, d.Craft)} {d.Craft.speed:0} m/s {(d.Craft.pilots[0].currentState is EscortPilot p ? $"off {p.Off:0} m" : d.Craft.pilots[0].currentState?.GetType().Name)}"))} | Mercator {a.speed:0} m/s bank {Bank(a):0}"); }
                    yield return new WaitForFixedUpdate();
                }
            }
            float Off(Drone d) => d.Craft.pilots[0].currentState is EscortPilot p ? p.Off : 9999f;
            yield return Watch(100f, true);
            Line($"  beside the Mercator after 100 s: {string.Join(", ", f.Out.Select(d => $"{Off(d):0} m off"))}; nearest to it {near:0} m ({nearest}), to each other {apart:0} m");
            if (f.Out.Count != drones.Count || f.Out.Any(d => Off(d) > 60f)) Fail("an escort isn't in its place");
            if (near < 90f) Fail($"an escort came within {near:0} m of the Mercator");
            Time.timeScale = 1f;
            yield return Snap("escort from ahead", a.transform.TransformPoint(new Vector3(150f, 60f, 330f)), a.transform.position, 60f);
            yield return Snap("escort from the cockpit", a.transform.TransformPoint(new Vector3(0f, 6f, 20f)), a.transform.TransformPoint(new Vector3(180f, 25f, 100f)), 50f);
            Time.timeScale = 2.5f;
            TestPilot.Take(a).Bank = 28f;
            yield return Watch(60f, true);
            Line($"  in a turn, 28 degrees of bank: {string.Join(", ", f.Out.Select(d => $"{Off(d):0} m off"))}; nearest to it {near:0} m ({nearest}), to each other {apart:0} m");
            if (f.Out.Any(d => Off(d) > 160f)) Fail("an escort can't keep up in a turn");
            if (near < 80f) Fail($"in the turn an escort came within {near:0} m of the Mercator");
            TestPilot.Take(a).Bank = 0f;
            Line("Hold: " + f.Give(Order.Hold));
            yield return Watch(110f, false);
            Line($"  on the circle after 110 s: {string.Join(", ", f.Out.Select(d => $"{Off(d):0} m off, {d.Craft.GlobalPosition().y - d.Point.y:0} m above, {FastMath.Distance(d.Craft.GlobalPosition(), d.Point):0} m from the middle"))}; nearest to each other {apart:0} m; the Mercator is {FastMath.Distance(a.GlobalPosition(), f.Out[0].Point) / 1000f:0.0} km away");
            if (f.Out.Any(d => Off(d) > 350f)) Fail("a drone doesn't hold on its circle");
            if (apart < 15f) Fail($"two drones came within {apart:0} m of each other");
            // and when their Mercator is lost: they fight on, or find themselves a base
            f.Give(Order.Escort);
            yield return new WaitForSeconds(3f);
            var left = f.Out.Select(d => d.Craft).ToList();
            foreach (var pilot in a.pilots) if (pilot != null) pilot.SwitchState(null);
            // the game's camera hangs on what it follows, and would be cleared away with the wreck
            if (SceneSingleton<CameraStateManager>.i != null) SceneSingleton<CameraStateManager>.i.SetFollowingUnit(left[0]);
            a.NetworkunitState = Unit.UnitState.Destroyed; a.Networkdisabled = true;
            float close = float.MaxValue;
            for (float t0 = Time.time; Time.time - t0 < 55f;)
            {
                foreach (var x in left) foreach (var y in left) if (x != null && y != null && x != y && !x.disabled && !y.disabled) close = Mathf.Min(close, Vector3.Distance(x.transform.position, y.transform.position));
                yield return new WaitForFixedUpdate();
            }
            Line($"  55 s after the Mercator is lost: {string.Join(", ", left.Select(d => d == null || d.disabled ? "LOST" : $"{d.pilots[0].currentState?.GetType().Name} {d.radarAlt:0} m up"))}; never nearer to each other than {close:0} m; {f.Out.Count} on the list");
            if (left.Any(d => d == null || d.disabled) || f.Out.Count > 0) Fail("the escorts didn't get over the loss of their Mercator");
            if (left.Any(d => d != null && !d.disabled && d.pilots[0].currentState is EscortPilot)) Fail("an escort still waits for its lost Mercator");
            Time.timeScale = 1f;
            Release();
        }

        // ---------- one target, no other; and home ----------

        private IEnumerator OrdersTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            if (enemy == null) { Fail("no enemy"); yield break; }
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            var strike = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Strike));
            yield return Airborne(def, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? strike : null!)).ToList()), 900f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            // six trucks 9 km ahead, all of them known; one is the target
            var units = Trucks(a, enemy, 6, out var kind);
            var right = Vector3.Cross(Vector3.up, Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized);
            if (units.Count < 4) { Fail("no ground for the targets"); yield break; }
            Line("Told to escort first: " + f.Give(Order.Escort));
            // as orders arrive from another player: all of it but the wire
            int messages = 0;
            void Wire(byte station, Unit? about, GlobalPosition at) { messages++; if (station < a.weaponStations.Count || !Flight.Heard(a, station, about, at)) Fail("an order wasn't taken for one"); }
            var some = f.Out.Take(2).ToList();
            Flight.Send(Order.Hold, Flight.Mask(some.Select(d => d.Number)), new List<Unit>(), Wire);
            bool held = some.All(d => d.Standing == Order.Hold) && f.Out.Skip(2).All(d => d.Standing == Order.Escort) && FastMath.Distance(some[0].Point, a.GlobalPosition()) < 50f;
            Flight.Send(Order.Attack, Flight.Mask(f.Out.Select(d => d.Number)), units.Cast<Unit>().ToList(), Wire);
            bool attack = f.Out.All(d => d.Targets.Count == units.Count && units.All(u => d.Targets.Contains(u)));
            Flight.Send(Order.Escort, Flight.Mask(f.Out.Select(d => d.Number)), new List<Unit>(), Wire);
            Line($"Orders from another player: two of {f.Out.Count} hold: {held}; all attack {units.Count} targets: {attack}; {messages} messages");
            if (!held || !attack || f.Out.Any(d => d.Standing != Order.Escort || d.Targets.Count > 0) || messages != units.Count + 2) Fail("orders from another player don't arrive as they were given");
            Line("Attack with nothing selected: " + f.Give(Order.Attack));
            yield return new WaitForSeconds(6f);
            foreach (var u in units) hq.RpcUpdateTrackingInfo(u.persistentID);
            var target = units[2];
            a.weaponManager.ClearTargetList();
            a.weaponManager.AddTargetList(target);
            string said = f.Give(Order.Attack);
            Line($"Attack: {said}; {units.Count} {kind.unitName} 9 km ahead, the target is number 3");
            if (!f.Out.Any(d => d.Targets.Contains(target))) Fail("nobody took the order");
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f, done = -1f; int wrong = 0;
            while (Time.time - t0 < 150f && done < 0f)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                wrong += f.Out.Count(d => d.After != null && d.After != target);
                if (target == null || target.disabled) done = Time.time - t0;
                yield return new WaitForFixedUpdate();
            }
            Line($"  the target {(done < 0f ? "is still there" : $"was destroyed after {done:0} s")}; others lost: {units.Count(u => u != target && (u == null || u.disabled))}; looks at another one: {wrong}");
            if (done < 0f) Fail("the target ordered wasn't destroyed");
            if (units.Any(u => u != target && (u == null || u.disabled)) || wrong > 0) Fail("a drone went for a target it wasn't given");
            // back to what they were told before
            yield return new WaitForSeconds(25f);
            Line("  25 s later: " + List(f));
            if (f.Out.Any(d => d.Now != Doing.Escorting && d.Now != Doing.Returning && d.Now != Doing.Approach)) Fail("they didn't go back to escorting");
            // one that hides: it was seen, then never again, and isn't there any more when they come
            var hidden = units.FirstOrDefault(u => u != null && !u.disabled);
            if (hidden != null)
            {
                var blind = new Harmony(Plugin.Guid + ".blind");
                a.weaponManager.ClearTargetList();
                a.weaponManager.AddTargetList(hidden);
                hq.RpcUpdateTrackingInfo(hidden.persistentID);
                yield return new WaitForSeconds(0.5f);
                Line("Attack one that hides: " + f.Give(Order.Attack));
                Unseen = hidden.persistentID;
                blind.Patch(AccessTools.Method(typeof(FactionHQ), nameof(FactionHQ.RpcUpdateTrackingInfo)), new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(Blind))));
                yield return new WaitForSeconds(5f);
                hidden.transform.position += Vector3.up * 3f - right * 30000f;
                float from = Time.time;
                Time.timeScale = 2.5f;
                while (Time.time - from < 240f && f.Out.Any(d => d.Targets.Count > 0)) yield return new WaitForFixedUpdate();
                yield return new WaitForSeconds(3f);
                Line($"  given up after {Time.time - from - 3f:0} s; {f.Out.Count(d => d.Craft.pilots[0].currentState is EscortPilot)} of {f.Out.Count} on their way back beside the Mercator");
                if (f.Out.Any(d => d.Targets.Count > 0 || !(d.Craft.pilots[0].currentState is EscortPilot))) Fail("they look for a target nobody sees for ever");
                blind.UnpatchSelf();
            }
            foreach (var u in units) if (u != null) Destroy(u.gameObject);
            Deck.TestReload = 10f;
            var deck = a.GetComponent<Deck>();
            string Where() => string.Join(", ", f.Out.Select(d => $"{d.Number} {Vector3.Distance(d.Craft.transform.position, a.transform.position) / 1000f:0.0} km {d.Craft.speed:0} m/s {d.Now}"));
            Line("Home: " + f.Give(Order.Home) + "; from " + Where());
            Time.timeScale = 2.5f;
            float most = f.Out.Max(d => Vector3.Distance(d.Craft.transform.position, a.transform.position));
            // (the Mercator flies away from them all the while)
            for (t0 = Time.time; Time.time - t0 < 200f + most / 40f && f.Out.Count > 0;)
            {
                if (Time.time - t0 > 60f * _homeSaid) { _homeSaid++; Line($"    {Time.time - t0:0} s: {Where()}; Mercator {a.speed:0} m/s"); }
                yield return new WaitForFixedUpdate();
            }
            Line($"  all aboard after {Time.time - t0:0} s: {deck.Recovered} recovered, {f.Out.Count} still out");
            if (deck.Recovered != drones.Count) Fail($"{deck.Recovered} of {drones.Count} came home when told to");
            Deck.TestReload = 0f;
            Time.timeScale = 1f;
            Release();
        }

        // ---------- launched at targets ----------

        /// <summary>Trucks of the enemy's, some 9 km ahead, at least 250 m apart.</summary>
        private static List<GroundVehicle> Trucks(Aircraft a, FactionHQ enemy, int count, out VehicleDefinition kind, float bearing = 0f)
        {
            Vector3 ahead = Quaternion.Euler(0f, bearing, 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            var units = new List<GroundVehicle>();
            for (int ring = 0; ring < 80 && units.Count < count; ring++)
            {
                float angle = ring * 2.4f, away = 300f * Mathf.Sqrt(ring);
                var top = a.transform.position + ahead * (9000f + Mathf.Cos(angle) * away) + right * (Mathf.Sin(angle) * away) + Vector3.up * 3000f;
                if (!Physics.Raycast(top, Vector3.down, out var hit, 20000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) || hit.normal.y < 0.97f || hit.point.y < Datum.LocalSeaY + 2f || units.Any(u => Vector3.Distance(u.transform.position, hit.point) < 250f)) continue;
                var one = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, enemy, $"Self-test target {units.Count}", 1f, true, null);
                if (one != null) units.Add(one);
            }
            return units;
        }

        /// <summary>As a player does it: two targets selected, the drones in the weapon list, fire. One goes for each.</summary>
        private IEnumerator AimedTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            if (enemy == null) { Fail("no enemy"); yield break; }
            var strike = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Strike));
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? strike : null!)).ToList()), x => a = x, new Vector3(0f, 900f, 0f));
            if (a == null) { Fail("no Mercator to launch from"); yield break; }
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(3f);
            var units = Trucks(a, enemy, 3, out var kind);
            var station = a.weaponStations.FirstOrDefault(s => s.Weapons.Any(w => w is MountedUnit));
            var f = Flight.Of(a);
            if (units.Count < 3 || station == null || f == null) { Fail("nothing to launch, or nothing to launch it at"); yield break; }
            foreach (var u in units) hq.RpcUpdateTrackingInfo(u.persistentID);
            a.weaponManager.ClearTargetList();
            a.weaponManager.AddTargetList(units[0]);
            a.weaponManager.AddTargetList(units[1]);
            a.weaponManager.SetActiveStation(station.Number);
            a.weaponManager.Fire();
            yield return new WaitForSeconds(9f);
            string Of(Unit? u) => u == null ? "nothing" : u is GroundVehicle v && units.Contains(v) ? $"truck {units.IndexOf(v) + 1}" : Hammerheads.Called(u);
            Line($"Two trucks selected of three, one trigger pull: {f.Out.Count} launched: {string.Join("; ", f.Out.Select(d => $"{d.Number} {d.Now} {Of(d.After)}, told: {string.Join(", ", d.Targets.Select(Of))}"))}");
            if (f.Out.Count != 2 || f.Out.Any(d => d.Targets.Count != 1) || !units.Take(2).All(u => f.Out.Any(d => d.Targets.Contains(u)))) Fail("the drones weren't given the targets they were launched at");
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f, done = -1f;
            int wrong = 0;
            while (Time.time - t0 < 150f && done < 0f)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                wrong += f.Out.Count(d => d.Targets.Count > 0 && d.After != null && !d.Targets.Contains(d.After));
                if (units.Take(2).All(u => u == null || u.disabled)) done = Time.time - t0;
                yield return new WaitForFixedUpdate();
            }
            Line($"  both {(done < 0f ? "are NOT destroyed" : $"destroyed after {done:0} s")}; looks at another one first: {wrong}; then: {List(f)}");
            if (done < 0f || wrong > 0) Fail("drones launched at targets don't go for those first");
            foreach (var u in units) if (u != null) Destroy(u.gameObject);
            Time.timeScale = 1f;
            Release();
        }

        // ---------- missiles at the Mercator, with Guardians and without ----------

        private IEnumerator ShieldTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            if (enemy == null || !Encyclopedia.Lookup.TryGetValue("trainer", out var from) || !(from is AircraftDefinition shooter)) { Fail("no enemy to shoot"); yield break; }
            var guard = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Guardian));
            var kinds = new[] { "AAM2", "AAM1", "AAM3", "AAM4" }.Where(k => Encyclopedia.Lookup.ContainsKey(k)).Select(k => (MissileDefinition)Encyclopedia.Lookup[k]).ToArray();
            var health = AccessTools.Field(typeof(Missile), "hitpoints");
            foreach (bool guarded in new[] { true, false })
            {
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                yield return Airborne(def, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(guarded && StealthPods.Is(x) && x.name.StartsWith("Left") ? guard : null!)).ToList()), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
                if (guarded && f == null) yield break;
                if (a == null) { a = _held.LastOrDefault()!; if (a == null) yield break; }
                if (guarded)
                {
                    if (f!.Out.Any(d => d.Standing != Order.Escort)) Fail("a Guardian doesn't escort by itself");
                    var first = f.Out[0].Craft;
                    var balls = f.Out[0].Lasers;
                    Line($"  its lasers: {string.Join("; ", balls.Select(b => $"{(b.Top ? "upper" : "lower")} out {b.Out:0.0}, on the mount {b.transform.parent.name}, station {first.weaponStations.FindIndex(s => s.Weapons.Contains(b.Laser))}"))}; stations {string.Join(", ", first.weaponStations.Select(s => $"{s.WeaponInfo.weaponName} x{s.Ammo}"))}; battery {first.GetPowerSupply().GetChargeKJ():0}");
                    if (balls.Length != 2) Fail($"{balls.Length} lasers on a Guardian, not 2");
                    for (int k = 0; k < 2; k++)
                    {
                        float yaw = k * 150f, pitch = k == 0 ? -16f : 22f;
                        yield return Snap($"guardian {(k == 0 ? "below" : "above")}", first.transform.TransformPoint(Quaternion.Euler(-pitch, yaw, 0f) * new Vector3(0f, 0f, 7.5f) + new Vector3(0f, 0f, 2f)), first.transform.TransformPoint(new Vector3(0f, -0.1f, 2.6f)), 40f);
                    }
                    Time.timeScale = 2.5f;
                    yield return new WaitForSeconds(40f);
                    Time.timeScale = 1f;
                    Line("  " + List(f) + $"; battery {first.GetPowerSupply().GetChargeKJ():0}, engine {first.GetComponentsInChildren<Component>(true).OfType<IEngine>().Select(e => e.GetRPM()).DefaultIfEmpty(0f).Max():0} rpm");
                }
                // (it may be shot down itself: a Guardian has missiles too)
                Aircraft Shooter() => NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, shooter.unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 24000f + Vector3.up * 2000f).ToGlobalPosition(), a.transform.rotation, a.transform.forward * 180f, null!, enemy, "Self-test shooter", 0.1f, 0.1f);
                var owner = Shooter();
                int hits = 0, sent = 0, shown = 0;
                Missile Send(int k, float bearing, float up)
                {
                    var kind = kinds[k % kinds.Length];
                    var way = Quaternion.Euler(0f, bearing, 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
                    var at = a.transform.position + way * (kind.jsonKey == "AAM3" ? 6000f : 9000f) + Vector3.up * up;
                    var to = (a.transform.position + a.rb.linearVelocity * 8f - at).normalized;
                    sent++;
                    if (owner == null || owner.disabled) owner = Shooter();
                    return NetworkSceneSingleton<Spawner>.i.SpawnMissile(kind, at, Quaternion.LookRotation(to, Vector3.up), to * 350f, a, owner);
                }
                // one after the other from all round, above and below; then four at once
                var rounds = guarded ? new[] { 1, 1, 1, 1, 1, 1, 1, 1, 4 } : new[] { 1, 1 };
                var bearings = new[] { 0f, 75f, -120f, 180f, 40f, -60f, 100f, -20f, 15f, 90f, -90f, 170f };
                int n = 0;
                foreach (int count in rounds)
                {
                    enemy.RpcUpdateTrackingInfo(a.persistentID);
                    var flying = Enumerable.Range(0, count).Select(_ => { var m = Send(n, bearings[n % bearings.Length], n % 3 == 0 ? 2500f : n % 3 == 1 ? -700f : 500f); n++; return (m, name: m.definition.unitName, bearing: bearings[(n - 1) % bearings.Length], end: new string[1], burnt: new float[] { -1f }, left: new float[] { 100f }, off: new float[1]); }).ToList();
                    float t0 = Time.time, last = Time.time;
                    while (Time.time - t0 < 40f && a != null && !a.disabled && flying.Any(x => x.end[0] == null))
                    {
                        if (Time.time - last > 1f) { last = Time.time; enemy.RpcUpdateTrackingInfo(a.persistentID); }
                        foreach (var x in flying)
                        {
                            if (x.end[0] != null) continue;
                            if (x.m == null || x.m.disabled) { x.end[0] = $"gone after {Time.time - t0:0.0} s, {x.off[0]:0} m from the Mercator, with {x.left[0]:0} of 100 left"; continue; }
                            x.off[0] = Vector3.Distance(x.m.transform.position, a.transform.position);
                            x.left[0] = (float)health.GetValue(x.m);
                            // through to the Mercator: that counts as a hit, and it is taken away, so that the next one finds the Mercator whole
                            if (x.off[0] < 90f) { hits++; x.end[0] = $"HIT after {Time.time - t0:0.0} s, with {x.left[0]:0} of 100 left"; Away(x.m); continue; }
                            if (!guarded) continue;
                            var by = f!.Out.SelectMany(d => d.Lasers).FirstOrDefault(b => b.Firing && b.Laser.GetTarget() == x.m);
                            if (by == null) continue;
                            if (x.burnt[0] < 0f) x.burnt[0] = Time.time - t0;
                            if (shown >= 3 || Time.time - t0 - x.burnt[0] < 0.25f) continue;
                            shown++;
                            Time.timeScale = 0f;
                            var c = by.Craft.transform;
                            var side = Vector3.Cross(Vector3.up, x.m.transform.position - c.position).normalized;
                            yield return Snap($"laser {shown}", c.TransformPoint(new Vector3(0f, 0f, 2.5f)) + side * 9f + Vector3.up * (by.Top ? 3f : -2f) - (x.m.transform.position - c.position).normalized * 5f, c.TransformPoint(new Vector3(0f, 0f, 2.8f)) + (x.m.transform.position - c.position).normalized * 3f, 55f);
                            if (shown == 1) yield return Snap("laser from the Mercator", a.transform.TransformPoint(new Vector3(0f, 9f, 24f)), c.position, 45f);
                            Time.timeScale = 1f;
                        }
                        yield return new WaitForFixedUpdate();
                    }
                    foreach (var x in flying) Line($"  {(guarded ? "guarded" : "alone")}{(count > 1 ? $", {count} at once" : "")}: {x.name} from {x.bearing:0} degrees: {x.end[0] ?? "ran out"}{(guarded ? $"; burning from {x.burnt[0]:0.0} s" : "")}");
                    if (guarded) Line($"      batteries: {string.Join(", ", f!.Out.Select(d => $"{d.Craft.GetPowerSupply().GetChargeKJ():0}"))}");
                    yield return new WaitForSeconds(3f);
                }
                Line($"Shield, {(guarded ? "two Guardians" : "no Guardian")}: {sent} missiles, {hits} hit; {(guarded ? $"{f!.Shield.Stopped} shot down; " : "")}Mercator {(a == null || a.disabled ? "LOST" : "flying")}");
                if (guarded && hits > 1) Fail($"{hits} of {sent} missiles got past two Guardians");
                if (guarded && drones.Any(d => d == null || d.disabled)) Fail("a Guardian was lost");
                if (guarded && a != null && a.partLookup.Any(q => q != null && q.hitPoints < 99f)) Fail("the Mercator was burnt: " + string.Join(", ", a.partLookup.Where(q => q != null && q.hitPoints < 99f).Select(q => $"{q.name} {q.hitPoints:0}")));
                if (guarded)
                {
                    // home again: the turrets in before the clamp takes them
                    Deck.TestReload = 600f;
                    Line("  " + f!.Give(Order.Home));
                    Time.timeScale = 2.5f;
                    bool seen = false, inside = true;
                    var deck = a!.GetComponent<Deck>();
                    for (float t0 = Time.time; Time.time - t0 < 150f && f.Out.Count > 0;)
                    {
                        foreach (var d in f.Out) if (d.Craft.GetComponentInChildren<GrabPoint>(true) is GrabPoint g && g.Up > 0.95f) { seen = true; inside &= d.Lasers.All(b => b.Out <= 0f); }
                        yield return new WaitForFixedUpdate();
                    }
                    Time.timeScale = 1f;
                    Deck.TestReload = 0f;
                    Line($"  {deck.Recovered} of {drones.Count} back aboard; lasers {(seen ? inside ? "in before the clamp" : "still OUT under the clamp" : "not seen there")}");
                    if (deck.Recovered != drones.Count) Fail("a Guardian didn't come home");
                    if (!inside) Fail("a laser was out when the clamp took the drone");
                }
                if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
                Release();
            }
        }

        // ---------- radar sites ----------

        private IEnumerator RadarTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets, string? which = null)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.unitPrefab.GetComponentInChildren<Radar>(true) != null).OrderByDescending(v => v.jsonKey.Contains("Radar")).ThenBy(v => v.armorTier).FirstOrDefault();
            if (which != null) kind = (VehicleDefinition)Encyclopedia.Lookup[which.Split('+')[0]];
            var second = which != null && which.Contains("+") ? (VehicleDefinition)Encyclopedia.Lookup[which.Split('+')[1]] : null;
            if (enemy == null || kind == null) { Fail("no radar site to send them at"); yield break; }
            // ("near 10": they fire from so many km, to compare)
            string parts = Plugin.SelfTestParts.Value;
            if (parts.Contains("near ")) Flight.SiteRange = 1000f * float.Parse(parts.Substring(parts.IndexOf("near ") + 5).Split(',')[0], System.Globalization.CultureInfo.InvariantCulture);
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            var hunter = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Hunter));
            yield return Airborne(def, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? hunter : null!)).ToList()), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            // (a site may shoot at the Mercator itself, 15 km away, and hit it: that would be the end of the test, a moment before their missiles are there)
            TestPilot.Spared = a;
            StartCoroutine(Unhurt(a));
            Vector3 ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            var units = new List<GroundVehicle>();
            var straight = ahead;
            for (int ring = 0; ring < (which != null ? 1300 : 120) && units.Count < (which != null ? 2 : 4); ring++)
            {
                // (where there is land: to the side, too)
                if (which != null && ring % 100 == 0) { int b = ring / 100; ahead = Quaternion.Euler(0f, (b + 1) / 2 * (b % 2 == 0 ? 14f : -14f), 0f) * straight; right = Vector3.Cross(Vector3.up, ahead); }
                float angle = ring * 2.4f, away = 700f * Mathf.Sqrt(which != null ? ring % 100 : ring);
                var top = a.transform.position + ahead * ((which != null ? 34000f : 20000f) + Mathf.Cos(angle) * away) + right * (Mathf.Sin(angle) * away) + Vector3.up * 3000f;
                if (!Physics.Raycast(top, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) || hit.normal.y < 0.95f || hit.point.y < Datum.LocalSeaY + 2f || units.Any(u => Vector3.Distance(u.transform.position, hit.point) < 900f)) continue;
                var one = NetworkSceneSingleton<Spawner>.i.SpawnVehicle((units.Count == 1 && second != null ? second : kind).unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(-ahead, Vector3.up), Vector3.zero, enemy, $"Self-test radar {units.Count}", 1f, true, null);
                if (one != null) units.Add(one);
            }
            Line($"Radar Hunters: {units.Count} {kind.unitName} ({kind.jsonKey}) 20 km ahead; {List(f)}");
            if (units.Count < 2) { Fail("no ground for the radars"); yield break; }
            // ("told": they are ordered to, as with the wheel; else they find them by themselves)
            if (parts.Contains("told"))
            {
                foreach (var u in units) hq.RpcUpdateTrackingInfo(u.persistentID);
                yield return new WaitForSeconds(1f);
                foreach (var d in f.Out) f.Do(d, Order.Attack, units.Cast<Unit>().ToList(), a.GlobalPosition());
                Line($"  told to attack them: {List(f)}");
            }
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f, next = 0f; int shots = 0; bool shown = false;
            var arms = f.Out.ToDictionary(d => d, d => d.Arms);
            var flying = new HashSet<Missile>();
            // each missile, from its launch: whose, at what, from how far, how near it came, and how it ended
            var paths = new Dictionary<Missile, (string what, float from, float least, float last, float speed, Unit? at)>();
            float Whole_(GroundVehicle u) => u.partLookup.Where(p => p != null).Sum(p => Mathf.Max(p.hitPoints, 0f));
            var health = units.ToDictionary(u => u, Whole_);
            while (Time.time - t0 < 200f && units.Any(u => u != null && !u.disabled) && f.Out.Count > 0)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                foreach (var u in UnitRegistry.allUnits) if (u is Missile m && m.definition.jsonKey == Missiles.Arad && flying.Add(m)) { shots++; if (shots <= 6) Line($"  {Time.time - t0:0} s: ARAD-58 away, {units.Where(x => x != null && !x.disabled).Select(x => Vector3.Distance(x.transform.position, m.transform.position) / 1000f).DefaultIfEmpty(0f).Min():0.0} km from the nearest radar"); }
                if (which != null)
                {
                    foreach (var u in UnitRegistry.allUnits)
                        if (u is Missile m && !m.disabled && !paths.ContainsKey(m))
                        {
                            var aim = UnitRegistry.TryGetUnit(m.targetID, out var at) ? at : null;
                            paths[m] = (m.definition.jsonKey + (m.NetworkHQ == hq ? "" : " of theirs"), aim != null ? Vector3.Distance(m.transform.position, aim.transform.position) : 0f, 1e9f, 0f, 0f, aim);
                        }
                    foreach (var m in paths.Keys.ToList())
                    {
                        if (m == null || m.disabled) continue;
                        var k = paths[m];
                        if (k.at == null || k.at.disabled) continue;
                        float d = Vector3.Distance(m.transform.position, k.at.transform.position);
                        paths[m] = (k.what, k.from, Mathf.Min(k.least, d), m.timeSinceSpawn, m.speed, k.at);
                    }
                }
                if (!shown && flying.FirstOrDefault(m => m != null && !m.disabled && m.timeSinceSpawn > 0.6f) is Missile first)
                {
                    shown = true;
                    Time.timeScale = 0.02f;
                    yield return Snap("arad", first.transform.position + first.transform.right * 12f + first.transform.up * 3f, first.transform.position, 40f);
                    Time.timeScale = 2.5f;
                }
                if (Time.time - t0 > next) { next += 25f; Line($"  {Time.time - t0:0} s: {units.Count(u => u == null || u.disabled)} radars gone; {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            int gone = units.Count(u => u == null || u.disabled);
            Line($"Radar Hunters: {shots} ARAD-58 fired, {gone} of {units.Count} radars destroyed in {Time.time - t0:0} s; {f.Out.Count} of {drones.Count} drones still out");
            foreach (var g in paths.Values.GroupBy(k => k.what)) Line($"    {g.Count()} {g.Key}: {string.Join("; ", g.Take(24).Select(k => $"from {k.from / 1000f:0.0} km to {k.least:0} m, {k.last:0} s, {k.speed:0} m/s at last"))}");
            if (which != null) Line($"    what is left of them: {string.Join(", ", units.Select(u => u == null || u.disabled ? "gone" : $"{Whole_(u) / health[u]:P0}"))}");
            if (a == null || a.disabled) Line("  the Mercator is gone, and its drones on their own");
            TestPilot.Spared = null;
            if (shots == 0) Fail("no Radar Hunter fired at a radar");
            if (gone < units.Count / 2) Fail("the Radar Hunters didn't get the radars");
            // (what the site still has in the air looks for it)
            foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled).ToList()) Away(m);
            yield return new WaitForSeconds(1.5f);
            foreach (var u in units) if (u != null) Destroy(u.gameObject);
            Release();
        }

        // ---------- into the ground, or not ----------

        /// <summary>
        /// Eighteen armed drones from three Mercators among the hills, with targets there that are far enough apart to keep them on their way, low
        /// as the game's pilot flies then. Every other one has the guard; how low they come, and how many are lost, with it and without.
        /// </summary>
        private IEnumerator GroundTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            if (enemy == null) { Fail("no enemy"); yield break; }
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            Release();
            GroundGuard.Saves = 0;
            var mothers = new List<Aircraft>();
            var classes = new[] { Hammerheads.A2G, Hammerheads.Gunfighter, Hammerheads.Strike, Hammerheads.Hunter };
            for (int k = 0; k < 3; k++)
            {
                int n = 0;
                var loadout = Loadout(sets, full: true);
                for (int i = 0; i < sets.Length; i++)
                {
                    if (!StealthPods.Is(sets[i])) continue;
                    string which = classes[(n++ + k) % classes.Length];
                    loadout.mounts[i] = new Loadout.Mount(StealthPods.Mounts.First(m => m.jsonKey.StartsWith(which)));
                }
                yield return Spawn(def, k == 2 ? _player : null, hq, home, loadout, x => { if (x != null) mothers.Add(x); }, new Vector3((k - 1) * 2500f, 1200f, (k - 1) * 1500f));
            }
            foreach (var m in mothers) { Hold(m); if (m.simplePhysics) m.SetComplexPhysics(); TestPilot.Take(m).Bank = 20f; }
            var a = mothers.Last();
            // the steepest places between 8 and 22 km away, not all in one
            var places = new List<(Vector3 at, float relief)>();
            for (int k = 0; k < 260; k++)
            {
                var c = a.transform.position + Quaternion.Euler(0f, k * 137.5f, 0f) * Vector3.forward * (8000f + 54f * k);
                float lo = 1e9f, hi = -1e9f; bool land = true;
                for (int j = 0; j < 9 && land; j++) { var q = c + new Vector3((j % 3 - 1) * 700f, 4000f, (j / 3 - 1) * 700f); land = Physics.Raycast(q, Vector3.down, out var h, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) && h.point.y > Datum.LocalSeaY + 3f; if (land) (lo, hi) = (Mathf.Min(lo, h.point.y), Mathf.Max(hi, h.point.y)); }
                if (land) places.Add((c, hi - lo));
            }
            var steep = new List<(Vector3 at, float relief)>();
            foreach (var q in places.OrderByDescending(q => q.relief)) if (steep.Count < 9 && steep.All(o => Vector3.Distance(o.at, q.at) > 3500f)) steep.Add(q);
            if (steep.Count < 4) { Fail("no hills here"); yield break; }
            var middle = steep.Select(q => q.at.ToGlobalPosition()).ToList();
            var units = new List<GroundVehicle>();
            int built = 0;
            void Build(int n)
            {
                for (int tries = 0; tries < 60 && n > 0; tries++)
                {
                    var c = middle[built++ % middle.Count].ToLocalPosition() + new Vector3(UnityEngine.Random.Range(-900f, 900f), 4000f, UnityEngine.Random.Range(-900f, 900f));
                    if (!Physics.Raycast(c, Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) || hit.normal.y < 0.84f || hit.point.y < Datum.LocalSeaY + 2f) continue;
                    var one = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(Vector3.ProjectOnPlane(Vector3.forward, hit.normal), hit.normal), Vector3.zero, enemy, $"Self-test hill target {built}", 1f, true, null);
                    if (one != null) { units.Add(one); n--; }
                }
            }
            Build(14);
            Line($"Ground: {units.Count} targets at {steep.Count} places among hills, {steep.Min(q => q.relief):0} to {steep.Max(q => q.relief):0} m from top to bottom, {steep.Min(q => Vector3.Distance(q.at, a.transform.position)) / 1000f:0} to {steep.Max(q => Vector3.Distance(q.at, a.transform.position)) / 1000f:0} km away");
            var drones = new List<Aircraft>();
            foreach (var m in mothers) yield return Out(m, drones);
            GroundGuard.Without.Clear();
            for (int i = 0; i < drones.Count; i += 2) GroundGuard.Without.Add(drones[i]);
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f; int gone = 0;
            var low = drones.ToDictionary(d => d, d => (least: 9999f, under: 0f, low: 0f, flown: 0f));
            var end = new Dictionary<Aircraft, string>();
            while (Time.time - t0 < 110f)
            {
                if (Time.time > seen)
                {
                    seen = Time.time + 1.5f;
                    int had = units.Count;
                    units.RemoveAll(u => u == null || u.disabled);
                    gone += had - units.Count;
                    if (units.Count < 10) Build(14 - units.Count);
                    foreach (var u in units) hq.RpcUpdateTrackingInfo(u.persistentID);
                    // never out of weapons: they go on and on
                    foreach (var d in drones) if (d != null && !d.disabled && d.weaponStations.All(s => s.Ammo == 0)) foreach (var s in d.weaponStations) s.Rearm(s.FullAmmo);
                }
                foreach (var d in drones)
                {
                    if (ReferenceEquals(d, null) || end.ContainsKey(d)) continue;
                    if (d == null || d.disabled || d.partLookup.Any(p => p == null || p.IsDetached()))
                    {
                        if (d != null && Deck.Gone.Contains(d)) { end[d] = ""; continue; }
                        end[d!] = $"{(d == null ? "gone" : "broke")} after {Time.time - t0:0} s, {low[d!].low:0} m over the ground";
                        continue;
                    }
                    var w = low[d];
                    w.low = d.radarAlt;
                    if (Time.time - t0 > 10f && !(d.pilots[0].currentState is RecoveryPilot)) { w.flown += Time.fixedDeltaTime; w.least = Mathf.Min(w.least, d.radarAlt); if (d.radarAlt < 15f) w.under += Time.fixedDeltaTime; }
                    low[d] = w;
                }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            int[] lost = new int[2];
            foreach (bool guard in new[] { false, true })
            {
                var these = drones.Where(d => GroundGuard.Without.Contains(d) != guard).ToList();
                var bad = these.Where(d => end.TryGetValue(d, out var e) && e != "").ToList();
                lost[guard ? 1 : 0] = bad.Count;
                Line($"Ground, {(guard ? "with" : "without")} the guard: {bad.Count} of {these.Count} drones lost{(bad.Count > 0 ? " (" + string.Join("; ", bad.Select(d => end[d])) + ")" : "")}; lowest over the ground {string.Join(", ", these.Select(d => low[d].least).OrderBy(x => x).Select(x => $"{x:0}"))} m; {these.Sum(d => low[d].under):0} s of {these.Sum(d => low[d].flown):0} s below 15 m");
            }
            Line($"Ground: {gone} targets destroyed; the guard stepped in {GroundGuard.Saves} times");
            if (lost[1] > 0) Fail($"{lost[1]} drones were lost to the ground with the guard on");
            foreach (var u in units) if (u != null) Destroy(u.gameObject);
            GroundGuard.Without.Clear();
            Release();
            yield return DiveTest(def, hq, home, sets);
        }

        /// <summary>A pilot that wants into the ground: always at the point 1.6 km ahead on it, and never mind the hills.</summary>
        private sealed class DivePilot : PilotBaseState
        {
            public override void EnterState(Pilot pilot) { this.pilot = pilot; Initialize(pilot); stateDisplayName = "Diving"; aircraft.SetFlightAssist(enabled: true); }
            public override void LeaveState() { }
            public override void UpdateState(Pilot pilot) { }
            public override void FixedUpdateState(Pilot pilot)
            {
                var t = aircraft.transform;
                var ahead = Vector3.ProjectOnPlane(aircraft.rb.linearVelocity, Vector3.up).normalized;
                var at = Physics.Raycast(t.position + ahead * 1600f + Vector3.up * 3000f, Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) ? hit.point : t.position + ahead * 1600f - Vector3.up * 1600f;
                controlInputs.throttle = 0.6f;
                controlInputs.customAxis1 = 1f;
                aircraft.autopilot.AutoAim((at - Vector3.up * 60f).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: true, runwayAlign: false, 1f, 180f, followTerrain: false, 0f, Vector3.zero);
            }
        }

        /// <summary>Six drones that dive at the ground on purpose, again and again: three without the guard, three with it.</summary>
        private IEnumerator DiveTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 900f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            GroundGuard.Saves = 0;
            yield return new WaitForSeconds(3f);
            f.Out.Clear();                                                      // nobody gives them another pilot meanwhile
            for (int i = 0; i < drones.Count; i++) { if (i % 2 == 0) GroundGuard.Without.Add(drones[i]); drones[i].pilots[0].SwitchState(new DivePilot()); }
            Line($"Dive: {drones.Count} drones at {string.Join(", ", drones.Select(d => $"{d.radarAlt:0}"))} m over the ground");
            var least = drones.ToDictionary(d => d, _ => 9999f);
            var end = new Dictionary<Aircraft, string>();
            for (float t0 = Time.time; Time.time - t0 < 45f;)
            {
                foreach (var d in drones)
                {
                    if (end.ContainsKey(d)) continue;
                    if (d == null || d.disabled || d.partLookup.Any(p => p == null || p.IsDetached())) end[d!] = $"into the ground after {Time.time - t0:0} s";
                    else least[d] = Mathf.Min(least[d], d.radarAlt);
                }
                yield return new WaitForFixedUpdate();
            }
            foreach (var d in drones) Line($"  {(GroundGuard.Without.Contains(d) ? "without the guard" : "with it")}: {(end.TryGetValue(d, out var e) ? e : $"flying, {least[d]:0} m at the lowest")}");
            Line($"Dive: the guard stepped in {GroundGuard.Saves} times");
            if (drones.Where(d => !GroundGuard.Without.Contains(d)).Any(end.ContainsKey)) Fail("the guard didn't keep a drone out of the ground");
            if (drones.Where(GroundGuard.Without.Contains).All(d => !end.ContainsKey(d))) Fail("the drones without the guard didn't fly into the ground: this shows nothing");
            GroundGuard.Without.Clear();
            Release();
        }

        // ---------- rearming at a base, as a pilot does it ----------

        /// <summary>
        /// The player's Mercator standing at a base with everything used up (pods gone, bays empty, no reloads), and a munitions truck beside it.
        /// The game looks every five seconds whether an aircraft that asked may be rearmed. All of it must be back then; and once more with money
        /// for a part of it only.
        /// </summary>
        private IEnumerator RearmTest(AircraftDefinition def, FactionHQ hq, List<Airbase> bases, HardpointSet[] sets)
        {
            Release();
            Airbase? at = null;
            var seen = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
            for (float end = Time.unscaledTime + 30f; at == null && Time.unscaledTime < end;)
            {
                foreach (var b in bases) if (b.GetAvailableAircraft().Contains(def) && b.TrySpawnAircraft(_player!, def, new LiveryKey(0), Loadout(sets, full: true), null!, 0.5f).Allowed) { at = b; break; }
                if (at == null) yield return new WaitForSecondsRealtime(1f);
            }
            if (at == null) { Line("Rearming: no friendly base here has room for a Mercator; not checked."); yield break; }
            Aircraft? a = null;
            for (float end = Time.unscaledTime + 40f; a == null && Time.unscaledTime < end;) { a = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(x => !seen.Contains(x) && x.definition == def); yield return null; }
            if (a == null) { Fail("the Mercator never came out"); yield break; }
            yield return new WaitForSeconds(6f);
            var deck = a.GetComponent<Deck>();
            if (deck == null || deck.Bays.Count != InAll) { Fail("no deck on the Mercator at the base"); yield break; }
            float mass = Dry(a);
            Line($"Rearming at {at.SavedAirbase.DisplayName}: {a.speed:0.0} m/s, {a.radarAlt:0.0} m over the ground, player's: {a.Player == _player}; reloads {Stock(deck)}; {Ammo(a)}; {mass:0} kg");
            // a munitions truck beside it, if there is nothing nearer
            var rearmers = FindObjectsByType<Rearmer>(FindObjectsSortMode.None).Where(r => r.attachedUnit != null && r.attachedUnit.NetworkHQ == hq && FastMath.InRange(a.GlobalPosition(), r.GetPosition(), r.Range)).ToList();
            Unit? truck = null;
            if (rearmers.Count == 0)
            {
                var kind = Encyclopedia.i.vehicles.FirstOrDefault(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponentInChildren<Rearmer>(true) != null);
                if (kind == null) { Fail("no munitions truck in the game"); yield break; }
                var spot = a.transform.position + a.transform.right * 45f + Vector3.up * 30f;
                if (Physics.Raycast(spot, Vector3.down, out var hit, 200f, PhysicsLayers.StaticsMask)) spot = hit.point;
                truck = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (spot + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), a.transform.rotation, Vector3.zero, hq, "Self-test munitions truck", 1f, true, null);
                yield return new WaitForSeconds(2f);
                var r = truck.GetComponentInChildren<Rearmer>();
                Line($"  a {kind.unitName} beside it: reaches {r.Range:0} m, {Vector3.Distance(truck.transform.position, a.transform.position):0} m away, carries {r.Capacity:0} kg");
            }
            else Line("  in reach: " + string.Join(", ", rearmers.Select(r => $"{r.name} {r.Capacity:0} kg")));
            for (int round = 0; round < 2; round++)
            {
                foreach (var b in deck.Bays) { b.Unit.ForceRemoval(); b.Supplies = 0; b.Pod?.LetGo(); }
                foreach (var station in a.weaponStations.Where(s => s.Weapons.Any(w => w is MountedUnit))) station.AccountAmmo();
                yield return new WaitForSeconds(1f);
                var info = a.weaponStations.First(s => s.Weapons.Any(w => w is MountedUnit)).WeaponInfo;
                float had = _player!.Allocation, money = round == 0 ? 1000f : info.costPerRound * 2.5f;
                _player.AddAllocation(money - had);
                Line($"  used up: aboard {deck.Aboard}, reloads {deck.Supplies}, pods {(deck.Bays.Where(b => b.Pod != null).All(b => b.Pod!.Gone) ? "gone" : "STILL THERE")}; {_player.Allocation:0.0} to spend, {info.costPerRound:0.0} each");
                a.RequestRearm();
                float t0 = Time.time;
                int want = round == 0 ? InAll : 2;
                while (Time.time - t0 < 25f && deck.Bays.Count(b => b.Loaded) < want) yield return null;
                yield return new WaitForSeconds(1f);
                int full = deck.Bays.Count(b => b.Loaded && !b.Loading && b.Usable);
                var pods = deck.Bays.Where(b => b.Pod != null).ToList();
                Line($"  after {Time.time - t0:0} s: {full} of {InAll} loaded, reloads {Stock(deck)}, pods {pods.Count(b => !b.Pod!.Gone && b.Pod.Pod.gameObject.activeSelf)} of {pods.Count}, doors {(deck.Bays.All(b => b.Hardpoint.bayDoors.All(d => d == null || !d.IsOpen())) ? "shut" : "OPEN")}; {Ammo(a)}; {Dry(a):0} kg; spent {money - _player.Allocation:0.0}");
                if (round == 0 && (full != InAll || deck.Supplies != Reloads || pods.Any(b => b.Pod!.Gone))) Fail("rearming at a base didn't bring everything back");
                if (round == 0 && Mathf.Abs(Dry(a) - mass) > 60f) Fail($"the Mercator's weight is off by {Dry(a) - mass:0} kg after rearming");
                // (the game fills all of a weapon that isn't a missile once some of it is paid for)
                if (round == 1 && (full < 2 || full == InAll)) Fail($"{full} loaded with money for two");
                if (round == 1 && deck.Bays.Any(b => b.Loaded != (b.Usable && b.Supplies == b.Full))) Fail("a place has supplies but no drone, or the other way round");
            }
            yield return Snap("rearmed at a base", a.transform.TransformPoint(new Vector3(48f, 4f, 40f)), a.transform.TransformPoint(new Vector3(8f, 0f, -8f)), 55f);
            if (truck != null) Destroy(truck.gameObject);
            Hold(a);
            Release();
            yield return new WaitForSeconds(1f);
        }

        // ---------- pictures for the read-me (only when asked for: "escortpictures") ----------

        private IEnumerator EscortPictures(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            var options = new List<(LiveryKey key, string label)>();
            LoadoutSelector.GetLiveryOptions(options, def, hq.faction.factionName, true);
            var mac = options.FirstOrDefault(x => x.key.Type == LiveryKey.KeyType.Workshop);
            WeaponMount Pod(string key) => StealthPods.Mounts.First(m => m.jsonKey.StartsWith(key));
            var loadout = Loadout(sets, full: true);
            for (int i = 0; i < sets.Length; i++) if (StealthPods.Is(sets[i])) loadout.mounts[i] = new Loadout.Mount(Pod(sets[i].name.StartsWith("Left") ? Hammerheads.Guardian : Hammerheads.Hunter));
            Aircraft? a = null;
            Release();
            Hour(17.0f);
            yield return Spawn(def, _player, hq, home, loadout, x => a = x, new Vector3(0f, 1500f, 0f));
            if (a == null || enemy == null) { Fail("no Mercator for the pictures"); yield break; }
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
            SceneSingleton<CameraStateManager>.i.SwitchState(SceneSingleton<CameraStateManager>.i.orbitState);
            if (mac.label != null) a.SetLiveryKey(mac.key);
            yield return Level(3f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(3f);
            var f = Flight.Of(a)!;
            Line(f.Give(Order.Escort));
            Time.timeScale = 2.5f;
            yield return new WaitForSeconds(100f);
            Time.timeScale = 1f;
            yield return new WaitForSeconds(1f);
            Vector3 W(float x, float y, float z) => a!.transform.TransformPoint(new Vector3(x, y, z));
            float o = RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, a.transform.right) < 0f ? -1f : 1f;
            yield return Shot("40_escort_ahead", W(o * 60f, 10f, 420f), W(o * 5f, 4f, 0f), 46f);
            yield return Shot("41_escort_behind", W(o * 120f, 45f, -330f), W(0f, 0f, 60f), 50f);
            foreach (var d in f.Out.OrderByDescending(d => Mathf.Abs(a.transform.InverseTransformPoint(d.Craft.transform.position).x)).Take(2))
            {
                var c = d.Craft.transform;
                float side = Mathf.Sign(a.transform.InverseTransformPoint(c.position).x);
                yield return Shot($"41_escort_beside_{d.Number}", c.TransformPoint(new Vector3(side * 13f, 4.5f, -19f)), Vector3.Lerp(c.position, a.transform.position, 0.18f) + a.transform.forward * 12f, 44f);
                yield return Shot($"41_escort_across_{d.Number}", c.TransformPoint(new Vector3(side * 16f, 3f, 15f)), Vector3.Lerp(c.position, a.transform.position, 0.16f) - a.transform.forward * 8f, 44f);
            }
            foreach (var d in f.Out.Where(d => Hammerheads.Guardian == d.Kind).Take(2))
            {
                var c = d.Craft.transform;
                float side = Mathf.Sign(a.transform.InverseTransformPoint(c.position).x);
                Vector3 C(float x, float y, float z) => c.TransformPoint(new Vector3(side * x, y, z));
                yield return Shot($"42_guardian_{d.Number}", C(7f, -1.6f, 10f), C(-1f, 0.2f, 0f), 40f);
                yield return Shot($"43_guardian_above_{d.Number}", C(9f, 3.4f, 7f), C(-2f, 0f, 0f), 42f);
                yield return Shot($"44_guardian_and_mothership_{d.Number}", C(17f, 1.8f, -4f), a.transform.position, 40f);
                yield return Shot($"45_guardian_near_{d.Number}", C(2.6f, -1.9f, 6.2f), C(0f, -0.3f, 2.2f), 46f);
            }
            // the lasers, at dusk
            Hour(18.6f);
            yield return new WaitForSeconds(3f);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            Aircraft Shooter() => NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 26000f + Vector3.up * 2000f).ToGlobalPosition(), a.transform.rotation, a.transform.forward * 180f, null!, enemy, "Self-test shooter", 0.1f, 0.1f);
            var owner = Shooter();
            var kind = (MissileDefinition)Encyclopedia.Lookup["AAM3"];
            foreach (float bearing in Taking ? new[] { -75f } : new[] { 25f, -40f, 65f, -75f })
            {
                var way = Quaternion.Euler(0f, bearing, 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
                // near enough to see it go: the lasers are let at it late
                foreach (var d in f.Out) foreach (var l in d.Lasers) l.Hold = true;
                var at = a.transform.position + way * 4200f + Vector3.up * 500f;
                var to = (a.transform.position + a.rb.linearVelocity * 4f - at).normalized;
                enemy.RpcUpdateTrackingInfo(a.persistentID);
                if (owner == null || owner.disabled) owner = Shooter();
                var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile(kind, at, Quaternion.LookRotation(to, Vector3.up), to * 350f, a, owner);
                bool let = false, one = false, two = false;
                for (float t0 = Time.time; Time.time - t0 < 9f && m != null && !m.disabled;)
                {
                    float off = Vector3.Distance(m.transform.position, a.transform.position);
                    if (!let && off < (Taking ? 1600f : 2000f)) { let = true; foreach (var d in f.Out) foreach (var l in d.Lasers) l.Hold = false; }
                    if (off < 100f) { m.Networkdisabled = true; Destroy(m.gameObject); break; }
                    var by = f.Out.SelectMany(d => d.Lasers).FirstOrDefault(b => b.Firing);
                    if (by != null && !one)
                    {
                        one = true;
                        if (Taking) { yield return Burns(by, m, $"laser_{bearing:0}"); continue; }
                        yield return new WaitForSeconds(0.12f);
                        var c = by.Craft.transform; var aim = (m.transform.position - c.position).normalized; var side = Vector3.Cross(Vector3.up, aim).normalized;
                        yield return Shot($"46_laser_{bearing:0}", c.position - aim * 13f + side * 6f + Vector3.up * 3f, c.position + aim * 30f, 50f);
                        yield return Shot($"47_laser_side_{bearing:0}", c.position + side * 15f - aim * 2f + Vector3.up * (by.Top ? 2.5f : -2.5f), c.position + aim * 6f + Vector3.up * 0.5f, 55f);
                        yield return Shot($"48_laser_wide_{bearing:0}", W(-Mathf.Sign(a.transform.InverseTransformPoint(c.position).x) * 45f, 16f, -70f), Vector3.Lerp(c.position, m.transform.position, 0.12f), 62f);
                    }
                    else if (one && !two && m.disabled) two = true;
                    yield return new WaitForFixedUpdate();
                }
                yield return new WaitForSeconds(3f);
            }
            if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            // a Radar Hunter's missile
            Hour(17.0f);
            yield return new WaitForSeconds(2f);
            var radar = Encyclopedia.i.vehicles.First(v => v != null && v.jsonKey == "RadarContainer1");
            Vector3 ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            var units = new List<GroundVehicle>();
            for (int ring = 0; ring < 240 && units.Count < 3; ring++)
            {
                var top = a.transform.position + Quaternion.Euler(0f, ring * 137.5f, 0f) * Vector3.forward * (11000f + 40f * ring) + Vector3.up * 3000f;
                if (!Physics.Raycast(top, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) || hit.normal.y < 0.95f || hit.point.y < Datum.LocalSeaY + 2f || units.Any(u => Vector3.Distance(u.transform.position, hit.point) < 900f)) continue;
                var u_ = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(radar.unitPrefab, (hit.point + Vector3.up * radar.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(-ahead, Vector3.up), Vector3.zero, enemy, $"Self-test radar {units.Count}", 1f, true, null);
                if (u_ != null) units.Add(u_);
            }
            foreach (var d in f.Out.Where(d => d.Kind == Hammerheads.Hunter)) f.Do(d, Order.Attack, units.Cast<Unit>().ToList(), a.GlobalPosition());
            foreach (var u in units) hq.RpcUpdateTrackingInfo(u.persistentID);
            // the list and the wheel, as the pilot sees them
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SwitchState(cams.cockpitState);
            foreach (var d in f.Out.Where(d => d.Kind != Hammerheads.Hunter && d.Kind != Hammerheads.Guardian)) f.Do(d, d.Number % 2 == 0 ? Order.Hold : Order.Hunt, new List<Unit>(), a.GlobalPosition());
            yield return new WaitForSeconds(5f);
            yield return Screen("list with orders");
            Wheel.TestHold = true;
            yield return new WaitForSecondsRealtime(0.5f);
            foreach (var (name, point) in new[] { ("attack", new Vector2(0f, 1f)), ("escort", new Vector2(0.9f, 0.5f)), ("home", new Vector2(0f, -1f)) })
            {
                Wheel.TestPoint = point;
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Screen("wheel " + name);
            }
            Wheel.TestPoint = Vector2.zero;
            SceneSingleton<RadialMenuMain>.i.CloseMenu();
            Wheel.TestHold = false;
            Wheel.TestPoint = null;
            yield return new WaitForSecondsRealtime(0.5f);
            cams.SwitchState(cams.orbitState);
            Time.timeScale = 2.5f;
            var had = new HashSet<Unit>(UnitRegistry.allUnits);
            int shots = 0; float seen = 0f, next = 0f;
            // (letting go of the wheel was an order, too: come home)
            foreach (var d in f.Out.Where(d => d.Kind == Hammerheads.Hunter)) f.Do(d, Order.Attack, units.Cast<Unit>().ToList(), a.GlobalPosition());
            for (float t0 = Time.time; Time.time - t0 < 260f && shots < 3;)      // (they go near before they fire)
            {
                if (Time.time > next)
                {
                    next = Time.time + 15f;
                    Line($"  {Time.time - t0:0} s: {units.Count(u => u == null || u.disabled)} of {units.Count} radars gone; " + string.Join("; ", f.Out.Where(d => d.Kind == Hammerheads.Hunter && d.Craft != null).Select(d => $"{d.Arms} {How(d)}, nearest {units.Where(u => u != null && !u.disabled).Select(u => Vector3.Distance(u.transform.position, d.Craft.transform.position) / 1000f).DefaultIfEmpty(0f).Min():0.0} km, too far {d.TooFar}")));
                }
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                if (UnitRegistry.allUnits.FirstOrDefault(u => u is Missile x && x.definition.jsonKey == Missiles.Arad && !had.Contains(x)) is Missile m)
                {
                    had.Add(m); shots++;
                    Time.timeScale = 1f;
                    yield return new WaitForSeconds(0.2f + shots * 0.12f);
                    if (m != null && m.owner != null)
                    {
                        var c = m.owner.transform; var t = m.transform; var side = Vector3.Cross(Vector3.up, t.forward).normalized;
                        yield return Shot($"49_arad_{shots}", t.position + t.forward * 9f + side * 6f + Vector3.up * 0.5f, Vector3.Lerp(t.position, c.position, 0.45f), 48f);
                        // (both of them in it, however far apart they are by now)
                        var mid = Vector3.Lerp(t.position, c.position, 0.45f); float room = Mathf.Max(13f, Vector3.Distance(t.position, c.position) * 0.85f);
                        yield return Shot($"50_arad_side_{shots}", mid + side * room - Vector3.up * room * 0.05f, mid, 50f);
                    }
                    Time.timeScale = 2.5f;
                }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            foreach (var u in units) if (u != null) Destroy(u.gameObject);
            Release();
        }
    }
}

// Developer check (config "Developer / SelfTest", off by default; it switches itself off after one run). Once a
// single-player mission runs, it writes to BepInEx/MercatorStealthPods-selftest what it finds, with pictures:
//   * menu: the real loadout screen at a friendly airbase with the Mercator: the wing stations are there with every pod;
//   * kit: a Mercator in the air with radar, nose laser, its capacitor, two Hammerheads in the bays and two pods under each
//     wing: the stations, the ammunition, the drone hidden inside the pod, the doors, the pylon; pictures frozen in time;
//   * livery: every livery there is for the C-75, workshop ones too: the pods must wear it, all four, and the pieces of one
//     that breaks away;
//   * fly: full pitch and roll both ways with the pods on: the wings must stay on;
//   * sound: a catch heard from outside and from the cockpit: every sound of the arm in its place;
//   * launch: the four wing drones, then the bays': the doors, the way out, the pod breaking away, how close each drone comes
//     to the Mercator over the next 25 seconds, putting the pods back; then all four wing drones at once in level flight, slow
//     flight, a hard turn and a push over, and for comparison without the steering of Departure.cs;
//   * recover: all six launched and left alone: they come back one by one onto the arrestor arm, are rearmed and go again;
//   * manoeuvre: five Mercators at once, slow, fast, turning, low over the ground, and one that turns hard as its drone
//     closes in: each must get its drone back, and the drone must not touch it;
//   * old: a loadout from before the pods (7 stations), or from when there was one under each wing (9), keeps its weapons.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest : MonoBehaviour
    {
        private bool _started;
        private float _checkAt;
        private string _dir = "";
        private StreamWriter? _log;
        private readonly List<string> _failed = new List<string>();
        private readonly List<Aircraft> _held = new List<Aircraft>(), _done = new List<Aircraft>();
        /// <summary>Moves the stick of the aircraft held (TestPilot.cs): pitch (+ pulls), roll (+ right), or the bank to hold (deg) when roll is NaN.</summary>
        private Vector3 Stick { set { foreach (var a in _held) if (a != null) { var c = TestPilot.Take(a); c.Stick = value; c.Bank = float.IsNaN(value.y) ? value.z : 0f; } } }


        private void Update()
        {
            if (_started || !Plugin.SelfTestRun.Value || Time.unscaledTime < _checkAt) return;
            _checkAt = Time.unscaledTime + 1f;
            if (GameManager.gameState == GameState.Menu && StealthPods.Mounts.Count > 0 && !_missionStarted && ++_menuSeconds > 6) { _missionStarted = true; if (Plugin.SelfTestParts.Value.Contains("encyclopedia")) StartCoroutine(Browse()); else if (Hosting || Joining) StartCoroutine(Guarded(Hosting ? TwoHost() : TwoJoin())); else StartCoroutine(FromMenu()); return; }
            if (GameManager.gameState != GameState.SinglePlayer || !MissionManager.IsRunning || FactionRegistry.HQLookup.Count == 0) return;
            if (NetworkSceneSingleton<Spawner>.i == null || !GameManager.GetLocalPlayer<Player>(out _)) return;
            _started = true;
            StartCoroutine(Guarded(Run()));
        }

        // the Mercator is the local player's, as in a real flight: others far from the camera get the game's simplified physics,
        // in which the stick hardly answers
        private Player? _player;
        /// <summary>Hammerheads aboard: one in each wing pod, two in the bays the nose laser leaves; and the reloads they have.</summary>
        private static int InPods => StealthPods.Stations;
        private static int InAll => InPods + 2;
        private static int Reloads => InPods * Deck.PodSupplies + 2 * Deck.BaySupplies;
        private bool _missionStarted;
        private int _menuSeconds;

        /// <summary>The mission's enemy ships and vehicles come nearer as the test goes on, and after a quarter of an hour shoot at it: away with them.</summary>
        private void Peace(FactionHQ hq)
        {
            var foes = FindObjectsByType<Unit>(FindObjectsSortMode.None).Where(u => u != null && u.NetworkHQ != null && u.NetworkHQ != hq && (u is Ship || u is GroundVehicle || u is Aircraft)).ToList();
            Line($"Enemies taken out of the mission: {foes.Count}{(foes.Count > 0 ? ": " + string.Join(", ", foes.GroupBy(u => u.definition != null ? u.definition.jsonKey : u.name).Select(g => $"{g.Count()} {g.Key}")) : "")}");
            foreach (var u in foes) { if (u is Aircraft a) foreach (var part in a.partLookup) if (part != null) Destroy(part.gameObject); Destroy(u.gameObject); }
        }

        private string _menuLine = "";
        /// <summary>What a player sees first: the line under the game's version that tells that the mod is there. Then the mission.</summary>
        private IEnumerator FromMenu()
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            var dir = Path.Combine(Paths.BepInExRootPath, "MercatorStealthPods-selftest");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "main_menu.jpg"), tex.EncodeToJPG(85));
            Destroy(tex);
            if (Loaded.Line is UnityEngine.UI.Text line && line != null && line.isActiveAndEnabled)
            {
                var corners = new Vector3[4];
                line.rectTransform.GetWorldCorners(corners);
                bool on = corners.All(c => c.x > 0f && c.y > 0f && c.x < UnityEngine.Screen.width && c.y < UnityEngine.Screen.height);
                _menuLine = on ? line.text : "off the screen: " + line.text;
            }
            StartMission();
        }

        /// <summary>From the main menu, as its single player page does: a peaceful Free Flight (nobody shoots at the test).</summary>
        private static void StartMission()
        {
            if (Plugin.SelfTestParts.Value.Contains("showcase") && Own(out _ownSays) is Mission own)
            {
                MissionManager.SetMission(own, checkIfSame: false);
                NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, own.MapKey));
                return;
            }
            var keys = MissionGroup.BuiltIn.GetMissions().Concat(MissionGroup.Default.GetMissions()).ToList();
            Plugin.Log.LogInfo("[self-test] missions: " + string.Join(", ", keys.Select(k => k.Name)));
            // ("map inverno": over another map)
            // ("mission cold front": one of the game's own, as it is, SelfTestWar.cs)
            if (RealMission != null) keys = keys.OrderBy(k => !k.Name.Equals(RealMission, StringComparison.OrdinalIgnoreCase)).ToList();
            string parts = Plugin.SelfTestParts.Value, map = parts.Contains("map ") ? parts.Substring(parts.IndexOf("map ") + 4).Split(',')[0].Trim() : "Heartland";
            foreach (var key in RealMission != null ? keys : keys.OrderBy(k => !k.Name.StartsWith("Free Flight") ? 2 : k.Name.IndexOf(map, StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1).ToList())
            {
                if (!MissionSaveLoad.TryLoad(key, out var mission, out string error)) { Plugin.Log.LogInfo($"[self-test] {key.Name}: {error}"); continue; }
                MissionManager.SetMission(mission, checkIfSame: false);
                NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline, GameState.SinglePlayer, mission.MapKey));
                return;
            }
        }

        private IEnumerator Guarded(IEnumerator run)
        {
            var stack = new Stack<IEnumerator>();
            stack.Push(run);
            while (stack.Count > 0)
            {
                object? current;
                try
                {
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                }
                catch (Exception e) { Fail("ERROR " + e); Finish(); yield break; }
                if (current is IEnumerator inner) { stack.Push(inner); continue; }
                yield return current;
            }
        }

        private IEnumerator Run()
        {
            _dir = Path.Combine(Paths.BepInExRootPath, "MercatorStealthPods-selftest");
            Directory.CreateDirectory(_dir);
            _now = this; _log ??= new StreamWriter(Path.Combine(_dir, "selftest.txt"), false) { AutoFlush = true };
            Line($"Mercator stealth pods self-test {DateTime.Now:yyyy-MM-dd HH:mm:ss}, mission \"{MissionManager.CurrentMission?.Name}\", game {Application.version}, Unity {Application.unityVersion}");
            Plugin.SelfTestRun.Value = false;   // once
            Application.logMessageReceived += Heard;
            if (gameObject.GetComponent<FlightRecorder>() == null) gameObject.AddComponent<FlightRecorder>();
            var harmony = new Harmony(Plugin.Guid + ".selftest");
            if (_round == 0) foreach (var patch in new[] { typeof(TestPilot.PlayerPatch), typeof(TestPilot.CrewPatch), typeof(TestPilot.OwnHitPatch), typeof(TestPilot.JoltPatch), typeof(TestPilot.FullPhysicsPatch), typeof(TestPilot.BreakPatch), typeof(TestPilot.StayPatch), typeof(TestPilot.EnterPatch), typeof(TestPilot.BlastPatch), typeof(TestPilot.CameraPatch), typeof(TestPilot.EjectPatch) }) harmony.PatchAll(patch);
            yield return new WaitForSecondsRealtime(2f);
            var wanted = Plugin.SelfTestParts.Value.ToLowerInvariant().Split(',').Select(s => s.Trim()).ToList();
            CinemaProfile.Quick = Draft;
            // "steps 45": the clouds in such steps, to compare
            foreach (string w in wanted) if (w.StartsWith("steps ") && float.TryParse(w.Substring(6), out float steps)) (CinemaProfile.Steps, CinemaProfile.Most) = (steps, steps > 20f ? 900 : steps < 20f ? 2048 : 1024);
            bool Part(string name) => wanted.Contains("all") || wanted.Contains(name);
            if (!Encyclopedia.Lookup.TryGetValue(Plugin.MercatorKey, out var unit) || !(unit is AircraftDefinition def)) { Fail("no Mercator"); Finish(); yield break; }
            Line($"On the main menu: \"{_menuLine}\"; the game goes by version {Application.version}; games hosted here are marked as modded: {NetworkManagerNuclearOption.ModdedServer}");
            if (_menuLine != "C-75 Mothership " + Plugin.Version) Fail("the main menu doesn't say that the mod is there");
            // (with many mods Blueprinter makes one short code of all their names: what counts is that it is another one without this mod)
            string with = Application.version;
            Loaded.Changed = false;
            string without = Application.version;
            Loaded.Changed = true;
            Line($"  without this mod it would be {without}");
            if (with == without) Fail("the version doesn't keep players without the mod apart");
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            Line($"Stations: {string.Join(" | ", sets.Select((s, i) => $"[{i}] {s.name} x{s.hardpoints.Count}: {s.weaponOptions.Count(o => o != null)} options"))}");
            Line("Pods: " + string.Join("; ", StealthPods.Mounts.Select(m => $"{m.mountName} ({m.jsonKey}, {m.mass:0} kg)")));
            if (sets.Length != StealthPods.StockSets + InPods || StealthPods.Mounts.Count == 0) { Fail("the pods weren't added"); Finish(); yield break; }

            if (!GameManager.GetLocalPlayer<Player>(out var player)) { Fail("no player"); Finish(); yield break; }
            _player = player;
            if (wanted.Contains("showcase")) { yield return ShowcaseTest(def); Verdict(); Finish(); yield break; }
            if (RealMission != null) { yield return War(def, wanted); Verdict(); Finish(); yield break; }
            var bases = FactionRegistry.airbaseLookup.Values.Where(a => a != null && a.CurrentHQ != null && !a.AttachedAirbase).ToList();
            var hq = player.HQ ?? bases.Select(a => a.CurrentHQ).FirstOrDefault(h => h != null) ?? FactionRegistry.HQLookup.Values.First(h => h != null);
            if (player.HQ != hq)
            {
                player.SetFaction(hq, skipPreventJoin: true);
                for (float end = Time.unscaledTime + 5f; player.HQ != hq && Time.unscaledTime < end;) yield return null;
            }
            CloseJoinMenu(hq);
            Peace(hq);
            if (wanted.Contains("paintdump"))
                DronePaint.Dump = (name, numbers) => { var bytes = new byte[numbers.Length * 4]; Buffer.BlockCopy(numbers, 0, bytes, 0, bytes.Length); File.WriteAllBytes(Path.Combine(_dir, "paint_" + name + ".bin"), bytes); };
            if (wanted.Contains("paintdump")) Maps();
            if (wanted.FirstOrDefault(w => w.StartsWith("anatomy ")) is string of) foreach (string key in of.Substring(8).Split(' ')) Anatomy(key);
            if (wanted.Contains("memory")) StartCoroutine(Memory());
            if (ForShow) { NetworkSceneSingleton<LevelInfo>.i.SetWeather(0.12f, 0f); NetworkSceneSingleton<LevelInfo>.i.SetCloudHeight(4200f, 0f); Hour(15.8f); }
            if (Part("menu")) yield return Menu(def, bases.Where(a => a.CurrentHQ == hq).ToList());

            var home = bases.FirstOrDefault(a => a.CurrentHQ == hq) ?? bases.FirstOrDefault();
            Aircraft? made = null;
            if (Part("old")) yield return Old(def, player, hq, home);
            if (Part("kit") || Part("fly") || Part("launch") || Part("push") || Part("smooth"))
            {
                yield return Spawn(def, player, hq, home, Loadout(sets, full: true), a => made = a, new Vector3(0f, 1200f, 0f));
                if (made == null) { Fail("no Mercator spawned"); Finish(); yield break; }
                if (Part("kit")) yield return Kit(made);
                if (Part("smooth")) yield return Smooth(made);
                if (Part("launch"))
                {
                    Plugin.Recovery.Value = false;                               // then the pods have nothing to wait for
                    yield return Launch(made);
                    Plugin.Recovery.Value = true;
                    float hold = float.NaN;
                    yield return Case("Steering off, level", def, hq, home, sets, new Vector3(hold, hold, 0f), 0.9f, 0f, false);
                    yield return Case("Steering off, slow", def, hq, home, sets, new Vector3(hold, hold, 0f), 0.5f, 115f, false);
                    yield return Case("Level", def, hq, home, sets, new Vector3(hold, hold, 0f), 0.9f, 0f, true);
                    yield return Case("Slow", def, hq, home, sets, new Vector3(hold, hold, 0f), 0.5f, 115f, true);
                    yield return Case("Hard turn", def, hq, home, sets, new Vector3(0.6f, hold, 40f), 0.9f, 0f, true);
                    yield return Case("Nosing down", def, hq, home, sets, new Vector3(-0.12f, hold, 0f), 0.9f, 0f, true);
                }
                if (Part("launch") || Part("push"))
                {
                    Plugin.Recovery.Value = false;                               // (or the first ones come back while the last are launched, and no launch beside those)
                    foreach (var (push, bank) in new[] { (-0.15f, 0f), (-0.3f, 0f), (-0.15f, 25f), (-0.15f, -25f), (-0.3f, 30f), (0f, -30f) }) yield return PushOver(def, hq, home, sets, push, bank);
                    Plugin.Recovery.Value = true;
                }
                if (Part("fly")) yield return Fly(def, hq, home, sets);
            }
            if (Part("sound")) yield return SoundTest(def, hq, home, sets);
            if (Part("wheel")) yield return WheelTest(def, hq, home, sets);
            if (Part("classes")) yield return ClassPageTest(def, hq, home, sets);
            if (Part("refit")) yield return RefitTest(def, hq, home, sets);
            if (Part("again")) yield return AgainTest(def, hq, home, sets);
            if (Part("ready")) yield return ReadyTest(def, hq, home, sets);
            if (Part("limit")) yield return LimitTest(def, hq, home, sets);
            if (Part("strays")) yield return Strays(def, hq, home, sets);
            if (Part("guardbays")) yield return GuardBaysTest(def, hq, home, sets);
            if (Part("churn")) yield return ChurnTest(def, hq, home, sets);
            if (Part("origin")) yield return OriginTest(def, hq, home, sets);
            if (Part("crowd")) yield return CrowdTest(def, hq, home, sets);
            if (Part("neighbours")) yield return NeighboursTest(def, hq, home, sets);
            if (Part("tumble")) yield return TumbleTest(def, hq, home, sets);
            if (Part("slowlow")) yield return SlowLowTest(def, hq, home, sets);
            if (Part("hudlist")) yield return ListTest(def, hq, home, sets);
            if (Part("bankdrop")) yield return BankDrop(def, hq, home, sets);
            if (wanted.Contains("ownfire")) yield return OwnFire(def, hq, home, sets);
            if (Part("mapping")) yield return MapTest(def, hq, home, sets);
            if (Part("carrier")) yield return CarrierTest(def, hq, home, sets);
            if (Part("chased")) yield return ChasedTest(def, hq, home, sets);
            if (Part("decoys")) yield return DecoysTest(def, hq, home, sets);
            if (Part("apart")) yield return ApartTest(def, hq, home, sets);
            if (Part("below")) yield return BelowTest(def, hq, home, sets);
            if (Part("few")) yield return FewTest(def, hq, home, sets);
            if (Part("runin")) yield return RunInTest(def, hq, home, sets);
            if (Part("alarm")) yield return AlarmTest(def, hq, home, sets);
            if (Part("swarm")) yield return SwarmTest(def, hq, home, sets);
            if (Part("hive")) yield return HiveTest(def, hq, home, sets);
            if (wanted.Contains("survey")) yield return Survey();
            if (wanted.Contains("heights")) Heights();
            if (Part("cost")) yield return CostTest(def, hq, home, sets);
            if (wanted.Contains("salvo")) yield return SalvoTest(def, hq, home, sets);
            if (wanted.Contains("reach")) yield return ReachTest(def, hq, home, sets);
            if (wanted.Contains("samsite")) yield return RadarTest(def, hq, home, sets, "RadarSAM1");
            if (wanted.Contains("samradar")) yield return RadarTest(def, hq, home, sets, "RadarSAM1+HLT-R");
            if (Part("homing")) yield return HomingTest(def, hq, home, sets);
            if (Part("skim")) yield return SkimTest(def, hq, home, sets);
            if (Part("ships")) yield return ShipsTest(def, hq, home, sets);
            if (Part("scout")) yield return ScoutTest(def, hq, home, sets);
            if (Part("dronelivery")) yield return DroneLiveryTest(def, hq, home, sets);
            if (Part("settings")) yield return SettingsTest(def, hq, home, sets);
            if (Part("intercept")) yield return InterceptTest(def, hq, home, sets);
            if (Part("decoy")) yield return DecoyTest(def, hq, home, sets);
            if (Part("escort")) yield return EscortTest(def, hq, home, sets);
            if (Part("orders")) yield return OrdersTest(def, hq, home, sets);
            if (Part("obey")) yield return ObeyTest(def, hq, home, sets);
            if (Part("obeyhome")) yield return ObeyHomeTest(def, hq, home, sets);
            if (Part("focus")) yield return FocusTest(def, hq, home, sets);
            if (Part("aimed")) yield return AimedTest(def, hq, home, sets);
            if (Part("marks")) yield return MarksTest(def, hq, home, sets);
            if (Part("launchall")) yield return LaunchAllTest(def, hq, home, sets);
            if (Part("hints")) yield return HintsTest(def, hq, home, sets);
            if (Part("polish")) yield return PolishTest(def, hq, home, sets);
            if (Part("pieces")) yield return Pieces(def, hq, home, sets);
            if (Part("another")) yield return SecondMercator(def, hq, home, sets);
            if (Part("fit")) yield return FitTest(def, hq, home, sets);
            if (Part("turrets")) yield return TurretsTest(def, hq, home, sets);
            if (Part("shield")) yield return ShieldTest(def, hq, home, sets);
            if (Part("radar")) yield return RadarTest(def, hq, home, sets);
            if (Part("ground")) yield return GroundTest(def, hq, home, sets);
            if (wanted.Contains("dive")) yield return DiveTest(def, hq, home, sets);
            if (Part("livery")) yield return Liveries(def, hq, home, sets);
            if (Part("strike")) yield return GroundStrike(def, hq, home, sets);
            if (wanted.Contains("cinema")) yield return Cinema(def, hq, home, sets);
            if (wanted.Contains("cinematic")) yield return CinematicTest(def, hq, home, sets);
            if (wanted.Contains("looks")) yield return Looks(def, hq, home, sets);
            if (wanted.Contains("gallery")) yield return Gallery(def, hq, home, sets);
            if (wanted.Any(w => w.StartsWith("trailer"))) yield return Trailer(def, hq, home, sets);
            if (wanted.Contains("escortpictures")) yield return EscortPictures(def, hq, home, sets);
            if (Part("recover")) yield return Recover(def, hq, home, sets);
            if (wanted.Contains("physics")) yield return PhysicsSwitch(def, hq, home, sets);
            if (Plugin.SelfTestParts.Value.Contains("tenkm")) yield return TenKilometres(hq);
            if (Plugin.SelfTestParts.Value.Contains("airbase")) yield return ToTheBase(hq, def, home, sets);
            if (Part("manoeuvre") || Part("turning") || Part("hard turn")) yield return Manoeuvre(def, hq, home, sets);
            if (Part("rearm")) yield return RearmTest(def, hq, bases.Where(x => x.CurrentHQ == hq).ToList(), sets);
            if (Part("takeoff")) yield return Takeoff(def, bases.Where(a => a.CurrentHQ == hq).ToList(), sets);
            // "second": the same once more in another mission, without the game having been started again, as players do
            if (wanted.Contains("second") && _round == 0)
            {
                Line($"---------- the first mission is over, {_failed.Count} failures; back to the main menu");
                Application.logMessageReceived -= Heard;
                Release();
                Time.timeScale = 1f;
                _held.Clear(); _done.Clear();
                NetworkManagerNuclearOption.i.Stop(setDisconnectReason: true);
                for (float end = Time.unscaledTime + 60f; GameManager.gameState != GameState.Menu && Time.unscaledTime < end;) yield return new WaitForSecondsRealtime(0.5f);
                if (GameManager.gameState != GameState.Menu) { Fail("the game doesn't go back to its menu"); Finish(); yield break; }
                yield return new WaitForSecondsRealtime(8f);
                yield return FromMenu();
                for (float end = Time.unscaledTime + 120f; Time.unscaledTime < end;)
                {
                    yield return new WaitForSecondsRealtime(1f);
                    if (GameManager.gameState == GameState.SinglePlayer && MissionManager.IsRunning && FactionRegistry.HQLookup.Count > 0 && NetworkSceneSingleton<Spawner>.i != null && GameManager.GetLocalPlayer<Player>(out _)) break;
                }
                _round = 1;
                Line($"---------- the second mission; the first unit's number is {UnitRegistry.allUnits.Where(u => u != null).Select(u => u.persistentID.Id).DefaultIfEmpty().Min()}");
                yield return Run();
                yield break;
            }
            if (_errors > 0) Fail($"{_errors} errors in the game's log, the first: {_error}");
            Verdict();
            Finish();
        }

        private static WeaponMount? Mount(string key) => Encyclopedia.WeaponLookup.TryGetValue(key, out var m) ? m : null;

        private static Loadout Loadout(HardpointSet[] sets, bool full)
        {
            var fighter = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Gunfighter));
            var strike = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(Hammerheads.Strike));
            var mounts = sets.Take(full ? sets.Length : StealthPods.StockSets).Select(s =>
            {
                WeaponMount? m = s.name == "Forward Drop Bays" ? Mount("Capacitor_20MJ_CJ1") : s.name == "Rear Drop Bays" ? Mount(Hammerheads.Gunfighter)
                    : s.name == "Nose Mount" ? Mount("laser_CargoJet1") : s.name == "Dorsal Mount" ? Mount("Radar_CJ1") : StealthPods.Is(s) ? s.name.StartsWith("Left") ? fighter : strike : null;
                return new Loadout.Mount(m!);
            }).ToList();
            return new Loadout(mounts);
        }

        // ---------- the loadout screen ----------

        /// <summary>What one of the game's missiles is made of: its parts, their sizes, and the numbers it flies by. (For weapons built from it.)</summary>
        private void Anatomy(string key)
        {
            var prefab = Encyclopedia.Lookup.Values.FirstOrDefault(u => u != null && string.Equals(u.jsonKey, key, StringComparison.OrdinalIgnoreCase))?.unitPrefab ?? Encyclopedia.WeaponLookup.Values.FirstOrDefault(m => m != null && string.Equals(m.jsonKey, key, StringComparison.OrdinalIgnoreCase))?.prefab;
            if (key == "ground")
            {
                foreach (var u in Encyclopedia.i.vehicles.Cast<UnitDefinition>().Concat(Encyclopedia.i.ships).Concat(Encyclopedia.i.buildings).Where(u => u != null))
                    Line($"  {u.jsonKey} \"{u.unitName}\" {u.GetType().Name}: armour tier {u.armorTier}, takes {u.damageTolerance}, worth {u.value}, surface {u.GetOpportunity(new RoleIdentity { antiSurface = 1f }):0.00}, seen from {u.visibleRange:0}, radar {u.radarSize}");
                return;
            }
            if (prefab == null) { Line($"  anatomy: no {key}"); return; }
            Line($"Anatomy of {key}:");
            string Value(object? v, int deep)
            {
                if (v == null || (v is UnityEngine.Object o && o == null)) return "-";
                if (v is UnityEngine.Object u) return $"<{u.name}>";
                if (v is string || v.GetType().IsPrimitive || v.GetType().IsEnum || v is Vector3 || v is Color) return v is float f ? f.ToString("0.####") : v.ToString();
                if (deep <= 0) return v.GetType().Name;
                if (v is System.Collections.IEnumerable all) return "[" + string.Join(" | ", all.Cast<object>().Take(12).Select(x => Value(x, deep - 1))) + "]";
                return "{" + string.Join(", ", v.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Take(40).Select(x => $"{x.Name}={Value(x.GetValue(v), deep - 1)}")) + "}";
            }
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                int depth = 0; for (var p = t; p != prefab.transform; p = p.parent) depth++;
                var mesh = t.GetComponent<MeshFilter>(); var r = t.GetComponent<Renderer>();
                Line($"  {new string(' ', depth * 2)}{t.name} at {t.localPosition:F2} turned {t.localEulerAngles:F0} x{t.localScale:F2}{(t.gameObject.activeSelf ? "" : " OFF")}{(mesh != null && mesh.sharedMesh != null ? $"; mesh {mesh.sharedMesh.name} {mesh.sharedMesh.bounds.size:F2} round {mesh.sharedMesh.bounds.center:F2}, {mesh.sharedMesh.vertexCount} points" : "")}{(r != null ? $"; {r.GetType().Name} {string.Join("+", r.sharedMaterials.Where(m => m != null).Select(m => m.name))}" : "")}; {string.Join(", ", t.GetComponents<Component>().Where(c => c != null && !(c is Transform) && !(c is MeshFilter) && !(c is Renderer)).Select(c => c is BoxCollider b ? $"Box {b.size:F2}" : c is CapsuleCollider k ? $"Capsule {k.radius:0.00}x{k.height:0.00}" : c.GetType().Name))}");
            }
            foreach (var c in prefab.GetComponentsInChildren<MonoBehaviour>(true).Where(c => c is Missile || c is MissileSeeker || c is MountedMissile || c is TargetDetector))
                Line($"  {c.GetType().Name}: {string.Join("; ", c.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly).Select(x => $"{x.Name}={Value(x.GetValue(c), 3)}"))}");
            foreach (var c in prefab.GetComponentsInChildren<TargetDetector>(true)) Line($"  eyes: {string.Join("; ", typeof(TargetDetector).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Select(x => $"{x.Name}={Value(x.GetValue(c), 1)}"))}");
            if (prefab.GetComponent<Missile>() is Missile m) Line($"  weapon: {Value(m.GetWeaponInfo().targetRequirements, 1)}; effectiveness {Value(m.GetWeaponInfo().effectiveness, 1)}; pierce {m.GetWeaponInfo().pierceDamage}, blast {m.GetWeaponInfo().blastDamage}, armour {m.GetWeaponInfo().armorTierEffectiveness}, pK {m.GetWeaponInfo().pK}, cost {m.GetWeaponInfo().costPerRound}, overHorizon {m.GetWeaponInfo().overHorizon}");
        }

        /// <summary>What piles up in the memory while a test runs, twice a minute.</summary>
        private IEnumerator Memory()
        {
            Dictionary<string, int> first = new Dictionary<string, int>(), last = new Dictionary<string, int>();
            for (float t0 = Time.realtimeSinceStartup; ; )
            {
                var now = Resources.FindObjectsOfTypeAll<UnityEngine.Object>().GroupBy(o => o.GetType().Name).ToDictionary(g => g.Key, g => g.Count());
                if (first.Count == 0) first = now;
                string More(Dictionary<string, int> than) => string.Join(", ", now.Select(k => (k.Key, more: k.Value - (than.TryGetValue(k.Key, out int was) ? was : 0))).Where(k => k.more > 20).OrderByDescending(k => k.more).Take(8).Select(k => $"{k.Key} +{k.more}"));
                Line($"  [memory] {Time.realtimeSinceStartup - t0:0} s: managed {GC.GetTotalMemory(false) >> 20} of {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20} MB, engine {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20} of {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20} MB, graphics {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() >> 20} MB, all {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB, {Time.frameCount} pictures; since the start: {More(first)}; since the last: {More(last)}");
                last = now;
                string Names<T>() where T : UnityEngine.Object => string.Join(", ", Resources.FindObjectsOfTypeAll<T>().GroupBy(o => o.name).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Count()} \"{g.Key}\""));
                long before = GC.GetTotalMemory(false); int ran = GC.CollectionCount(0);
                GC.Collect();
                Line($"    pictures {Names<Texture2D>()}; materials {Names<Material>()}; the collector ({UnityEngine.Scripting.GarbageCollector.GCMode}, ran {ran} times) takes managed from {before >> 20} to {GC.GetTotalMemory(true) >> 20} MB");
                yield return new WaitForSecondsRealtime(30f);
            }
        }

        /// <summary>What the drone's material is made of, for the paint.</summary>
        private void Maps()
        {
            var own = Encyclopedia.Lookup[Plugin.DroneKey].unitPrefab.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).First(m => m != null && m.name.StartsWith("UCAV1_skin"));
            Line($"  {own.name}, {own.shader.name}: {string.Join(", ", Enumerable.Range(0, own.shader.GetPropertyCount()).Where(i => own.shader.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Texture).Select(i => $"{own.shader.GetPropertyName(i)} {(own.shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Float || own.shader.GetPropertyType(i) == UnityEngine.Rendering.ShaderPropertyType.Range ? own.GetFloat(own.shader.GetPropertyName(i)).ToString("0.##") : "")}"))}");
            foreach (string name in own.GetTexturePropertyNames())
            {
                var t = own.GetTexture(name);
                Line($"    {name}: {(t == null ? "none" : $"{t.name} {t.width}x{t.height} {t.graphicsFormat}")}");
                if (t == null) continue;
                var rt = RenderTexture.GetTemporary(1024, 1024, 0, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm);
                Graphics.Blit(t, rt);
                var before = RenderTexture.active; RenderTexture.active = rt;
                var read = new Texture2D(1024, 1024, TextureFormat.RGBA32, false, true); read.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0); read.Apply();
                RenderTexture.active = before; RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes(Path.Combine(_dir, $"map{name}.bin"), read.GetRawTextureData());
                Destroy(read);
            }
        }

        private IEnumerator Menu(AircraftDefinition def, List<Airbase> bases)
        {
            var ui = SceneSingleton<GameplayUI>.i;
            Line($"The Mercator is offered at: {string.Join(", ", FactionRegistry.airbaseLookup.Values.Where(b => b != null && b.GetAvailableAircraft().Contains(def)).Select(b => $"{b.SavedAirbase.DisplayName} ({(b.CurrentHQ != null ? b.CurrentHQ.faction.factionName : "nobody")})"))}");
            var at = bases.FirstOrDefault(b => b.GetAvailableAircraft().Contains(def));
            if (at == null) { Line("Menu: no friendly airbase here offers the Mercator; the screen isn't checked."); yield break; }
            ui.SelectAirbase(at);
            ui.SelectAircraft();
            yield return new WaitForSecondsRealtime(1.5f);
            var menu = FindFirstObjectByType<AircraftSelectionMenu>();
            if (menu == null) { Fail("the loadout screen didn't open"); yield break; }
            menu.SetSelectedType(def);
            yield return new WaitForSecondsRealtime(2f);
            var preview = AccessTools.Field(typeof(AircraftSelectionMenu), "previewAircraft").GetValue(menu) as Aircraft;
            var selectors = FindObjectsByType<WeaponSelector>(FindObjectsInactive.Include, FindObjectsSortMode.None).ToList();
            string Name(WeaponSelector s) => (AccessTools.Field(typeof(WeaponSelector), "hardpointName").GetValue(s) as TMP_Text)?.text ?? "?";
            TMP_Dropdown Drop(WeaponSelector s) => (TMP_Dropdown)AccessTools.Field(typeof(WeaponSelector), "dropdown").GetValue(s);
            Line($"Menu at {at.SavedAirbase.DisplayName}: " + string.Join(" | ", selectors.Select(s => $"{Name(s)}{(s.gameObject.activeSelf ? "" : " (merged)")}: {string.Join(", ", Drop(s).options.Select(o => o.text))}")));
            var wings = new[] { StealthPods.TipSets, StealthPods.InnerSets }.Select(n => selectors.FirstOrDefault(s => s.gameObject.activeInHierarchy && Name(s) == n)!).ToList();
            if (wings.Any(w => w == null)) { Fail("the loadout screen lacks an entry for the pods"); yield return Screen("menu without pods"); yield break; }
            if (wings.Any(w => StealthPods.Mounts.Any(m => Drop(w).options.All(o => o.text != m.mountName)))) Fail("some pods aren't offered on the loadout screen (rank or airbase limits?)");
            // pick a pod as a click does, then look
            var wing = wings[0];
            for (int k = 0; k < wings.Count; k++)
            {
                Drop(wings[k]).value = Drop(wings[k]).options.FindIndex(o => o.text == StealthPods.Mounts[0].mountName);
                yield return new WaitForSecondsRealtime(1.5f);
                Line($"  picked \"{Drop(wings[k]).captionText?.text}\" for {Name(wings[k])}: pods on the Mercator in the hangar: {Pods(preview).Count}");
                if (Pods(preview).Count != 2 * (k + 1)) Fail("choosing a pod didn't fit one under each wing");
            }
            yield return Screen("menu pods chosen");
            Drop(wing).Show();
            yield return new WaitForSecondsRealtime(1f);
            yield return Screen("menu list open");
            Drop(wing).Hide();
            if (preview != null && Pods(preview).Count == InPods)
            {
                yield return Parked(preview, "parked");
                // the livery list, as a click on it does
                var list = (TMP_Dropdown)AccessTools.Field(typeof(LoadoutSelector), "liveryDropdown").GetValue(FindFirstObjectByType<LoadoutSelector>());
                Line($"  liveries offered: {string.Join(", ", list.options.Select(o => o.text))}; at first {list.captionText?.text}");
                for (int k = 0; k < list.options.Count; k++)
                {
                    list.value = (list.value + 1) % list.options.Count;
                    if (list.options.Count == 1) list.onValueChanged.Invoke(0);
                    yield return Dressed(preview, $"in the hangar, \"{list.options[list.value].text}\"");
                    yield return Snap($"hangar livery {k + 1}", preview.transform.TransformPoint(new Vector3(41f, -1.5f, 12f)), preview.transform.TransformPoint(new Vector3(26f, 0f, -11f)), 45f);
                }
            }
            foreach (var w in wings) Drop(w).value = 0;
            yield return new WaitForSecondsRealtime(1f);
            menu.ReturnToMap();
            yield return new WaitForSecondsRealtime(1f);
        }

        // ---------- the paint ----------

        /// <summary>The livery on the wing itself, and whether all four pods have it on.</summary>
        private static Texture? OnWing(Aircraft a) => a.partLookup.FirstOrDefault(p => p != null && p.name == "wing3_R")?.GetComponent<MeshRenderer>()?.sharedMaterial?.GetTexture("_Livery");

        private IEnumerator Dressed(Aircraft a, string what)
        {
            var was = OnWing(a);
            float t0 = Time.realtimeSinceStartup, on = -1f;
            var pods = Pods(a).Select(h => h.GetSpawnedPrefab().GetComponent<PodPaint>()).ToList();
            bool All() => pods.All(p => p.Wears != null && ReferenceEquals(p.Wears, OnWing(a)));
            // the game itself takes a moment to load it
            while (Time.realtimeSinceStartup - t0 < 12f && (Time.realtimeSinceStartup - t0 < 1.5f || !All()))
            {
                if (on < 0f && !ReferenceEquals(OnWing(a), was)) on = Time.realtimeSinceStartup - t0;
                yield return null;
            }
            var paints = pods.Select(p => p.Mine != null ? p.Mine.GetTexture("_Livery") : null).ToList();
            Line($"  {what}: wing wears {OnWing(a)?.name ?? "nothing"} {(on < 0f ? "(as before)" : $"after {on:0.0} s")}; pods wear {string.Join(" | ", paints.Select(p => p == null ? "NOTHING" : p.name))}");
            if (!All()) Fail($"{what}: the pods don't wear the wing's livery");
            if (paints.Distinct().Count() != pods.Count) Fail($"{what}: two pods have the same picture on");
            if (pods.Any(p => p.Mine != null && p.Skins.Any(r => !r.sharedMaterials.Contains(p.Mine)))) Fail($"{what}: a part of a pod isn't painted");
        }

        private IEnumerator Liveries(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, 1500f, 0f));
            if (a == null) { Fail("no Mercator for the liveries"); yield break; }
            Hold(a);
            yield return Level(3f);
            void Say(string s) => Line("    " + s);
            PaintShop.Done += Say;
            var options = new List<(LiveryKey key, string label)>();
            LoadoutSelector.GetLiveryOptions(options, def, hq.faction.factionName, true);
            // the game's own of both sides, then those from the workshop, and the first again: that one is there already
            var all = def.aircraftParameters.liveries.Select((l, i) => (key: new LiveryKey(i), label: l.name)).Concat(options.Where(o => o.key.Type != LiveryKey.KeyType.Builtin)).ToList();
            all.Add(all[0]); all.Add(all[1]);
            Vector3 W(float x, float y, float z) => a.transform.TransformPoint(new Vector3(x, y, z));
            for (int k = 0; k < all.Count; k++)
            {
                a.SetLiveryKey(all[k].key);
                yield return Dressed(a, $"in flight, \"{all[k].label}\"");
                if (k >= all.Count - 2) continue;
                float was = Time.timeScale; Time.timeScale = 0f;
                yield return Snap($"livery {k} front", W(43f, -3f, 10f), W(25f, 0.3f, -10f), 45f);
                yield return Snap($"livery {k} behind", W(12f, -4f, -29f), W(26f, 0.3f, -11f), 42f);
                yield return Snap($"livery {k} below", W(30f, -17f, 4f), W(27f, 0f, -11f), 45f);
                yield return Snap($"livery {k} left", W(-41f, 3.5f, 6f), W(-26f, 0f, -11f), 45f);
                yield return Snap($"livery {k} close", W(38.5f, -1.2f, -7.5f), W(31f, 0f, -12f), 45f);
                yield return Snap($"livery {k} whole", W(42f, 10f, 40f), W(4f, 0f, -4f), 50f);
                Time.timeScale = was;
            }
            PaintShop.Done -= Say;
            // a pod's pieces in it (the last put on: camouflage)
            Plugin.Recovery.Value = false;
            var pod = Pods(a)[1];
            var release = pod.GetSpawnedPrefab().GetComponent<PodRelease>();
            var carried = pod.GetSpawnedPrefab().GetComponentInChildren<MountedUnit>(true);
            var station = a.weaponStations.First(s => s.Weapons.Contains(carried));
            for (int k = 0; k < 2 && !release.Gone; k++)
            {
                station.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                for (float end = Time.time + 6f; !release.Gone && Time.time < end;) yield return new WaitForFixedUpdate();
            }
            if (!release.Gone) Fail("the painted pod didn't break away");
            yield return new WaitForSeconds(0.75f);
            float scale = Time.timeScale; Time.timeScale = 0f;
            yield return Snap("livery pod away", W(50f, -1f, -38f), W(29f, -4f, -17f), 58f);
            var debris = FindFirstObjectByType<PodDebris>();
            if (debris == null || debris.GetComponentsInChildren<MeshRenderer>().Count(r => r.sharedMaterials.Any(m => m != null && m.HasProperty("_Livery") && m.GetTexture("_Livery") == release.GetComponent<PodPaint>().Mine!.GetTexture("_Livery"))) < 4) Fail("the pieces of the pod aren't in its livery");
            else yield return Snap("livery pieces", debris.Pieces[0].position + a.transform.right * 9f + a.transform.up * 1.5f - a.transform.forward * 6f, (debris.Pieces[0].position + debris.Pieces[1].position) / 2f, 55f);
            Time.timeScale = scale;
            Plugin.Recovery.Value = true;
            Release();
        }

        private IEnumerator Parked(Aircraft a, string name)
        {
            var t = a.transform;
            yield return Snap(name + " front", t.TransformPoint(new Vector3(24f, 0f, 48f)), t.TransformPoint(new Vector3(12f, 0f, -4f)), 50f);
            yield return Snap(name + " pods", t.TransformPoint(new Vector3(41f, -1.5f, 12f)), t.TransformPoint(new Vector3(26f, 0f, -11f)), 45f);
        }

        private static List<Hardpoint> Pods(Aircraft? a) =>
            a?.weaponManager?.hardpointSets?.Where(StealthPods.Is).SelectMany(s => s.hardpoints).Where(h => h.GetSpawnedPrefab() != null).ToList() ?? new List<Hardpoint>();

        // ---------- a loadout from before ----------

        private IEnumerator Old(AircraftDefinition def, Player player, FactionHQ hq, Airbase? home)
        {
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            foreach (int length in new[] { StealthPods.StockSets, StealthPods.StockSets + 2 })
            {
                Aircraft? a = null;
                var old = new Loadout(Loadout(sets, full: true).mounts.Take(length).ToList());
                yield return Spawn(def, null, hq, home, old, x => a = x);
                if (a == null) { Fail("no Mercator for the old loadout"); yield break; }
                var got = a.weaponManager.hardpointSets.Select(s => s.mount.WeaponMount?.jsonKey ?? "-").ToList();
                Line($"Old {length}-station loadout: {a.loadout.mounts.Count} entries now: {string.Join(", ", got)}");
                if (a.loadout.mounts.Count != sets.Length || got[5] != "laser_CargoJet1" || got.Skip(StealthPods.StockSets).Take(length - StealthPods.StockSets).Any(g => g == "-") || got.Skip(length).Any(g => g != "-")) Fail("an old loadout doesn't keep its weapons");
                // (gone in the moment between a launch and its sound: the game stumbled over that)
                foreach (var unit in a.GetComponentsInChildren<MountedUnit>(true).Where(u => u.GetAmmoLoaded() > 0).Take(2))
                    unit.Fire(a, null!, Vector3.zero, a.weaponStations.First(s => s.Weapons.Contains(unit)), a.GlobalPosition());
                NetworkSceneSingleton<Spawner>.i.DestroyLocal(a.gameObject, 0f);
                yield return new WaitForSeconds(StealthPods.RailDelay + 1f);
            }
        }

        // ---------- the pods on the aircraft ----------

        private IEnumerator Kit(Aircraft a)
        {
            var t = a.transform;
            float was = Time.timeScale;
            Time.timeScale = 0f;
            Line("Weapon stations: " + string.Join(", ", a.weaponStations.Select(s => $"{s.WeaponInfo?.weaponName} {s.Ammo}")));
            int drones = a.weaponStations.SelectMany(s => s.Weapons).OfType<MountedUnit>().Count();
            Line($"Hammerheads aboard: {drones}");
            if (drones != InAll) Fail($"{drones} Hammerheads aboard, not {InAll}");
            var pods = Pods(a);
            if (pods.Count != InPods) { Fail($"{pods.Count} pods on the wings"); Time.timeScale = was; yield break; }
            foreach (var h in pods)
            {
                var g = h.GetSpawnedPrefab();
                Bounds B(string child)
                {
                    var c = g.transform.Find(child); Bounds? b = null;
                    foreach (var f in c.GetComponentsInChildren<MeshFilter>())
                        foreach (var k in Corners(f.sharedMesh.bounds)) { var p = g.transform.InverseTransformPoint(f.transform.TransformPoint(k)); if (b == null) b = new Bounds(p, Vector3.zero); else { var x = b.Value; x.Encapsulate(p); b = x; } }
                    return b ?? new Bounds();
                }
                Bounds pod = B("Stealth pod"), drone = B("Drone"), pylon = B("Pylon");
                Line($"  {h.part.name}: pod at {V(t.InverseTransformPoint(g.transform.position))}, {V(pod.min)}..{V(pod.max)}; drone {V(drone.min)}..{V(drone.max)}; pylon {V(pylon.min)}..{V(pylon.max)}; doors {h.bayDoors.Length}; wing part {h.part.rb?.mass:0} kg");
                if (!(drone.min.x > pod.min.x && drone.max.x < pod.max.x && drone.min.y > pod.min.y && drone.max.y < pod.max.y && drone.min.z > pod.min.z && drone.max.z < pod.max.z)) Fail("the drone sticks out of the pod");
                if (h.bayDoors.Length != 2) Fail("the pod's doors aren't the hardpoint's");
            }
            Vector3 W(float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));
            yield return Snap("air front below", W(20f, -14f, 60f), W(4f, 0f, -4f), 50f);
            yield return Snap("air behind above", W(-30f, 22f, -60f), W(0f, 0f, -4f), 50f);
            yield return Snap("pod front", W(38f, -4f, 9f), W(27.5f, 0.3f, -11f), 45f);
            yield return Snap("pods ahead", W(27f, -1.5f, 16f), W(26f, 0.5f, -11f), 45f);
            yield return Snap("pod side", W(48f, -0.5f, -13f), W(30.5f, 0.3f, -12.6f), 45f);
            yield return Snap("pod inboard", W(11f, -2.5f, -20f), W(26f, 0.3f, -11f), 45f);
            yield return Snap("pod behind", W(33f, -3f, -34f), W(27f, 0.3f, -11f), 45f);
            yield return Snap("pod below", W(27.5f, -21f, -8f), W(27f, 0f, -11.4f), 50f);
            yield return Snap("left pod", W(-40f, -3.5f, 5f), W(-27.5f, 0.3f, -11.4f), 45f);
            yield return Snap("pylon close", W(36f, 0.6f, -6.7f), W(31f, 1.3f, -12.3f), 45f);
            yield return Snap("pylon inner", W(18.9f, -0.2f, -14.5f), W(24.5f, 1.3f, -9.8f), 45f);
            foreach (var d in pods.SelectMany(h => h.bayDoors)) d.SetOpenInstant(true);
            yield return Snap("doors open below", W(35f, -10f, -2f), W(28f, -0.5f, -11.4f), 48f);
            yield return Snap("doors open behind", W(23f, -7f, -27f), W(27.5f, -0.8f, -11.4f), 45f);
            foreach (var d in pods.SelectMany(h => h.bayDoors)) d.SetOpenInstant(false);
            Time.timeScale = was;
        }

        // ---------- hard flying ----------

        private IEnumerator Fly(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            // the same loadout without and with the pods, side by side, the same stick
            Aircraft? plain = null, podded = null;
            var without = Loadout(sets, full: true);
            for (int i = StealthPods.StockSets; i < without.mounts.Count; i++) without.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.Empty;
            yield return Spawn(def, null, hq, home, without, a => plain = a, new Vector3(-400f, 2500f, 0f));
            yield return Spawn(def, null, hq, home, Loadout(sets, full: true), a => podded = a, new Vector3(400f, 2500f, 0f));
            if (plain == null || podded == null) { Fail("no aircraft for the flying test"); yield break; }
            Release();
            Hold(plain); Hold(podded);
            yield return Level(6f);
            string State(Aircraft a) => a == null ? "gone" : string.Join(" ", new[] { "wing3_L", "wingtip_L", "wing3_R", "wingtip_R" }.Select(n => { var p = a.partLookup.FirstOrDefault(x => x != null && x.name == n); return p == null || p.IsDetached() ? n + ":OFF" : $"{p.hitPoints:0}"; })) + (a.disabled ? " LOST" : "");
            foreach (var (name, stick, seconds) in new[] { ("pull up", new Vector3(1f, float.NaN, 0f), 4f), ("push over", new Vector3(-0.6f, float.NaN, 0f), 2.5f), ("roll right", new Vector3(float.NaN, 1f, 0f), 4f), ("roll left", new Vector3(float.NaN, -1f, 0f), 4f), ("pull in a bank", new Vector3(1f, float.NaN, 60f), 6f), ("roll while pulling", new Vector3(0.7f, 1f, 0f), 3f) })
            {
                foreach (var x in _held) TestPilot.Take(x).MaxG = 0f;
                Stick = stick;
                float b0 = Bank(plain), b1 = Bank(podded);
                yield return new WaitForSeconds(seconds);
                string Say(Aircraft a, float b) => a == null ? "gone" : $"{TestPilot.Take(a).MaxG:0.0} g, bank {b:0} -> {Bank(a):0}, {a.speed:0} m/s, {State(a)}";
                Line($"  {name}: without pods {Say(plain, b0)} | with {Say(podded, b1)}");
                yield return Level(5f);
            }
            if (State(podded).Contains("OFF") || State(podded).Contains("LOST")) Fail(State(plain).Contains("OFF") || State(plain).Contains("LOST") ? "both Mercators broke up: the test flies too hard" : "the Mercator with the pods broke up where the one without didn't");
            Release();
        }

        private static float Bank(Aircraft a) => -Mathf.DeltaAngle(0f, a.transform.eulerAngles.z);

        private void Hold(Aircraft a)
        {
            if (!_held.Contains(a)) _held.Add(a);
            TestPilot.Take(a);
        }

        private IEnumerator Level(float seconds)
        {
            Stick = Course.Free;
            yield return new WaitForSeconds(seconds);
        }

        /// <summary>Done with these: they fly on level until the next one is in the air, then they and their drones are taken away.</summary>
        private void Release()
        {
            Stick = Course.Free;
            foreach (var a in _held) if (a != null) { TestPilot.Take(a).Speed = 200f; _done.Add(a); }
            _held.Clear();
        }

        private void Clean(Aircraft? keep)
        {
            // the camera hangs on what it follows, and would go with it: without one the whole game throws errors from then on
            var cam = SceneSingleton<CameraStateManager>.i;
            if (cam != null && cam.followingUnit != keep && _done.Count > 0) cam.SetFollowingUnit(keep!);
            foreach (var a in _done.Where(a => a != null && !a.disabled && a != keep).Concat(FindObjectsByType<Aircraft>(FindObjectsSortMode.None).Where(x => _done.Count > 0 && x.definition.jsonKey == "UCAV1")).ToList())
            {
                // nobody at the stick any more: a drone that then wants to land, and may not, has the game look for its pilot's parachute when it is gone
                foreach (var pilot in a.pilots) if (pilot != null && pilot.currentState != null) pilot.SwitchState(null);
                if (!a.disabled) { a.NetworkunitState = Unit.UnitState.Returned; a.Networkdisabled = true; }      // (one shot down is still falling: away with it too)
                foreach (var p in a.partLookup) if (p != null) Destroy(p.gameObject, 1f);
                Destroy(a.gameObject, 1f);
            }
            _done.Clear();
            // the old one's pilot, leaving after the new one is there, takes the HUD along; for a player it is the other way round
            var hud = SceneSingleton<CombatHUD>.i;
            if (keep != null && hud != null && hud.aircraft != keep && _player != null && _player.Aircraft == keep) hud.SetAircraft(keep);
        }

        /// <summary>What Mercators and Hammerheads touched since the last time.</summary>
        /// <summary>A word from the mod itself while the test runs.</summary>
        internal static void Note(string what) => _now?.Line("    " + what);
        private static SelfTest? _now;
        internal static SelfTest? Self => _now;

        private bool Touched(string when)
        {
            var c = TestPilot.Contacts.ToList();
            TestPilot.Contacts.Clear();
            Line($"  contacts {when}: " + (c.Count == 0 ? "none" : string.Join("; ", c.OrderBy(k => k.Value.first).Select(k => $"{k.Key} x{k.Value.n} from {k.Value.first:0.0} s, {k.Value.speed:0} m/s"))));
            // (now and then the game puts a new drone together with its fins against its own body: both at rest, nothing hits anything)
            return c.Any(k => !(k.Value.speed < 0.5f && System.Text.RegularExpressions.Regex.IsMatch(k.Key, @"^UCAV1(#\d+) \S+ (hits|rubs) UCAV1\1 ")));
        }

        // ---------- as it is drawn ----------

        /// <summary>
        /// Where a launched drone is drawn, frame by frame, seen from the Mercator, from the pod until it flies: it must go on without a
        /// jump, also where the real drone takes the place of the one in the pod.
        /// </summary>
        private IEnumerator Smooth(Aircraft a)
        {
            // ("fps 240": as on a fast screen; 60 otherwise)
            // (the game holds its own pace: its clock is moved on by that much with every picture instead)
            float fps = Said("fps ", 0f), step0 = Time.captureDeltaTime; int frames = 0; float since0 = 0f;
            if (fps > 0f) Time.captureDeltaTime = 1f / fps;
            Hold(a);
            var manager = SceneSingleton<CameraStateManager>.i;
            manager.SetFollowingUnit(a);
            manager.SwitchState(manager.orbitState);
            yield return Level(4f);
            var deck = a.GetComponent<Deck>();
            foreach (var bay in deck.Bays.OrderBy(b => b.Pod == null ? 1 : 0).ToList())
            {
                string name = $"{bay.Name} {deck.Bays.IndexOf(bay) + 1}";
                var had = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
                using var w = new StreamWriter(Path.Combine(_dir, $"frames_{name.Replace(' ', '_')}.csv"));
                w.WriteLine("time,dt,fixed,phase,x,y,z,ax,ay,az,simple,mercator_z,wing_z");
                a.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                Aircraft? drone = null;
                MeshRenderer? skin = null;
                Vector3 last = Vector3.zero, speed = Vector3.zero;
                float worst = 0f, worstAt = 0f; string worstIn = ""; bool any = false; int moved = -100, stalled = 0; float slowest = 0f, before = 0f; Vector3 lastAt = a.transform.position;
                Camera? cam = null;
                int shot = 0;
                float swapped = -1f;
                if (Plugin.SelfTestParts.Value.Contains("frames"))
                {
                    cam = new GameObject("MercatorStealthPods self-test camera").AddComponent<Camera>();
                    cam.cullingMask &= ~((1 << PhysicsLayers.HUD) | (1 << PhysicsLayers.UI));
                    cam.fieldOfView = 40f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 40000f;
                    cam.targetTexture = new RenderTexture(800, 450, 24);
                    var hang = bay.Hardpoint.transform.position;
                    cam.transform.SetParent(bay.Hardpoint.transform, false);
                    cam.transform.position = hang + a.transform.TransformVector(new Vector3(bay.Hardpoint.transform.position.x < a.transform.position.x ? -16f : 16f, -3f, 14f));
                    cam.transform.rotation = Quaternion.LookRotation(hang - a.transform.up * 5f - cam.transform.position, a.transform.up);
                }
                for (float t0 = Time.time; Time.time - t0 < 8f;)
                {
                    yield return new WaitForEndOfFrame();
                    frames++; since0 += Time.deltaTime;
                    if (cam != null)
                    {
                        if (swapped < 0f && drone != null) swapped = Time.time;
                        // a few before it, those of the swap, and where the drone itself is shown again
                        float since = Time.time - swapped;
                        bool take = swapped < 0f ? bay.Unit.ammo == 0 && Fallen(bay) > 4.35f : since < 0.05f || (since > 0.33f && since < 0.42f);
                        if (take)
                        {
                            RenderTexture.active = cam.targetTexture;
                            var tex = new Texture2D(800, 450, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, 800, 450), 0, 0);
                            RenderTexture.active = null;
                            File.WriteAllBytes(Path.Combine(_dir, $"frame_{name.Replace(' ', '_')}_{shot++:00}_{(swapped < 0f ? "before" : drone != null && drone.GetComponent<Handover>() != null ? "handover" : "after")}.jpg"), tex.EncodeToJPG(90));
                            Destroy(tex);
                        }
                    }
                    if (drone == null) drone = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(x => !had.Contains(x) && x.definition.jsonKey == "UCAV1");
                    if (skin == null && drone != null) skin = drone.partLookup.Where(p => p != null).SelectMany(p => p.GetComponents<MeshRenderer>()).FirstOrDefault(r => r.GetComponent<MeshFilter>()?.sharedMesh?.name == "UCAV1_fuselage");
                    bool inPod = bay.Unit.gameObject.activeInHierarchy && bay.Unit.ammo == 0;
                    Transform? at = inPod ? bay.Unit.GetComponentsInChildren<MeshFilter>().FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name == "UCAV1_fuselage")?.transform : skin != null ? skin.transform : null;
                    string phase = inPod ? "pod" : skin != null ? "free" : "none";
                    if (at == null) { if (bay.Unit.ammo == 0) w.WriteLine($"{Time.time - t0:0.0000},{Time.deltaTime:0.0000},{Time.fixedTime - t0:0.0000},{phase}"); continue; }
                    var p = a.transform.InverseTransformPoint(at.position + (inPod || drone == null ? Vector3.zero : drone.GetComponent<Handover>()?.Off ?? Vector3.zero));
                    var e = (Quaternion.Inverse(a.transform.rotation) * at.rotation).eulerAngles;
                    w.WriteLine(System.FormattableString.Invariant($"{Time.time - t0:0.0000},{Time.deltaTime:0.0000},{Time.fixedTime - t0:0.0000},{phase},{p.x:0.000},{p.y:0.000},{p.z:0.000},{Mathf.DeltaAngle(0f, e.x):0.00},{Mathf.DeltaAngle(0f, e.y):0.00},{Mathf.DeltaAngle(0f, e.z):0.00},{(drone != null && drone.simplePhysics ? 1 : 0)},{Vector3.Dot(a.transform.position, a.transform.forward):0.000},{a.transform.InverseTransformPoint(bay.Hardpoint.transform.position).z:0.000}"));
                    if (any)
                    {
                        var step = p - last;
                        float off = (step - speed * Time.deltaTime).magnitude;                 // from where it should be by its own motion
                        // (once a kilometre the game moves its whole world back: that frame isn't the drone's)
                        if ((a.transform.position - lastAt).magnitude > 300f) moved = Time.frameCount;
                        // (nor can it be told after a stall: in a fifth of a second its speed changes by itself)
                        bool stall = Time.deltaTime > 0.045f || before > 0.045f;
                        if (stall) stalled++;
                        before = Time.deltaTime;
                        if (!stall && off > worst && Time.time - t0 > 0.05f && Time.frameCount - moved > 4) (worst, worstAt, worstIn) = (off, Time.time - t0, phase);
                        slowest = Mathf.Max(slowest, Time.unscaledDeltaTime);
                        if (Time.deltaTime > 0f) speed = step / Time.deltaTime;
                    }
                    (last, any, lastAt) = (p, true, a.transform.position);
                }
                if (cam != null) { cam.targetTexture.Release(); Destroy(cam.gameObject); }
                Line($"Smooth, {name}: worst jump between two frames {worst * 100f:0} cm, {worstAt:0.00} s after the launch ({worstIn}); longest frame {slowest * 1000f:0} ms, {stalled} left out; {frames / Mathf.Max(since0, 0.01f):0} pictures a second");
                frames = 0; since0 = 0f;
                if (stalled > 40) Fail($"{name}: too many stalls to tell");
                if (worst > Mathf.Max(0.12f, 0.12f * 60f / (fps > 0f ? fps : 60f))) Fail($"{name}: the drone jumps {worst * 100f:0} cm");
                yield return new WaitForSeconds(1f);
            }
            Time.captureDeltaTime = step0;
            Release();
        }

        /// <summary>What a drone is attacking: which unit, whose, how far off.</summary>
        private static string After(Aircraft drone)
        {
            var state = drone.pilots != null && drone.pilots.Length > 0 ? drone.pilots[0]?.AICombatState : null;
            if (state == null || AccessTools.Field(state.GetType(), "currentTarget")?.GetValue(state) is not Unit u || u == null) return "";
            return $" [{u.GetType().Name} {u.definition?.jsonKey} \"{u.unitName}\" #{u.persistentID} of {u.NetworkHQ?.faction?.factionName ?? "nobody"}, {(u.disabled ? "destroyed, " : "")}{Vector3.Distance(u.transform.position, drone.transform.position) / 1000f:0.0} km off, mission time {Time.timeSinceLevelLoad:0} s]";
        }

        private static float Fallen(Deck.Bay bay) => -bay.Unit.transform.localPosition.y;

        /// <summary>How a drone is drawn while the clamp takes it and the one on the arm takes its place: that must not jump either.</summary>
        private IEnumerator Seen(Aircraft a, Deck deck)
        {
            var last = new Dictionary<Deck.Bay, (Vector3 p, Vector3 v, float worst, int since, bool on)>();
            var hulls = new Dictionary<Component, Transform?>();
            Transform? Hull(Component of) => hulls.TryGetValue(of, out var h) && h != null ? h : hulls[of] = (of is Aircraft c ? c.partLookup.Where(p => p != null).SelectMany(p => p.GetComponents<MeshFilter>()) : of.GetComponentsInChildren<MeshFilter>()).FirstOrDefault(f => f.sharedMesh != null && f.sharedMesh.name == "UCAV1_fuselage")?.transform;
            while (a != null && deck != null)
            {
                yield return new WaitForEndOfFrame();
                if (a == null || deck == null) yield break;
                foreach (var bay in deck.Bays)
                {
                    bool on = bay.Unit != null && bay.Unit.gameObject.activeSelf && bay.Loading;
                    var drone = deck.Lanes.FirstOrDefault(l => l.For == bay)?.Active?.Drone;
                    var at = on ? Hull(bay.Unit!) : drone != null ? Hull(drone) : null;
                    if (at == null) { last.Remove(bay); continue; }
                    var p = bay.Hardpoint.transform.InverseTransformPoint(at.position);
                    if (!last.TryGetValue(bay, out var w)) { last[bay] = (p, Vector3.zero, 0f, on ? 99 : -1, on); continue; }
                    if (Time.deltaTime <= 0f) continue;
                    var v = (p - w.p) / Time.deltaTime;
                    int since = on && !w.on ? 0 : w.since >= 0 ? w.since + 1 : -1;
                    float worst = since >= 0 && since < 8 ? Mathf.Max(w.worst, (p - w.p - w.v * Time.deltaTime).magnitude) : w.worst;
                    if (since == 8)
                    {
                        Line($"    seen at the {bay.Name}: the drone on the arm took its place within {worst * 100f:0.0} cm");
                        if (worst > 0.12f) Fail($"the drone jumps {worst * 100f:0} cm as the arm takes it");
                    }
                    last[bay] = (p, v, worst, since, on);
                }
            }
        }

        // ---------- what happens to drones on their way to an enemy base ----------

        /// <summary>A drone broke up on its way to attack the enemy's air base. Eight of the game's own and eight Gunfighters go there: what happens to them, and whose doing it is.</summary>
        private IEnumerator ToTheBase(FactionHQ hq, AircraftDefinition def, Airbase? home, HardpointSet[] sets)
        {
            var tower = FindObjectsByType<Building>(FindObjectsSortMode.None).Where(b => b.NetworkHQ != null && b.NetworkHQ != hq && b.definition != null && b.definition.jsonKey == "controlTower1").OrderBy(b => Vector3.Distance(b.transform.position, SceneSingleton<CameraStateManager>.i.transform.position)).FirstOrDefault();
            if (tower == null) { Fail("no enemy air base"); yield break; }
            hq.CmdUpdateTrackingInfo(tower.persistentID);
            var eye = SceneSingleton<CameraStateManager>.i.transform.position;
            var there = tower.transform.position - eye; there.y = 0f;
            Line($"To the base: {tower.unitName} #{tower.persistentID}, {there.magnitude / 1000f:0.0} km from the camera");
            var kinds = new[] { Hammerheads.A2A, Hammerheads.Gunfighter }.Select(k => Hammerheads.All.First(m => m.jsonKey == k).prefab.GetComponentInChildren<MountedUnit>(true)).ToArray();
            TestPilot.BreakPatch.Seen.Clear(); TestPilot.Contacts.Clear(); TestPilot.Blasts.Clear(); TestPilot.Hits.Clear();
            TestPilot.CountHits = true;
            var forward = there.normalized; var right = Vector3.Cross(Vector3.up, forward);
            var sent = new List<(Aircraft a, string kind, float[] v, string[] end)>();       // most g; speed and height at the last step before it broke
            bool launched = Plugin.SelfTestParts.Value.Contains("launched");
            if (launched)
            {
                // three Mercators, high up, let all of theirs go
                Release();
                var mothers = new List<Aircraft>();
                for (int k = 0; k < 3; k++) yield return Spawn(def, k == 2 || Plugin.SelfTestParts.Value.Contains("abandoned") ? _player : null, hq, home, Loadout(sets, full: true), x => { if (x != null) mothers.Add(x); }, new Vector3((k - 1) * 3000f, 1800f, 0f));
                foreach (var m in mothers) { Hold(m); if (m.simplePhysics) m.SetComplexPhysics(); }
                yield return Level(6f);
                for (int n = 0; n < InAll; n++)
                {
                    foreach (var m in mothers)
                    {
                        var had = new HashSet<Aircraft>(UnitRegistry.allAircraft);
                        m.weaponStations.FirstOrDefault(x => x.Ammo > 0 && x.Weapons.Any(w => w is MountedUnit))?.LaunchMount(m, null, m.GlobalPosition() + m.transform.forward * 50000f);
                        Aircraft? d = null;
                        for (float end = Time.time + 4f; d == null && Time.time < end;) { yield return new WaitForFixedUpdate(); d = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !had.Contains(x) && x.definition.jsonKey == "UCAV1"); }
                        if (d != null) { sent.Add((d, "launched", new float[1], new string[1])); StartCoroutine(Path_(m, d)); }
                    }
                }
                Line($"  {sent.Count} launched from {mothers.Count} Mercators, {mothers[0].radarAlt:0} m up");
            }
            else for (int i = 0; i < 16; i++)
            {
                var unit = kinds[i % 2];
                var load = (Loadout)AccessTools.Field(typeof(MountedUnit), "loadout").GetValue(unit);
                var pos = eye + forward * Mathf.Min(6000f, there.magnitude * 0.3f) + right * ((i - 7.5f) * 250f) + Vector3.up * 500f;
                var a = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, unit.definition.unitPrefab, load, 0.6f, default, pos.ToGlobalPosition(), Quaternion.LookRotation(forward, Vector3.up), forward * 200f, null!, hq, $"To the base {i}", 1f, 0.5f);
                if (i % 2 == 1) GrabPoint.Fit(a.transform);
                sent.Add((a, i % 2 == 0 ? "stock" : "Gunfighter", new float[1], new string[1]));
            }
            Time.timeScale = 2.5f;
            float t0 = Time.time;
            while (Time.time - t0 < (launched ? 190f : 150f) && sent.Any(d => d.end[0] == null && !(d.a != null && Deck.Gone.Contains(d.a))) && !(Plugin.SelfTestParts.Value.Contains("short") && Time.time - t0 > 25f))
            {
                yield return new WaitForFixedUpdate();
                foreach (var d in sent)
                {
                    if (d.end[0] != null) continue;
                    if (!ReferenceEquals(d.a, null) && Deck.Gone.Contains(d.a)) d.end[0] = "came home";
                    else if (d.a == null || d.a.disabled || d.a.partLookup.Any(p => p == null || p.IsDetached()))
                        d.end[0] = d.a == null ? "gone" : $"broke after {Time.time - t0:0} s at {d.a.speed:0} m/s, {d.a.radarAlt:0} m over the ground, {(d.a.simplePhysics ? "simple" : "full")} physics, {Vector3.Distance(tower.transform.position, d.a.transform.position) / 1000f:0.0} km from the base{After(d.a)}";
                    else if (Time.time - t0 > 2f) d.v[0] = Mathf.Max(d.v[0], Mathf.Abs(d.a.gForce));
                }
            }
            Time.timeScale = 1f;
            TestPilot.CountHits = false;
            foreach (var kind in sent.Select(d => d.kind).Distinct()) Line($"To the base, {kind}: {sent.Count(d => d.kind == kind && d.end[0] != null && d.end[0] != "came home")} of {sent.Count(d => d.kind == kind)} lost; of those {sent.Count(d => d.kind == kind && d.end[0] != null && d.end[0] != "came home" && !(d.a is Aircraft x && TestPilot.Hits.ContainsKey(x)))} without a hit");
            foreach (var d in sent)
            {
                Line($"  {d.kind}: {d.end[0] ?? "still flying"}; at most {d.v[0]:0.0} g before");
                if (!ReferenceEquals(d.a, null) && TestPilot.Hits.TryGetValue(d.a, out var hits)) foreach (var h in hits) Line("      " + h);
            }
            foreach (var b in TestPilot.Blasts.Take(20)) Line("  blast: " + b);
            foreach (var c in TestPilot.Contacts.Where(c => !c.Key.Contains("hits UCAV1#") && !c.Key.Contains("rubs")).Take(15)) Line($"  touched: {c.Key} from {c.Value.first:0.0} s, {c.Value.speed:0} m/s");
            foreach (var d in sent) if (d.a != null) { foreach (var part in d.a.partLookup) if (part != null) Destroy(part.gameObject); Destroy(d.a.gameObject); }
            TestPilot.BreakPatch.Seen.Clear(); TestPilot.Contacts.Clear(); TestPilot.Blasts.Clear(); TestPilot.Hits.Clear();
        }

        /// <summary>The first 25 seconds of a drone as its Mercator sees it, and how that flies meanwhile.</summary>
        private IEnumerator Path_(Aircraft m, Aircraft d)
        {
            var path = new List<string>();
            float t0 = Time.time, next = 0f, least = 999f, at = 0f;
            var from = m.transform.InverseTransformPoint(d.transform.position);
            string who = $"#{d.persistentID} from #{m.persistentID} ({(m.disabled ? "ABANDONED" : m.Player != null ? "the player's" : "crewed")})";
            while (Time.time - t0 < 25f && m != null && d != null && !d.disabled)
            {
                var rel = m.transform.InverseTransformPoint(d.transform.position);
                float t = Time.time - t0;
                if (t > 3f && rel.magnitude < least) (least, at) = (rel.magnitude, t);
                if (t >= next) { next += 1f; path.Add($"{t:0} s ({rel.x:0},{rel.y:0},{rel.z:0}) {d.speed:0} m/s {d.pilots?[0]?.GetCurrentState()} | {m.speed:0} m/s bank {Bank(m):0} climb {m.rb.linearVelocity.y:0}"); }
                yield return new WaitForFixedUpdate();
            }
            Line($"  path {who}, launched at {t0:0.0} s from ({from.x:0},{from.y:0},{from.z:0}): nearest {least:0} m after {at:0.0} s, followed for {Time.time - t0:0.0} s{(least < 25f || Time.time - t0 < 24f ? ": " + string.Join("; ", path) : "")}");
        }

        // ---------- where the game changes its physics ----------

        /// <summary>
        /// Ten kilometres from the camera the game switches an aircraft between its simple and its full physics; a drone was seen to
        /// break up there. Many cross that line, out and in: half of them as the game makes them, half with our grab point on.
        /// </summary>
        private IEnumerator TenKilometres(FactionHQ hq)
        {
            if (!Encyclopedia.Lookup.TryGetValue("UCAV1", out var what) || what is not AircraftDefinition drone) { Fail("no Hammerhead to send"); yield break; }
            TestPilot.BreakPatch.Seen.Clear();
            var lost = new Dictionary<string, (int sent, int lost, int crossed)>();
            for (int round = 0; round < 6; round++)
            {
                bool outwards = round % 2 == 0;
                var sent = new List<(Aircraft a, string kind, bool simple, bool[] crossed)>();
                var eye = SceneSingleton<CameraStateManager>.i.transform.position;
                for (int i = 0; i < 24; i++)
                {
                    var way = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                    var pos = eye + way * (outwards ? 9500f : 10500f) + Vector3.up * 1200f;
                    var heading = outwards ? way : -way;
                    var a = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, drone.unitPrefab, new Loadout(), 0.6f, default, pos.ToGlobalPosition(), Quaternion.LookRotation(heading, Vector3.up), heading * 240f, null!, hq, $"Ten kilometres {round} {i}", 0.5f, 0.5f);
                    bool ours = i % 2 == 1;
                    if (ours) GrabPoint.Fit(a.transform);
                    sent.Add((a, (ours ? "with the grab point" : "stock") + (outwards ? ", going out" : ", coming in"), a.simplePhysics, new bool[1]));
                }
                for (float t0 = Time.time; Time.time - t0 < 9f;)
                {
                    yield return new WaitForFixedUpdate();
                    foreach (var d in sent) if (d.a != null && Time.time - t0 > 1f && d.a.simplePhysics == outwards) d.crossed[0] = true;
                }
                foreach (var d in sent)
                {
                    lost.TryGetValue(d.kind, out var n);
                    bool broke = d.a == null || d.a.disabled || d.a.partLookup.Any(p => p == null || p.IsDetached());
                    lost[d.kind] = (n.sent + 1, n.lost + (broke ? 1 : 0), n.crossed + (d.crossed[0] ? 1 : 0));
                    if (d.a != null) { foreach (var part in d.a.partLookup) if (part != null) Destroy(part.gameObject); Destroy(d.a.gameObject); }
                }
                yield return new WaitForSeconds(1f);
            }
            foreach (var k in lost) Line($"Ten kilometres, {k.Key}: {k.Value.sent} sent, {k.Value.crossed} changed physics, {k.Value.lost} broke up");
            foreach (var b in TestPilot.BreakPatch.Seen.Take(12)) Line("  broke: " + b.what);
            TestPilot.BreakPatch.Seen.Clear();
            TestPilot.Contacts.Clear();
        }

        // ---------- letting them go ----------

        private static readonly System.Reflection.FieldInfo InputsField = AccessTools.Field(typeof(Aircraft), "controlInputs");
        private static ControlInputs Inputs(Aircraft a) => (ControlInputs)InputsField.GetValue(a);

        private sealed class Followed { public Aircraft Drone = null!; public bool Bay; public float From, Least = 9999f, LeastAt, Next, Other = 9999f, Ended; public string Near = "", End = "", Doing = ""; public readonly List<string> Path = new List<string>(); }

        /// <summary>Watches the drones in the list from the moment each is out (it may grow meanwhile), until told to stop.</summary>
        private IEnumerator Watch(Aircraft a, List<Followed> list, Func<bool> done)
        {
            var hull = a.partLookup.Where(p => p != null && !p.IsDetached()).SelectMany(p => p.GetComponents<Collider>()).Where(c => c != null && c.enabled && !c.isTrigger && (!(c is MeshCollider m) || m.convex)).ToList();
            while (!done() && !a.disabled)
            {
                foreach (var f in list)
                {
                    float t = Time.time - f.From;
                    if (f.Drone == null || f.Drone.disabled)
                    {
                        if (f.End == "") (f.Ended, f.End) = (t, $"{t:0.0} s after its release, {f.Doing}, the nearest other drone {f.Other:0} m away; {(f.Drone != null ? TestPilot.Hurt(f.Drone) : "")}; {string.Join(", ", TestPilot.Contacts.Where(c => c.Value.first > Time.time - 1.5f && c.Key.Contains("UCAV1")).Select(c => $"{c.Key} at {c.Value.speed:0} m/s").Take(4))}");
                        continue;
                    }
                    var at = f.Drone.transform.position;
                    f.Other = list.Where(o => o != f && o.Drone != null && !o.Drone.disabled).Select(o => Vector3.Distance(o.Drone.transform.position, at)).DefaultIfEmpty(9999f).Min();
                    f.Doing = f.Drone.pilots[0].currentState?.GetType().Name ?? "";
                    if (t > 25f) continue;
                    // a drone from the bays passes the sponsons on its way out, as the game has it: counted once it is out
                    if (t > (f.Bay ? 1f : 0.3f)) foreach (var c in hull) { if (c == null) continue; float d = Vector3.Distance(c.ClosestPoint(at), at); if (d < f.Least) { f.Least = d; f.LeastAt = t; f.Near = c.name; } }
                    if (t >= f.Next) { var r = a.transform.InverseTransformPoint(at); f.Path.Add($"{t:0}s({r.x:0},{r.y:0},{r.z:0})"); f.Next += t < 9.5f ? 1f : 4f; }
                }
                yield return new WaitForFixedUpdate();
            }
        }

        private void Report(List<Followed> list, string name, bool judge)
        {
            foreach (var f in list)
            {
                Line($"  {name}, {(f.Bay ? "bay" : "pod")}: closest to the Mercator {f.Least:0.0} m ({f.Near}, {f.LeastAt:0.0} s after release); {(f.Drone == null ? "GONE" : f.Drone.disabled ? "LOST" : "flying")}; right,up,ahead: {string.Join(" ", f.Path)}");
                if (!judge) continue;
                if (f.End.Length > 0) Line($"    lost: {f.End}");
                if (f.Drone == null || f.Drone.disabled) Fail($"{name}: a drone was lost");
                if (f.Least < 5.5f) Fail($"{name}: a drone came within {f.Least:0.0} m of the Mercator");
            }
        }

        private IEnumerator Launch(Aircraft a)
        {
            Release();
            Hold(a);
            yield return Level(5f);
            var seen = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
            var pods = Pods(a);
            var hp = a.partLookup.Where(p => p != null).ToDictionary(p => p, p => p.hitPoints);
            var out_ = new List<Followed>();
            bool stop = false;
            StartCoroutine(Watch(a, out_, () => stop));
            int n = 0;
            foreach (var h in pods)                           // in the order they stand in line
            {
                n++;
                var g = h.GetSpawnedPrefab();
                var carried = g.GetComponentInChildren<MountedUnit>(true);
                var release = g.GetComponent<PodRelease>();
                var station = a.weaponStations.First(s => s.Weapons.Contains(carried));
                float o = Mathf.Sign(a.transform.InverseTransformPoint(g.transform.position).x), x0 = Mathf.Abs(a.transform.InverseTransformPoint(g.transform.position).x);
                a.weaponManager.SetActiveStation(station.Number);
                int ammo = station.Ammo;
                float wing = h.part.rb.mass, rcs = a.RCS;
                Line($"Launch {n}: {station.WeaponInfo.weaponName} from {h.part.name}, {ammo} aboard; first in line: {(station.Weapons.FirstOrDefault(w => w.GetAmmoLoaded() > 0) == carried ? "the pod's" : "a bay's")}");
                float t0 = Time.time, opened = -1f, gone = -1f, away = -1f;
                a.weaponManager.Fire();
                int shot = 0;
                Followed? flying = null;
                while (Time.time - t0 < 8f)
                {
                    float s = Time.time - t0;
                    if (opened < 0f && h.bayDoors.All(d => d.IsOpen())) opened = s;
                    if (gone < 0f && !carried.gameObject.activeSelf) gone = s;
                    if (away < 0f && release.Gone) away = s;
                    if (flying == null) { var x = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(q => q != null && !seen.Contains(q) && q.definition.jsonKey == "UCAV1"); if (x != null) { seen.Add(x); flying = new Followed { Drone = x, From = Time.time }; out_.Add(flying); } }
                    // the drop, then the break-away timed from its start
                    float[] at = { 0.6f, 1.2f, 1.5f, 1.75f, 2.2f, 2.8f };
                    float[] after = { 0.05f, 0.3f, 0.5f, 0.75f, 1.05f, 1.5f, 2.2f };
                    string? name = null;
                    if (n == 1 && shot < at.Length && s >= at[shot]) name = $"drop {at[shot++]:0.00}s";
                    else if (n == 1 && shot >= at.Length && shot < at.Length + after.Length && away > 0f && s - away >= after[shot - at.Length]) name = $"pod away {after[shot++ - at.Length]:0.00}s";
                    if (name != null)
                    {
                        float was = Time.timeScale; Time.timeScale = 0f;
                        var t = a.transform;
                        bool pod = name.StartsWith("pod");
                        yield return Snap(name, t.TransformPoint(pod ? new Vector3(o * 50f, -1f, -38f) : new Vector3(o * 45f, -5f, 3f)), t.TransformPoint(pod ? new Vector3(o * 29f, -4f, -17f) : new Vector3(o * 29f, -3f, -12f)), 58f);
                        if (pod) yield return Snap(name + " front", t.TransformPoint(new Vector3(o * 41f, -3f, 8f)), t.TransformPoint(new Vector3(o * 29f, -3f, -16f)), 55f);
                        Time.timeScale = was;
                    }
                    yield return new WaitForFixedUpdate();
                }
                Line($"  doors open after {opened:0.00} s, drone gone after {gone:0.00} s, pod let go after {away:0.00} s; station {station.Ammo}; wing part {wing:0} -> {h.part.rb.mass:0} kg, signature {rcs:0.0000} -> {a.RCS:0.0000}; bank {Bank(a):0.0} deg");
                if (gone < 0f || flying == null) Fail($"launch {n}: no drone came out");
                if (opened < 0f || opened > gone) Fail($"launch {n}: the doors weren't open in time");
                if (station.Ammo != ammo - 1) Fail($"launch {n}: the count is wrong");
                if (away < 0f || g.transform.Find("Stealth pod").gameObject.activeSelf || !g.transform.Find("Pylon").gameObject.activeSelf) Fail($"launch {n}: the pod didn't break away and leave the pylon");
            }
            // and the drop bay's own two
            foreach (var s in a.weaponStations.Where(s => s.Weapons.Any(w => w is MountedUnit)).ToList())
                while (s.Ammo > 0)
                {
                    int before = s.Ammo;
                    s.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                    s.AccountAmmo();
                    for (float end = Time.time + 2.5f; Time.time < end;)
                    {
                        var x = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(q => q != null && !seen.Contains(q) && q.definition.jsonKey == "UCAV1");
                        if (x != null) { seen.Add(x); out_.Add(new Followed { Drone = x, From = Time.time, Bay = true }); break; }
                        yield return new WaitForFixedUpdate();
                    }
                    if (s.Ammo >= before) break;
                }
            Line($"  {out_.Count} Hammerheads away in all");
            if (out_.Count != InAll) Fail($"{out_.Count} drones launched, not {InAll}");
            yield return new WaitForSeconds(25f);
            stop = true;
            Report(out_, "Level flight", true);
            var hurt = hp.Where(k => k.Key == null || k.Key.IsDetached() || k.Key.hitPoints < k.Value - 0.5f).Select(k => k.Key == null ? "a part gone" : $"{k.Key.name} {k.Value:0} -> {k.Key.hitPoints:0}").ToList();
            Line("  Mercator: " + (hurt.Count == 0 ? "unharmed" : string.Join(", ", hurt)));
            if (hurt.Count > 0) Fail("the launches damaged the Mercator");
            var tt = a.transform;
            float ts = Time.timeScale; Time.timeScale = 0f;
            yield return Snap("pylon left", tt.TransformPoint(new Vector3(38f, -4f, 4f)), tt.TransformPoint(new Vector3(29f, 1f, -12f)), 45f);
            Time.timeScale = ts;
            // re-armed at a base, through the station as the game does it: a new pod with its drone, and it launches again
            foreach (var station in a.weaponStations.Where(s => s.Weapons.Any(w => w is MountedUnit)).ToList())
            {
                var wi = station.WeaponInfo;
                float empty = pods[1].part.rb.mass;
                station.Rearm(station.FullAmmo - station.GetAmmoTotal());
                yield return new WaitForSeconds(0.5f);
                bool back = pods.All(h => { var u = h.GetSpawnedPrefab().GetComponentInChildren<MountedUnit>(true); return !station.Weapons.Contains(u) || (h.GetSpawnedPrefab().transform.Find("Stealth pod").gameObject.activeSelf && h.bayDoors.All(d => !d.IsOpen()) && u.gameObject.activeSelf && u.transform.localPosition.y > -3.2f); });
                int loaded = station.Ammo, came = 0;
                float full = pods[1].part.rb.mass;
                for (int k = 0; k < loaded; k++)
                {
                    station.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                    for (float end = Time.time + 4f; Time.time < end;)
                    {
                        var x = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(q => q != null && !seen.Contains(q) && q.definition.jsonKey == "UCAV1");
                        if (x != null) { seen.Add(x); came++; break; }
                        yield return new WaitForFixedUpdate();
                    }
                }
                Line($"Re-armed {wi.weaponName}: {loaded} aboard, pods back {back}, left wing part {empty:0} -> {full:0} kg; {came} launched again (a base's re-arming counts {wi.massPerRound:0} kg and {wi.costPerRound:0.0} each)");
                if (!back) Fail("re-arming didn't bring the pod back");
                if (came != loaded) Fail($"re-armed {wi.weaponName}: only {came} of {loaded} would launch");
            }
            Release();
        }

        /// <summary>All pod drones one right after the other, however the Mercator is flying; with the steering off, only to compare.</summary>
        private IEnumerator Case(string name, AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets, Vector3 stick, float throttle, float untilSpeed, bool steered)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(-1500f, 2200f, 0f));
            if (a == null) { Fail("no Mercator for " + name); yield break; }
            Hold(a);
            yield return Level(4f);
            if (untilSpeed > 0f) TestPilot.Take(a).Speed = untilSpeed;
            for (float end = Time.time + 60f; untilSpeed > 0f && a.speed > untilSpeed + 6f && Time.time < end;) yield return new WaitForFixedUpdate();
            Stick = stick;
            yield return new WaitForSeconds(4f);
            Departure.Enabled = steered;
            var seen = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
            var hp = a.partLookup.Where(p => p != null).ToDictionary(p => p, p => p.hitPoints);
            var list = new List<Followed>();
            bool stop = false;
            StartCoroutine(Watch(a, list, () => stop));
            string how = $"{a.speed:0} m/s, bank {Bank(a):0} deg, climbing {a.rb.linearVelocity.y:0} m/s";
            float t0 = Time.time;
            var pods = Pods(a);
            for (int fired = 0; Time.time - t0 < 28f;)
            {
                if (fired < pods.Count && Time.time - t0 >= fired * 0.4f)
                {
                    var carried = pods[fired++].GetSpawnedPrefab().GetComponentInChildren<MountedUnit>(true);
                    a.weaponStations.First(s => s.Weapons.Contains(carried)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                }
                if (list.Count < pods.Count)
                    foreach (var x in FindObjectsByType<Aircraft>(FindObjectsSortMode.None))
                        if (x != null && x.definition.jsonKey == "UCAV1" && seen.Add(x)) list.Add(new Followed { Drone = x, From = Time.time });
                yield return new WaitForFixedUpdate();
            }
            stop = true;
            Departure.Enabled = true;
            var hurt = hp.Where(k => k.Key == null || k.Key.IsDetached() || k.Key.hitPoints < k.Value - 0.5f).Select(k => k.Key == null ? "a part gone" : $"{k.Key.name} {k.Value:0} -> {k.Key.hitPoints:0}").ToList();
            Line($"{name}: {how}; all four within a second and a half: {list.Count} drones out; Mercator {(hurt.Count == 0 ? "unharmed" : string.Join(", ", hurt))}");
            Report(list, name, steered);
            if (steered && list.Count != InPods) Fail($"{name}: {list.Count} drones came out, not {InPods}");
            if (steered && hurt.Count > 0) Fail($"{name}: the Mercator was damaged");
            Release();
        }

        /// <summary>One after the other out of the bays and the pods, and with each the pilot pushes the nose down: none may touch the Mercator.</summary>
        private IEnumerator PushOver(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets, float push, float bank)
        {
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => made = x, new Vector3(-1500f, 2600f, 0f));
            if (made == null) { Fail("no Mercator to push over"); yield break; }
            var a = made; var deck = a.GetComponent<Deck>();
            Hold(a);
            yield return Level(4f);
            TestPilot.Take(a).Bank = bank;
            yield return new WaitForSeconds(6f);
            Time.timeScale = 2f;
            var hp = a.partLookup.Where(p => p != null).ToDictionary(p => p, p => p.hitPoints);
            TestPilot.Contacts.Clear();
            int freed = Departure.Freed;
            var out_ = new List<string>();
            foreach (var bay in deck.Bays.Where(b => b.Loaded).OrderBy(b => b.Since).ToList())
            {
                for (float t0 = Time.time; Deck.NotNow(a) != "" && Time.time - t0 < 25f;) yield return new WaitForFixedUpdate();
                var had = new HashSet<Aircraft>(UnitRegistry.allAircraft);
                a.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                Aircraft? d = null;
                var station = a.weaponStations.First(s => s.Weapons.Contains(bay.Unit)); float fired = Time.time; string before = $"station ammo {station.Ammo}, unit ammo {bay.Unit.ammo}, loaded {bay.Loaded}";
                for (float t0 = Time.time; d == null && Time.time - t0 < 15f;) { yield return new WaitForFixedUpdate(); d = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !had.Contains(x) && x.definition.jsonKey == "UCAV1"); }
                if (d == null) { Fail($"no drone came out of {bay.Hardpoint.transform.name} ({Deck.NotNow(a)}): {before} before, station ammo {station.Ammo}, unit ammo {(bay.Unit != null ? bay.Unit.ammo.ToString() : "gone")} after; stations: {string.Join(", ", a.weaponStations.Select(s => $"{s.Number}: {s.Weapons.Count} weapons {s.Ammo}"))}"); continue; }
                if (Time.time - fired > 5f) Line($"    {bay.Hardpoint.transform.name} took {Time.time - fired:0.0} s");
                float began = Time.time, least = 1e9f, at = 0f, down = 0f;
                if (push < 0f) Stick = new Vector3(push, float.NaN, 0f);
                var way = new List<string>(); float note = 0f, later = 1e9f;
                while (Time.time - began < 9f && a != null && d != null && !d.disabled)
                {
                    if (Time.time - began > 3.5f) Stick = Course.Free;
                    float gap = Gap(a, d);
                    if (Time.time - began > 0.6f && gap < least) (least, at, down) = (gap, Time.time - began, a.transform.InverseTransformPoint(d.transform.position).y);
                    if (Time.time - began > 1.5f) later = Mathf.Min(later, gap);
                    if (Time.time - began >= note) { note += 0.5f; var r = a.transform.InverseTransformPoint(d.transform.position); way.Add($"{Time.time - began:0.0}s({r.x:0},{r.y:0},{r.z:0} gap {gap:0})"); }
                    yield return new WaitForFixedUpdate();
                }
                if (later < 9f) Line($"    {bay.Hardpoint.transform.name}: only {later:0.0} m from it after it had fallen away; right,up,ahead: {string.Join(" ", way)}");
                if (later < 3f) Fail($"a drone comes within {later:0.0} m of the Mercator (stick {push:0.00}, bank {bank:0})");
                out_.Add($"{least:0} m at {at:0.0} s ({down:0} up)");
                yield return Level(3f);
            }
            var hurt = hp.Where(k => k.Key == null || k.Key.IsDetached() || k.Key.hitPoints < k.Value - 0.5f).Select(k => k.Key == null ? "a part gone" : $"{k.Key.name} {k.Value:0} -> {k.Key.hitPoints:0}").ToList();
            var touched = TestPilot.Contacts.Where(c => c.Key.Contains("CargoJet1") && c.Key.Contains("UCAV1")).Select(c => c.Key).ToList();
            Time.timeScale = 1f;
            Line($"Pushing the nose down at each drop (stick {push:0.00}, bank {bank:0}): nearest to the Mercator {string.Join(", ", out_)}; {Departure.Freed - freed} got their controls sooner; Mercator {(hurt.Count == 0 ? "unharmed" : string.Join(", ", hurt))}{(touched.Count > 0 ? "; touched: " + string.Join("; ", touched) : "")}");
            if (hurt.Count > 0 || touched.Count > 0) Fail($"a drone hits the Mercator that noses down (stick {push:0.00}, bank {bank:0})");
            Release();
        }

        /// <summary>The least distance between the parts of the two (between the colliders' boxes).</summary>
        private static float Gap(Aircraft a, Aircraft b)
        {
            float least = 1e9f;
            foreach (var p in a.partLookup)
            {
                if (p == null) continue;
                foreach (var c in p.GetComponentsInChildren<Collider>())
                {
                    if (c.isTrigger || !c.enabled) continue;
                    foreach (var q in b.partLookup) if (q != null) least = Mathf.Min(least, Vector3.Distance(c.bounds.ClosestPoint(q.transform.position), q.transform.position));
                }
            }
            return least;
        }

        // ---------- what the classes can do ----------

        /// <summary>Each class let go near enemy vehicles that its side has spotted: what it fires, and what is left of them.</summary>
        private IEnumerator GroundStrike(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.FirstOrDefault(h => h != null && h != hq);
            if (enemy == null) { Fail("no enemy to strike"); yield break; }
            var all = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null).ToList();
            Line("Vehicles: " + string.Join(", ", all.Select(v => $"{v.jsonKey} (tier {v.armorTier:0.#}{(v.unitPrefab.GetComponentInChildren<Radar>(true) != null ? ", radar" : "")})")));
            var armed = all.Where(v => v.roleIdentity.antiAir < 0.15f).ToList();
            var light = armed.OrderBy(v => v.armorTier).Take(Mathf.Max(1, armed.Count / 3)).ToList(); var heavy = armed.OrderByDescending(v => v.armorTier).First();
            var radar = all.Where(v => v.unitPrefab.GetComponentInChildren<Radar>(true) != null).OrderBy(v => v.roleIdentity.antiAir).FirstOrDefault();
            foreach (var key in new[] { Hammerheads.Strike, Hammerheads.Gunfighter, Hammerheads.Jammer })
            {
                Aircraft? a = null;
                Release();
                var pod = StealthPods.Mounts.First(m => m.jsonKey.StartsWith(key));
                var loadout = new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? pod : null!)).ToList());
                yield return Spawn(def, _player, hq, home, loadout, x => a = x, new Vector3(0f, 600f, 0f));
                if (a == null) { Fail("no Mercator for " + key); continue; }
                Hold(a);
                if (Plugin.SelfTestParts.Value.Contains("cinema")) { SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a); SceneSingleton<CameraStateManager>.i.SwitchState(SceneSingleton<CameraStateManager>.i.orbitState); }
                TestPilot.Take(a).Speed = 160f;
                yield return Level(4f);
                // flat dry ground, the nearest to 9 km ahead
                Vector3 f = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized, r = Vector3.Cross(Vector3.up, f);
                var spots = new List<Vector3>();
                for (int ring = 0; ring < 60 && spots.Count < 6; ring++)
                {
                    float angle = ring * 2.4f, away = 180f * Mathf.Sqrt(ring);
                    var top = a.transform.position + f * (9000f + Mathf.Cos(angle) * away) + r * (Mathf.Sin(angle) * away) + Vector3.up * 3000f;
                    if (Physics.Raycast(top, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) && hit.normal.y > 0.97f && hit.point.y > Datum.LocalSeaY + 2f) spots.Add(hit.point);
                }
                if (spots.Count < 3) { Fail("no ground for the targets"); continue; }
                var units = new List<GroundVehicle>();
                for (int k = 0; k < spots.Count; k++)
                {
                    var kind = key == Hammerheads.Jammer && k < 2 && radar != null ? radar : k % 3 == 0 && key != Hammerheads.Gunfighter ? heavy : light[k % light.Count];
                    var u = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (spots[k] + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(r, Vector3.up), Vector3.zero, enemy, $"Self-test target {key} {k}", 1f, true, null!);
                    if (u != null) units.Add(u);
                }
                Line($"{key}: {units.Count} targets 9 km ahead: {string.Join(", ", units.Select(u => u.definition.jsonKey))}");
                int jams = 0;
                foreach (var u in units) u.onJam += _ => jams++;
                var drones = new List<Aircraft>();
                var out_ = Out(a, drones);
                yield return out_;
                var arms = drones.ToDictionary(d => d, d => Arms(d));
                Line($"  {drones.Count} launched, each with {(drones.Count > 0 ? arms[drones[0]].arms : "nothing")}");
                if (drones.Count != InPods) Fail($"{key}: {drones.Count} launched, not {InPods}");
                float t0 = Time.time, next = 0f, spotted = 0f; int shots = 0; bool shown = false;
                var rounds = drones.ToDictionary(d => d, d => Arms(d).rounds);
                var hitAlready = new HashSet<Unit>();
                Time.timeScale = 2.5f;
                while (Time.time - t0 < 170f && units.Any(u => u != null && !u.disabled) && drones.Any(d => d != null && !d.disabled))
                {
                    if (Time.time > spotted) { spotted = Time.time + 1.5f; foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                    foreach (var d in drones)
                    {
                        if (d == null || d.disabled) continue;
                        int now = Arms(d).rounds;
                        if (now < rounds[d]) { shots += rounds[d] - now; if (!shown) { shown = true; Line($"  {Time.time - t0:0} s: the first shot, {units.Where(u => u != null).Min(u => Vector3.Distance(u.transform.position, d.transform.position)):0} m from the nearest target"); if (Plugin.SelfTestParts.Value.Contains("cinema")) { Time.timeScale = 1f; yield return new WaitForSeconds(0.22f); if (d != null) yield return Shot("24_fires_" + key.Substring(10), d.transform.position + d.transform.right * 10f + d.transform.up * 2.5f - d.transform.forward * 9f, d.transform.position + d.transform.forward * 7f, 55f); Time.timeScale = 2.5f; } } }
                        rounds[d] = now;
                    }
                    if (Plugin.SelfTestParts.Value.Contains("cinema") && units.FirstOrDefault(u => u != null && u.disabled && hitAlready.Add(u)) is GroundVehicle gone && hitAlready.Count < 4)
                    {
                        Time.timeScale = 1f; yield return new WaitForSeconds(0.25f);
                        if (gone != null) yield return Shot($"25_hit_{key.Substring(10)}_{hitAlready.Count}", gone.transform.position + r * 38f + Vector3.up * 9f - f * 14f, gone.transform.position + Vector3.up * 4f, 50f);
                        Time.timeScale = 2.5f;
                    }
                    if (Time.time - t0 > next) { next += 30f; Line($"  {Time.time - t0:0} s: targets left {units.Count(u => u != null && !u.disabled)}; {string.Join("; ", drones.Select(d => d == null ? "aboard" : d.disabled ? "lost" : $"{units.Where(u => u != null && !u.disabled).Select(u => Vector3.Distance(u.transform.position, d.transform.position)).DefaultIfEmpty(0f).Min():0} m off, {d.pilots?[0]?.GetCurrentState()}, {string.Join(" ", d.weaponStations.Select(s => $"{s.WeaponInfo?.weaponName} {s.Ammo}"))}"))}"); }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                int dead = units.Count(u => u == null || u.disabled);
                Line($"  {key}: {shots} rounds fired in {Time.time - t0:0} s, jammed {jams} times, {dead} of {units.Count} targets destroyed; Mercator {(a == null || a.disabled ? "LOST" : "flying")}; drones: {string.Join(", ", drones.Select(d => d == null ? "aboard" : d.disabled ? d.unitState.ToString() : "flying"))}");
                // the Gunfighter is for the air: the game's AI seldom gets its guns on the ground
                if (shots == 0 && key != Hammerheads.Gunfighter) Fail($"{key}: never fired");
                if (dead == 0 && key != Hammerheads.Gunfighter) Fail($"{key}: hit nothing");
                if (key == Hammerheads.Jammer && jams == 0) Fail($"{key}: never jammed");
                foreach (var u in units) if (u != null) Destroy(u.gameObject);
            }
            Release();
            if (Plugin.SelfTestParts.Value.Contains("cinema")) yield break;

            // and what flies: Gunfighters against two trainers
            Aircraft? m = null;
            var guns = StealthPods.Mounts.First(x => x.jsonKey.StartsWith(Hammerheads.Gunfighter));
            yield return Spawn(def, _player, hq, home, new Loadout(sets.Select(x => new Loadout.Mount(StealthPods.Is(x) ? guns : null!)).ToList()), x => m = x, new Vector3(0f, 600f, 0f));
            if (m == null || !Encyclopedia.Lookup.TryGetValue("trainer", out var kindOf)) { Fail("no air targets"); yield break; }
            Hold(m);
            yield return Level(4f);
            var foes = new List<Aircraft>();
            for (int k = 0; k < 2; k++)
            {
                var f = NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, kindOf.unitPrefab, new Loadout(), 0.6f, default, (m.transform.position + m.transform.forward * 9000f + m.transform.right * (k * 900f - 450f)).ToGlobalPosition(), Quaternion.LookRotation(m.transform.right, Vector3.up), m.transform.right * 180f, null!, enemy, "Self-test air target " + k, 0.5f, 0.5f);
                foes.Add(f);
            }
            var hunters = new List<Aircraft>();
            yield return Out(m, hunters);
            float from = Time.time, spot = 0f;
            Time.timeScale = 2.5f;
            while (Time.time - from < 170f && foes.Any(f => f != null && !f.disabled))
            {
                if (Time.time > spot) { spot = Time.time + 1.5f; foreach (var f in foes) if (f != null && !f.disabled) hq.RpcUpdateTrackingInfo(f.persistentID); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            int down = foes.Count(f => f == null || f.disabled);
            Line($"Gunfighters against {foes.Count} trainers: {down} shot down in {Time.time - from:0} s; left: {string.Join("; ", hunters.Select(d => d == null ? "aboard" : d.disabled ? "lost" : Arms(d).arms))}");
            if (down == 0) Fail("the Gunfighters shot nothing down");
            foreach (var f in foes) if (f != null) { foreach (var part in f.partLookup) if (part != null) Destroy(part.gameObject); Destroy(f.gameObject); }
            Release();
        }

        // ---------- pictures to show ----------

        /// <summary>A picture as the game draws it, through its own camera and at the size of the screen, without the displays.</summary>
        private IEnumerator Shot(string name, Vector3 eye, Vector3 at, float fov, float roll = 0f, float opening = 0f, float focus = 0f)
        {
            if (Taking || !Picked(name)) yield break;
            if (Filming) { yield return Still4K(name, eye, at, fov, roll, opening, focus); yield break; }
            var manager = SceneSingleton<CameraStateManager>.i;
            var cam = manager.mainCamera;
            var cams = cam.GetComponentsInChildren<Camera>(true);
            var was = cams.Select(c => c.fieldOfView).ToArray();
            var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas).ToList();
            var (place, turn) = (cam.transform.localPosition, cam.transform.localRotation);
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            TestPilot.CameraPatch.Still = true;
            var seen = cams.Select(c => c.cullingMask).ToArray();
            foreach (var c in cams) c.cullingMask &= ~((1 << PhysicsLayers.HUD) | (1 << PhysicsLayers.UI));
            foreach (var c in canvases) c.enabled = false;
            for (float end = Time.realtimeSinceStartup + 0.6f; Time.realtimeSinceStartup < end;)
            {
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up) * Quaternion.Euler(0f, 0f, roll));
                foreach (var c in cams) c.fieldOfView = fov;
                yield return new WaitForEndOfFrame();
            }
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, "cine_" + name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            foreach (var c in canvases) if (c != null) c.enabled = true;
            for (int i = 0; i < cams.Length; i++) (cams[i].fieldOfView, cams[i].cullingMask) = (was[i], seen[i]);
            cam.transform.localPosition = place; cam.transform.localRotation = turn;
            TestPilot.CameraPatch.Still = false;
            Time.timeScale = scale;
            Line($"  picture {name}");
        }

        private static void Hour(float hour)
        {
            // for the pictures that are shown: low sun, and clouds to fly over, or under
            if (Filming)
            {
                float up = _now?._player?.Aircraft is Aircraft a && a != null ? a.GlobalPosition().y : 2700f;
                Sky(hour < 12f ? 6.6f : hour > 18f ? 17.85f : hour > 17.3f ? 17.5f : 17.15f, 0.33f, up > 1900f ? up - 900f : up + 700f);
                return;
            }
            var level = NetworkSceneSingleton<LevelInfo>.i;
            level.NetworktimeOfDay = hour;
        }

        private IEnumerator Cinema(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var options = new List<(LiveryKey key, string label)>();
            LoadoutSelector.GetLiveryOptions(options, def, hq.faction.factionName, true);
            var mac = options.FirstOrDefault(o => o.key.Type == LiveryKey.KeyType.Workshop);
            Aircraft? a = null;
            Hour(16.9f);
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, 1500f, 0f));
            if (a == null) { Fail("no Mercator for the pictures"); yield break; }
            Hold(a);
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
            SceneSingleton<CameraStateManager>.i.SwitchState(SceneSingleton<CameraStateManager>.i.orbitState);
            if (mac.label != null) a.SetLiveryKey(mac.key);
            yield return Level(6f);
            Vector3 W(float x, float y, float z) => a!.transform.TransformPoint(new Vector3(x, y, z));
            // the side the sun is on
            float o = RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, a.transform.right) < 0f ? -1f : 1f;
            yield return Shot("01_mothership", W(o * 50f, 3f, 52f), W(o * 7f, 0f, -5f), 44f);
            yield return Shot("02_mothership_low", W(o * 36f, -13f, 42f), W(o * 10f, 1f, -6f), 52f, o * 4f);
            yield return Shot("03_from_behind", W(o * 52f, 17f, -66f), W(o * 4f, 0f, -2f), 44f);
            yield return Shot("04_pods", W(o * 45f, -1f, 9f), W(o * 25f, 0.2f, -12f), 40f);
            yield return Shot("05_above", W(o * 26f, 62f, -46f), W(0f, 0f, -4f), 50f);

            // the launch: everything on this side, then the rest
            var deck = a.GetComponent<Deck>();
            Deck.TestReload = 12f;
            var had = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
            var bays = deck.Bays.OrderBy(b => a.transform.InverseTransformPoint(b.Hardpoint.transform.position).x * -o).ToList();
            foreach (var b in bays.Take(2))
            {
                a.weaponStations.First(s => s.Weapons.Contains(b.Unit)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                yield return new WaitForSeconds(0.35f);
            }
            yield return new WaitForSeconds(0.55f);
            yield return Shot("06_doors_open", W(o * 47f, -8f, 12f), W(o * 27f, -2.6f, -12f), 46f);
            yield return new WaitForSeconds(0.38f);
            yield return Shot("07_launch", W(o * 44f, -9f, 10f), W(o * 27f, -5.5f, -12f), 50f);
            yield return new WaitForSeconds(0.9f);
            yield return Shot("08_away", W(o * 52f, -14f, 22f), W(o * 27f, -9f, -16f), 52f);
            yield return LaunchAll(a);
            var drones = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).Where(x => !had.Contains(x) && x.definition.jsonKey == "UCAV1" && !x.disabled).ToList();
            Line($"  {drones.Count} drones out");

            // all together: put beside it for the picture, and back
            yield return new WaitForSeconds(6f);
            Time.timeScale = 0f;
            foreach (var d in drones) if (!d.simplePhysics) d.SetSimplePhysics();
            var places = new[] { new Vector3(12f, -6f, 40f), new Vector3(-12f, -6f, 40f), new Vector3(27f, -4f, 24f), new Vector3(-27f, -4f, 24f), new Vector3(43f, -2f, 8f), new Vector3(-43f, -2f, 8f) };
            var were = drones.Select(d => (d.transform.position, d.transform.rotation)).ToList();
            for (int i = 0; i < drones.Count && i < places.Length; i++) drones[i].transform.SetPositionAndRotation(W(places[i].x, places[i].y, places[i].z), a.transform.rotation * Quaternion.Euler(-1.5f, 0f, 0f));
            yield return Shot("09_formation", W(o * 27f, 1f, 72f), W(o * 3f, -1f, 0f), 54f);
            yield return Shot("10_formation_behind", W(o * 24f, 20f, -58f), W(0f, -2f, 14f), 56f);
            yield return Shot("11_wingman", W(o * 40f, -1f, 40f), W(o * 20f, -2f, 8f), 52f);
            for (int i = 0; i < drones.Count; i++) if (drones[i] != null) drones[i].transform.SetPositionAndRotation(were[i].position, were[i].rotation);
            Time.timeScale = 1f;

            // coming home
            Hour(17.35f);
            Empty(drones, null);
            var done = new HashSet<string>();
            Deck.Lane? filmed = null;
            for (float wall = Time.unscaledTime + 330f; Time.unscaledTime < wall && done.Count < 9 && !a.disabled;)
            {
                var lane = deck.Lanes.Where(l => l.Pods && l.For != null && l.For.Arm.Out).OrderByDescending(l => l.Active?.Leg ?? 9).FirstOrDefault(l => l == filmed) ?? deck.Lanes.FirstOrDefault(l => l.Pods && l.For != null && l.For.Arm.Out);
                filmed = lane;
                var pod = lane?.For;
                bool busy = pod != null && pod.Arm.Out;
                Time.timeScale = busy ? 1f : 2.5f;
                if (busy)
                {
                    var t = a.transform;
                    float side = Mathf.Sign(t.InverseTransformPoint(pod!.Arm.ClampAt).x);
                    var pilot = lane!.Active;
                    Vector3 G(float x, float y, float z) => pod.Arm.ClampAt + t.right * (side * x) + t.up * y + t.forward * z;   // where it is by then
                    if (pilot != null && pilot.Leg == 1 && pilot.Off < 2f && t.InverseTransformPoint(pilot.Drone.transform.position).z > -52f && done.Add("approach"))
                    {
                        yield return Shot("12_approach", pilot.Drone.transform.position + t.right * (side * 13f) + t.up * 4f - t.forward * 17f, W(side * 26f, -3f, -8f), 50f);
                        yield return Shot("13_approach_front", W(side * 50f, -13f, 16f), W(side * 27f, -6f, -24f), 50f);
                    }
                    if (pilot != null && pilot.Leg == 2 && pilot.Off < 0.4f && Vector3.Distance(pilot.Drone.transform.position, pod.Arm.ClampAt) < 3f && done.Add("under")) yield return Shot("14_under_the_clamp", G(7f, -0.8f, 6.5f), G(0f, 0.3f, -0.3f), 50f);
                    if (pod.Arm.Now == RecoveryArm.Phase.Closing && pod.Arm.Open > 0.5f && pod.Arm.Hanging.depth > RecoveryArm.Reach - 0.15f && done.Add("close")) yield return Shot("15_clamp", G(1.7f, 0.45f, 1.5f), G(0f, 0.12f, 0f), 44f);
                    if (pod.Arm.Now == RecoveryArm.Phase.Carrying && done.Add("caught")) { yield return new WaitForSeconds(0.7f); yield return Shot("16_caught", G(8f, 0.5f, 8f), G(0f, 1.2f, -0.5f), 52f); yield return new WaitForSeconds(1.6f); yield return Shot("17_wings_folding", G(9f, -2.5f, 8f), G(0f, 1f, -0.5f), 50f); }
                    if (pod.Arm.Now == RecoveryArm.Phase.Raising && pod.Unit.gameObject.activeSelf && pod.Arm.Hanging.depth < 3.4f && done.Add("in")) yield return Shot("18_into_the_pod", W(side * 45f, -9f, 8f), W(side * 27f, -2.5f, -12f), 44f);
int near = deck.Coming.Count(c => c.Guided && c.Leg >= 1 && c.Off < 3f) + deck.Bays.Count(b => b.Arm.Now == RecoveryArm.Phase.Carrying);
                    if (near >= 4 && done.Add("many")) { yield return Shot("19_all_at_once", W(side * 34f, -16f, -62f), W(0f, -4f, -8f), 58f); yield return Shot("20_all_at_once_front", W(side * 36f, -15f, 42f), W(side * 4f, -4f, -10f), 58f); }
                    if (near >= 4 && deck.Bays.Count(b => b.Arm.Out) >= 4 && deck.Coming.Count(c => c.Guided && c.Leg >= 2) >= 3 && done.Add("full")) { yield return Shot("19b_full_house", W(side * 26f, -13f, -52f), W(0f, -5f, -8f), 62f); yield return Shot("20b_full_house_front", W(side * 24f, -14f, 34f), W(side * 3f, -5f, -11f), 62f); yield return Shot("20c_wing", W(side * 52f, -8f, 8f), W(side * 26f, -5f, -12f), 50f); }
                }
                if (deck.Aboard >= InAll) break;
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Release();
            Deck.TestReload = 0f;

            // a pod breaks away, in camouflage
            Hour(8.1f);
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(0f, 900f, 0f));
            if (a == null) yield break;
            Hold(a);
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
            a.SetLiveryKey(new LiveryKey(1));
            yield return Level(6f);
            o = RenderSettings.sun != null && Vector3.Dot(-RenderSettings.sun.transform.forward, a.transform.right) < 0f ? -1f : 1f;
            yield return Shot("21_camouflage", W(o * 56f, 6f, 58f), W(o * 5f, 0f, -4f), 42f);
            yield return Shot("22_camouflage_pods", W(o * 47f, -4f, 13f), W(o * 24f, 0f, -11f), 42f);
            Plugin.Recovery.Value = false;
            var last = a.GetComponent<Deck>().Bays.Where(b => b.Pod != null).OrderBy(b => a.transform.InverseTransformPoint(b.Hardpoint.transform.position).x * -o).First();
            a.weaponStations.First(s => s.Weapons.Contains(last.Unit)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
            for (float end = Time.time + 8f; !last.Pod!.Gone && Time.time < end;) yield return new WaitForFixedUpdate();
            yield return new WaitForSeconds(0.62f);
            yield return Shot("23_pod_breaks_away", W(o * 53f, -5f, -34f), W(o * 28f, -4f, -16f), 50f);
            Plugin.Recovery.Value = true;
            Release();
            Hour(17.2f);
            yield return GroundStrike(def, hq, home, sets);
        }

        // ---------- coming home ----------

        /// <summary>
        /// All six away; then nothing is done for them: they come back on their own, two at a time, one to a pod and one to a bay, each to where it was
        /// launched from, and go again. Twice, until the Mercator has nothing left for them; then it is rearmed at a base.
        /// </summary>
        private IEnumerator Recover(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(-1500f, 1500f, 0f));
            if (a == null) { Fail("no Mercator for the recovery"); yield break; }
            Hold(a);
            var course = TestPilot.Take(a);
            course.Speed = 180f;
            yield return Level(4f);
            var deck = a.GetComponent<Deck>();
            if (deck == null) { Fail("the Mercator has no arrestor arms"); yield break; }
            Line($"Recovery: arms in {deck.Bays.Count(b => b.Pod == null)} bays and {deck.Bays.Count(b => b.Pod != null)} pods, room for {Deck.HoldRoom} in the hold; reloads {Stock(deck)}");
            if (deck.Bays.Count != InAll || deck.Supplies != Reloads) Fail("not two bays with two reloads and four pods with one");
            yield return ArmPictures(a, deck);
            Deck.TestReload = 15f;
            float mass = Dry(a);
            var hp = a.partLookup.Where(p => p != null).ToDictionary(p => p, p => p.hitPoints);
            string Hurt() => string.Join(", ", hp.Where(k => k.Key == null || k.Key.IsDetached() || k.Key.hitPoints < k.Value - 0.5f).Select(k => k.Key == null ? "a part gone" : $"{k.Key.name} {k.Value:0} -> {k.Key.hitPoints:0}").DefaultIfEmpty("unharmed"));

            StartCoroutine(Seen(a, deck));
            // the first time out, and back
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(2f);
            Line($"  {drones.Count} launched; aboard {deck.Aboard}; pods {(deck.Bays.Any(b => b.Pod != null && b.Pod.Gone) ? "let go" : "still there")}");
            if (deck.Bays.Any(b => b.Pod != null && b.Pod.Gone)) Fail("a pod broke away with its reload still in it");
            Touched("at the launch");
            var first = new List<(string arms, int rounds, float fuel)>();
            Empty(drones, first);
            yield return Homecoming(a, deck, drones, "first");
            Line($"  first time back: {deck.Recovered} recovered, aboard {deck.Aboard} ({deck.Hold.Count} in the hold); reloads {Stock(deck)}; Mercator {Hurt()}; ammo {Ammo(a)}");
            if (Touched("on the way home")) Fail("something touched on the way home");
            if (deck.Recovered != InAll) Fail($"{deck.Recovered} of {InAll} drones recovered");
            if (deck.Hold.Count > 0) Fail("a drone went to the hold with its own place free");
            if (deck.Bays.Any(b => b.Supplies != (b.Pod != null ? 0 : 1))) Fail("the reloads weren't counted right after the first recovery");
            if (deck.Bays.Any(b => !b.Loaded)) Fail("a place isn't loaded again");
            if (Hurt() != "unharmed") Fail("the recovery damaged the Mercator");

            if (Plugin.SelfTestParts.Value.Contains("once")) { Deck.TestReload = 0f; Release(); yield break; }

            // out again, all rearmed; now the pods go
            drones.Clear();
            yield return Out(a, drones);
            Rearmed(drones, first, InAll);
            yield return new WaitForSeconds(1f);
            var pods = deck.Bays.Where(b => b.Pod != null).ToList();
            Line($"  second time out: pods {string.Join(", ", pods.Select(b => b.Pod!.Gone ? $"let go {b.Pod.GoneAt:0.0} s" : "still there"))}; aboard {deck.Aboard}");
            if (pods.Any(b => !b.Pod!.Gone)) Fail("an empty pod didn't break away");
            yield return Shoot(drones);
            Empty(drones, null);
            int before = deck.Recovered;
            course.Bank = 20f;                                                  // and this time in a turn
            yield return Homecoming(a, deck, drones, "second");
            Line($"  second time back: {deck.Recovered - before} recovered, aboard {deck.Aboard} ({deck.Hold.Count} in the hold); reloads {Stock(deck)}; Mercator {Hurt()}; ammo {Ammo(a)}");
            if (Touched("on the way home the second time")) Fail("something touched on the second way home");
            if (deck.Recovered - before != InAll) Fail($"{deck.Recovered - before} of {InAll} drones recovered the second time");
            if (deck.Supplies != 0) Fail("the bays should have nothing left now");
            if (Hurt() != "unharmed") Fail("the second recovery damaged the Mercator");
            course.Bank = 0f;

            // two were rearmed, four only taken aboard
            Plugin.Recovery.Value = false;
            drones.Clear();
            yield return Out(a, drones);
            for (float end = Time.time + 40f; Time.time < end && drones.Count < 2;) { yield return Out(a, drones); yield return new WaitForSeconds(1f); }
            Rearmed(drones, first, 2);
            float now = Dry(a);
            Line($"  third time out: {drones.Count}; aboard, with nothing left to rearm them: {deck.Aboard}; Mercator {mass:0} kg at first, {now:0} kg now");
            if (drones.Count != 2 || deck.Aboard != InPods) Fail("not two launched and four left aboard");
            Plugin.Recovery.Value = true;

            // a base's rearming, as the game does it (without landing for it)
            var base_ = FindObjectsByType<Rearmer>(FindObjectsSortMode.None).FirstOrDefault(x => x != null && x.GetComponentInParent<Unit>() is Unit u && u.NetworkHQ == a.NetworkHQ);
            if (base_ == null) Fail("no base to rearm at");
            else
            {
                _player!.AddAllocation(1000f);
                bool did = base_.ProcessRearmRequest(a, out int shortfall);
                yield return new WaitForSeconds(1.5f);
                float full = Dry(a);
                Line($"  rearmed at {base_.name}: {(did ? "done" : "nothing done")}, {shortfall} short; reloads {Stock(deck)}; aboard {deck.Aboard} ({deck.Hold.Count} in the hold); pods {(pods.All(b => !b.Pod!.Gone && b.Pod.Pod.gameObject.activeSelf && b.Arm.gameObject.activeSelf) ? "back" : "MISSING")}; ammo {Ammo(a)}; Mercator {full:0} kg");
                if (deck.Supplies != Reloads || deck.Aboard != InAll || deck.Hold.Count > 0 || deck.Bays.Any(b => !b.Loaded || b.Loading || !b.Usable)) Fail("a base's rearming didn't bring everything back");
                if (Mathf.Abs(full - mass) > 60f) Fail($"the Mercator's weight is off by {full - mass:0} kg after all of it");
            }
            Deck.TestReload = 0f;
            Release();
        }

        /// <summary>The Mercator's weight without its fuel, which it burns meanwhile (kg).</summary>
        private static float Dry(Aircraft a) => a.partLookup.Where(p => p != null && p.rb != null).Select(p => p.rb).Distinct().Sum(r => r.mass) - a.GetFuelTanks().Where(t => t != null).Sum(t => t.fuelMass);

        private static string Stock(Deck deck) => string.Join(", ", deck.Bays.Select(b => $"{b.Name} {b.Supplies}{(b.Usable ? "" : " (gone)")}"));
        private static string Ammo(Aircraft a) => string.Join(", ", a.weaponStations.Where(s => s.Weapons.Any(w => w is MountedUnit)).Select(s => $"{s.WeaponInfo.weaponName} {s.Ammo}/{s.FullAmmo}"));

        /// <summary>All that are loaded away; the new ones added to the list.</summary>
        private IEnumerator Out(Aircraft a, List<Aircraft> drones)
        {
            var had = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
            yield return LaunchAll(a);
            // (only its own: others in the mission let go drones, too, meanwhile)
            var its = Flight.Of(a) is Flight f ? new HashSet<Aircraft>(f.Out.Select(d => d.Craft).Where(c => c != null)) : new HashSet<Aircraft>();
            drones.AddRange(FindObjectsByType<Aircraft>(FindObjectsSortMode.None).Where(x => !had.Contains(x) && x.definition.jsonKey == "UCAV1" && !x.disabled && (its.Count == 0 || its.Contains(x))));
        }

        /// <summary>They come home with nothing left: what they carry when they go again is what the Mercator put on them.</summary>
        private void Empty(List<Aircraft> drones, List<(string arms, int rounds, float fuel)>? first)
        {
            foreach (var d in drones)
            {
                var had = Arms(d);
                first?.Add(had);
                foreach (var s in d.weaponStations)
                {
                    foreach (var w in s.Weapons) if (w is MountedMissile) w.ForceRemoval(); else w.SetAmmoLevel(0f);
                    s.AccountAmmo();
                }
                Line($"  drone {drones.IndexOf(d) + 1} left with {had.arms}; emptied: {Arms(d).arms}");
                if (had.rounds == 0 || Arms(d).rounds != 0) Fail("a drone's weapons couldn't be counted or emptied");
            }
        }

        private void Rearmed(List<Aircraft> drones, List<(string arms, int rounds, float fuel)> first, int number)
        {
            foreach (var d in drones)
            {
                var (arms, rounds, fuel) = Arms(d);
                bool full = rounds > 0 && d.weaponStations.All(s => s.Weapons.Sum(w => w.GetAmmoTotal()) == s.Weapons.Sum(w => w.GetFullAmmo())) && first.Any(f => f.rounds == rounds && fuel > f.fuel - 0.05f);
                Line($"  relaunched drone {drones.IndexOf(d) + 1} carries {arms}: {(full ? "fully rearmed" : "NOT FULL")}");
                if (!full) Fail("a relaunched drone wasn't fully rearmed");
            }
            if (drones.Count != number) Fail($"{drones.Count} recovered drones launched again, not {number}");
        }

        /// <summary>One of them fires a missile the Mercator put on it.</summary>
        private IEnumerator Shoot(List<Aircraft> drones)
        {
            var shooter = drones.FirstOrDefault(d => d != null && d.weaponStations.Any(s => s.Weapons.Any(w => w is MountedMissile)));
            if (shooter == null) yield break;
            yield return new WaitForSeconds(6f);
            var rounds = new HashSet<Missile>(FindObjectsByType<Missile>(FindObjectsSortMode.None));
            var s = shooter.weaponStations.First(x => x.Weapons.Any(w => w is MountedMissile));
            int had = Arms(shooter).rounds;
            s.LaunchMount(shooter, null, shooter.GlobalPosition() + shooter.transform.forward * 50000f);
            yield return new WaitForSeconds(3f);
            var shot = FindObjectsByType<Missile>(FindObjectsSortMode.None).FirstOrDefault(m => !rounds.Contains(m) && m.owner == shooter);
            Line($"  relaunched drone {drones.IndexOf(shooter) + 1} fires {s.WeaponInfo.weaponName}: {(shot != null ? $"{shot.definition.unitName} away at {shot.speed:0} m/s" : "nothing came out")}, {had} -> {Arms(shooter).rounds} rounds");
            if (shot == null) Fail("a rearmed drone couldn't fire");
        }

        /// <summary>How still a drone holds while the clamp shuts on it, and how well the clamp meets it.</summary>
        private sealed class Stillness
        {
            private Vector3 _lo = Vector3.one * 99f, _hi = Vector3.one * -99f;
            private float _off, _tilt, _spin, _miss, _time;

            internal void Look(Deck.Bay bay, RecoveryPilot pilot)
            {
                var d = pilot.Drone;
                bay.Arm.CatchPoint(out var at, out var turn);
                var p = Quaternion.Inverse(turn) * (d.rb.position - at);
                _lo = Vector3.Min(_lo, p); _hi = Vector3.Max(_hi, p);
                _off = Mathf.Max(_off, p.magnitude);
                _tilt = Mathf.Max(_tilt, Quaternion.Angle(d.rb.rotation, turn));
                _spin = Mathf.Max(_spin, d.rb.angularVelocity.magnitude * Mathf.Rad2Deg);
                _time += Time.fixedDeltaTime;
                if (bay.Arm.Open < 0.3f) _miss = Mathf.Max(_miss, Vector3.Distance(bay.Arm.ClampAt, d.GetComponentInChildren<GrabPoint>().Bar));
            }

            internal bool Seen => _time > 0f;
            internal bool Good => (_hi - _lo).magnitude < 0.25f && _tilt < 6f && _miss < 0.05f;
            public override string ToString() => $"held still {_time:0.0} s under the clamp: moved {(_hi - _lo).magnitude * 100f:0} cm in all, at most {_off * 100f:0} cm off its place, {_tilt:0.0} degrees off the Mercator's attitude, turning {_spin:0.0} degrees/s; the jaws met the bar within {_miss * 100f:0.0} cm";
        }

        /// <summary>How a drone swings on the arm, and whether that brings it near the doors it is drawn in between.</summary>
        private sealed class Dangling
        {
            private Vector3 _shift = Vector3.zero, _tilt = Vector3.zero, _in;
            private float _last = -1f, _time;
            private Vector3 _was, _late; private float _quick, _fore, _aft;
            internal readonly System.Text.StringBuilder Track = new System.Text.StringBuilder();     // how it hung all the way in, for the check against the doors' shapes

            internal void Look(Deck.Bay bay)
            {
                var (shift, tilt, depth) = bay.Arm.Hanging;
                if (depth > 2.5f) { _time += Time.fixedDeltaTime; for (int i = 0; i < 3; i++) { _shift[i] = Mathf.Max(_shift[i], Mathf.Abs(shift[i])); _tilt[i] = Mathf.Max(_tilt[i], Mathf.Abs(tilt[i])); } }
                if (depth > 2.5f) { _fore = Mathf.Max(_fore, tilt.x); _aft = Mathf.Max(_aft, -tilt.x); }
                if (_time > 3.4f) _late = Vector3.Max(_late, new Vector3(Mathf.Abs(shift.x), Mathf.Abs(tilt.y), Mathf.Abs(tilt.z)));      // folded: between the doors next
                if (depth < 0.6f) _in = Vector3.Max(_in, new Vector3(Mathf.Abs(shift.x), Mathf.Abs(shift.z), tilt.magnitude));
                if (_last < 0f || Time.time - _last > 0.2f)                       // over a few frames: it moves once a frame, this looks once a physics step
                {
                    if (_last >= 0f) _quick = Mathf.Max(_quick, (tilt - _was).magnitude / (Time.time - _last));
                    (_was, _last) = (tilt, Time.time);
                }
                if (Time.frameCount % 3 == 0) Track.Append(System.FormattableString.Invariant($"{depth:0.000} {shift.x:0.0000} {shift.y:0.0000} {shift.z:0.0000} {tilt.x:0.00} {tilt.y:0.00} {tilt.z:0.00}\n"));
            }

            internal bool Seen => _time > 0f;
            /// <summary>Back and forth, hardly sideways; not at all sideways between the doors, and quiet when it is inside.</summary>
            internal bool Good => _fore + _aft > 4.5f && Mathf.Min(_fore, _aft) > 1.2f && _tilt.x < 8.4f && _tilt.y < 1.6f && _tilt.z < 1.6f && _late.x < 0.01f && _late.y < 0.3f && _late.z < 0.3f && _in.magnitude < 0.5f && _quick < 40f;
            public override string ToString() => $"on the arm it rocked {_fore:0.0} degrees nose down, {_aft:0.0} nose up, at most {_quick:0} degrees/s; sideways {_shift.x * 100f:0.0} cm, {_tilt.y:0.0} degrees yaw, {_tilt.z:0.0} roll as the clamp shut, {_late.x * 100f:0.0} cm, {_late.y:0.0}, {_late.z:0.0} once folded; the arm gave {_shift.y * 100f:0} cm up and down, {_shift.z * 100f:0} cm ahead and back; {_in.z:0.0} degrees left when nearly in";
        }

        /// <summary>Watches them come back until all are aboard and ready, with pictures of the first into a bay and into a pod.</summary>
        private IEnumerator Homecoming(Aircraft a, Deck deck, List<Aircraft> drones, string round)
        {
            float t0 = Time.time, next = 0f, wall = Time.unscaledTime + 420f, both = 0f, apart = 999f;
            int caught = 0, shut = 0, arms = 0, most = 0;
            Aircraft? watched = null;
            bool first = round == "first", seenBoth = false;
            var ways = deck.Lanes.Select(l => new Way { Lane = l, Done = !first || (l.Pods && l != deck.Lanes[0]) }).ToArray();
            while (Time.unscaledTime < wall && !a.disabled && (deck.Aboard < InAll || deck.Bays.Any(b => b.Arm.Out || (b.Loading && !float.IsInfinity(b.ReadyAt)))))
            {
                // measured right after the physics step, before anything is drawn
                foreach (var w in ways)
                    if (w.Lane.For != null && w.Lane.Active is RecoveryPilot p && p.Guided && p.Leg == 3) { Remember(p.Drone); w.Last = p.Drone; w.Still.Look(w.Lane.For, p); }
                bool Busy(Way w) => w.Bay != null && !w.Done && ((w.Lane.Active != null && w.Lane.Active.Guided && w.Lane.Active.Leg > 0) || w.Bay.Arm.Now == RecoveryArm.Phase.Carrying || (w.Bay.Arm.Now == RecoveryArm.Phase.Raising && w.Bay.Unit.gameObject.activeSelf));
                Time.timeScale = ways.Any(Busy) ? 1f : 2.5f;
                // never the arms of two drop bays out, but those of all the pods
                if (deck.Bays.Count(b => b.Pod == null && b.Arm.Out) > 1) { if (shut++ == 0) Fail("two drop bays had their arms out at once"); }
                arms = Mathf.Max(arms, deck.Bays.Count(b => b.Arm.Out));
                var guided = deck.Coming.Where(c => c.Guided && c.Drone != null).ToList();
                most = Mathf.Max(most, guided.Count);
                if (guided.Count >= 2)
                {
                    both += Time.fixedDeltaTime;
                    for (int i = 0; i < guided.Count; i++) for (int j = i + 1; j < guided.Count; j++) apart = Mathf.Min(apart, Vector3.Distance(guided[i].Drone.rb.position, guided[j].Drone.rb.position));
                    if (first && !seenBoth && guided.Count(g => g.Leg >= 2) >= 3)
                    {
                        seenBoth = true;
                        float scale = Time.timeScale; Time.timeScale = 0f;
                        yield return null; yield return null;
                        var t = a.transform;
                        float side = Mathf.Sign(guided.Select(g => t.InverseTransformPoint(g.Drone.transform.position).x).OrderByDescending(Mathf.Abs).First());
                        yield return Snap("both at once behind", t.position - t.forward * 52f + t.right * (side * 34f) - t.up * 13f, t.position + t.right * (side * 13f) - t.up * 3f, 50f);
                        yield return Snap("both at once front", t.position + t.forward * 34f + t.right * (side * 46f) - t.up * 9f, t.position + t.right * (side * 14f) - t.up * 3f - t.forward * 6f, 50f);
                        Time.timeScale = scale;
                    }
                }
                foreach (var w in ways)
                {
                    var active = w.Lane.Active;
                    if (w.Lane.For != null) w.Bay = w.Lane.For;
                    var bay = w.Bay;
                    if (active != w.Pilot || (active != null && active.Leg != w.Leg))
                    {
                        w.Pilot = active;
                        w.Leg = active?.Leg ?? -1;
                        if (active != null) Line($"  {Time.time - t0:0} s: drone {drones.IndexOf(active.Drone) + 1} {(active.Guided ? $"guided, leg {w.Leg}, off by {active.Off:0.00} m" : $"joining for a {(w.Lane.Pods ? "pod" : "bay")}")}, {Rel(a, active.Drone)}");
                        if (active != null && first && caught >= 1 && w.Leg == 2 && watched == null) { watched = active.Drone; SceneSingleton<CameraStateManager>.i.SetFollowingUnit(watched); }
                        if (active != null && !w.Done && active.Guided && w.Leg >= 1 && bay != null) yield return Around(a, bay, $"{bay.Name} approach leg {w.Leg}", active.Drone.transform.position);
                    }
                    // the grab point: shut, opening, up
                    if (active != null && first && w.Lane.Pods && w.Grabs < 3)
                    {
                        float up = active.Drone.GetComponentInChildren<GrabPoint>().Up;
                        if (up >= new[] { 0f, 0.5f, 1f }[w.Grabs]) yield return Grab(active.Drone, new[] { "shut", "opening", "up" }[w.Grabs++]);
                    }
                    if (bay == null) continue;
                    if (bay.Arm.Now == RecoveryArm.Phase.Carrying || (bay.Arm.Now == RecoveryArm.Phase.Raising && bay.Unit.gameObject.activeSelf)) w.Swings.Look(bay);
                    if (bay.Arm.Now != w.Was)
                    {
                        var was = w.Was = bay.Arm.Now;
                        w.Phase = Time.time;
                        Line($"  {Time.time - t0:0} s: {bay.Name} {deck.Bays.IndexOf(bay) + 1} arm {was}; aboard {deck.Aboard}, in the hold {deck.Hold.Count}");
                        if (was == RecoveryArm.Phase.Carrying)
                        {
                            caught++;
                            Line($"    {w.Still}; off by {bay.Arm.LastMiss * 100f:0.0} cm when taken");
                            if (!w.Still.Good) Fail($"a drone didn't hold still under the {bay.Name}'s clamp");
                            w.Still = new Stillness();
                            w.Swings = new Dangling();
                            if (watched != null && ReferenceEquals(w.Last, watched))
                            {
                                var cam = SceneSingleton<CameraStateManager>.i;
                                bool ok = cam.followingUnit == a && cam.isActiveAndEnabled && cam.mainCamera.isActiveAndEnabled;
                                Line($"  watching that one from outside as it is caught: the camera {(ok ? "goes over to the Mercator" : $"follows {(cam.followingUnit == null ? "nothing" : cam.followingUnit.name)}, {(cam.isActiveAndEnabled ? "on" : "off")}")}");
                                if (!ok) Fail("the camera lost the drone it was watching");
                            }
                            if (!ReferenceEquals(w.Last, null)) StartCoroutine(NothingLeft($"drone {drones.IndexOf(w.Last) + 1}", w.Last));
                            w.Shots = new List<(float, string)> { (0.02f, "taken 0.02s"), (0.5f, "taken 0.5s"), (1.2f, "swinging 1.2s"), (2.1f, "folding 2.1s"), (3.4f, "folded 3.4s") };
                        }
                        else if (was == RecoveryArm.Phase.Raising && first && !w.Done) { Shapes(bay); w.Shots = new List<(float, string)> { (1.3f, "raising 1.3s"), (2.2f, "raising 2.2s"), (3.2f, "raising 3.2s") }; }
                        else if (was == RecoveryArm.Phase.Down) w.Shots = new List<(float, string)> { (0.6f, "clamp waiting") };
                        else if (was == RecoveryArm.Phase.Closing) w.Shots = new List<(float, string)> { (0.8f, "clamp coming 0.8s"), (1.5f, "clamp there 1.5s"), (1.72f, "clamp shutting 1.7s") };
                        else if (was == RecoveryArm.Phase.Stowed)
                        {
                            if (w.Swings.Seen) { File.AppendAllText(Path.Combine(_dir, $"track_{bay.Name}.txt"), w.Swings.Track.ToString()); Line($"    {w.Swings}"); if (!w.Swings.Good) Fail($"a drone didn't swing on the {bay.Name}'s arm as it should"); w.Swings = new Dangling(); }
                            if (caught > 0 && !bay.Free) w.Done = true;
                        }
                    }
                    if (!w.Done && w.Shots.Count > 0 && Time.time - w.Phase >= w.Shots[0].at) { string n = w.Shots[0].name; w.Shots.RemoveAt(0); bay.Arm.CatchPoint(out var at, out _); yield return Around(a, bay, bay.Name + " " + n, at); }
                }
                if (Time.time - t0 > next)
                {
                    next += 10f;
                    Line($"  {Time.time - t0:0} s: " + string.Join("; ", drones.Select((d, i) => d == null ? $"{i + 1} aboard" : d.disabled ? $"{i + 1} {d.unitState}" : $"{i + 1} {Rel(a, d)} {d.speed:0} m/s {d.pilots?[0]?.GetCurrentState()}")) + $" | Mercator {a.speed:0} m/s, bank {Bank(a):0}, climb {a.rb.linearVelocity.y:0}");
                }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  all back after {Time.time - t0:0} s; up to {most} on their way in and {arms} arms out at a time, {both:0} s with more than one, never nearer than {apart:0.0} m to each other");
            if (first && most < 3) Fail("three drones were never on their way in at the same time");
            if (apart < 6.2f) Fail("two drones on their way in came too near each other");
        }

        /// <summary>The drone's folded parts, and all that is round it on the way in, doors open: their real shapes in the mount's frame, for tools\clearance.py.</summary>
        private void Shapes(Deck.Bay bay)
        {
            using var w = new BinaryWriter(File.Create(Path.Combine(_dir, $"shapes_{bay.Name}.bin")));
            var arm = bay.Arm.Resting;
            w.Write(bay.Arm.Hanging.depth); w.Write(RecoveryArm.Grip.y); w.Write(RecoveryArm.Grip.z); w.Write(bay.Unit.definition.spawnOffset.y);
            void Add(int kind, Matrix4x4 to, MeshFilter m)
            {
                var r = m.GetComponent<MeshRenderer>();
                if (m.sharedMesh == null || r == null || !r.enabled || !m.gameObject.activeInHierarchy || m.name.Contains("LOD") || m.GetComponentInParent<GrabPoint>() != null) return;
                var x = to * m.transform.localToWorldMatrix;
                var (points, triangles) = Read(m.sharedMesh);
                w.Write(kind); w.Write(m.sharedMesh.name); w.Write(points.Length); w.Write(triangles.Length);
                foreach (var p in points) { var q = x.MultiplyPoint3x4(p); w.Write(q.x); w.Write(q.y); w.Write(q.z); }
                foreach (var t in triangles) w.Write(t);
            }
            foreach (var m in bay.Unit.GetComponentsInChildren<MeshFilter>()) Add(1, bay.Unit.transform.worldToLocalMatrix, m);
            // where the drone would be without swinging, that far down, is the origin
            var near = bay.Deck.Mother.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<MeshFilter>()).Concat(bay.Hardpoint.transform.GetComponentsInChildren<MeshFilter>()).Concat(bay.Hardpoint.bayDoors.SelectMany(d => d.GetComponentsInChildren<MeshFilter>())).Distinct();
            foreach (var m in near)
                if (!m.transform.IsChildOf(bay.Unit.transform) && m.GetComponentInParent<RecoveryArm>() == null && m.GetComponent<MeshRenderer>() is MeshRenderer r && r.bounds.SqrDistance(bay.Unit.transform.position) < 100f) Add(2, arm.inverse, m);
            w.Write(0);
        }

        /// <summary>A mesh's points and triangles, also when the game keeps them on the graphics card only.</summary>
        private static (Vector3[] points, int[] triangles) Read(Mesh m)
        {
            if (m.isReadable) return (m.vertices, m.triangles);
            const UnityEngine.Rendering.VertexAttribute position = UnityEngine.Rendering.VertexAttribute.Position;
            int offset = m.GetVertexAttributeOffset(position);
            bool whole = m.GetVertexAttributeFormat(position) == UnityEngine.Rendering.VertexAttributeFormat.Float32;
            using var vb = m.GetVertexBuffer(m.GetVertexAttributeStream(position));
            var raw = new byte[vb.count * vb.stride]; vb.GetData(raw);
            var points = new Vector3[m.vertexCount];
            for (int i = 0; i < points.Length; i++)
                for (int k = 0; k < 3; k++) points[i][k] = whole ? System.BitConverter.ToSingle(raw, i * vb.stride + offset + 4 * k) : Mathf.HalfToFloat(System.BitConverter.ToUInt16(raw, i * vb.stride + offset + 2 * k));
            using var ib = m.GetIndexBuffer();
            raw = new byte[ib.count * ib.stride]; ib.GetData(raw);
            var triangles = new List<int>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var d = m.GetSubMesh(s);
                if (d.topology == MeshTopology.Triangles) for (int i = d.indexStart; i < d.indexStart + d.indexCount; i++) triangles.Add((ib.stride == 2 ? System.BitConverter.ToUInt16(raw, i * 2) : System.BitConverter.ToInt32(raw, i * 4)) + d.baseVertex);
            }
            return (points, triangles.ToArray());
        }

        /// <summary>What is seen on one way in.</summary>
        private sealed class Way
        {
            public Deck.Lane Lane = null!; public Deck.Bay? Bay; public RecoveryArm.Phase Was; public float Phase; public RecoveryPilot? Pilot; public int Leg = -1, Grabs; public Aircraft? Last; public bool Done;
            public Stillness Still = new Stillness(); public Dangling Swings = new Dangling(); public List<(float at, string name)> Shots = new List<(float, string)>();
        }

        /// <summary>The grab point on a drone's back, from close by.</summary>
        private IEnumerator Grab(Aircraft drone, string name)
        {
            float was = Time.timeScale; Time.timeScale = 0f;
            yield return null; yield return null;
            var g = drone.GetComponentInChildren<GrabPoint>().transform;
            yield return Snap($"grab {name} side", g.TransformPoint(new Vector3(1.5f, 0.75f, 0.9f)), g.TransformPoint(new Vector3(0f, 0.12f, -0.12f)), 48f);
            yield return Snap($"grab {name} behind", g.TransformPoint(new Vector3(-0.8f, 0.8f, -1.9f)), g.TransformPoint(new Vector3(0f, 0.12f, -0.1f)), 48f);
            yield return Snap($"grab {name} far", g.TransformPoint(new Vector3(6.5f, 3f, 5.5f)), g.TransformPoint(new Vector3(0f, -0.2f, 0f)), 48f);
            Time.timeScale = was;
        }

        /// <summary>
        /// The game swaps an AI aircraft's physics as the camera nears or leaves it: does a Mercator survive that, bare (nothing
        /// of this mod on it) and with my parts? Each keeps what it flew like, second by second, until it breaks.
        /// </summary>
        private IEnumerator PhysicsSwitch(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Release();
            var all = new List<(string n, Aircraft a)>();
            // one thing each, so that what breaks one is known
            Loadout Only(params string[] keep) => new Loadout(sets.Select((x, k) =>
            {
                WeaponMount? m = !keep.Contains(x.name) ? null : x.name == "Forward Drop Bays" ? Mount("Capacitor_20MJ_CJ1") : x.name == "Rear Drop Bays" ? Mount("UCAV1_internal_A2A")
                    : x.name == "Nose Mount" ? Mount("laser_CargoJet1") : x.name == "Dorsal Mount" ? Mount("Radar_CJ1") : StealthPods.Mounts[0];
                return new Loadout.Mount(m!);
            }).ToList());
            foreach (var (n, load, bank) in new[] { ("bare", Only(), 0f), ("laser", Only("Nose Mount"), 0f), ("radar", Only("Dorsal Mount"), 0f), ("capacitors", Only("Forward Drop Bays"), 0f), ("drones in the bays", Only("Rear Drop Bays"), 0f), ("pods", Only(sets.Where(StealthPods.Is).Select(s => s.name).ToArray()), 0f), ("everything", Loadout(sets, true), 0f) })
            {
                Aircraft? a = null;
                yield return Spawn(def, null, hq, home, load, x => a = x, new Vector3((all.Count - 3f) * 700f, 0f, 0f));
                if (a == null) continue;
                Hold(a);
                if (a.simplePhysics) a.SetComplexPhysics();
                TestPilot.Take(a).Bank = bank;
                all.Add((n, a));
                Line($"Physics switch: {n}: {Pods(a).Count} pods, {(a.GetComponent<Deck>() is Deck deck ? deck.Bays.Count : 0)} arms, {a.partLookup.Count} parts");
            }
            string Hurt(Aircraft a) => a == null ? "gone" : (a.disabled ? "LOST " : "") + string.Join(", ", a.partLookup.Where(p => p != null && (p.IsDetached() || p.hitPoints < 99f)).Take(4).Select(p => $"{p.name} {(p.IsDetached() ? "off" : p.hitPoints.ToString("0"))}").DefaultIfEmpty("whole"));
            yield return new WaitForSeconds(6f);
            TestPilot.FullPhysicsPatch.Off = true;
            TestPilot.Contacts.Clear();
            var broken = new HashSet<string>();
            float began = Time.time;
            TestPilot.BreakPatch.Seen.Clear();
            for (int k = 0; k < 4; k++)
            {
                bool simple = k % 2 == 0;
                foreach (var (_, a) in all) if (a != null && !a.disabled) a.SetPhysicsMode(simple).Forget();
                Line($"  {Time.time - began:0} s, frame {Time.frameCount} ({Time.time:0.00} s, {1f / Time.unscaledDeltaTime:0} frames a second, time x{Time.timeScale:0.0}): to {(simple ? "simple" : "full")} physics");
                for (float until = Time.time + 4f; Time.time < until;)
                {
                    yield return new WaitForSeconds(2f);
                    foreach (var (n, a) in all)
                    {
                        if (broken.Contains(n)) continue;
                        string hurt = Hurt(a);
                        Line($"    {Time.time - began:0} s {n}: {hurt}" + (a == null ? "" : $", {(a.simplePhysics ? "simple" : "full")}, {a.speed:0} m/s, bank {Bank(a):0}, nose {-Mathf.DeltaAngle(0f, a.transform.eulerAngles.x):0}, climb {a.rb.linearVelocity.y:0}, {a.radarAlt:0} m up, g {a.gForce:0.0}, stick {a.GetInputs().pitch:0.00}/{a.GetInputs().roll:0.00}"));
                        if (hurt == "whole") continue;
                        broken.Add(n);
                        Touched($"when \"{n}\" broke ({Time.time:0.0} s now)");
                        foreach (var b in TestPilot.BreakPatch.Seen.Where(x => x.unit == a).Take(3)) Line($"      {b.what}");
                    }
                }
            }
            TestPilot.FullPhysicsPatch.Off = false;
            Release();
        }

        private sealed class Trial { public string Name = ""; public Aircraft Mother = null!; public Aircraft? Drone; public Course Course = null!; public Deck Deck = null!; public List<Collider> Hull = null!; public Dictionary<UnitPart, float> Hp = null!; public float Gap = 999f, GuidedAt, CaughtAt, Turn; public int Backed, Leg, Steps; public Vector3 Spin; public string JerkAt = ""; public float SpinAt = -1f, Jerk, Tilt, TiltMost, OffMost, Wait; public string Near = "", How = "", Into = ""; public bool HardTurn; public readonly Stillness Still = new Stillness(); }

        /// <summary>
        /// Taken aboard in every kind of flight, each time by the player's own Mercator with the camera by it: far from the
        /// camera the game's physics are others, and too coarse for a whole aircraft's joints.
        /// </summary>
        private IEnumerator Manoeuvre(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var cases = new (string name, float speed, float bank, float low, float up)[] { ("slow", 145f, 0f, 0f, 0f), ("fast", 235f, 0f, 0f, 600f), ("turning", 185f, 25f, 0f, 1200f), ("low", 180f, 0f, 220f, -600f), ("hard turn", 185f, 0f, 0f, 1800f) };
            // one case by its name ("turning"), or all
            var only = Plugin.SelfTestParts.Value.ToLowerInvariant();
            if (cases.Any(c => only.Contains(c.name))) cases = cases.Where(c => only.Contains(c.name)).ToArray();
            foreach (var c in cases)
            {
                // nothing left over from the strike
                Peace(hq);
                yield return Manoeuvre(def, hq, home, sets, new[] { c });
            }
        }

        private IEnumerator Manoeuvre(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets, (string name, float speed, float bank, float low, float up)[] cases)
        {
            Release();
            TestPilot.Contacts.Clear();
            TestPilot.BreakPatch.Seen.Clear();
            var trials = new List<Trial>();
            foreach (var c in cases)
            {
                Aircraft? a = null;
                // back into a pod out under the wing, which moves more; fast and low into a bay
                bool bay = c.name == "fast" || c.name == "low";
                var load = Loadout(sets, full: true);
                if (bay) for (int i = StealthPods.StockSets; i < load.mounts.Count; i++) load.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.Empty;
                yield return Spawn(def, _player, hq, home, load, x => a = x, new Vector3(0f, c.up, 0f));
                if (a == null) { Fail("no Mercator for " + c.name); continue; }
                Hold(a);
                if (a.simplePhysics) a.SetComplexPhysics();
                var course = TestPilot.Take(a);
                (course.Speed, course.Bank, course.Low) = (c.speed, c.bank, c.low);
                trials.Add(new Trial { Name = c.name, Mother = a, Course = course, Deck = a.GetComponent<Deck>(), HardTurn = c.name == "hard turn",
                    Hull = a.partLookup.Where(p => p != null).SelectMany(p => p.GetComponents<Collider>()).Where(k => k != null && k.enabled && !k.isTrigger && (!(k is MeshCollider m) || m.convex)).ToList() });
            }
            // the Mercator of the case before is still being removed (a second): its doors hit it as it goes. None of it may be this one.
            yield return new WaitForSeconds(2f);
            bool own = trials.Any(t => TestPilot.Contacts.Keys.Any(k => k.Contains($"#{t.Mother.persistentID} ")));
            Touched($"while the one before was removed (this one is #{string.Join(", #", trials.Select(t => t.Mother.persistentID.ToString()))})");
            if (own) Fail($"{cases[0].name}: the new Mercator touched something");
            Time.timeScale = 2.5f;
            yield return new WaitForSeconds(12f);
            foreach (var t in trials)
            {
                Line($"  {t.Name}: Mercator #{t.Mother.persistentID} {(t.Mother.disabled ? "lost" : $"{t.Mother.speed:0} m/s, bank {Bank(t.Mother):0}, climb {t.Mother.rb.linearVelocity.y:0}, {t.Mother.radarAlt:0} m up{(t.Mother.simplePhysics ? ", simple" : "")}")}");
                if (t.Mother.disabled) continue;
                if (Mathf.Abs(t.Mother.rb.linearVelocity.y) > 12f && t.Course.Low == 0f) Fail($"{t.Name}: the test pilot doesn't hold its height");
                t.Hp = t.Mother.partLookup.Where(p => p != null).ToDictionary(p => p, p => p.hitPoints);
                var seen = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
                t.Mother.weaponStations.First(s => s.Weapons.Any(w => w is MountedUnit)).LaunchMount(t.Mother, null, t.Mother.GlobalPosition() + t.Mother.transform.forward * 50000f);
                for (float end = Time.time + 6f; t.Drone == null && Time.time < end;) { t.Drone = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(x => !seen.Contains(x) && x.definition.jsonKey == "UCAV1"); yield return null; }
                // this is about coming home. Armed, they first go after whatever there is: ten minutes on, an enemy air base
                if (t.Drone != null) { yield return new WaitForSeconds(0.5f); Empty(new List<Aircraft> { t.Drone }, null); }
            }
            // nose, tail, wingtips, fins, back and belly of the drone
            var points = new[] { new Vector3(0f, 0f, 4.5f), new Vector3(0f, 0f, -4.4f), new Vector3(3f, 0f, -1.6f), new Vector3(-3f, 0f, -1.6f), new Vector3(0.9f, 0.75f, -3.8f), new Vector3(-0.9f, 0.75f, -3.8f), new Vector3(0f, 0.55f, 0f), new Vector3(0f, -0.5f, 0f) };
            float t0 = Time.time, wall = Time.unscaledTime + 100f, next = 0f;
            while (Time.unscaledTime < wall && trials.Any(t => t.CaughtAt == 0f && t.Drone != null && !t.Mother.disabled))
            {
                foreach (var t in trials)
                {
                    if (t.CaughtAt != 0f || t.Mother.disabled) continue;
                    if (t.Deck.Recovered > 0) { if (!ReferenceEquals(t.Drone, null)) StartCoroutine(NothingLeft(t.Name, t.Drone)); t.CaughtAt = Time.time - t0; t.How = $"{t.Mother.speed:0} m/s, bank {Bank(t.Mother):0}, climb {t.Mother.rb.linearVelocity.y:0}, {t.Mother.radarAlt:0} m up"; continue; }
                    if (t.Drone == null || t.Drone.disabled) { t.CaughtAt = -1f; continue; }
                    var active = t.Deck.Lanes.Select(l => l.Active).FirstOrDefault(x => x != null);
                    int leg = active != null && active.Guided ? active.Leg : -1;
                    if (leg == 3) { Remember(t.Drone!); if (t.Deck.LaneOf(active!)?.For is Deck.Bay to) { t.Still.Look(to, active!); t.Into = to.Name; } }
                    if (leg >= 0 && t.GuidedAt == 0f) t.GuidedAt = Time.time - t0;
                    if (leg < t.Leg) t.Backed++;
                    t.Leg = leg;
                    if (t.HardTurn && leg >= 1 && t.Turn == 0f) { t.Turn = Time.time; t.Course.Bank = 55f; }
                    if (t.Turn > 0f && Time.time - t.Turn > 25f) t.Course.Bank = 0f;
                    if (leg >= 1)
                    {
                        // how it flies beside the Mercator: apart from it, or as if bolted to it
                        var spin = t.Drone!.rb.angularVelocity;
                        t.Steps++;
                        // only from one step to the very next: it may have backed off in between
                        float jerk = Time.fixedTime - t.SpinAt < 1.5f * Time.fixedDeltaTime ? (spin - t.Spin).magnitude * Mathf.Rad2Deg / Time.fixedDeltaTime : 0f;
                        if (jerk > t.Jerk) { t.Jerk = jerk; t.JerkAt = $"leg {leg}, {Time.time - t0:0.0} s"; }
                        t.Spin = spin; t.SpinAt = Time.fixedTime;
                        float tilt = Mathf.DeltaAngle(Bank(t.Mother), Bank(t.Drone));
                        t.Tilt += Mathf.Abs(tilt);
                        t.TiltMost = Mathf.Max(t.TiltMost, Mathf.Abs(tilt));
                        t.OffMost = Mathf.Max(t.OffMost, active!.Off);
                        if (leg == 2) t.Wait += Time.fixedDeltaTime;
                    }
                    if (leg < 0 || Time.frameCount % 2 != 0) continue;
                    foreach (var p in points)
                    {
                        var at = t.Drone.transform.TransformPoint(p);
                        foreach (var c in t.Hull) { if (c == null) continue; float d = Vector3.Distance(c.ClosestPoint(at), at); if (d < t.Gap) { t.Gap = d; t.Near = $"{c.name}, leg {leg}, at {Rel(t.Mother, t.Drone)}"; } }
                    }
                }
                if (Time.time - t0 > next)
                {
                    next += 20f;
                    Line($"  {Time.time - t0:0} s: " + string.Join("; ", trials.Where(t => t.CaughtAt == 0f && t.Drone != null && t.Mother != null).Select(t => $"{t.Name} {Rel(t.Mother, t.Drone!)} leg {t.Leg} {t.Drone!.speed:0} m/s {t.Drone.pilots?[0]?.GetCurrentState()}{After(t.Drone)} | {t.Mother.speed:0} m/s bank {Bank(t.Mother):0} climb {t.Mother.rb.linearVelocity.y:0} alt {t.Mother.radarAlt:0}{(t.Mother.simplePhysics ? " simple" : "")}")));
                }
                yield return new WaitForFixedUpdate();
            }
            yield return new WaitForSeconds(9f);
            Time.timeScale = 1f;
            if (Touched($"in \"{cases[0].name}\"")) Fail($"{cases[0].name}: something touched");
            foreach (var b in TestPilot.BreakPatch.Seen.Take(12)) Line("  broke: " + b.what);
            foreach (var b in TestPilot.Blasts) Line("  blast: " + b);
            TestPilot.Blasts.Clear();
            foreach (var t in trials.Where(t => t.Hp == null)) Fail($"{t.Name}: the Mercator was lost before the launch");
            foreach (var t in trials.Where(t => t.Hp != null))
            {
                var hurt = t.Hp.Where(k => k.Key == null || k.Key.IsDetached() || k.Key.hitPoints < k.Value - 0.5f).Select(k => k.Key == null ? "a part gone" : $"{k.Key.name} {k.Value:0} -> {k.Key.hitPoints:0}").ToList();
                Line($"Recovery, {t.Name}: {(t.CaughtAt > 0f ? $"caught after {t.CaughtAt:0} s ({t.CaughtAt - t.GuidedAt:0} s after closing in) at {t.How}" : t.CaughtAt < 0f ? "drone lost" : "not caught")}; backed off {t.Backed}x; lowest {t.Course.Lowest:0} m over the ground; the drone never nearer than {t.Gap:0.0} m to the Mercator ({t.Near}); aboard {t.Deck.Aboard}; off by {t.Deck.Bays.Max(b => b.Arm.LastMiss):0.00} m when taken; Mercator {(t.Mother.disabled ? "lost" : hurt.Count == 0 ? "unharmed" : string.Join(", ", hurt))}");
                Line($"    beside the Mercator: banks {t.Tilt / Mathf.Max(1, t.Steps):0.0} degrees apart on average, {t.TiltMost:0.0} at most; up to {t.OffMost:0.00} m off its place; turning changes by {t.Jerk:0} degrees/s2 at most ({t.JerkAt}); {t.Wait:0.0} s getting to its place");
                if (t.Still.Seen) Line($"    into a {t.Into}: {t.Still}");
                if (t.Still.Seen && !t.Still.Good) Fail($"{t.Name}: the drone didn't hold still under the clamp");
                if (t.Jerk > 400f) Fail($"{t.Name}: the drone's attitude jumps");
                if (t.CaughtAt <= 0f) Fail($"{t.Name}: the drone wasn't recovered");
                if (hurt.Count > 0) Fail($"{t.Name}: the Mercator was damaged");
                if (t.Gap < 0.3f) Fail($"{t.Name}: the drone came within {t.Gap:0.0} m of the Mercator");
            }
            Release();
        }

        private static string Rel(Aircraft a, Aircraft d) { var r = a.transform.InverseTransformPoint(d.transform.position); return $"({r.x:0},{r.y:0},{r.z:0})"; }

        /// <summary>Every piece of the drone being guided in, to see that none is left once it is caught.</summary>
        private readonly Dictionary<Aircraft, List<GameObject>> _pieces = new Dictionary<Aircraft, List<GameObject>>();

        private void Remember(Aircraft d)
        {
            if (_pieces.ContainsKey(d)) return;
            _pieces[d] = d.partLookup.Where(p => p != null).Select(p => p.gameObject).Concat(d.GetComponentsInChildren<Collider>(true).Select(c => c.gameObject)).Append(d.gameObject).Distinct().ToList();
        }

        private IEnumerator NothingLeft(string name, Aircraft d)
        {
            if (!_pieces.TryGetValue(d, out var pieces)) yield break;
            for (int k = 0; k < 40; k++)
            {
                yield return new WaitForFixedUpdate();
                var left = pieces.Where(p => p != null && p.activeInHierarchy).Select(p => p.name).ToList();
                if (k < 2 || left.Count == 0) { if (k == 39) Line($"    {name}: nothing of the real one's {pieces.Count} pieces is left at the clamp"); continue; }
                Fail($"{name}: {left.Count} pieces of it still about at the hook ({string.Join(", ", left.Take(6))})");
                yield break;
            }
        }

        /// <summary>What a drone carries: every weapon's rounds, and fuel.</summary>
        private static (string arms, int rounds, float fuel) Arms(Aircraft d)
        {
            int rounds = d.weaponStations.Sum(s => s.Weapons.Sum(w => w.GetAmmoTotal()));
            return (string.Join(", ", d.weaponStations.Select(s => $"{s.WeaponInfo?.weaponName} {s.Weapons.Sum(w => w.GetAmmoTotal())}/{s.Weapons.Sum(w => w.GetFullAmmo())}")) + $", fuel {d.GetFuelLevel() * 100f:0}%", rounds, d.GetFuelLevel());
        }

        private IEnumerator LaunchAll(Aircraft a)
        {
            foreach (var s in a.weaponStations.Where(s => s.Weapons.Any(w => w is MountedUnit)).ToList())
                for (int k = 0; k < InAll && s.Ammo > 0; k++)
                {
                    s.LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f);
                    s.AccountAmmo();
                    yield return new WaitForSeconds(2.5f);
                }
        }

        private IEnumerator Around(Aircraft a, Deck.Bay bay, string name, Vector3 at)
        {
            float was = Time.timeScale; Time.timeScale = 0f;
            yield return null;                                                  // drawn between two physics steps: where things are once it stands still
            yield return null;
            var t = a.transform;
            var hook = bay.Hardpoint.transform.position;
            if (name.Contains("clamp") || name.Contains("taken") || name.EndsWith("leg 3"))
            {
                var grip = bay.Arm.ClampAt;
                float o = bay.Hardpoint.transform.localPosition.x < 0f || t.InverseTransformPoint(hook).x < 0f ? -1f : 1f;
                yield return Snap(name + " close", grip + t.right * (o * 1.9f) + t.up * 0.35f + t.forward * 0.8f, grip + t.up * 0.05f, 48f);
            }
            var middle = Vector3.Lerp(hook, at, 0.6f);
            float far = Mathf.Max(17f, Vector3.Distance(hook, at) * 1.1f), side = bay.Hardpoint.transform.localPosition.x < 0f || t.InverseTransformPoint(hook).x < 0f ? -1f : 1f;
            yield return Snap(name + " side", middle + t.right * (side * far) - t.up * 2.5f + t.forward * 4f, middle, 52f);
            yield return Snap(name + " behind", middle - t.forward * (far * 0.8f) + t.right * (side * far * 0.45f) - t.up * 4f, middle + t.up * 1f, 52f);
            Time.timeScale = was;
        }

        /// <summary>The arm on its own, up close: down with the doors open, and folded.</summary>
        private IEnumerator ArmPictures(Aircraft a, Deck deck)
        {
            var bay = deck.Bays.First(b => b.Pod == null);
            bay.Unit.gameObject.SetActive(false);
            bay.Arm.Lower();
            yield return new WaitForSeconds(4.2f);
            float was = Time.timeScale; Time.timeScale = 0f;
            var t = bay.Hardpoint.transform;
            float side = a.transform.InverseTransformPoint(t.position).x < 0f ? -1f : 1f;
            yield return Snap("arm close", t.TransformPoint(new Vector3(side * 7.5f, -3.5f, -4.5f)), t.TransformPoint(new Vector3(0f, -0.9f, 1.2f)), 54f);
            yield return Snap("arm clamp", bay.Arm.ClampAt + t.right * (side * 1.1f) + t.up * 0.3f + t.forward * 0.9f, bay.Arm.ClampAt + t.up * 0.15f, 45f);
            yield return Snap("arm up into bay", t.TransformPoint(new Vector3(side * 0.9f, -4.5f, -4.5f)), t.TransformPoint(new Vector3(0f, 1.5f, 1.5f)), 60f);
            Time.timeScale = was;
            bay.Arm.PutAway();
            yield return new WaitForSeconds(3.2f);
            bay.Unit.gameObject.SetActive(true);
            bay.Hardpoint.SetBayDoorsInstant(true);
            bay.Hardpoint.SpringOpenBayDoors();
            yield return null;
            was = Time.timeScale; Time.timeScale = 0f;
            yield return Snap("arm folded over drone", t.TransformPoint(new Vector3(side * 0.6f, -4.5f, 6.5f)), t.TransformPoint(new Vector3(0f, 1.6f, 0.5f)), 60f);
            Time.timeScale = was;
            yield return new WaitForSeconds(3f);
        }

        // ---------- off the ground ----------

        /// <summary>How near each wing joint is to breaking, as the physics have it now (1: it breaks).</summary>
        private static void Strain(Aircraft a, Dictionary<string, float> most)
        {
            foreach (var p in a.partLookup)
            {
                if (p == null || !p.name.StartsWith("wing") || !(AccessTools.Field(typeof(AeroPart), "joints").GetValue(p) is PartJoint[] joints)) continue;
                foreach (var j in joints)
                {
                    if (j?.joint == null) continue;
                    float s = Mathf.Max(j.joint.currentForce.magnitude / j.joint.breakForce, j.joint.currentTorque.magnitude / j.joint.breakTorque);
                    if (!most.TryGetValue(p.name, out float was) || s > was) most[p.name] = s;
                }
            }
        }

        /// <summary>AI Mercators from a hangar, without and with the pods: taxi, take-off, climb; the pods' room over the ground.</summary>
        private IEnumerator Takeoff(AircraftDefinition def, List<Airbase> bases, HardpointSet[] sets)
        {
            bool plainUp = false, podsUp = true;
            foreach (var (with, staff) in new[] { (false, false), (true, false), (true, false), (true, true) })
            {
                var loadout = Loadout(sets, full: true);
                float fuel = 0.3f;
                // as the game's own staff sends it, with the drones and the fuel it has for that: this one landed again at once, once
                if (staff)
                {
                    var its = def.aircraftParameters.StandardLoadouts.FirstOrDefault(l => CarrierPilot.Drones(l) && !l.Name.StartsWith("Mothership"));
                    if (its == null) { Line("  (the game has no loadout with drones of its own for it)"); continue; }
                    (loadout, fuel) = (its.loadout, its.FuelRatio);
                    Line($"As the game's staff sends it, \"{its.Name}\", with {fuel:P0} fuel:");
                }
                if (!with) for (int i = StealthPods.StockSets; i < loadout.mounts.Count; i++) loadout.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.Empty;
                var seen = new HashSet<Aircraft>(FindObjectsByType<Aircraft>(FindObjectsSortMode.None));
                Airbase? from = null;
                for (float end = Time.unscaledTime + 60f; from == null && Time.unscaledTime < end;)
                {
                    foreach (var b in bases) if (b.GetAvailableAircraft().Contains(def) && b.TrySpawnAircraft(null!, def, new LiveryKey(0), loadout, null!, fuel).Allowed) { from = b; break; }
                    if (from == null) yield return new WaitForSecondsRealtime(1f);
                }
                if (from == null) { Line("Take-off: no friendly base here would send a Mercator; not checked."); yield break; }
                Aircraft? a = null;
                for (float end = Time.unscaledTime + 60f; a == null && Time.unscaledTime < end;) { a = FindObjectsByType<Aircraft>(FindObjectsSortMode.None).FirstOrDefault(x => !seen.Contains(x) && x.definition == def); yield return null; }
                if (a == null) { Fail("the Mercator never came out of the hangar"); yield break; }
                // with the camera by it, for the real physics: from afar the game leaves the joints out
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
                float t0 = Time.time, low = 99f, tilt = 0f, fast = 0f, wall = Time.unscaledTime + 130f;
                var strain = new Dictionary<string, float>();
                int shot = 0;
                bool up = false;
                string last = "";
                while (a != null && !a.disabled && Time.unscaledTime < wall)
                {
                    if (Time.timeScale != 0f) Time.timeScale = 3f;
                    fast = Mathf.Max(fast, a.speed);
                    if (a.speed > 1f && a.radarAlt < 15f)
                    {
                        Strain(a, strain);
                        tilt = Mathf.Max(tilt, Mathf.Abs(Bank(a)));
                        foreach (var h in Pods(a))
                            foreach (float z in new[] { -5f, 0f, 5f })
                                if (Physics.Raycast(h.GetSpawnedPrefab().transform.TransformPoint(new Vector3(0f, -2.62f, z)), Vector3.down, out var hit, 60f, PhysicsLayers.StaticsMask)) low = Mathf.Min(low, hit.distance);
                    }
                    last = $"{a.speed:0} m/s, {a.radarAlt:0} m, bank {Bank(a):0}";
                    if (with && ((shot == 0 && a.speed > 8f) || (shot == 1 && a.speed > 55f) || (shot == 2 && a.radarAlt > 25f)))
                    {
                        shot++;
                        Time.timeScale = 0f;
                        var t = a.transform;
                        yield return Snap(new[] { "taxi", "takeoff run", "airborne" }[shot - 1], t.TransformPoint(new Vector3(52f, 3f, 42f)), t.TransformPoint(new Vector3(8f, 0f, -8f)), 50f);
                        Time.timeScale = 3f;
                    }
                    if (a.radarAlt > 70f) { up = true; break; }
                    yield return null;
                }
                Time.timeScale = 1f;
                Line($"Take-off from {from.SavedAirbase.DisplayName} {(with ? "with" : "without")} pods: {(up ? "airborne" : a == null ? "GONE" : a.disabled ? "LOST" : "NOT up in time")} after {Time.time - t0:0} s ({last}; fastest {fast:0} m/s); most bank near the ground {tilt:0.0} deg{(with ? $", least room under a pod {low:0.0} m" : "")}");
                Line($"  wing joints, most of what they take: {string.Join(", ", strain.OrderByDescending(k => k.Value).Take(6).Select(k => $"{k.Key} {k.Value:P0}"))}");
                if (with && strain.Values.DefaultIfEmpty(0f).Max() > 0.6f) Fail("the wings are near breaking on the ground");
                if (with) podsUp &= up; else plainUp = up;
                if (a != null && !up) Line("  parts hurt: " + string.Join(", ", a.partLookup.Where(p => p != null && (p.IsDetached() || p.hitPoints < 99f)).Select(p => $"{p.name} {(p.IsDetached() ? "off" : p.hitPoints.ToString("0"))}").Take(12)));
                if (with && up && low < 0.5f) Fail("a pod nearly touched the ground");
                // and on: with drones aboard the computer flies it as a mothership from there
                if (with && up && a != null && Plugin.ComputerCarriers.Value)
                {
                    float began = Time.time, lowest = 1e9f, slowest = 1e9f, next = 0f; string how = ""; bool high = false;
                    Time.timeScale = 3f;
                    while (Time.time - began < 260f && a != null && !a.disabled && !high)
                    {
                        lowest = Mathf.Min(lowest, a.radarAlt); slowest = Mathf.Min(slowest, a.speed);
                        high = a.pilots[0].currentState is CarrierPilot && a.radarAlt > 1500f;
                        if (Time.time - began > next) { next += 20f; how += $"{Time.time - began:0} s {a.radarAlt:0} m {a.speed:0} m/s {(a.pilots[0].currentState is CarrierPilot c ? c.Doing : a.pilots[0].currentState?.GetType().Name)}; "; }
                        yield return new WaitForFixedUpdate();
                    }
                    Time.timeScale = 1f;
                    Line($"  then by itself: {how}{(high ? "up at its height" : a == null || a.disabled ? "LOST" : "NOT up at its height")}; never under {lowest:0} m and {slowest:0} m/s");
                    if (!high) Fail("the computer's mothership doesn't get to its height after the take-off");
                    if (slowest < 60f) Fail($"the computer's mothership is down to {slowest:0} m/s after the take-off");
                }
            }
            if (!podsUp) { if (plainUp) Fail("the Mercator with the pods didn't take off, the one without did"); else Line("  (neither did: the AI's own trouble with the Mercator here)"); }
        }

        // ---------- helpers ----------

        private IEnumerator Spawn(AircraftDefinition def, Player? player, FactionHQ hq, Airbase? home, Loadout loadout, Action<Aircraft?> done, Vector3? offset = null)
        {
            var forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward;
            var pos = home != null ? home.transform.position + Vector3.up * 1800f - forward * 1500f : new Vector3(0f, Datum.LocalSeaY + 1800f, 0f);
            if (offset != null) pos += Quaternion.LookRotation(forward, Vector3.up) * offset.Value;
            var spawner = NetworkSceneSingleton<Spawner>.i;
            var a = spawner.SpawnAircraft(player!, def.unitPrefab, loadout, 0.6f, default, pos.ToGlobalPosition(), Quaternion.LookRotation(forward, Vector3.up), forward * 190f, null!, hq, "Stealth pod self-test", 1f, 0.5f);
            if (player != null) spawner.RpcOnGivenAircraftControl(player.Owner);
            for (float end = Time.unscaledTime + 20f; Time.unscaledTime < end && a != null && (a.weaponStations == null || a.weaponStations.Count == 0 || (player != null && player.Aircraft != a));) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            try { if (DynamicMap.mapMaximized && SceneSingleton<DynamicMap>.i != null) SceneSingleton<DynamicMap>.i.Minimize(); } catch (Exception e) { Line("Map: " + e.Message); }
            if (a != null) Clean(a);
            done(a);
        }

        private static IEnumerable<Vector3> Corners(Bounds b)
        {
            for (int i = 0; i < 8; i++) yield return b.center + Vector3.Scale(b.extents, new Vector3((i & 1) * 2 - 1, (i >> 1 & 1) * 2 - 1, (i >> 2 & 1) * 2 - 1));
        }

        private IEnumerator Snap(string name, Vector3 eye, Vector3 at, float fov)
        {
            var go = new GameObject("MercatorStealthPods self-test camera");
            var cam = go.AddComponent<Camera>();
            cam.cullingMask &= ~((1 << PhysicsLayers.HUD) | (1 << PhysicsLayers.UI));
            cam.fieldOfView = fov; cam.nearClipPlane = 0.1f; cam.farClipPlane = 40000f;
            var rt = new RenderTexture(1600, 900, 24);
            cam.targetTexture = rt;
            go.transform.position = eye;
            go.transform.rotation = Quaternion.LookRotation(at - eye, Vector3.up);
            yield return null;
            yield return new WaitForEndOfFrame();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Path.Combine(_dir, name.Replace(' ', '_') + ".jpg"), tex.EncodeToJPG(90));
            Destroy(tex);
            cam.targetTexture = null;
            rt.Release();
            Destroy(go);
        }

        private IEnumerator Screen(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(_dir, name.Replace(' ', '_') + ".jpg"), tex.EncodeToJPG(85));
            Destroy(tex);
        }

        private void CloseJoinMenu(FactionHQ hq)
        {
            try
            {
                if (SceneSingleton<DynamicMap>.i != null) SceneSingleton<DynamicMap>.i.SetFaction(hq);
                var menu = AccessTools.Field(typeof(GameplayUI), "leaderboardMenu").GetValue(SceneSingleton<GameplayUI>.i) as Component;
                if (menu != null && menu.gameObject.activeSelf) AccessTools.Method(menu.GetType(), "Close").Invoke(menu, null);
            }
            catch (Exception e) { Line("Join menu: " + e.Message); }
        }

        private static string V(Vector3 v) => $"({v.x:0.00}, {v.y:0.00}, {v.z:0.00})";

        private void Fail(string why) { _failed.Add(why); Line("FAIL: " + why); }

        private void Line(string s)
        {
            Plugin.Log.LogInfo("[self-test] " + s);
            try { _log?.WriteLine(s); } catch { /* log only */ }
        }

        private int _errors, _round; private string _error = "";
        /// <summary>How often Unity drew something after a plan that didn't fit any more: that picture is black.</summary>
        private static int _unfit;
        /// <summary>Errors in the game's log that are known to be the game's own.</summary>
        private int _theirs;

        private void Heard(string text, string trace, LogType type)
        {
            if (text.StartsWith("RenderPass: The dimensions", StringComparison.Ordinal)) _unfit++;
            if (type != LogType.Exception && !text.StartsWith("NullReferenceException", StringComparison.Ordinal)) return;
            // the game's own, without any mod too: a SAM's missile goes on asking for a radar that has been destroyed since (SARHSeeker looks whether it is there only after it has used it)
            if (trace.Contains("SARHSeeker.GetTrackingStrength") && !trace.Contains(nameof(MercatorStealthPods))) { _theirs++; return; }
            if (trace.Contains("SpawnEjectingPilot")) return;                    // the crew of a Mercator the test has just taken away, as the game gives its player the next one
            if (_errors++ == 0) { _error = text.Split('\n')[0] + " / " + string.Join(" / ", trace.Split('\n').Where(l => l.Length > 0 && !l.Contains("ThrowHelper")).Take(3).Select(l => l.Split('[')[0].Trim())); Line("ERROR in the game's log: " + _error); }
        }

        /// <summary>How it went; and nothing of ours may have piled up in the memory meanwhile, in any part.</summary>
        private void Verdict()
        {
            try
            {
                long before = GC.GetTotalMemory(false);
                long kept = GC.GetTotalMemory(true) >> 20;
                int pictures = Resources.FindObjectsOfTypeAll<Texture2D>().Count(t => t.name.StartsWith(PaintShop.Ours)), materials = Resources.FindObjectsOfTypeAll<Material>().Count(m => m.name.StartsWith("Mercator pod") || m.name.EndsWith("(Mercator's livery)"));
                Line($"Drones that caught themselves: {Catch.Caught}; the nose steadied for {SteadyNosePatch.Steps * Time.fixedDeltaTime:0} s in all; out of control: {FlightRecorder.Spins}; the longest on its nose: {FlightRecorder.Hung:0.0} s ({FlightRecorder.HungWho})");
                Line($"Memory at the end: {kept} MB managed ({before >> 20} before cleaning up), {pictures} pictures and {materials} materials of the mod's own");
                if (kept > 900) Fail($"{kept} MB of managed memory are kept");
                if (pictures > 60 || materials > 80) Fail($"the mod's pictures or materials pile up ({pictures}, {materials})");
                if (_unfit > 0) Fail($"{_unfit} pictures were drawn after plans that didn't fit their size");
                if (PaintShop.Refused > 0) Fail($"the mod's own paint was taken for a livery {PaintShop.Refused} times");
            }
            catch (Exception e) { Line("The memory couldn't be checked: " + e.Message); }
            if (TestPilot.FriendHits > 0) Line($"({TestPilot.FriendHits} shells hit an aircraft of their own side)");
            foreach (var h in TestPilot.OthersOwnHits.Take(3)) Line("  (not ours) into itself: " + h);
            if (TestPilot.OwnHits.Count > 0)
            {
                foreach (var h in TestPilot.OwnHits.Take(6)) Line("  into itself: " + h);
                Fail($"{TestPilot.OwnHits.Count} shells hit the aircraft that fired them");
            }
            if (_theirs > 0) Line($"({_theirs} errors of the game's own in its log: a SAM was destroyed while its missile was in the air)");
            Line(_failed.Count == 0 ? "RESULT: PASS" : "RESULT: FAIL - " + string.Join("; ", _failed));
        }

        private void Finish()
        {
            Application.logMessageReceived -= Heard;
            Release();
            if (Time.timeScale == 0f) Time.timeScale = 1f;
            Line("DONE" + (_failed.Count == 0 ? "" : " with failures: " + string.Join("; ", _failed)));
            try { _log?.Dispose(); } catch { /* closing */ }
            _log = null;
            LightProfile.Wanted = CinemaProfile.Wanted = false;
            if (Plugin.SelfTestQuit.Value) Application.Quit();
        }
    }
}

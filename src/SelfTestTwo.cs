// The self-test with two players: two copies of the game on one machine, each with this plugin, joined over the game's own direct
// connection (this machine only, with a password). One is the host ("twohost"): it gives the other a Mercator, sends missiles at it, and
// writes down what the drones really do. The other ("twojoin") flies that Mercator: it launches, reads the list, gives orders, looks at
// the lasers and the arms, and calls the drones home. Start the host first; each writes its own selftest.txt. Started with -batchmode
// -nographics, the host is what a dedicated server is: without a screen, and without a player of its own.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private const int Port = 7793;
        private const string Word = "c75 self-test";
        private static bool Hosting => Plugin.SelfTestParts.Value.Contains("twohost");
        private static bool Joining => Plugin.SelfTestParts.Value.Contains("twojoin");
        private static bool Quick => Plugin.SelfTestParts.Value.Contains("quick") || Refits;  // only out and home
        private static bool Refits => Plugin.SelfTestParts.Value.Contains("refit");          // each drone comes home for another class, and goes out again
        private static bool Late => Plugin.SelfTestParts.Value.Contains("late");             // the other one joins when the host's Mercator has had its drones out, home and changed
        /// <summary>For the class change with two players: what each is to become, by its number.</summary>
        private static readonly string[] Goals = { Hammerheads.Swarm, Hammerheads.Strike, Hammerheads.Jammer, "", Hammerheads.Scout, Hammerheads.Ships };
        /// <summary>All that has to be the same on both machines.</summary>
        private static string Same(Aircraft a) { var deck = a.GetComponent<Deck>(); return $"{deck.Groups} || {string.Join(", ", deck.Bays.OrderBy(b => b.Id).Select(b => $"{b.Id}: {b.Number} {Hammerheads.ShortName(b.Kind)} {(b.Loaded ? "ready" : "empty")} {b.Supplies}{(b.Pod != null && b.Pod.Gone ? " gone" : "")}"))} || hold {deck.Hold.Count}"; }

        /// <summary>Started without a screen the game runs a server of its own and announces it on Steam: not for this test, which stays on this machine.</summary>
        private void Awake()
        {
            if (Plugin.SelfTestRun.Value && Hosting) NuclearOption.BuildScripts.CommandLineArgParser.IsAutoStart = true;
            if (Plugin.SelfTestRun.Value) InvokeRepeating(nameof(Brisk), 5f, 3f);
        }

        /// <summary>A window nobody sees gets only a few pictures a second as long as it waits for the screen: a test doesn't.</summary>
        private void Brisk() { if (GameManager.IsHeadless) return; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60; Application.runInBackground = true; }

        private void Open(string what)
        {
            _dir = Path.Combine(Paths.BepInExRootPath, "MercatorStealthPods-selftest");
            Directory.CreateDirectory(_dir);
            _now = this; _log = new StreamWriter(Path.Combine(_dir, "selftest.txt"), false) { AutoFlush = true };
            Line($"Two players, {what}: game {Application.version}, mod {Plugin.Version}");
            Plugin.SelfTestRun.Value = false;
            Application.logMessageReceived += Heard;
            var harmony = new Harmony(Plugin.Guid + ".selftest");
            foreach (var patch in new[] { typeof(TestPilot.PlayerPatch), typeof(TestPilot.EjectPatch), typeof(TestPilot.OwnHitPatch) }) harmony.PatchAll(patch);
        }

        private void Close()
        {
            if (_errors > 0) Fail($"{_errors} errors in the game's log, the first: {_error}");
            Verdict();
            Finish();
        }

        private static string Said(Flight f) => string.Join("; ", f.Out.OrderBy(d => d.Number).Select(d => $"{d.Number} {d.Name} {d.Standing}/{d.Now}{(d.After != null ? " " + Hammerheads.Called(d.After) : "")} {d.Arms} {d.Fuel * 100f:0}%"));

        // ---------- the host ----------

        private IEnumerator TwoHost()
        {
            bool server = GameManager.IsHeadless;
            Open(server ? "a dedicated server" : "the host");
            if (server)
            {
                var like = typeof(NuclearOption.DedicatedServer.DedicatedServerManager);
                AccessTools.PropertySetter(like, "Config").Invoke(NuclearOption.DedicatedServer.DedicatedServerManager.Instance, new object[] { NuclearOption.DedicatedServer.DedicatedServerConfig.CreateDefault() });
                AccessTools.PropertySetter(like, "IsRunning").Invoke(null, new object[] { true });
            }
            var key = MissionGroup.BuiltIn.GetMissions().Concat(MissionGroup.Default.GetMissions()).OrderBy(k => k.Name == "Free Flight - Heartland" ? 0 : k.Name.StartsWith("Free Flight") ? 1 : 2).First();
            if (!MissionSaveLoad.TryLoad(key, out var mission, out string error)) { Fail(error); Finish(); yield break; }
            MissionManager.SetMission(mission, checkIfSame: false);
            // (in this mode the game asks the host's own player for the password too)
            ((NuclearOption.Networking.Authentication.NetworkAuthenticatorNuclearOption)AccessTools.Field(typeof(NetworkManagerNuclearOption), "authenticator").GetValue(NetworkManagerNuclearOption.i)).SetClientPassword(Word);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.UDP, GameState.Multiplayer, mission.MapKey) { UdpPort = Port, Password = Word, MaxConnections = 2 });
            Player? me = null; bool up = false;
            for (float end = Time.unscaledTime + 120f; Time.unscaledTime < end; )
            {
                yield return new WaitForSecondsRealtime(3f);
                bool there = GameManager.GetLocalPlayer<Player>(out me);
                up = GameManager.gameState == GameState.Multiplayer && FactionRegistry.HQLookup.Count > 0 && NetworkSceneSingleton<Spawner>.i != null && (there || server);
                if (up) break;
                Line($"    not yet: {GameManager.gameState}, {FactionRegistry.HQLookup.Count} sides, spawner {NetworkSceneSingleton<Spawner>.i != null}, a player of my own {there}, mission running {MissionManager.IsRunning}");
                me = null;
            }
            if (!up) { Fail("no game to host"); Finish(); yield break; }
            var bases = FactionRegistry.airbaseLookup.Values.Where(a => a != null && a.CurrentHQ != null && !a.AttachedAirbase).ToList();
            var hq = (me != null ? me.HQ : null) ?? bases.Select(a => a.CurrentHQ).FirstOrDefault(h => h != null) ?? FactionRegistry.HQLookup.Values.First(h => h != null);
            // (what is new in 1.2: this one is for the other side, and stays that)
            var side = Fresh ? FactionRegistry.HQLookup.Values.First(h => h != null && h != hq) : hq;
            if (me != null && me.HQ != side) me.SetFaction(side, skipPreventJoin: true);
            if (!server) CloseJoinMenu(side);
            Peace(hq);
            Line($"Hosting \"{mission.Name}\", {GameManager.gameState}, a player of my own: {me != null}, a screen: {!server}");
            Player? other = null;
            if (Late && me != null) { yield return LateHost(me, hq, bases); yield break; }
            for (float end = Time.unscaledTime + 150f; other == null && Time.unscaledTime < end;) { yield return new WaitForSecondsRealtime(1f); other = FindObjectsByType<Player>(FindObjectsSortMode.None).FirstOrDefault(p => p != me); }
            if (other == null) { Fail("nobody joined"); Finish(); yield break; }
            yield return new WaitForSecondsRealtime(10f);
            other.SetFaction(hq, skipPreventJoin: true);
            yield return new WaitForSecondsRealtime(2f);
            Encyclopedia.Lookup.TryGetValue(Plugin.MercatorKey, out var unit);
            var def = (AircraftDefinition)unit;
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            var home = bases.FirstOrDefault(x => x.CurrentHQ == hq);
            if (Fresh) { yield return FreshHost(me, other, hq, def, sets, home); yield break; }
            if (Duo && me != null) { yield return DuoHost(me, other, hq, def, sets, home); yield break; }
            var loadout = Loadout(sets, full: true);
            for (int i = 0; i < sets.Length; i++) if (StealthPods.Is(sets[i])) loadout.mounts[i] = new Loadout.Mount(StealthPods.Mounts.First(m => m.jsonKey.StartsWith(sets[i].name.StartsWith("Left") ? Hammerheads.Guardian : Hammerheads.Hunter)));
            Aircraft? a = null;
            yield return Spawn(def, other, hq, home, loadout, x => a = x, new Vector3(0f, 1500f, 0f));
            if (a == null) { Fail("no Mercator for the other player"); Finish(); yield break; }
            var f = Flight.Make(a);
            var deck = a.GetComponent<Deck>();
            Line($"The other player has a Mercator: its own there: {a.remoteSim}, {deck.Bays.Count} places");
            IEnumerator Until(string what, System.Func<bool> so, float seconds)
            {
                float t0 = Time.time, next = 0f;
                while (!so() && Time.time - t0 < seconds && a != null && !a.disabled)
                {
                    if (Time.time - t0 >= next) { next += 20f; Line($"    waiting for {what}, {Time.time - t0:0} s: {a.speed:0} m/s, {a.radarAlt:0} m up; {Said(f)}{(deck.Coming.Count > 0 ? $" | {(deck.Steady ? "steady" : "NOT steady: " + deck.Unsteady)}, smoothed by {deck.Steadier.magnitude:0.0} m; " + string.Join(", ", deck.Coming.Select(c => c.Guided ? $"leg {c.Leg} off by {c.Off:0.00} m, arm {deck.LaneOf(c)?.For?.Arm.Now}" : $"{c.Distance:0} m away")) : "")}"); }
                    yield return new WaitForSeconds(0.25f);
                }
                Line($"  {what}: {(so() ? $"after {Time.time - t0:0} s" : "NOT")}; {Said(f)}");
                if (!so()) Fail(what + " didn't happen");
            }
            yield return Until("six launched by the other player", () => f.Out.Count == InAll, 90f);
            yield return Until("the order to escort", () => f.Out.Count > 0 && f.Out.All(d => d.Standing == Order.Escort), 60f);
            if (!Quick)
            {
                // six trucks close together; the other player picks one of them: that one, and no other
                var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
                var trucks = Trucks(a, foe, 6, out _);
                var harmony = new Harmony(Plugin.Guid + ".shots");
                foreach (var m in AccessTools.GetDeclaredMethods(typeof(Spawner)).Where(m => m.Name == nameof(Spawner.SpawnMissile))) harmony.Patch(m, postfix: new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(CountShot))));
                Shots.Clear();
                float seen = 0f; Unit? told = null; Order was = Order.Hunt;
                bool Hit() { if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var t in trucks) if (t != null && !t.disabled) hq.RpcUpdateTrackingInfo(t.persistentID); } if (told == null) { told = f.Out.SelectMany(d => d.Targets).FirstOrDefault(); if (told != null) was = f.Out.First(d => d.Targets.Count > 0).Standing; } return !ReferenceEquals(told, null) && (told == null || told.disabled); }
                yield return Until("the target the other player picked", Hit, 200f);
                int wrong = Shots.Count(s => !ReferenceEquals(s.at, told)), lost = trucks.Count(t => !ReferenceEquals(t, told) && (t == null || t.disabled));
                Line($"  {Shots.Count} missiles and bombs, {wrong} of them at others; others lost: {lost}");
                if (wrong > 0 || lost > 0 || trucks.Count < 4) Fail("drones went for something the other player didn't pick");
                yield return new WaitForSeconds(20f);
                Line($"  20 s later, told to {was} before: {Said(f)}");
                harmony.UnpatchSelf();
                foreach (var t in trucks) if (t != null) Destroy(t.gameObject);
            }
            if (!Quick) yield return Until("the Guardians beside it", () => f.Out.Where(d => d.Kind == Hammerheads.Guardian).All(d => d.Craft.pilots[0].currentState is EscortPilot p && p.Off < 200f), 90f);
            // missiles for its Guardians
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Encyclopedia.Lookup.TryGetValue("trainer", out var from);
            Aircraft Shooter() => NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, ((AircraftDefinition)from).unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + a.transform.forward * 26000f + Vector3.up * 2000f).ToGlobalPosition(), a.transform.rotation, a.transform.forward * 180f, null!, enemy, "Self-test shooter", 0.1f, 0.1f);         // (its Guardians have missiles too)
            var owner = Shooter();
            int through = 0;
            foreach (float bearing in Quick ? new float[0] : new[] { 20f, -60f, 100f, 180f })
            {
                var way = Quaternion.Euler(0f, bearing, 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
                var at = a.transform.position + way * 8000f + Vector3.up * 600f;
                enemy.RpcUpdateTrackingInfo(a.persistentID);
                if (owner == null || owner.disabled) owner = Shooter();
                var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup["AAM2"], at, Quaternion.LookRotation(a.transform.position - at, Vector3.up), (a.transform.position - at).normalized * 350f, a, owner);
                for (float t0 = Time.time, told = t0; Time.time - t0 < 25f && m != null && !m.disabled;)
                {
                    if (Time.time - told > 1f) { told = Time.time; enemy.RpcUpdateTrackingInfo(a.persistentID); }
                    if (Vector3.Distance(m.transform.position, a.transform.position) < 120f) { through++; Away(m); break; }
                    yield return new WaitForFixedUpdate();
                }
                yield return new WaitForSeconds(2f);
            }
            Line($"  4 missiles at it: {f.Shield.Stopped} shot down, {through} through");
            if (!Quick && (through > 0 || f.Shield.Stopped < 3)) Fail("the Guardians didn't protect the other player");
            if (owner != null) { foreach (var part in owner.partLookup) if (part != null) Destroy(part.gameObject); Destroy(owner.gameObject); }
            Deck.TestReload = 10f;
            yield return Until("the order to come home", () => f.Out.Count < InAll || f.Out.All(d => d.Homeward), 90f);
            float worst = 0f;
            yield return Until("all six back aboard", () => { foreach (var b in deck.Bays) if (b.Loading) worst = Mathf.Max(worst, b.Arm.LastMiss); return deck.Recovered == InAll; }, 300f);
            Line($"  the clamps took them at most {worst:0.00} m off, as drawn here");
            yield return Until("all six ready again", () => deck.Bays.All(b => b.Loaded || !b.Usable), 60f);
            if (Refits)
            {
                yield return new WaitForSeconds(3f);
                Line("SAME after the change: " + Same(a));
                yield return Until("six launched again", () => f.Out.Count == InAll, 90f);
                yield return new WaitForSeconds(6f);
                foreach (var d in f.Out.OrderBy(d => d.Number)) { Line($"  out again: {d.Number} {d.Name} with {Carries(d.Craft)}"); if (Carries(d.Craft) != Carries(d.Kind) || (Goals[d.Number - 1] != "" && d.Kind != Goals[d.Number - 1])) Fail($"{d.Number} isn't what it was told to become"); }
                Line("SAME out again: " + Same(a));
            }
            yield return new WaitForSecondsRealtime(12f);                       // (the other one looks at that too)
            Close();
        }

        // ---------- the one who joins ----------

        private IEnumerator TwoJoin()
        {
            Open("the one who joins");
            Player? me = null;
            for (int tries = 1; tries <= 12 && me == null; tries++)
            {
                var net = NetworkManagerNuclearOption.i;
                if (!net.Client.Active) net.StartClient(new ConnectOptions(SocketType.UDP, "127.0.0.1", Port) { Password = Word });
                for (float end = Time.unscaledTime + (net.Client.Active ? 14f : 5f); Time.unscaledTime < end && me == null;) { yield return new WaitForSecondsRealtime(1f); if (net.Client.IsConnected) end = Time.unscaledTime + 60f; GameManager.GetLocalPlayer<Player>(out me); }
                if (me == null) yield return new WaitForSecondsRealtime(3f);
            }
            if (me == null) { Fail("couldn't join"); Finish(); yield break; }
            Line($"Joined: {GameManager.gameState}, a server here too: {Deck.Server}");
            if (Late) { yield return LateJoin(); yield break; }
            Aircraft? a = null;
            for (float end = Time.unscaledTime + 120f; Time.unscaledTime < end; ) { yield return new WaitForSecondsRealtime(0.5f); if (GameManager.GetLocalAircraft(out a) && a.weaponStations != null && a.weaponStations.Count > 0) break; }
            if (a == null) { Fail("no aircraft of my own"); Finish(); yield break; }
            var hq = a.NetworkHQ;
            CloseJoinMenu(hq);
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return new WaitForSeconds(8f);
            var deck = a.GetComponent<Deck>();
            Line($"My {a.definition.unitName}: flown here: {a.LocalSim}, {a.speed:0} m/s, {a.radarAlt:0} m up; {(deck == null ? "NO deck" : $"{deck.Bays.Count} places, {Stock(deck)}")}; {Ammo(a)}");
            if (deck == null || deck.Bays.Count != InAll) { Fail("the Mercator isn't fitted here"); Finish(); yield break; }
            if (Fresh) { yield return FreshJoin(a, deck); yield break; }
            if (Duo) { yield return DuoJoin(a, deck); yield break; }
            int pods = deck.Bays.Count(b => b.Pod != null && b.Pod.Pod.gameObject.activeSelf);
            // painted on before they go, and the same on the host's machine
            var painted = deck.Bays.Select(b => (number: b.Planned, kind: b.Kind)).ToList();
            Line($"  painted on those aboard: {string.Join("; ", deck.Bays.Select(b => $"{b.Id} {Markings.On(b.Unit)}"))}");
            if (deck.Bays.Any(b => !Markings.On(b.Unit).StartsWith($"{b.Planned} {Hammerheads.ShortName(b.Kind)}, 8")) || painted.Select(p => p.number).Distinct().Count() != InAll) Fail("those aboard aren't marked here");
            var drones = new List<Aircraft>();
            // the first one out, as it is drawn here beside its pod: right, up, ahead, ten times a second
            var falls = new List<string>(); Aircraft? falling = null; float fell = 0f; var there = new HashSet<Unit>(UnitRegistry.allUnits);
            var blank = new Dictionary<Aircraft, float>();
            void Fall()
            {
                foreach (var x in UnitRegistry.allAircraft) if (x != null && !there.Contains(x) && x.definition.jsonKey == Plugin.DroneKey) { blank.TryGetValue(x, out float t); blank[x] = t + (Markings.On(x) == "" ? Time.deltaTime : 0f); }
                if (falling == null) { falling = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !there.Contains(x) && x.definition.jsonKey == Plugin.DroneKey); }
                if (falling == null || falls.Count >= 45 || Time.time < fell) return;
                fell = Time.time + 0.1f;
                var r = a!.transform.InverseTransformPoint(falling.transform.position);
                falls.Add($"{r.x:0.0},{r.y:0.0},{r.z:0.0}");
            }
            Application.onBeforeRender += Fall;
            if (!Refits) yield return Out(a, drones);
            else
            {
                // this time all at once, from the wheel
                string on = "", list = "";
                yield return WheelLaunch(s => on = s);
                for (float end = Time.time + 45f; Time.time < end && (Flight.Of(a)?.Out.Count ?? 0) < InAll;) { if (list == "" && StatusPanel.Shown.Contains("TO BE LAUNCHED")) list = StatusPanel.Shown; yield return new WaitForSeconds(0.2f); }
                yield return new WaitForSeconds(2f);
                drones.AddRange(UnitRegistry.allAircraft.Where(x => x != null && !there.Contains(x) && x.definition.jsonKey == Plugin.DroneKey));
                Line($"  \"{on}\" on the wheel: {drones.Count} came out; the list meanwhile:\n{list}");
                if (!on.Contains("6 ready") || list == "") Fail("\"Launch all\" isn't right for the one who joined");
            }
            Application.onBeforeRender -= Fall;
            Line($"  the first one launched, right, up and ahead of the Mercator as drawn here, ten times a second: {string.Join(" ", falls)}");
            Line($"  seconds without marks, just out: {string.Join(" ", blank.Values.Select(b => $"{b:0.00}"))}");
            if (blank.Count < InAll || blank.Values.Any(b => b > 0.1f)) Fail("just launched, the drones have no marks here for a while");
            yield return new WaitForSeconds(5f);
            var f = Flight.Of(a);
            if (f == null) { Fail("no list of drones here"); Finish(); yield break; }
            Line($"  {drones.Count} launched, {f.Out.Count} on my list: {Said(f)}; pods {pods}");
            Line("The list on my screen:\n" + StatusPanel.Shown);
            yield return Screen("two list");
            Line($"  painted on them: {string.Join("; ", f.Out.Select(d => Markings.On(d.Craft)))}");
            if (f.Out.Any(d => !Markings.On(d.Craft).StartsWith($"{d.Number} {d.Name}, 8"))) Fail("the drones aren't marked as on the list here");
            if (painted.Any(p => !f.Out.Any(d => d.Number == p.number && d.Kind == p.kind))) Fail("the drones have other numbers than those painted on before");
            if (drones.Count != InAll || f.Out.Count != InAll) Fail($"{drones.Count} drones launched, {f.Out.Count} on the list");
            if (f.Out.Count(d => d.Kind == Hammerheads.Guardian) != 2 || f.Out.Count(d => d.Kind == Hammerheads.Hunter) != 2) Fail("the list has their classes wrong");
            // through the wheel, as a player does it
            Wheel.TestHold = true;
            yield return new WaitForSecondsRealtime(0.5f);
            Wheel.TestPoint = new Vector2(0.9f, 0.5f);
            yield return new WaitForSecondsRealtime(0.4f);
            string text = Wheel.Text;
            Wheel.TestHold = false;
            yield return new WaitForSecondsRealtime(0.3f);
            Wheel.TestPoint = null;
            yield return new WaitForSeconds(3f);
            Line($"  \"{text}\" on the wheel, three seconds later: {Said(f)}");
            if (f.Out.Any(d => d.Standing != Order.Escort)) Fail("the order to escort didn't arrive");
            if (!Quick)
            {
                // one of the trucks the host puts there, and "attack" on the wheel
                Unit? truck = null;
                for (float end = Time.time + 60f; truck == null && Time.time < end;) { yield return new WaitForSeconds(0.5f); truck = UnitRegistry.allUnits.OfType<GroundVehicle>().Where(v => v != null && !v.disabled && v.NetworkHQ != null && v.NetworkHQ != hq && hq.IsTargetBeingTracked(v) && Vector3.Distance(v.transform.position, a.transform.position) < 14000f).OrderBy(v => Vector3.Distance(v.transform.position, a.transform.position)).FirstOrDefault(); }
                if (truck == null) Fail("no truck to be seen here");
                else
                {
                    a.weaponManager.ClearTargetList();
                    a.weaponManager.AddTargetList(truck);
                    Wheel.TestHold = true; yield return new WaitForSecondsRealtime(0.3f); Wheel.TestPoint = new Vector2(0f, 0.9f); yield return new WaitForSecondsRealtime(0.4f);
                    string attack = Wheel.Text; Wheel.TestHold = false; yield return new WaitForSecondsRealtime(0.2f); Wheel.TestPoint = null;
                    yield return new WaitForSeconds(3f);
                    Line($"  \"{attack}\" on the wheel, three seconds later: {Said(f)}");
                    for (float end = Time.time + 200f; truck != null && !truck.disabled && Time.time < end;) yield return new WaitForSeconds(0.5f);
                    Line($"  the target is {(truck == null || truck.disabled ? "gone" : "STILL THERE")}");
                }
            }
            // the lasers, seen from here
            float beams = 0f, out_ = 0f; bool shown = false;
            for (float t0 = Time.time; Time.time - t0 < (Quick ? 1f : 190f);)
            {
                var lasers = f.Out.SelectMany(d => d.Lasers).Where(l => l != null).ToList();
                if (lasers.Count > 0 && lasers.All(l => l.Out >= 1f)) out_ += Time.deltaTime;
                var by = lasers.FirstOrDefault(l => l.Firing);
                if (by != null)
                {
                    beams += Time.deltaTime;
                    if (!shown && by.Laser.GetTarget() is Unit u) { shown = true; var c = by.Craft.transform; var aim = (u.transform.position - c.position).normalized; yield return Snap("two laser", c.position - aim * 14f + Vector3.Cross(Vector3.up, aim).normalized * 7f + Vector3.up * 3f, c.position + aim * 30f, 55f); }
                }
                // (the host's four missiles are over when none has been burnt for a while)
                if (beams > 0f && by == null && Time.time - t0 > 60f && UnitRegistry.allUnits.All(x => !(x is Missile m) || m.disabled || !m.targetID.Equals(a.persistentID))) { yield return new WaitForSeconds(4f); if (UnitRegistry.allUnits.All(x => !(x is Missile m) || m.disabled || !m.targetID.Equals(a.persistentID))) break; }
                yield return null;
            }
            Line($"  the Guardians' turrets out for {out_:0} s, beams seen for {beams:0.0} s");
            if (!Quick && out_ < 10f) Fail("the turrets aren't seen here");
            if (!Quick && beams < 0.5f) Fail("the beams aren't seen here");
            // what the host tells this player, and what is lost of the drones that are only taken aboard: nothing
            var heard = new List<string>(); var fallen = new HashSet<int>();
            void Hears(System.Text.StringBuilder s) { foreach (string l in s.ToString().Split('\n')) if (l != "" && !heard.Contains(l)) heard.Add(l); }
            AircraftActionsReport.onTextChanged += Hears;
            if (!Refits) Line("  " + f.Give(Order.Home));
            else for (int n = 1; n <= InAll; n++) { PickOne(f, n); Line("  " + f.Give(Order.Home, Goals[n - 1])); yield return new WaitForSeconds(0.3f); }
            float arms = 0f, masts = 0f, worst = 0f, sample = 0f; int held = 0, shots = 0;
            var samples = new List<string>();
            // how the first drone under an arm is drawn here, along the way: four times a second
            void Sample()
            {
                if (Time.time < sample || samples.Count >= 80 || deck == null || !(deck.Bays.FirstOrDefault(b => b.Arm.Now == RecoveryArm.Phase.Down && b.Coming != null && Vector3.Distance(b.Coming.transform.position, b.Arm.transform.position) < 40f) is Deck.Bay under)) return;
                sample = Time.time + 0.25f;
                under.Arm.CatchPoint(out var hook, out _);
                samples.Add($"{a!.transform.InverseTransformVector(under.Coming!.transform.position - hook).z:0.0}");
            }
            Application.onBeforeRender += Sample;
            for (float t0 = Time.time, next = 0f; Time.time - t0 < 320f && (f.Out.Count > 0 || Time.time - t0 < 10f);)
            {
                if (deck.Bays.Any(b => b.Arm.Out)) arms += Time.deltaTime;
                foreach (var o in f.Fallen) fallen.Add(o.number);
                if (f.Out.Any(d => d.Craft != null && d.Craft.GetComponentInChildren<GrabPoint>(true) is GrabPoint g && g.Up > 0.9f)) masts += Time.deltaTime;
                held = Mathf.Max(held, deck.Bays.Count(b => b.Loading) + deck.Hold.Count);
                foreach (var b in deck.Bays) if (b.Loading) worst = Mathf.Max(worst, b.Arm.LastMiss);
                // the clamp shutting, and the hoist, as they look from here
                if (shots < 2 && deck.Bays.FirstOrDefault(b => b.Pod != null && (shots == 0 ? b.Arm.Now == RecoveryArm.Phase.Closing && b.Arm.Open < 0.6f : b.Arm.Now == RecoveryArm.Phase.Carrying)) is Deck.Bay near)
                {
                    shots++;
                    var c = near.Arm.ClampAt; float o = Mathf.Sign(a.transform.InverseTransformPoint(c).x);
                    yield return Snap(shots == 1 ? "two clamp" : "two carried", c + a.transform.right * (o * 12f) - a.transform.up * 1.5f + a.transform.forward * 9f, c, 55f);
                }
                if (Time.time - t0 >= next) { next += 30f; Line($"    {Time.time - t0:0} s: {Said(f)}; {deck.Bays.Count(b => b.Loading)} being rearmed, {deck.Bays.Count(b => b.Loaded)} ready"); }
                yield return null;
            }
            yield return new WaitForSeconds(14f);
            Application.onBeforeRender -= Sample;
            AircraftActionsReport.onTextChanged -= Hears;
            Line($"  said here: {string.Join(" / ", heard)}; shown as lost: {string.Join(", ", fallen)}");
            if (!heard.Any(h => h.Contains("returning"))) Fail("the host's messages don't reach this player");
            if (fallen.Count > 0 || heard.Any(h => h.Contains(" lost"))) Fail("a drone taken aboard counts as lost here");
            foreach (var h in heard.GroupBy(h => h.Split('(')[0]).Where(g => g.Count() > 1)) Line($"  said twice, a little differently: {string.Join(" / ", h)}");
            Line($"  a drone under its arm, metres ahead of its place as drawn here, four times a second: {string.Join(" ", samples)}");
            Line($"  home: arms out for {arms:0} s, masts up for {masts:0} s, up to {held} being rearmed, taken at most {worst:0.00} m off as drawn here; now {deck.Bays.Count(b => b.Loaded)} of {InAll} ready, {f.Out.Count} still out; {Stock(deck)}; {Ammo(a)}");
            Line("The list on my screen:\n" + StatusPanel.Shown);
            if (arms < 5f || masts < 5f) Fail("the arms or the masts aren't seen here");
            if (deck.Bays.Count(b => b.Loaded) != InAll || f.Out.Count > 0) Fail("not all are back and ready here");
            if (Refits)
            {
                Line("SAME after the change: " + Same(a));
                foreach (var b in deck.Bays) if (b.Number > 0 && Goals[b.Number - 1] != "" && b.Kind != Goals[b.Number - 1]) Fail($"{b.Number} is a {Hammerheads.ShortName(b.Kind)} here");
                yield return new WaitForSeconds(6f);                            // (the host looks at them a moment later: not before that)
                drones.Clear();
                yield return Out(a, drones);
                yield return new WaitForSeconds(6f);
                Line($"  {drones.Count} out again: {Said(f)}");
                foreach (var d in f.Out) if (Goals[d.Number - 1] != "" && d.Kind != Goals[d.Number - 1]) Fail($"{d.Number} went out as a {d.Name}");
                if (f.Out.Count != InAll) Fail($"{f.Out.Count} went out again");
                Line("SAME out again: " + Same(a));
                yield return Screen("two refit list");
            }
            Close();
        }
    }
}

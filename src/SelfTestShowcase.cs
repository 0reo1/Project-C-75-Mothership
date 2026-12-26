// The self-test's part "showcase": the mod's own mission, started from the game's list as a player does, looked over, and played to its
// end: everything stands where it should, the hints come, and the drones the player starts with can win it.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static readonly List<string> Told = new List<string>();

        [HarmonyPatch(typeof(MissionMessages), nameof(MissionMessages.ShowMessage), typeof(string), typeof(bool), typeof(FactionHQ), typeof(bool))]
        private static class ToldPatch { private static void Prefix(string message) => Told.Add($"{Time.timeSinceLevelLoad:0} s: {message}"); }

        /// <summary>From the game's list of missions; null if it isn't there.</summary>
        private static Mission? Own(out string says)
        {
            var key = MissionGroup.BuiltIn.GetMissions().Where(k => k.Name == Showcase.Name).ToList();
            if (key.Count != 1) { says = $"the mission is in the game's list {key.Count} times"; return null; }
            var picture = MissionGroup.BuiltIn.GetPreview(key[0].Key, default);
            string pic = picture.Status == Cysharp.Threading.Tasks.UniTaskStatus.Succeeded && picture.GetAwaiter().GetResult() is Sprite s && s != null ? $"its picture {s.texture.width}x{s.texture.height}" : "no picture";
            if (!MissionSaveLoad.TryLoad(key[0], out var mission, out string error)) { says = "the mission can't be loaded: " + error; return null; }
            says = $"in the game's list with {pic}; \"{mission.missionSettings.description}\"";
            return mission;
        }

        private static string _ownSays = "";

        private IEnumerator<object?> ShowcaseTest(AircraftDefinition def)
        {
            Line($"The mod's mission: {_ownSays}");
            if (MissionManager.CurrentMission?.Name != Showcase.Name) { Fail("the mod's mission doesn't start: " + _ownSays); yield break; }
            if (!_ownSays.Contains("its picture")) Fail("the mission has no picture in the list");
            new Harmony(Plugin.Guid + ".selftest").CreateClassProcessor(typeof(ToldPatch)).Patch();
            for (float t0 = Time.unscaledTime; Time.unscaledTime - t0 < 20f && (_player == null || _player.Aircraft == null);) yield return null;
            var a = _player != null ? _player.Aircraft : null;
            if (a == null) { Fail("the player isn't put into the Mercator"); yield break; }
            Hold(a);
            var mine = TestPilot.Take(a);
            (mine.Speed, mine.Bank, mine.Level) = (185f, 0f, 3000f);
            yield return new WaitForSeconds(2f);
            var deck = a.GetComponent<Deck>(); var f = Flight.Of(a)!;
            Line($"  the player: {a.definition.unitName} of {a.NetworkHQ?.faction?.factionName}, {a.radarAlt:0} m over the ground at {a.speed:0} m/s; aboard: {deck.Groups}; reloads {deck.Supplies}; weapons: {string.Join(", ", a.weaponStations.Where(s => s.WeaponInfo != null).Select(s => s.WeaponInfo.weaponName + " x" + s.Ammo))}");
            if (a.definition != def || deck.Bays.Count(b => b.Loaded) != InAll || a.radarAlt < 1000f) Fail("the player doesn't start in the air with six drones aboard");
            var units = FindObjectsByType<Unit>(FindObjectsSortMode.None).Where(u => u != null && u != a && u.NetworkHQ != null && !(u is Building) && !(u is Missile)).ToList();
            foreach (var g in units.GroupBy(u => u.NetworkHQ.faction.factionName)) Line($"  {g.Key}: {string.Join(", ", g.GroupBy(u => u.definition != null ? u.definition.unitName : u.name).Select(k => $"{k.Count()} {k.Key}"))}");
            foreach (var u in units.Where(u => u is GroundVehicle)) if (Physics.Raycast(u.transform.position + Vector3.up * 30f, Vector3.down, out var under, 200f, (int)PhysicsLayers.StaticsMask) && (Mathf.Abs(under.distance - 30f) > 4f || Vector3.Angle(u.transform.up, Vector3.up) > 30f)) Fail($"{u.unitName} stands {under.distance - 30f:0.0} m over the ground, {Vector3.Angle(u.transform.up, Vector3.up):0} degrees askew");
            foreach (var u in units.Where(u => u is Ship)) if (Mathf.Abs(u.transform.position.y - Datum.LocalSeaY) > 8f || Vector3.Angle(u.transform.up, Vector3.up) > 15f) Fail($"{u.unitName} doesn't float");
            var all = MissionManager.Objectives.AllObjectives;
            Line($"  objectives: {string.Join("; ", all.Select(o => $"{o.SavedObjective.UniqueName} {o.Status}"))}");
            yield return Screen("mission begins");
            // the player: out with them all, then a wide circle south of it all
            string how = Plugin.SelfTestParts.Value;
            if (!how.Contains("nolaunch")) foreach (var b in deck.Bays) b.Duty = new Deck.Duty { Standing = b.Kind == Hammerheads.Guardian ? Order.Escort : Order.Hunt };
            bool Spent(Drone d) => d.Craft == null || d.Craft.weaponStations.All(s => s.Ammo <= 0);
            float began = Time.time, next = 0f; bool over = false; int least = InAll; var state = new Dictionary<string, ObjectiveStatus>(); int told = 0;
            bool map = false; float orders = 60f; var sent = new Dictionary<Aircraft, string>(); var since = new Dictionary<Aircraft, float>(); var track = new Dictionary<Aircraft, float>();
            TestPilot.BreakPatch.Seen.Clear(); TestPilot.Blasts.Clear(); int broke = 0, blasts = 0;
            Time.timeScale = how.Contains("realtime") ? 1f : 3f;
            if (how.Contains("slowpc")) { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 15; }
            while (Time.time - began < (how.Contains("short") ? 45f : 1500f) && !over)
            {
                if (a == null || a.disabled) { Fail("the mothership was shot down, flying level south of the enemy"); break; }
                // as a player would: a circle south of it all, and the drones sent where something is left
                var from = a.GlobalPosition() - new GlobalPosition(8000f, 0f, -16500f); from.y = 0f;
                var way = Quaternion.Euler(0f, from.magnitude > 9000f ? 75f : 45f, 0f) * from.normalized * 7000f - from; var v = a.rb.linearVelocity; v.y = 0f;
                mine.Bank = Mathf.Clamp(Vector3.SignedAngle(v, way, Vector3.up) * 0.7f, -17f, 17f);
                if (!how.Contains("short") && Time.time - began > orders)
                {
                    orders = Time.time - began + 15f;
                    var spots = new[] { ("Stop the column", new GlobalPosition(14000f, 2500f, -1900f)), ("Sink the boats", new GlobalPosition(-1000f, 2500f, 600f)), ("Silence the air defence", new GlobalPosition(20000f, 3000f, 13000f)) };
                    var left = spots.Where(s => all.Any(o => o.SavedObjective.UniqueName == s.Item1 && o.Status != ObjectiveStatus.Complete)).ToList();
                    // the air defence is for Radar Hunters: home with them all, and out again as those
                    if (left.Count == 1 && left[0].Item1 == "Silence the air defence")
                    {
                        foreach (var d in f.Out.Where(d => d.Kind != Hammerheads.Guardian && d.Kind != Hammerheads.Hunter && d.Kind != Hammerheads.Scout && !(d.Homeward && d.Next == Hammerheads.Hunter)).ToList()) { f.Do(d, Order.Home, new List<Unit>(), a.GlobalPosition(), Hammerheads.Hunter); Line($"  {Time.time - began:0} s: {d.Number} {d.Name} called home to be a Radar Hunter"); }
                        foreach (var b in deck.Bays.Where(b => b.Loaded && b.Kind == Hammerheads.Hunter)) b.Duty = new Deck.Duty { Standing = Order.Escort };
                        // (two or more together, as the mission says; and the Scout, to see what is there)
                        bool pair = f.Out.Count(d => d.Kind == Hammerheads.Hunter && !d.Homeward && !Spent(d)) >= 2;
                        foreach (var d in f.Out.Where(d => (d.Kind == Hammerheads.Hunter && pair || d.Kind == Hammerheads.Scout) && !d.Homeward && Time.timeSinceLevelLoad - d.LaunchedAt > 6f && !(sent.TryGetValue(d.Craft, out var last) && last == left[0].Item1)).ToList())
                        {
                            sent[d.Craft] = left[0].Item1;
                            f.Do(d, Order.Hunt, new List<Unit>(), left[0].Item2, again: true, area: true);
                            Line($"  {Time.time - began:0} s: {d.Number} {d.Name} sent there: {left[0].Item1}");
                        }
                    }
                    else if (left.Count > 0) foreach (var d in f.Out.Where(d => d.Kind != Hammerheads.Guardian && !d.Homeward && Time.timeSinceLevelLoad - d.LaunchedAt > 6f).ToList())
                    {
                        var (what, spot) = d.Kind == Hammerheads.Ships && left.Any(l => l.Item1 == "Sink the boats") ? left.First(l => l.Item1 == "Sink the boats") : left[0];
                        if (sent.TryGetValue(d.Craft, out var last) && last == what) continue;
                        sent[d.Craft] = what;
                        f.Do(d, Order.Hunt, new List<Unit>(), spot, again: true, area: true);
                        Line($"  {Time.time - began:0} s: {d.Number} {d.Name} sent there: {what}");
                    }
                }
                foreach (var o in all)
                    if (!state.TryGetValue(o.SavedObjective.UniqueName, out var was) || was != o.Status) { state[o.SavedObjective.UniqueName] = o.Status; if (o.Status == ObjectiveStatus.Complete) Line($"  {Time.time - began:0} s: \"{o.SavedObjective.UniqueName}\" done"); }
                for (; told < Told.Count; told++) Line("  told: " + Told[told]);
                foreach (var d in f.Out)
                {
                    if (!how.Contains("short") || d.Craft == null) continue;
                    if (!since.TryGetValue(d.Craft, out float born)) { since[d.Craft] = born = Time.time; track[d.Craft] = 0f; Line($"  {Time.time:0.00} s: #{d.Craft.persistentID} {d.Name} out"); }
                    if (Time.time - born > 14f || Time.time < track[d.Craft]) continue;
                    track[d.Craft] = Time.time + 0.4f;
                    var rel = a.transform.InverseTransformPoint(d.Craft.transform.position);
                    Line($"      #{d.Craft.persistentID} +{Time.time - born:0.0} s: {rel.x:0.0} right {rel.y:0.0} up {rel.z:0.0} ahead, {d.Craft.speed - a.speed:0.0} m/s faster, bank {Bank(d.Craft):0}, nose {-Mathf.DeltaAngle(0f, d.Craft.transform.eulerAngles.x):0.0}, climbing {d.Craft.rb.linearVelocity.y:0.0}, stick {d.Craft.GetInputs().pitch:0.00} {d.Craft.GetInputs().roll:0.00}, throttle {d.Craft.GetInputs().throttle:0.0}, gear {d.Craft.gearState}, {(d.Craft.simplePhysics ? "simple" : "full")}, {(Departure.Turn(d.Craft, out _, out _) ? "led" : "free")}, {d.Craft.pilots[0]?.currentState?.GetType().Name}; the Mercator {a.gForce:0.0} g, bank {Bank(a):0}, climbing {a.rb.linearVelocity.y:0.0}, pitch {-Mathf.DeltaAngle(0f, a.transform.eulerAngles.x):0.0}");
                }
                for (; broke < TestPilot.BreakPatch.Seen.Count; broke++) if (TestPilot.BreakPatch.Seen[broke].unit == a)
                    {
                        Line("  broke: " + TestPilot.BreakPatch.Seen[broke].what);
                        Line($"    the Mercator then: {a.speed:0} m/s, bank {Bank(a):0}, {a.gForce:0.0} g, {1f / Mathf.Max(Time.unscaledDeltaTime, 0.001f):0} pictures a second; gone: {string.Join(", ", a.partLookup.Where(p => p == null || p.IsDetached()).Select(p => p == null ? "?" : p.name))}; touched: {string.Join("; ", TestPilot.Contacts.OrderByDescending(c => c.Value.first).Take(8).Select(c => $"{c.Key} x{c.Value.n} from {c.Value.first:0.0} s"))}; out: {List(f)}");
                    }
                for (; blasts < TestPilot.Blasts.Count; blasts++) Line("  blast: " + TestPilot.Blasts[blasts]);
                if (!map && Time.time - began > 100f) { map = true; Time.timeScale = 1f; SceneSingleton<DynamicMap>.i.Maximize(); yield return new WaitForSecondsRealtime(1f); yield return Screen("mission map"); SceneSingleton<DynamicMap>.i.Minimize(); Time.timeScale = 3f; }
                over = all.Any(o => o.SavedObjective.UniqueName == "Everything" && o.Status == ObjectiveStatus.Complete);
                if (Time.time - began > next) { next += 60f; Line($"    {Time.time - began:0} s: score {f.Score}, recovered {deck.Recovered}, reloads {deck.Supplies}, damage {a.partDamageTracker.GetDetachedRatio():P0}; {List(f)}");
                    Line($"      {Agreed(f)}; {string.Join("; ", f.Out.Where(d => d.Area && d.Craft != null).Select(d => $"{d.Number} {FastMath.Distance(d.Craft.GlobalPosition(), d.Point) / 1000f:0.0} km from there"))}; known of the enemy: {string.Join(", ", units.Where(u => u != null && !u.disabled && u.NetworkHQ != a.NetworkHQ).Select(u => $"{u.definition?.code ?? u.unitName} {(a.NetworkHQ!.IsTargetBeingTracked(u) ? "seen" : a.NetworkHQ.TryGetKnownPosition(u, out _) ? "remembered" : "no")}"))}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            if (how.Contains("short")) { Line($"  after {Time.time - began:0} s: damage {a!.partDamageTracker.GetDetachedRatio():P0}"); yield break; }
            for (; told < Told.Count; told++) Line("  told: " + Told[told]);
            Line($"  after {Time.time - began:0} s: {(over ? "won" : "NOT won")}; score {f.Score}, recovered {deck.Recovered}, reloads left {deck.Supplies}; left: {string.Join(", ", units.Where(u => u != null && !u.disabled && u.NetworkHQ != a!.NetworkHQ).Select(u => u.unitName))}");
            if (!over) Fail("the drones can't win the mission within 25 minutes");
            if (Told.Count < 11) Fail($"only {Told.Count} of the mission's messages came");
            yield return new WaitForSeconds(3f);
            yield return Screen("mission over");
        }
    }
}

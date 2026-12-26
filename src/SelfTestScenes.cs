// The scenes of the film about 1.2, shot in one of the game's own missions, "Cold Front" on the Inverno map ("mission cold front, film, takes, scene open" and so on; "draft"
// for a quick look, "ear" for the sound). The war there is the game's; the targets are the mission's own units, where it has them: a tank battalion, a base with ballistic
// missiles, a corvette, the air defences between them. The Mercators are put into the air near them, and nobody can shoot those down while the camera runs. What flies, flies as
// it does when it is played. The camera is held by somebody, or bolted to an aircraft (Hands, SelfTestFilm.cs). tools/film.py cuts it together.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static bool Scene(string name) => Plugin.SelfTestParts.Value.Split(',').Any(p => p.Trim() == "scene " + name);

        private IEnumerator Scenes(AircraftDefinition def, FactionHQ hq)
        {
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets;
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            // (the war has begun when the first picture is taken)
            Time.timeScale = 4f;
            yield return new WaitForSeconds(20f);
            Time.timeScale = 1f;
            // ("hour 17.4, cloudy 0.32, deck 1500": in that light, all of them)
            if (Plugin.SelfTestParts.Value.Contains("hour ")) { Sky(Said("hour ", 17.3f), Said("cloudy ", 0.32f), Said("deck ", 1500f)); yield return new WaitForSeconds(1f); }
            // ("peace": nobody of theirs is about, and nothing of theirs flies: a bang of flak in a quiet picture belongs to another film)
            if (Plugin.SelfTestParts.Value.Contains("peace")) { Peace(hq); StartCoroutine(Ceasefire(foe)); }
            if (Plugin.SelfTestParts.Value.Contains("story ")) yield return Stories(def, hq);
            if (Scene("clips")) yield return Clips();
            if (Scene("survey")) Line("  their vehicles: " + string.Join("; ", UnitRegistry.allUnits.OfType<GroundVehicle>().Where(u => u != null && !u.disabled && u.NetworkHQ == foe).Select(u => $"{u.definition.jsonKey} {u.GlobalPosition().x / 1000f:0.00} {u.GlobalPosition().z / 1000f:0.00} {u.speed:0}")));
            if (Scene("open") || Scene("under") || Scene("salvo")) yield return Leaving(def, hq, sets);
            if (Scene("parade")) yield return Parade(def, hq, sets);
            if (Scene("scout")) yield return Scouts(def, hq, foe, sets);
            if (Scene("hive") || Scene("unfold") || Scene("nose") || Scene("force") || Scene("force road") || Scene("force low")) yield return Hives(def, hq, foe, sets);
            if (Scene("column")) yield return Column(def, hq, foe, sets);
            if (Scene("swarm") || Scene("swarm road")) yield return Swarms(def, hq, foe, sets);
            if (Scene("decoy")) yield return Decoys(def, hq, foe, sets);
            if (Scene("ship") || Scene("shipfar") || Scene("shipin")) yield return AtTheShip(def, hq, foe, sets);
            if (Scene("duel")) yield return Duel(def, hq, foe, sets);
            if (Scene("home") || Scene("homefar")) yield return Homing(def, hq, sets);
            if (Scene("map") || Scene("rearm")) yield return Displays(def, hq, foe, sets);
        }

        // ---------- where things are ----------

        /// <summary>A place on the map: kilometres to the east and to the north of its middle, metres above the sea.</summary>
        private static GlobalPosition Km(float x, float z, float up) => new GlobalPosition(x * 1000f, up, z * 1000f);
        private static Vector3 Flatly(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }
        private static List<Unit> Around(FactionHQ whose, float x, float z, float km, Func<Unit, bool>? only = null) =>
            UnitRegistry.allUnits.Where(u => u != null && !u.disabled && u.NetworkHQ == whose && !(u is Missile) && !(u is Aircraft) && Flight.Across(u.GlobalPosition(), Km(x, z, 0f)) < km * 1000f && (only == null || only(u))).ToList();
        private static void See(FactionHQ hq, IEnumerable<Unit> units) { foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }

        /// <summary>That high over the ground at least.</summary>
        private static Vector3 Over(Vector3 at, float least) { if (Physics.Raycast(at + Vector3.up * 3000f, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) at.y = Mathf.Max(at.y, hit.point.y + least); return at; }

        private static Vector3 Ground(Vector3 at) => Physics.Raycast(at + Vector3.up * 3000f, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) ? hit.point : at;

        /// <summary>Follows something gently, the same however often it is asked (a draft is drawn once for a picture, the film twenty times). "slow": in so many seconds it is nearly there.</summary>
        private sealed class Soft
        {
            private readonly float _slow; private float _t; private Vector3 _is; private bool _on;
            internal Soft(float slow) => _slow = slow;
            private float Step() { float dt = Time.time - _t; _t = Time.time; bool first = !_on; _on = true; return first ? 1f : 1f - Mathf.Exp(-Mathf.Max(dt, 0f) / _slow); }
            internal Vector3 Way(Vector3 to) { float k = Step(); return _is = k >= 1f ? to : Vector3.Slerp(_is, to, k); }
            internal Vector3 At(Vector3 to) { float k = Step(); return _is = k >= 1f ? to : Vector3.Lerp(_is, to, k); }
            /// <summary>The same for what flies: along with it, as fast as that.</summary>
            internal Vector3 At(Vector3 to, Vector3 fast) { if (_on) _is += fast * Mathf.Max(Time.time - _t, 0f); return At(to); }
        }

        /// <summary>Six of them: four in the pods, two in the rear drop bays.</summary>
        private static Loadout Six(HardpointSet[] sets, string pods, string bays) =>
            new Loadout(sets.Select(s => new Loadout.Mount(StealthPods.Is(s) ? StealthPods.Mounts.First(m => m.jsonKey == pods + StealthPods.KeySuffix) : s.name == "Rear Drop Bays" ? Mount(bays)! : null!)).ToList());

        /// <summary>
        /// The mission's own reinforcements for that place, now instead of later: an armoured column with its air defences. "rows": as many of those, side by side. "guarded": with those.
        /// </summary>
        private List<Unit> Reinforce(FactionHQ foe, float x, float z, float km, int rows, float apart = 36f, bool halt = false, bool guarded = true)
        {
            var saved = MissionManager.CurrentMission!.vehicles.Where(v => v.faction == foe.faction.factionName && Flight.Across(v.globalPosition, Km(x, z, 0f)) < km * 1000f).ToList();
            var here = UnitRegistry.allUnits.Where(u => u != null && !u.disabled && !string.IsNullOrEmpty(u.UniqueName)).GroupBy(u => u.UniqueName).ToDictionary(g => g.Key, g => g.First());
            var all = new List<Unit>();
            if (!guarded) saved.RemoveAll(v => new[] { "SAM", "SPAAG", "AA", "CRAM", "Laser" }.Any(v.type.Contains));
            if (saved.Count == 0) return all;
            var way = Flatly(saved.OrderBy(v => v.globalPosition.z).Last().globalPosition - saved.OrderBy(v => v.globalPosition.z).First().globalPosition); var beside = Vector3.Cross(Vector3.up, way);
            foreach (var v in saved)
                for (int r = 0; r < rows; r++)
                {
                    if (r == 0 && here.TryGetValue(v.UniqueName, out var there)) { all.Add(there); continue; }
                    if (!Encyclopedia.i.TryGetPrefab(v.type, out var prefab)) continue;
                    var at = r == 0 ? v.globalPosition : (Ground(v.globalPosition.ToLocalPosition() + beside * (apart * r) + way * (9f * r)) + Vector3.up * 0.8f).ToGlobalPosition();
                    all.Add(NetworkSceneSingleton<Spawner>.i.SpawnVehicle(prefab, at, v.rotation, Vector3.zero, foe, r == 0 ? v.UniqueName : $"{v.UniqueName} row {r}", v.skill, halt || v.holdPosition, null!));
                }
            return all;
        }

        private static string Named(IEnumerable<Unit> units) => string.Join(", ", units.Where(u => u != null).GroupBy(u => u.definition.unitName).Select(g => $"{g.Count()} {g.Key}"));

        // (the game draws its trees without anything one could bump into)
        private static List<Vector3>? _trees;
        /// <summary>Nothing in the way: neither a hill nor a tree.</summary>
        private static bool Clear(Vector3 eye, Vector3 at)
        {
            if (Physics.Linecast(eye, at, (int)PhysicsLayers.StaticsMask)) return false;
            if (_trees == null)
            {
                _trees = new List<Vector3>();
                foreach (var t in FindObjectsByType<TerrainScatter>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    foreach (var kind in t.scatterTypes) if (kind?.SavedData != null) _trees.AddRange(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Vector3>(kind.SavedData.bytes).ToArray());
                _now?.Line($"  {_trees.Count} trees on the map");
            }
            var from = eye.ToGlobalPosition(); var to = at.ToGlobalPosition(); var way = new Vector2(to.x - from.x, to.z - from.z); float far = way.magnitude; if (far < 1f) return true; way /= far;
            foreach (var tree in _trees)
            {
                float x = tree.x - from.x, z = tree.z - from.z, along = x * way.x + z * way.y;
                if (along < -6f || along > far - 4f) continue;
                if (Mathf.Abs(x * way.y - z * way.x) < 5f + along * 0.02f && Mathf.Lerp(from.y, to.y, along / far) < tree.y + 17f) return false;
            }
            return true;
        }

        /// <summary>A Mercator in the air there: the player's, or one of the computer's.</summary>
        private IEnumerator Mothership(AircraftDefinition def, FactionHQ hq, GlobalPosition at, float heading, Loadout loadout, Action<Aircraft> then, bool mine = true)
        {
            var way = Quaternion.Euler(0f, heading, 0f);
            int paint = Mathf.Max(0, Enumerable.Range(0, def.aircraftParameters.liveries.Count).FirstOrDefault(i => def.aircraftParameters.liveries[i].faction == hq.faction));
            var spawner = NetworkSceneSingleton<Spawner>.i;
            var a = spawner.SpawnAircraft(mine ? _player! : null!, def.unitPrefab, loadout, 0.6f, new LiveryKey(paint), at, way, way * Vector3.forward * 175f, null!, hq, "Self-test in the war", 1f, 0.8f);
            if (mine) spawner.RpcOnGivenAircraftControl(_player!.Owner);
            for (float end = Time.unscaledTime + 25f; Time.unscaledTime < end && a != null && (a.weaponStations == null || a.weaponStations.Count == 0 || (mine && _player!.Aircraft != a));) yield return null;
            yield return new WaitForSecondsRealtime(1.5f);
            if (a == null) { Fail("no Mercator for the scene"); yield break; }
            if (mine)
            {
                Clean(a);
                Hold(a);
                TestPilot.Take(a).Speed = 170f;
                TestPilot.Spared = a;
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
                try { if (DynamicMap.mapMaximized && SceneSingleton<DynamicMap>.i != null) SceneSingleton<DynamicMap>.i.Minimize(); } catch (Exception e) { Line("Map: " + e.Message); }
            }
            StartCoroutine(Unhurt(a));
            then(a);
        }

        /// <summary>For the camera's sake.</summary>
        private IEnumerator Unhurt(Aircraft a)
        {
            while (a != null && !a.disabled && a != _mortal) { foreach (var p in a.partLookup) if (p != null) p.hitPoints = 1e7f; yield return new WaitForSeconds(0.4f); }
        }

        /// <summary>From where it is, sideways as seen from above, upwards, and the way it flies.</summary>
        private static Vector3 Beside(Transform of, float right, float up, float ahead) { var way = Flatly(of.forward); return of.position + Vector3.Cross(Vector3.up, way) * right + Vector3.up * up + way * ahead; }

        private IEnumerator LaunchOne(Aircraft a, Deck.Bay bay) { a.weaponStations.First(s => s.Weapons.Contains(bay.Unit)).LaunchMount(a, null, a.GlobalPosition() + a.transform.forward * 50000f); yield break; }

        // ---------- 1: over the mountains, and out they go ----------

        private IEnumerator Leaving(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(43f, 14f, 2500f), 12f, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(5f);
            var t = a.transform; float o = Sunny(t);
            if (Scene("open"))
                // from an aircraft that flies ahead of it, far away, with a long lens: the four pods under its wings, the mountains behind it
                foreach (var (name, side, up, ahead, far, fov) in new[] { ("open_a", o, -34f, 330f, 250f, 10.5f), ("open_b", -o, -22f, 300f, 330f, 10f), ("open_c", o, 26f, 420f, 170f, 9.5f), ("open_d", o, -16f, 120f, 430f, 10f) })
                {
                    yield return Take(name, 5f, s =>
                    {
                        float k = s / 5f;
                        return new View(Beside(t, side * Mathf.Lerp(far, far * 0.93f, k), Mathf.Lerp(up, up * 0.7f, k), Mathf.Lerp(ahead, ahead * 0.88f, k)), Beside(t, 0f, -1.2f, -3f), Mathf.Lerp(fov, fov * 0.95f, k), 0f, 0.10f);
                    }, shadows: 700f, hand: 1.15f);
                }
            var deck = a.GetComponent<Deck>();
            if (Scene("under"))
            {
                var side = deck.Bays.Where(b => b.Pod != null && t.InverseTransformPoint(b.Hardpoint.transform.position).x * o > 0f).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).ToList();
                IEnumerator Go() { yield return new WaitForSeconds(0.7f); yield return LaunchOne(a, side[1]); yield return new WaitForSeconds(1.15f); yield return LaunchOne(a, side[0]); }
                StartCoroutine(Go());
                // bolted to the belly, as where one films how something drops clear
                yield return Take("under", 6f, s => new View(t.TransformPoint(new Vector3(o * 13.5f, -3.6f, 0.5f)), t.TransformPoint(new Vector3(o * 26f, -7.4f, -13f)), 62f, o * -4f), shadows: 160f, mount: 1f);
                yield return new WaitForSeconds(6f);
            }
            if (Scene("salvo"))
            {
                Release();
                yield return Mothership(def, hq, Km(44f, 15f, 2500f), 8f, Loadout(sets, full: true), x => a = x);
                if (a == null) yield break;
                yield return Level(5f);
                t = a.transform; deck = a.GetComponent<Deck>(); o = Sunny(t);
                IEnumerator All()
                {
                    yield return new WaitForSeconds(0.5f);
                    foreach (var b in deck.Bays.Where(b => b.Usable && b.Loaded).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).ToList()) { yield return LaunchOne(a, b); yield return new WaitForSeconds(0.32f); }
                }
                StartCoroutine(All());
                // from below and ahead: they fall towards the camera and light up
                yield return Take("salvo", 8f, s =>
                {
                    float k = s / 8f;
                    return new View(Beside(t, o * Mathf.Lerp(66f, 34f, k), Mathf.Lerp(-58f, -88f, k), Mathf.Lerp(150f, 126f, k)), Beside(t, o * Mathf.Lerp(4f, 2f, k), Mathf.Lerp(-9f, -34f, k), Mathf.Lerp(-4f, 2f, k)), Mathf.Lerp(31f, 40f, k));
                }, shadows: 420f, hand: 1f);
            }
            Release();
        }

        // ---------- the whole of it, for one picture ----------

        /// <summary>
        /// Six Hives behind their 72 Wasps, and the Mercator behind them all. As on parade, for the picture: each is held in its place. (In the war the Wasps leave their Hives, fly low and
        /// apart from each other.)
        /// </summary>
        private IEnumerator Parade(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(44f, 11f, 2750f), 14f, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            TestPilot.Take(a).Speed = 150f;
            yield return Level(4f);
            float o = Sunny(a.transform);
            var kind = Hammerheads.All.First(m => m.jsonKey == Hammerheads.Hive);
            var hives = new List<Aircraft>(); var wasps = new List<Missile>();
            // (nearer than 150 m they count as its own and get its livery: here that is wanted)
            for (int i = 0; i < 6; i++) { hives.Add(Extra(kind, a.transform.TransformPoint(new Vector3((i - 2.5f) * 44f, -45f - 14f * (i % 2), 60f)), a.transform.rotation, hq)); yield return null; }
            for (int i = 0; i < hives.Count; i++) { Markings.Wear(hives[i], i + 1, Hammerheads.Hive); if (hives[i] is { } h) { RecoveryPilot.GuidedNow.Add(h); StartCoroutine(Unhurt(h)); } }
            yield return new WaitForSeconds(6f);
            for (int i = 0; i < 72; i++)
            {
                wasps.Add(NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[i % 2 == 0 ? Missiles.Pierce : Missiles.Burst], a.transform.TransformPoint(new Vector3((i % 12 - 5.5f) * 8f, -90f - 6f * (i / 12), 40f)), a.transform.rotation, a.transform.forward * 160f, null!, hives[i / 12]));
                if (i % 6 == 5) yield return null;
            }
            yield return new WaitForSeconds(2.2f);                              // (their wings unfold, their engines light up)
            foreach (var d in hives) if (d != null) { if (!d.simplePhysics) d.SetSimplePhysics(); RecoveryPilot.GuidedNow.Add(d); }
            foreach (var m in wasps)
            {
                if (m == null) continue;
                if (m.TryGetComponent<Wasp>(out var w)) w.enabled = false;
                if (m.TryGetComponent<MissileSeeker>(out var seeker)) seeker.enabled = false;
                m.enabled = false;
                m.rb.isKinematic = true;
            }
            float now = Time.time;
            // the frame they all fly in goes along with the Mercator, but doesn't copy each of its movements
            var way = new Soft(1.2f); var frame = new Soft(0.6f); int drawn = -1; Vector3 at = default; Quaternion turn = Quaternion.identity;
            void Frame() { if (drawn == Time.frameCount) return; drawn = Time.frameCount; at = frame.At(a.transform.position, a.rb.linearVelocity); turn = Quaternion.LookRotation(way.Way(a.rb.linearVelocity.normalized), Vector3.up); }
            Vector3 P(float x, float y, float z) { Frame(); return at + turn * new Vector3(x, y, z); }
            for (int i = 0; i < hives.Count; i++)
            {
                int me = i; float x = i - 2.5f;
                _posed.Add((hives[i].transform, () => { var stir = Air(me, Time.time - now, 1.1f); return (P(x * 12.5f + stir.x, -30f + stir.y, 78f - Mathf.Abs(x) * 5f + stir.z), turn * Quaternion.Euler(-2f - stir.y * 1.4f, stir.x * 0.8f, -stir.x * 4.5f)); }));
            }
            for (int i = 0; i < wasps.Count; i++)
            {
                if (wasps[i] == null) continue;
                int me = i + 10, row = i / 24; float x = i % 24 - 11.5f + (row == 1 ? 0.5f : 0f);
                _posed.Add((wasps[i].transform, () => { var stir = Air(me, (Time.time - now) * 1.5f, 0.55f); return (P(x * 2.7f + stir.x, -34.5f - 0.5f * row + stir.y, 92f + 4.2f * row - Mathf.Abs(x) * 1.05f + stir.z), turn * Quaternion.Euler(-1.5f - stir.y * 4f, stir.x * 3f, -stir.x * 16f)); }));
            }
            yield return null;
            foreach (var h in hives) if (h == null || h.disabled || h.partLookup.Any(x => x == null || x.IsDetached())) Fail("one of the Hives on parade isn't whole");
            Line($"  on parade: {hives.Count(d => d != null && !d.disabled)} Hives and {wasps.Count(m => m != null)} Wasps");
            // it begins beside one of the first Wasps, and goes back and up until all of them are there
            var first = wasps[48 + 12].transform;
            yield return Take("parade_go", 6f, s =>
            {
                float k = Ease(s / 6f), near = 1f - Ease(s / 3.2f);
                var eye = Vector3.Lerp(P(1.35f + o * 1.5f, -35f, 101.6f), P(o * 12f, -30.4f, 115f), k);
                var to = Vector3.Lerp(first != null ? first.position : P(1.35f, -35.5f, 100f), P(o * -2.5f, -26.5f, 64f), Ease(s / 4.4f));
                return new View(eye, to, Mathf.Lerp(38f, 46f, k), 0f, 0.022f, Mathf.Lerp(45f, 2.2f, near));
            }, shadows: 420f, hand: 0.5f);
            // once from the side, along the rows; and once from above, against the ground
            if (Story("peel")) { yield return Peel(hives, wasps, P, () => turn, o); _posed.Clear(); foreach (var m in wasps) if (m != null) Away(m); Release(); yield break; }
            yield return Take("parade_side", 6f, s => { float k = s / 6f; return new View(P(o * Mathf.Lerp(43f, 38f, k), Mathf.Lerp(-36.5f, -31f, k), Mathf.Lerp(110f, 97f, k)), P(o * Mathf.Lerp(6f, -2f, k), -33f, Mathf.Lerp(88f, 82f, k)), 33f, 0f, 0.03f); }, shadows: 420f, hand: 0.9f);
            yield return Take("parade_above", 6f, s => { float k = s / 6f; return new View(P(o * Mathf.Lerp(30f, 24f, k), Mathf.Lerp(-4f, -9f, k), Mathf.Lerp(150f, 142f, k)), P(o * 1f, -33f, Mathf.Lerp(84f, 80f, k)), Mathf.Lerp(33f, 36f, k), 0f, 0.03f); }, shadows: 420f, hand: 0.9f);
            yield return Take("parade_far", 6f, s => { float k = s / 6f; return new View(P(o * Mathf.Lerp(96f, 80f, k), Mathf.Lerp(-6f, 2f, k), Mathf.Lerp(270f, 250f, k)), P(0f, -22f, 60f), Mathf.Lerp(17f, 18.5f, k), 0f, 0.05f); }, shadows: 900f, hand: 1f);
            _posed.Clear();
            foreach (var m in wasps) if (m != null) Away(m);
            Release();
        }

        // ---------- 2: what they do ----------

        /// <summary>From an aircraft that flies behind: a drone, and what it has just let go, on its way.</summary>
        private IEnumerator Chased(string name, Aircraft by, Missile m, float seconds, float side = 22f, float back = 34f, float up = 5f, float fov = 30f)
        {
            float o = Sunny(by.transform); Vector3 last = m.transform.position, was = by.transform.position; var turn = new Soft(0.8f); var to = new Soft(0.25f); var way = Flatly(by.transform.forward);
            yield return Take(name, seconds, s =>
            {
                if (m != null && !m.disabled) last = m.transform.position;
                if (by != null) { was = by.transform.position; way = turn.Way(Flatly(by.transform.forward)); }
                var beside = Vector3.Cross(Vector3.up, way) * o; float k = Ease(s / seconds);
                return new View(was + beside * Mathf.Lerp(side, side * 0.75f, k) - way * Mathf.Lerp(back, back * 0.9f, k) + Vector3.up * Mathf.Lerp(up, up * 0.7f, k), was + to.At(Vector3.ClampMagnitude(last - was, 90f) * 0.4f), Mathf.Lerp(fov, fov * 0.82f, k), 0f, 0.02f);
            }, shadows: 260f, hand: 1f, subject: () => by != null ? (by.transform.position, Vector3.Distance(last, was)) : ((Vector3, float)?)null);
        }

        private IEnumerator Scouts(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(46.5f, 13f, 2500f), 0f, Pods(sets, Hammerheads.Scout), x => a = x);
            if (a == null) yield break;
            yield return Level(3f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!; var tanks = Reinforce(foe, 46.6f, 36.9f, 1.3f, 1);
            Line($"  the Scout is to look at {tanks.Count} at the battalion");
            Time.timeScale = 2.5f;
            yield return new WaitForSeconds(12f);
            See(hq, tanks); yield return new WaitForFixedUpdate();
            foreach (var d in f.Out) f.Do(d, Order.Attack, tanks.Take(1).ToList(), a.GlobalPosition());
            for (float t0 = Time.time; Time.time - t0 < 90f;)
            {
                if (UnitRegistry.allUnits.OfType<Missile>().FirstOrDefault(m => m != null && !m.disabled && m.definition.jsonKey == "AGM_scanner1" && m.timeSinceSpawn < 0.6f) is Missile eye && eye.owner is Aircraft by) { yield return Chased("scout", by, eye, 4f, 16f, 24f, 4f, 34f); break; }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Release();
        }

        /// <summary>
        /// Six Hives are sent to an armoured column on the plain: the mission's own reinforcements, twice, with the guns and missiles those have against aircraft.
        /// "hive": how they let go; "nose": through the eye of one; "force": what comes of it, from afar.
        /// </summary>
        private IEnumerator Hives(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(46.5f, 9f, 2600f), 0f, Six(sets, Hammerheads.Hive, Hammerheads.Hive), x => a = x);
            if (a == null) yield break;
            yield return Level(2f);
            var units = Reinforce(foe, 46.6f, 36.9f, 1.3f, 2);
            Line($"  the column: {units.Count}: {Named(units)}");
            if (units.Count == 0) { Fail("no column there"); yield break; }
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!; float t0 = Time.time, next = 0f;
            // (in formation first, so that they go together)
            f.Give(Order.Escort);
            Time.timeScale = 2.5f;
            while (Time.time - t0 < 45f && !f.Out.All(d => d.Craft != null && d.Craft.pilots[0].currentState is EscortPilot p && p.Off < 200f)) yield return new WaitForFixedUpdate();
            var middle = Middle(units).ToGlobalPosition();
            See(hq, units); yield return new WaitForFixedUpdate();
            foreach (var d in f.Out) f.Do(d, Order.Hunt, new List<Unit>(), new GlobalPosition(middle.x, a.GlobalPosition().y, middle.z), "", false, true);
            IEnumerator Seeing() { while (a != null && !a.disabled) { See(hq, units); yield return new WaitForSeconds(1.5f); } }
            StartCoroutine(Seeing());
            var filmed = new HashSet<string>();
            // (how they leave is checked here, too: once they came up through their Hive in the picture)
            var ways = new List<(float rises, float near, string told)>();
            IEnumerator Leaving()
            {
                var had = new HashSet<Wasp>();
                while (a != null) { foreach (var w in Wasp.Flying) if (w != null && w.From != null && had.Add(w)) StartCoroutine(Leaves(w.GetComponent<Missile>(), w.From, ways)); yield return new WaitForFixedUpdate(); }
            }
            StartCoroutine(Leaving());
            t0 = Time.time;
            while (Time.time - t0 < 260f && f.Out.Count + Wasp.Flying.Count > 0)
            {
                if (Plugin.SelfTestParts.Value.Contains("pick hive_go") && filmed.Contains("go") && (ways.Count >= f.Out.Count * 12 - 2 || Time.time - t0 > 60f)) break;     // (that is all that was wanted)
                var flying = Wasp.Flying.Where(w => w != null).ToList();
                // (on their way they take what they meet, too: only those count that are after the column)
                float Left(Wasp w) => w != null && w.At != null && !w.At.disabled && units.Contains(w.At) ? Vector3.Distance(w.transform.position, w.At.transform.position) : 1e9f;
                if (Scene("unfold") && filmed.Count(x => x.StartsWith("unfold")) < 3 && flying.FirstOrDefault(w => w != null && w.GetComponent<Missile>().timeSinceSpawn is > 0.02f and < 0.3f) is Wasp fresh)
                {
                    // one of them, from close by, as it opens its wings
                    filmed.Add("unfold" + filmed.Count);
                    var it = fresh.transform; float o = Sunny(it); Vector3 at = it.position; var turn = new Soft(0.5f);
                    yield return Take("unfold_" + filmed.Count(x => x.StartsWith("unfold")), 2.6f, s =>
                    {
                        if (it != null) at = it.position;
                        var way = turn.Way(it != null ? Flatly(it.forward) : Vector3.forward); var beside = Vector3.Cross(Vector3.up, way) * o; float k = Ease(s / 2.6f);
                        return new View(at + beside * Mathf.Lerp(2.1f, 2.6f, k) + way * Mathf.Lerp(1.7f, 0.4f, k) + Vector3.up * Mathf.Lerp(0.3f, 0.75f, k), at, Mathf.Lerp(34f, 40f, k), 0f, 0.015f);
                    }, 0.55f, shadows: 60f, hand: 0.55f);
                    Time.timeScale = 2.5f;
                }
                if (Scene("hive") && !filmed.Contains("go") && f.Out.FirstOrDefault(d => d.Craft != null && Flight.Across(d.Craft.GlobalPosition(), middle) < Wasp.Range + 190f) is Drone first)
                {
                    filmed.Add("go");
                    Line($"  they are {string.Join(", ", f.Out.Select(d => $"{Vector3.Distance(d.Craft.transform.position, first.Craft.transform.position):0}"))} m from the first");
                    var c = first.Craft.transform; float o = Sunny(c);
                    // from below and ahead, on the side of the light: its belly opens, and they come out
                    yield return Take("hive_go", 5.5f, s => { float k = s / 5.5f; float far = Said("far ", 1f); return new View(Beside(c, o * Mathf.Lerp(12f, 15f, k) * far, Mathf.Lerp(-5f, -3.4f, k) * far, Mathf.Lerp(9f, -1f, k) * far), Beside(c, 0f, Mathf.Lerp(-0.9f, -2.2f, k), Mathf.Lerp(0.2f, -0.6f, k)), Mathf.Lerp(42f, 47f, k), 0f, 0.02f); }, shadows: 140f, hand: 0.9f, subject: () => c != null ? (c.position, Wasp.Flying.Count) : ((Vector3, float)?)null);
                    var others = f.Out.Where(d => d.Craft != null).Select(d => d.Craft.transform).ToList(); var with = new Soft(0.5f); var along = new Soft(0.8f);
                    // and all of them, from ahead
                    yield return Take("hive_all", 5f, s =>
                    {
                        var there = others.Where(x => x != null).ToList(); float k = s / 5f;
                        var centre = with.At(there.Aggregate(Vector3.zero, (v, x) => v + x.position) / there.Count, there[0].GetComponent<Aircraft>().rb.linearVelocity); var way = along.Way(Flatly(there[0].forward));
                        return new View(centre + Vector3.Cross(Vector3.up, way) * (o * Mathf.Lerp(120f, 90f, k)) + way * Mathf.Lerp(210f, 180f, k) - Vector3.up * Mathf.Lerp(38f, 48f, k), centre - Vector3.up * 14f, 27f);
                    }, shadows: 700f, hand: 1.1f);
                    Time.timeScale = 2.5f;
                }
                if (Scene("hive") && !filmed.Contains("low") && flying.Count(w => w != null && w.GetComponent<Missile>().radarAlt < 220f) >= 8)
                {
                    filmed.Add("low");
                    // the one with the most of them close ahead
                    flying.RemoveAll(w => w == null);
                    var it = flying.OrderByDescending(w => flying.Count(x => x != w && Vector3.Distance(x.transform.position, w.transform.position) < 220f && Vector3.Angle(x.transform.position - w.transform.position, Flatly(w.transform.forward)) < 24f)).First().transform;
                    float o = Sunny(it); Vector3 last = it.position; var turn = new Soft(0.9f); var way = Flatly(it.forward);
                    yield return Take("wasp_low", 4f, s =>
                    {
                        if (it != null) { last = it.position; way = turn.Way(Flatly(it.forward)); }
                        var beside = Vector3.Cross(Vector3.up, way) * o; float k = Ease(s / 5f);
                        return new View(last - way * Mathf.Lerp(4.6f, 3.2f, k) + beside * Mathf.Lerp(2.4f, 1.5f, k) + Vector3.up * Mathf.Lerp(1.1f, 0.6f, k), last + way * 8f - Vector3.up * 0.3f, 50f);
                    }, shadows: 500f, hand: 0.8f);
                    Time.timeScale = 2.5f;
                }
                // through the eye of one, to the end
                if (Scene("nose") && filmed.Count(x => x.StartsWith("nose")) < 3 && flying.Where(w => Left(w) < 1150f && Left(w) > 800f).OrderBy(w => Vector3.Distance(w.At!.transform.position, middle.ToLocalPosition())).FirstOrDefault() is Wasp nose)
                {
                    int n = filmed.Count(x => x.StartsWith("nose")) + 1; filmed.Add("nose" + n);
                    var it = nose.transform; var at = nose.At!; GlobalPosition eye = default; var turn = new Soft(0.15f); var look = it.forward; float over = -1f, now = 0f;
                    yield return Take("wasp_nose_" + n, 9f, s =>
                    {
                        now = s;
                        if (it != null && !nose.GetComponent<Missile>().disabled) { eye = (it.position + it.forward * 0.85f).ToGlobalPosition(); look = turn.Way(it.forward); }
                        else if (over < 0f) over = s;
                        return new View(eye.ToLocalPosition(), eye.ToLocalPosition() + look * 60f, 44f);
                    }, until: () => over >= 0f && now - over > 0.4f, shadows: 500f, mount: 1.3f, subject: () => at != null ? (at.transform.position + Vector3.up * 1.2f, Vector3.Distance(at.transform.position, eye.ToLocalPosition())) : ((Vector3, float)?)null);
                    Time.timeScale = 1f;
                }
                // all of it from afar, when the first of them get there
                if ((Scene("force") || Scene("force road") || Scene("force low")) && !filmed.Contains("whole") && flying.Any(w => Left(w) < 520f))
                {
                    filmed.Add("whole");
                    // (one look at it in each run: "force" from the side, "force road" from the road ahead of them, "force low" from the snow beside it)
                    if (Scene("force road")) yield return FromTheRoad("force_road", units, 12f);
                    else if (Scene("force low")) yield return TheWhole("force_low", units, 12f, 330f, -40f, 9f);
                    else yield return TheWhole("force_whole", units, 12f, 560f, 33f, 48f);
                    Time.timeScale = 1f;
                }
                if ((Scene("force") || Scene("force road") || Scene("force low")) && filmed.Contains("whole") && filmed.Count(x => x.StartsWith("hit")) < 4 && flying.FirstOrDefault(w => Left(w) is < 420f and > 180f) is Wasp near)
                {
                    int n = filmed.Count(x => x.StartsWith("hit")) + 1; filmed.Add("hit" + n);
                    yield return FromTheGround("wasp_hit_" + n, near.At!.transform.position, near.transform.position, 5f, 170f, 11f, on: near.At.transform);
                    Time.timeScale = 1f;
                }
                if (Time.time - t0 > next) { next += 15f; Line($"    {Time.time - t0:0} s: {f.Out.Count} Hives out, {Wasp.Flying.Count} Wasps fly, {units.Count(u => u != null && !u.disabled)} of {units.Count} left; filmed {string.Join(" ", filmed)}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  {units.Count(u => u == null || u.disabled)} of the {units.Count} destroyed; filmed {string.Join(", ", filmed)}");
            Left("over the column", ways);
            Release();
        }

        /// <summary>The column by itself, before anything has happened to it: it comes down its road towards the camera.</summary>
        private IEnumerator Column(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(46.5f, -14f, 3000f), 90f, Pods(sets, Hammerheads.Scout), x => a = x);
            if (a == null) yield break;
            var units = Reinforce(foe, 46.6f, 36.9f, 1.3f, 2);
            Time.timeScale = 2.5f;
            yield return new WaitForSeconds(75f);                               // (until they all roll)
            Time.timeScale = 1f;
            // (along the road where the first of them drives: it bends)
            yield return FromTheRoad("column", units, 10f, 130f, 17f, 0.12f);
            Release();
        }

        /// <summary>Those that are close together: not the one that has driven off by itself.</summary>
        private static List<Vector3> Together(IEnumerable<Unit> units, float within = 420f)
        {
            var l = units.Where(u => u != null && !u.disabled).Select(u => u.transform.position).ToList();
            if (l.Count < 3) return l;
            var heart = l.OrderBy(p => l.Sum(q => Mathf.Min(Vector3.Distance(p, q), 1000f))).First();
            return l.Where(p => Vector3.Distance(p, heart) < within).ToList();
        }
        private static Vector3 Middle(IEnumerable<Unit> units) { var l = Together(units); return l.Count == 0 ? Vector3.zero : l.Aggregate(Vector3.zero, (v, u) => v + u) / l.Count; }

        /// <summary>From the side of the road ahead of them, with a long lens along the column: they come towards it.</summary>
        private IEnumerator FromTheRoad(string name, List<Unit> units, float seconds, float ahead = 210f, float aside = 26f, float into = 0.45f)
        {
            var there = Together(units);
            if (there.Count < 2) { Line($"  {name}: nothing left to film"); yield break; }
            var middle = there.Aggregate(Vector3.zero, (v, u) => v + u) / there.Count;
            var fast = units.Where(u => u != null && !u.disabled && u.rb != null).Select(u => u.rb.linearVelocity).Aggregate(Vector3.zero, (v, u) => v + u); var end = there.OrderByDescending(p => Vector3.Distance(p, middle)).First();
            var way = fast.magnitude > there.Count * 1.5f ? Flatly(fast) : Flatly(end - middle);
            var head = there.OrderByDescending(p => Vector3.Dot(p - middle, way)).First();
            if (ahead < 200f && units.Where(u => u != null && !u.disabled && u.rb != null).OrderBy(u => Vector3.Distance(u.transform.position, head)).First() is Unit first && first.rb.linearVelocity.magnitude > 4f) way = Flatly(first.rb.linearVelocity);
            Vector3 eye = default; bool clear = false;
            foreach (float up in new[] { 3.5f, 9f, 18f })
            {
                foreach (float side in new[] { aside, -aside, aside + 18f, -aside - 18f, aside + 44f, -aside - 44f })
                {
                    eye = Over(head + way * ahead + Vector3.Cross(Vector3.up, way) * side, up);
                    if (clear = Clear(eye, head + Vector3.up * 2f) && Clear(eye, middle + Vector3.up * 3f)) break;
                }
                if (clear) break;
            }
            Line($"  {name}: {there.Count} of them, {(clear ? "clear" : "something in the way")}, {Vector3.Distance(eye, head):0} m from the first and {Vector3.Distance(eye, middle):0} m from the middle; they drive {fast.magnitude / Mathf.Max(units.Count(u => u != null && !u.disabled), 1):0} m/s");
            var (stands, looks) = (eye.ToGlobalPosition(), Vector3.Lerp(head, middle, into).ToGlobalPosition());
            yield return Take(name, seconds, s => new View(stands.ToLocalPosition(), looks.ToLocalPosition() + Vector3.up * Mathf.Lerp(6f, 8f, s / seconds), Mathf.Lerp(12.5f, 11.5f, s / seconds), 0f, 0.06f), shadows: 700f, hand: 1.5f);
        }

        /// <summary>
        /// From a helicopter, or a hill: a long lens, so far to the side of the column's own direction, that the whole of it is in the picture. "off": how many degrees; "up": over the ground.
        /// </summary>
        private IEnumerator TheWhole(string name, List<Unit> units, float seconds, float far, float off, float up, float slow = 1f, Func<bool>? until = null)
        {
            var there = Together(units);
            if (there.Count < 2) { Line($"  {name}: nothing left to film"); yield break; }
            var middle = there.Aggregate(Vector3.zero, (v, u) => v + u) / there.Count;
            var end = there.OrderByDescending(p => Vector3.Distance(p, middle)).First(); var axis = Flatly(end - middle);
            var sun = Flatly(RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.right);
            // from either end, on either side: where the light comes from the side, and one can see them
            var eye = new[] { axis, -axis }.SelectMany(w => new[] { Quaternion.Euler(0f, Mathf.Abs(off), 0f) * w, Quaternion.Euler(0f, -Mathf.Abs(off), 0f) * w })
                .Select(w => (w, at: Ground(middle + w * far) + Vector3.up * up)).OrderBy(x => (Clear(x.at, middle + Vector3.up * 4f) ? 0f : 10f) + Mathf.Abs(Vector3.Dot(x.w, sun) - (off < 0f ? -0.45f : 0.45f))).First();
            var look = Quaternion.LookRotation(middle - eye.at); float wide = there.Max(p => { var v = Quaternion.Inverse(look) * (p - eye.at); return Mathf.Abs(Mathf.Atan2(v.x, v.z)) * Mathf.Rad2Deg; });
            float fov = Mathf.Clamp(2f * Mathf.Atan(Mathf.Tan((wide * 1.12f + 0.6f) * Mathf.Deg2Rad) * 9f / 16f) * Mathf.Rad2Deg, 7f, 19f);
            var stands = eye.at.ToGlobalPosition(); var drift = Vector3.Cross(Vector3.up, eye.w) * (far * 0.05f);
            // (those that drive, drive on; those that burn stay behind: it looks at all of them)
            var its = units.Where(u => u != null && !u.disabled && there.Any(p => Vector3.Distance(p, u.transform.position) < 1f)).Select(u => u.transform).ToList(); var with = new Soft(1.6f);
            Vector3 Now() { var l = its.Where(x => x != null).Select(x => x.position).ToList(); return l.Count == 0 ? middle : l.Aggregate(Vector3.zero, (v, p) => v + p) / l.Count; }
            Line($"  {name}: {its.Count} of them, from {far:0} m, {up:0} m up, {fov:0.0} degrees; light {Vector3.Dot(eye.w, sun):0.00}");
            yield return Take(name, seconds, s => new View(stands.ToLocalPosition() + drift * (s / seconds - 0.5f), with.At(Now()) + Vector3.up * Mathf.Lerp(6f, 11f, s / seconds), Mathf.Lerp(fov, fov * 0.93f, s / seconds), 0f, 0.05f), slow, until, shadows: far * 1.7f, hand: 1.25f);
        }

        /// <summary>Somebody lies in the snow with a long lens, on the side the light comes from.</summary>
        private IEnumerator FromTheGround(string name, Vector3 at, Vector3 from, float seconds, float far, float fov, float up = 5f, float slow = 1f, Func<bool>? until = null, Transform? on = null)
        {
            var place = at.ToGlobalPosition(); var with = new Soft(0.5f); var way = Flatly(from - at); var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            var beside = Vector3.Cross(Vector3.up, way); if (Vector3.Dot(beside, sun) < 0f) beside = -beside;
            // (a spot from which it can be seen)
            Vector3 eye = default; bool clear = false;
            foreach (float more in new[] { 0f, 9f, 24f })
            {
                foreach (float turn in new[] { 0f, 18f, -18f, 36f, -36f, 55f, -55f, 75f, 180f, 160f, -160f })
                {
                    eye = Over(at + Quaternion.Euler(0f, turn, 0f) * (beside * 0.92f - way * 0.38f).normalized * far, up + more);
                    if (clear = Clear(eye, at + Vector3.up * 3f)) break;
                }
                if (clear) break;
            }
            if (!clear) Line($"  {name}: something is in the way from everywhere");
            var stands = eye.ToGlobalPosition();
            yield return Take(name, seconds, s => new View(stands.ToLocalPosition(), with.At(on != null ? on.position : place.ToLocalPosition()) + Vector3.up * Mathf.Lerp(4f, 5.5f, s / seconds) + way * 3f, Mathf.Lerp(fov, fov * 0.95f, s / seconds), 0f, 0.05f), slow, until, shadows: 700f, hand: 1.5f);
        }

        /// <summary>How each of the small bombs ended, and through whom.</summary>
        private static readonly List<string> Ends = new List<string>();
        [HarmonyLib.HarmonyPatch(typeof(Missile), nameof(Missile.Detonate))]
        internal static class EndPatch
        {
            private static void Prefix(Missile __instance, bool hitArmor, bool hitTerrain)
            {
                if (__instance.definition.unitName != "GS25" || Ends.Count > 400) return;
                __instance.UpdateRadarAlt();
                var from = new System.Diagnostics.StackTrace().GetFrames().Skip(1).Select(f => f.GetMethod()).Where(m => m != null && m.DeclaringType != null && !m.Name.StartsWith("DMD")).Take(5).Select(m => $"{m.DeclaringType.Name}.{m.Name}");
                Ends.Add($"{__instance.timeSinceSpawn:0.0} s after it was let go, {__instance.radarAlt:0} m up, {__instance.speed:0} m/s{(hitArmor ? ", armour" : "")}{(hitTerrain ? ", ground" : "")}: {string.Join(" < ", from)}");
            }
        }

        /// <summary>The armoured column has halted on its road: and there come Swarms, with a bomb for each of them.</summary>
        private IEnumerator Swarms(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            // (its air defences shoot bombs down that come from high above, nearly all of them. The Wasps have been here before: what is left has none)
            var units = Reinforce(foe, 46.6f, 36.9f, 1.3f, 2, halt: true, guarded: Scene("swarm guarded"));
            foreach (var u in units.Where(u => u != null && u.definition.roleIdentity.antiAir > 0.3f)) Line($"  {u.definition.unitName}: against aircraft {u.definition.roleIdentity.antiAir:0.00}");
            if (units.Count == 0) { Fail("no column there"); yield break; }
            yield return new WaitForSeconds(2f);
            var middle = Middle(units).ToGlobalPosition();
            Line($"  the column has halted: {units.Count}: {Named(units)}; at {middle.x / 1000f:0.0} {middle.z / 1000f:0.0}");
            Aircraft a = null!;
            yield return Mothership(def, hq, new GlobalPosition(middle.x + 1500f, 2700f, middle.z - 21000f), 356f, Six(sets, Hammerheads.Swarm, Hammerheads.Swarm), x => a = x);
            if (a == null) yield break;
            yield return Level(2f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!;
            f.Give(Order.Escort);
            Time.timeScale = 2.5f;
            float t0 = Time.time, seen = 0f, next = 0f;
            while (Time.time - t0 < 30f && !f.Out.All(d => d.Craft != null && d.Craft.pilots[0].currentState is EscortPilot p && p.Off < 200f)) yield return new WaitForFixedUpdate();
            See(hq, units); yield return new WaitForFixedUpdate();
            middle = Middle(units).ToGlobalPosition();
            foreach (var d in f.Out) f.Do(d, Order.Hunt, new List<Unit>(), new GlobalPosition(middle.x, a.GlobalPosition().y, middle.z), "", false, true);
            var filmed = new HashSet<string>();
            t0 = Time.time;
            Ends.Clear();
            new HarmonyLib.Harmony(Plugin.Guid + ".ends").PatchAll(typeof(EndPatch));
            int still = 1; var its = new Dictionary<Missile, (GlobalPosition at, float over, float left, float after)>();
            while (Time.time - t0 < 260f && units.Any(u => u != null && !u.disabled) && f.Out.Count + still > 0)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; See(hq, units); }
                var bombs = UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled && m.definition.unitName == "GS25").ToList();
                still = bombs.Count;
                foreach (var m in bombs) { m.UpdateRadarAlt(); its[m] = (m.GlobalPosition(), m.radarAlt, m.targetID.TryGetUnit(out var at) && at != null ? Flight.Across(at.GlobalPosition(), m.GlobalPosition()) : -1f, m.timeSinceSpawn); }
                if (!filmed.Contains("go") && bombs.FirstOrDefault(m => m.timeSinceSpawn < 0.4f) is Missile fresh)
                {
                    filmed.Add("go");
                    var c = fresh.owner.transform; float o = Sunny(c);
                    yield return Take("swarm_go", 3.4f, s => { float k = s / 3.4f; return new View(Beside(c, o * Mathf.Lerp(7f, 9f, k), Mathf.Lerp(-9f, -11.5f, k), Mathf.Lerp(5f, -2f, k)), Beside(c, 0f, Mathf.Lerp(-1.8f, -4.5f, k), Mathf.Lerp(-1f, -2f, k)), 54f, 0f, 0.02f); }, shadows: 140f, hand: 0.9f, subject: () => c != null ? (c.position, bombs.Count) : ((Vector3, float)?)null);
                    Time.timeScale = 2.5f;
                }
                if (!filmed.Contains("hit") && bombs.Any(m => m != null && Vector3.Distance(m.transform.position, middle.ToLocalPosition()) < 1000f))
                {
                    filmed.Add("hit");
                    if (Scene("swarm road")) yield return FromTheRoad("swarm_road", units, 11f); else yield return TheWhole("swarm_whole", units, 11f, 520f, 32f, 45f);
                    Time.timeScale = 2.5f;
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {f.Out.Count} out, {bombs.Count} bombs fall, {units.Count(u => u != null && !u.disabled)} of {units.Count} left; {string.Join("; ", f.Out.Select(d => $"{d.Now} {d.Arms} {Flight.Across(d.Craft.GlobalPosition(), middle) / 1000f:0.0} km"))}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  {units.Count(u => u == null || u.disabled)} of the {units.Count} destroyed; filmed {string.Join(", ", filmed)}");
            var ended = its.Values.ToList();
            foreach (var g in Ends.GroupBy(e => e.Substring(e.IndexOf(": ") + 2)).OrderByDescending(g => g.Count())) Line($"  {g.Count()} ended by {g.Key}: {string.Join("; ", g.Take(4).Select(e => e.Substring(0, e.IndexOf(": "))))}");
            Line($"  of {ended.Count} bombs: {ended.Count(b => b.over < 60f && b.left >= 0f && b.left < 60f)} came down at their target, {ended.Count(b => b.over < 60f && b.left >= 60f)} beside it ({string.Join(" ", ended.Where(b => b.over < 60f && b.left >= 60f).Take(12).Select(b => $"{b.left:0}"))} m), {ended.Count(b => b.over < 60f && b.left < 0f)} without one, {ended.Count(b => b.over >= 60f)} ended in the air ({string.Join(" ", ended.Where(b => b.over >= 60f).Take(14).Select(b => $"{b.over:0}/{b.left:0}"))} m up/away)");
            Release();
        }

        /// <summary>The air defences see a Mercator, and it is a Decoy.</summary>
        private IEnumerator Decoys(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(45f, 2f, 3000f), 2f, Pods(sets, Hammerheads.Decoy, Hammerheads.Decoy), x => a = x);
            if (a == null) yield break;
            yield return Level(3f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            Time.timeScale = 3f;
            int filmed = 0; float t0 = Time.time, next = 0f;
            while (Time.time - t0 < 300f && filmed < 3 && drones.Any(d => d != null && !d.disabled))
            {
                foreach (var d in drones) if (d != null && !d.disabled) foe.RpcUpdateTrackingInfo(d.persistentID);
                var sam = UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled && m.NetworkHQ == foe).Select(m => (m, at: drones.FirstOrDefault(d => d != null && !d.disabled && m.targetID.Equals(d.persistentID)))).FirstOrDefault(x => x.at != null && Vector3.Distance(x.m.transform.position, x.at.transform.position) < 3300f);
                if (sam.m != null)
                {
                    filmed++;
                    var c = sam.at.transform; var m = sam.m; float o = Sunny(c); Vector3 last = m.transform.position, was = c.position, way = Flatly(c.forward); float over = -1f, now = 0f; var turn = new Soft(1f); var to = new Soft(0.25f);
                    yield return Take("decoy_" + filmed, 8f, s =>
                    {
                        now = s;
                        if (m != null && !m.disabled) last = m.transform.position; else if (over < 0f) over = s;
                        if (c != null) { was = c.position; way = turn.Way(Flatly(c.forward)); }
                        var beside = Vector3.Cross(Vector3.up, way) * o;
                        return new View(was + beside * 24f - way * 40f + Vector3.up * 8f, was + to.At(Vector3.ClampMagnitude(last - was, 130f) * 0.35f) + way * 6f, 33f);
                    }, until: () => over >= 0f && now - over > 1.5f, shadows: 400f, hand: 1.2f, subject: () => c != null ? (c.position, Vector3.Distance(last, was)) : ((Vector3, float)?)null);
                    Time.timeScale = 2f;
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {drones.Count(d => d != null && !d.disabled)} Decoys, {UnitRegistry.allUnits.OfType<Missile>().Count(m => m != null && !m.disabled && m.NetworkHQ == foe)} of their missiles in the air, filmed {filmed}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Release();
        }

        /// <summary>Four Ship Killers and a corvette before the coast.</summary>
        private IEnumerator AtTheShip(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            var fleet = UnitRegistry.allUnits.OfType<Ship>().Where(s => s != null && !s.disabled && s.NetworkHQ == foe).ToList();
            Line("  their ships: " + string.Join("; ", fleet.Select(s => $"{s.definition.jsonKey} {s.GlobalPosition().x / 1000f:0.0}/{s.GlobalPosition().z / 1000f:0.0}")));
            Unit? ship = fleet.Where(s => s.definition.jsonKey == "Corvette1").OrderBy(s => Flight.Across(s.GlobalPosition(), Km(-24f, 65f, 0f))).FirstOrDefault();
            if (ship == null) { Fail("no corvette there"); yield break; }
            Line($"  {ship.definition.unitName} at {ship.GlobalPosition()}");
            Aircraft a = null!;
            var north = ship.GlobalPosition();
            yield return Mothership(def, hq, new GlobalPosition(north.x + 1100f, 2300f, north.z + 22000f), 183f, Six(sets, Hammerheads.Ships, Hammerheads.Ships), x => a = x);
            if (a == null) yield break;
            yield return Level(2f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!;
            yield return new WaitForSeconds(3f);
            f.Give(Order.Escort);
            Time.timeScale = 2.5f;
            for (float t1 = Time.time; Time.time - t1 < 60f && !f.Out.All(d => d.Craft != null && d.Craft.pilots[0].currentState is EscortPilot p && p.Off < 250f);) yield return new WaitForFixedUpdate();
            Time.timeScale = 1f;
            See(hq, new[] { ship });
            yield return new WaitForSeconds(0.3f);
            a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(ship);
            Line("  " + f.Give(Order.Attack).Replace('\n', ';') + $", {Vector3.Distance(a.transform.position, ship.transform.position) / 1000f:0.0} km");
            var shots = new HashSet<Missile>(); bool go = false; int ran = 0; float t0 = Time.time, seen = 0f, next = 0f;
            Time.timeScale = 2.5f;
            while (Time.time - t0 < 260f && ship != null && !ship.disabled && f.Out.Count + shots.Count(m => m != null && !m.disabled) > 0)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; See(hq, new[] { ship }); }
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>()) if (m != null && m.definition.jsonKey == Missiles.Agm) shots.Add(m);
                var flying = shots.Where(m => m != null && !m.disabled).ToList();
                if (!go && flying.FirstOrDefault(m => m.timeSinceSpawn < 0.5f) is Missile fresh && fresh.owner is Aircraft by && Scene("ship"))
                {
                    go = true;
                    var c = by.transform; float o = Sunny(c);
                    // from below: one after the other out of its belly, and their engines light up
                    yield return Take("ship_go", 4f, s => { float k = Ease(s / 4f); return new View(Beside(c, o * Mathf.Lerp(8f, 13f, k), Mathf.Lerp(-8f, -7f, k), Mathf.Lerp(9f, -16f, k)), Beside(c, 0f, Mathf.Lerp(-1.6f, -4.5f, k), Mathf.Lerp(0f, 9f, k)), Mathf.Lerp(50f, 46f, k), 0f, 0.02f); }, shadows: 200f, hand: 1f, subject: () => c != null ? (c.position, flying.Count) : ((Vector3, float)?)null);
                    Time.timeScale = 2.5f;
                }
                // (some are shot down on their way: then along with another one)
                if (ran < (Scene("shipfar") || Scene("shipin") ? 1 : 4) && flying.Where(x => x != null && Vector3.Distance(x.transform.position, ship.transform.position) < (Scene("shipin") ? 1350f : 1750f) && Vector3.Distance(x.transform.position, ship.transform.position) > 500f).OrderBy(x => Vector3.Distance(x.transform.position, ship.transform.position)).FirstOrDefault() is Missile one)
                {
                    ran++;
                    if (Scene("shipin"))
                    {
                        // low over the water before its side, and all of them past the camera into it
                        var at = ship.transform.position.ToGlobalPosition(); var way = Flatly(one.transform.position - ship.transform.position); var beside = Vector3.Cross(Vector3.up, way); if (Vector3.Dot(beside, -RenderSettings.sun.transform.forward) < 0f) beside = -beside;
                        yield return Take("ship_in", 8f, s => { var x = at.ToLocalPosition(); var e = x + way * Mathf.Lerp(262f, 236f, s / 8f) + beside * 34f; e.y = Datum.LocalSeaY + 4.5f; return new View(e, x + Vector3.up * 11f, 27f, 0f, 0.04f); }, shadows: 900f, hand: 1.8f);
                    }
                    else if (Scene("shipfar"))
                    {
                        // from another ship, a long way off: they all come at once
                        var at = ship.transform.position.ToGlobalPosition(); var way = Flatly(one.transform.position - ship.transform.position); var beside = Vector3.Cross(Vector3.up, way); if (Vector3.Dot(beside, -RenderSettings.sun.transform.forward) < 0f) beside = -beside;
                        yield return Take("ship_far", 9f, s => new View(at.ToLocalPosition() + (beside * 0.86f + way * 0.5f).normalized * 780f + Vector3.up * 17f, at.ToLocalPosition() + Vector3.up * Mathf.Lerp(9f, 16f, s / 9f), Mathf.Lerp(8.6f, 9.6f, s / 9f), 0f, 0.05f), shadows: 1400f, hand: 1.7f);
                    }
                    else yield return Along(one, ship, ran);
                    Time.timeScale = 1f;
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {shots.Count} away, {flying.Count} fly, {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  the corvette is {(ship == null || ship.disabled ? "sunk" : "still there")} after {shots.Count} AGM-59");
            Release();
        }

        /// <summary>Behind one of them, low over the waves, to the end; and there the camera stays behind.</summary>
        private IEnumerator Along(Missile m, Unit ship, int which)
        {
            float o = Sunny(m.transform); GlobalPosition eye = default, last = m.transform.position.ToGlobalPosition(); var way = Flatly(m.transform.forward); float over = -1f, now = 0f; var turn = new Soft(0.8f);
            yield return Take("ship_run_" + which, 11f, s =>
            {
                now = s;
                if (m != null && !m.disabled)
                {
                    last = m.transform.position.ToGlobalPosition(); way = turn.Way(Flatly(m.transform.forward));
                    var at = m.transform.position; var e = at - way * 10.5f + Vector3.Cross(Vector3.up, way) * (o * 2.5f) + Vector3.up * 1.1f; e.y = Mathf.Max(e.y, Datum.LocalSeaY + 2.4f); eye = e.ToGlobalPosition();
                    return new View(e, at + way * 45f + Vector3.up * 0.6f, 46f);
                }
                if (over < 0f) over = s;
                var stays = eye.ToLocalPosition() - way * (150f * Ease((s - over) / 1.4f)) + Vector3.up * (15f * Ease((s - over) / 1.6f));
                return new View(stays, Vector3.Lerp(last.ToLocalPosition(), ship != null ? ship.transform.position + Vector3.up * 9f : last.ToLocalPosition(), Ease((s - over) / 0.7f)), 46f);
            }, until: () => over >= 0f && now - over > 3.4f, shadows: 700f, hand: 1.3f, subject: () => ship != null ? (ship.transform.position + Vector3.up * 10f, Vector3.Distance(ship.transform.position, last.ToLocalPosition())) : ((Vector3, float)?)null);
        }

        // ---------- 3: motherships of the computer's, on both sides ----------

        private IEnumerator Duel(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            var air = def.aircraftParameters.StandardLoadouts.First(l => l.Name.Contains("air superiority")).loadout;
            Aircraft a = null!, theirs = null!, friend = null!;
            // ours and a friendly one side by side, theirs 46 km ahead: both of those fly by themselves (and at about this height: from higher up they would go down to it first)
            yield return Mothership(def, hq, Km(66f, -8f, 3000f), 0f, Pods(sets, Hammerheads.Interceptor, Hammerheads.Interceptor, Hammerheads.A2A, Hammerheads.A2A), x => a = x);
            if (a == null) yield break;
            float o = Sunny(a.transform);
            yield return Mothership(def, hq, (Beside(a.transform, -o * 165f, 14f, -70f)).ToGlobalPosition(), 0f, air, x => friend = x, mine: false);
            yield return Mothership(def, foe, Km(67f, 38f, 3200f), 180f, air, x => theirs = x, mine: false);
            if (friend == null || theirs == null) yield break;
            Line($"  three motherships: ours, {friend.pilots[0].currentState?.GetType().Name} beside it, {theirs.pilots[0].currentState?.GetType().Name} on the other side");
            IEnumerator Knowing()
            {
                while (a != null && !a.disabled)
                {
                    foreach (var u in UnitRegistry.allAircraft.Where(x => x != null && !x.disabled && (x == a || x == friend || x == theirs || Flight.Find(x, out _, out _))).ToList()) (u.NetworkHQ == hq ? foe : hq).RpcUpdateTrackingInfo(u.persistentID);
                    yield return new WaitForSeconds(1.5f);
                }
            }
            StartCoroutine(Knowing());
            var t = a.transform;
            // two of them, and their drones drop out
            var deck = a.GetComponent<Deck>();
            IEnumerator Mine() { yield return new WaitForSeconds(1.2f); foreach (var b in deck.Bays.Where(b => b.Usable && b.Loaded).ToList()) { yield return LaunchOne(a, b); yield return new WaitForSeconds(0.45f); } }
            StartCoroutine(Mine());
            yield return Take("duel_pair", 6.5f, s => { float k = s / 6.5f; return new View(Beside(t, o * Mathf.Lerp(120f, 85f, k), Mathf.Lerp(-12f, -26f, k), Mathf.Lerp(330f, 290f, k)), Beside(t, -o * 62f, Mathf.Lerp(2f, -14f, k), -20f), Mathf.Lerp(23f, 25f, k)); }, shadows: 900f, hand: 1f);
            var tt = theirs.transform;
            Time.timeScale = 2f;
            for (float w = Time.time; Time.time - w < 40f && (Flight.Of(theirs)?.Out.Count ?? 0) < 1;) yield return new WaitForFixedUpdate();
            Time.timeScale = 1f;
            float oo = -Sunny(tt);
            yield return Take("duel_enemy", 6f, s => { float k = s / 6f; return new View(Beside(tt, oo * Mathf.Lerp(210f, 150f, k), Mathf.Lerp(-46f, -34f, k), Mathf.Lerp(300f, 215f, k)), Beside(tt, 0f, Mathf.Lerp(0f, -5f, k), 0f), Mathf.Lerp(15.5f, 17f, k), 0f, 0.06f); }, shadows: 700f, hand: 1.2f, subject: () => tt != null ? (tt.position, Flight.Of(theirs)?.Out.Count ?? 0) : ((Vector3, float)?)null);
            // and then drone against drone
            int shots = 0, ends = 0; float t0 = Time.time, next = 0f;
            Time.timeScale = 2f;
            while (Time.time - t0 < 260f && ends < 5 && theirs != null)
            {
                bool Hammerhead(Unit? u) => u is Aircraft x && !x.disabled && Flight.Find(x, out _, out _);
                var missiles = UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled).Select(m => (m, at: m.targetID.TryGetUnit(out var u) ? u : null)).Where(x => Hammerhead(x.at)).ToList();
                if (shots < 2 && missiles.FirstOrDefault(x => x.m.timeSinceSpawn < 0.4f && x.m.NetworkHQ == hq && Hammerhead(x.m.owner)).m is Missile fresh && fresh.owner is Aircraft by)
                {
                    shots++;
                    yield return Chased("duel_fire_" + shots, by, fresh, 3.6f, 15f, 26f, 4f, 36f);
                    Time.timeScale = 2f;
                }
                var close = missiles.Where(x => Vector3.Distance(x.m.transform.position, x.at!.transform.position) < 1500f && x.m.timeSinceSpawn > 1.5f).OrderBy(x => x.at!.NetworkHQ == foe ? 0 : 1).FirstOrDefault();
                if (close.m != null)
                {
                    ends++;
                    var m = close.m; var c = ((Aircraft)close.at!).transform; var craft = (Aircraft)close.at!; float side = Sunny(c); Vector3 last = m.transform.position, was = c.position, way = Flatly(c.forward); float over = -1f, now = 0f; bool died = false; var turn = new Soft(1.4f); var to = new Soft(0.25f); var fall = new Soft(0.4f);
                    yield return Take($"duel_end_{ends}", 7f, s =>
                    {
                        now = s;
                        if (m != null && !m.disabled) last = m.transform.position; else if (over < 0f) over = s;
                        if (craft != null && !craft.disabled && c != null) { was = fall.At(c.position, craft.rb.linearVelocity); way = turn.Way(Flatly(c.forward)); } else { died = true; if (c != null) was = fall.At(c.position); }
                        return new View(was + Vector3.Cross(Vector3.up, way) * (side * 30f) - way * 52f + Vector3.up * 9f, was + to.At(Vector3.ClampMagnitude(last - was, 60f) * 0.2f), 24f);
                    }, until: () => over >= 0f && now - over > (died ? 2.4f : 1f), shadows: 400f, hand: 1.4f, subject: () => c != null ? (c.position, Vector3.Distance(last, was)) : ((Vector3, float)?)null);
                    Line($"  duel_end_{ends}: a Hammerhead of {(craft != null ? craft.NetworkHQ?.faction?.factionName : "?")} {(died ? "is shot down" : "gets away")}");
                    Time.timeScale = 2f;
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: ours {Flight.Of(a)?.Out.Count ?? 0}, the friendly one's {Flight.Of(friend)?.Out.Count ?? 0}, theirs {Flight.Of(theirs)?.Out.Count ?? 0} out; {missiles.Count} missiles at Hammerheads"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Release();
        }

        // ---------- 4: what the pilot sees ----------

        /// <summary>The column on the map, and all six are told to hunt there; and the page of classes, one after the other.</summary>
        private IEnumerator Displays(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(46.2f, 21f, 2300f), 0f, Six(sets, Hammerheads.Hive, Hammerheads.Decoy), x => a = x);
            if (a == null) yield break;
            var units = Reinforce(foe, 46.6f, 36.9f, 1.3f, 2, halt: true);
            yield return Level(2f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!; f.Give(Order.Escort);
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            IEnumerator Seeing() { while (a != null && !a.disabled) { See(hq, units); yield return new WaitForSeconds(1.5f); } }
            StartCoroutine(Seeing());
            // (while it films, the game's own screen is small and plain: here that is the picture)
            LightProfile.Wanted = false;
            (CinemaProfile.Larger, CinemaProfile.Clouds, CinemaProfile.Wanted) = (1f, 0.5f, true);
            yield return new WaitForSeconds(9f);
            // (as on a smaller screen, where it is larger: a film is looked at on a phone, too)
            IEnumerator Larger()
            {
                while (a != null && !a.disabled)
                {
                    foreach (var c in FindObjectsByType<UnityEngine.UI.CanvasScaler>(FindObjectsSortMode.None)) if (c.name == "Hammerhead orders" && c.referenceResolution.y > 1000f)
                        {
                            c.referenceResolution = new Vector2(1130f, 636f);
                            // (and nearer to the middle of the picture)
                            var ring = (RectTransform)c.transform.Find("Wheel"); var said = (RectTransform)c.transform.Find("Said"); var under = said.anchoredPosition - ring.anchoredPosition;
                            ring.anchoredPosition = new Vector2(325f, 20f); said.anchoredPosition = ring.anchoredPosition + under;
                        }
                    yield return null;
                }
            }
            StartCoroutine(Larger());
            Vector2 Way(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad)) * 0.85f;
            if (Scene("map"))
            {
                var map = SceneSingleton<DynamicMap>.i;
                map.Maximize();
                yield return For(1f);
                var middle = Middle(units).ToGlobalPosition(); var here = a.GlobalPosition();
                map.SetMapTarget(new GlobalPosition((middle.x + here.x) / 2f, 0f, (middle.z + here.z) / 2f));
                Line($"  the map's zoom is {map.GetZoomLevel():0.0}");
                yield return For(2f);
                IEnumerator There()
                {
                    yield return For(0.7f);
                    MapOrders.TestSpot = middle;
                    Wheel.TestHold = true; yield return For(0.45f);
                    Wheel.TestPoint = Way(120f); yield return For(0.18f); Wheel.TestPoint = Way(180f); yield return For(0.18f); Wheel.TestPoint = Way(240f); yield return For(0.9f);
                    Wheel.TestHold = false; yield return For(0.3f);
                    (Wheel.TestPoint, MapOrders.TestSpot) = (null, null);
                    Line("  told on the map: " + Wheel.Said.Replace('\n', ';'));
                }
                yield return OnScreen("ui_map", 5f, There());
                map.Minimize();
                yield return For(1f);
            }
            if (Scene("rearm"))
            {
                IEnumerator As()
                {
                    yield return For(0.4f);
                    Wheel.TestHold = true; yield return For(0.35f);
                    Wheel.TestPoint = Way(180f);
                    for (float end = Time.unscaledTime + 3f; Wheel.Offers.Count == 0 && Time.unscaledTime < end;) yield return null;
                    yield return For(0.35f);
                    int n = Wheel.Offers.Count;
                    for (int i = 1; i < n; i++) { Wheel.TestPoint = Way(180f + i * 360f / Mathf.Max(n, 1)); yield return For(0.2727f); }
                    yield return For(0.8f);
                    Wheel.TestHold = false; yield return For(0.2f);
                    Wheel.TestPoint = null;
                    Line($"  {n} places on the page of classes; " + Wheel.Said.Replace('\n', ';'));
                }
                yield return OnScreen("ui_rearm", 7.5f, As());
            }
            (CinemaProfile.Wanted, LightProfile.Wanted) = (false, true);
            cams.SwitchState(cams.orbitState);
            Release();
        }

        // ---------- 5: home ----------

        private IEnumerator Homing(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(45f, 8f, 2800f), 20f, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(4f);
            var t = a.transform; float o = Sunny(t); var deck = a.GetComponent<Deck>();
            Deck.TestReload = 12f;
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(6f);
            Empty(drones, null);
            var done = new HashSet<string>(); Deck.Lane? filmed = null;
            for (float wall = Time.realtimeSinceStartup + (Draft ? 400f : 3000f); Time.realtimeSinceStartup < wall && deck.Aboard < InAll && !a.disabled;)
            {
                int near = deck.Coming.Count(c => c.Guided && c.Leg >= 1 && c.Off < 3f) + deck.Bays.Count(b => b.Arm.Now == RecoveryArm.Phase.Carrying);
                if (Scene("homefar") && near >= 3 && done.Add("far"))
                {
                    // all of them under their pods at the same time, from far away
                    yield return Take("home_far", 6f, s => { float k = s / 6f; return new View(Beside(t, o * Mathf.Lerp(250f, 225f, k), Mathf.Lerp(-34f, -20f, k), Mathf.Lerp(70f, 20f, k)), Beside(t, o * 9f, -6f, -10f), Mathf.Lerp(14f, 12f, k), 0f, 0.08f); }, shadows: 700f, hand: 1.1f);
                    break;
                }
                var lane = filmed ?? deck.Lanes.Where(l => l.Pods && l.For != null && l.For.Arm.Out).FirstOrDefault(l => t.InverseTransformPoint(l.For!.Arm.ClampAt).x * o > 0f);
                var pod = lane?.For;
                Time.timeScale = pod != null && pod.Arm.Out ? 1f : 2.5f;
                if (Scene("home") && pod != null && pod.Arm.Out && lane!.Active is RecoveryPilot pilot && pilot.Leg >= 2 && pilot.Off < 0.5f && Vector3.Distance(pilot.Drone.transform.position, pod.Arm.ClampAt) < 2.6f)
                {
                    filmed = lane;
                    float caught = -1f, now = 0f; var hang = pod.Hardpoint.transform;
                    // bolted into the roof of the pod, looking down: the drone comes, the clamp shuts, and up it comes until it fills the picture
                    yield return Take("bay_cam", 14f, s =>
                    {
                        now = s; if (caught < 0f && pod.Arm.Now == RecoveryArm.Phase.Carrying) caught = s;
                        return new View(hang.position + t.forward * 3.9f - t.up * 1.35f, Vector3.Lerp(pod.Arm.ClampAt, hang.position - t.up * 9f - t.forward * 0.6f, 0.35f), 66f);
                    }, until: () => caught > 0f && !pod.Arm.Out, shadows: 90f, mount: 0.8f);
                    break;
                }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Deck.TestReload = 0f;
            Release();
        }
    }
}

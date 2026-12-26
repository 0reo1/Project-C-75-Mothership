// The self-test for the newer classes, each in what it is for:
//   * swarm: two of them against a column of ten trucks;
//   * ships: four Ship Killers against a corvette, then a destroyer, at sea;
//   * scout: two of them out ahead of the Mercator, and trucks nobody knows of;
//   * intercept: two Interceptors, and three aircraft on their way from 40 km;
//   * decoy: a radar air defence ahead, once with two Decoys and once without: at whom it shoots.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>A loadout with pods only: these, one after the other.</summary>
        private static Loadout Pods(HardpointSet[] sets, params string[] kinds)
        {
            int k = 0;
            return new Loadout(sets.Select(s => new Loadout.Mount(StealthPods.Is(s) && k < kinds.Length && kinds[k++] is string kind && kind != "" ? StealthPods.Mounts.First(m => m.jsonKey == kind + StealthPods.KeySuffix) : null!)).ToList());
        }

        /// <summary>A drone from below with its bays open.</summary>
        private IEnumerator Underneath(Aircraft drone, string name)
        {
            for (float end = Time.time + 1.2f; Time.time < end && drone != null;) { foreach (var s in drone.weaponManager.hardpointSets) foreach (var h in s.hardpoints) h.SpringOpenBayDoors(); yield return null; }
            if (drone == null) yield break;
            var t = drone.transform;
            Line($"  its bays: {string.Join("; ", drone.weaponManager.hardpointSets.Select(s => $"{s.name} {string.Join(", ", s.hardpoints.Select(h => string.Join("+", h.transform.GetComponentsInChildren<Weapon>().Select(w => { var p = t.InverseTransformPoint(w.transform.position); return $"{w.info.weaponName} ({p.x:0.00},{p.y:0.00},{p.z:0.00})"; }))))}"))}");
            yield return Still(name + " from below", t, new Vector3(1.6f, -4.2f, 3.2f), new Vector3(0f, -0.3f, -0.4f), 48f);
            yield return Still(name + " bays", t, new Vector3(0f, -4.5f, -0.4f), new Vector3(0f, 0f, -0.39f), 52f);
        }

        /// <summary>A picture of something that flies, from a place beside it: with the world standing still, or it would be gone from there.</summary>
        private IEnumerator Still(string name, Transform of, Vector3 eye, Vector3 at, float fov)
        {
            float was = Time.timeScale;
            Time.timeScale = 0f;
            yield return null; yield return null;
            if (of != null) yield return Picture(name, of.TransformPoint(eye), of.TransformPoint(at), fov);
            Time.timeScale = was;
        }

        /// <summary>Pictures to show to others are wanted: a clear sky, no HUD.</summary>
        private static bool ForShow => Plugin.SelfTestParts.Value.Contains("pictures") || Filming;

        /// <summary>A drone and what it has just let go of, from the side.</summary>
        private IEnumerator Shows(string name, Aircraft by, Missile m)
        {
            if (!ForShow || by == null || m == null) yield break;
            if (Taking) { yield return Fires(name, by, m); yield break; }
            float was = Time.timeScale;
            Time.timeScale = 0f;
            yield return null; yield return null;
            Vector3 along = Vector3.ProjectOnPlane(by.transform.forward, Vector3.up).normalized, beside = Vector3.Cross(Vector3.up, along), centre = Vector3.Lerp(by.transform.position, m.transform.position, 0.5f);
            float room = Mathf.Max(11f, Vector3.Distance(by.transform.position, m.transform.position) * 0.85f);
            yield return Picture(name, centre + beside * room + along * room * 0.8f + Vector3.up * room * 0.25f, centre, 50f);
            Time.timeScale = was;
        }

        /// <summary>With "cinema" or "pictures" as the game itself draws it, to show it to others; else a plain one, to look at.</summary>
        private IEnumerator Picture(string name, Vector3 eye, Vector3 at, float fov)
        {
            if (!Plugin.SelfTestParts.Value.Contains("cinema") && !ForShow) { yield return Snap(name, eye, at, fov); yield break; }
            Hour(16.2f);
            // (from outside: in the cockpit the game draws its HUD into the picture)
            var cams = SceneSingleton<CameraStateManager>.i;
            if (_player != null && _player.Aircraft != null && cams.currentState != cams.orbitState) { cams.SetFollowingUnit(_player.Aircraft); cams.SwitchState(cams.orbitState); yield return null; yield return null; }
            yield return Shot(name.Replace(' ', '_'), eye, at, fov);
        }

        /// <summary>How the game's pilot is going about its target: which way of attacking, how far off, how high, how far to the side.</summary>
        private static string How(Drone d)
        {
            if (!(d.Craft?.pilots[0]?.currentState is AIPilotCombatModes c)) return "";
            var prey = Flight.PreyOf(d.Craft);
            string at = prey == null ? "no target" : $"{Vector3.Distance(prey.transform.position, d.Craft.transform.position) / 1000f:0.0} km off, {d.Craft.transform.position.y - prey.transform.position.y:0} m above it, {Vector3.Angle(prey.transform.position - d.Craft.transform.position, d.Craft.transform.forward):0} degrees to the side";
            return $"{d.Number}: {HarmonyLib.AccessTools.Field(typeof(AIPilotCombatModes), "attackMode").GetValue(c)}, {at}, {d.Craft.speed:0} m/s";
        }

        private static bool Land(Vector3 at, out RaycastHit hit) => Physics.Raycast(at + Vector3.up * 3000f, Vector3.down, out hit, 20000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) && hit.normal.y > 0.97f && hit.point.y > Datum.LocalSeaY + 2f;

        /// <summary>Turns the Mercator to where there is flat land so far ahead: the middle of it, and the ways ahead and to the right.</summary>
        private IEnumerator Landward(Aircraft a, float away, System.Action<GlobalPosition, Vector3, Vector3> then)
        {
            Vector3 Way(float bearing) => Quaternion.Euler(0f, bearing, 0f) * Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized;
            float best = Enumerable.Range(0, 24).Select(i => (i + 1) / 2 * (i % 2 == 0 ? 15f : -15f)).OrderByDescending(b => Mathf.Min(20, Enumerable.Range(0, 30).Count(k => Land(a.transform.position + Way(b) * (away - 1000f + k % 6 * 500f) + Way(b + 90f) * (k / 6 * 600f - 1200f), out _))) - Mathf.Abs(b) * 0.05f).First();
            Vector3 ahead = Way(best);
            var middle = (a.transform.position + ahead * away).ToGlobalPosition();
            Time.timeScale = 2.5f;
            for (float t = Time.time; Time.time - t < 200f && Vector3.Angle(Vector3.ProjectOnPlane(a.transform.forward, Vector3.up), ahead) > 4f;) { TestPilot.Take(a).Bank = 28f * Mathf.Sign(Vector3.SignedAngle(a.transform.forward, ahead, Vector3.up)); yield return new WaitForFixedUpdate(); }
            TestPilot.Take(a).Bank = 0f;
            Time.timeScale = 1f;
            Line($"  turned by {best:0} degrees towards land");
            then(middle, ahead, Vector3.Cross(Vector3.up, ahead));
        }

        private IEnumerator InterceptTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.Interceptor, Hammerheads.Interceptor), 2500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line($"  each with {Arms(drones[0]).arms}; the drone weighs {drones[0].GetMass():0} kg");
            yield return Underneath(drones[0], "interceptor");
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            Encyclopedia.Lookup.TryGetValue("trainer", out var kind);
            Vector3 ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            var foes = new List<Aircraft>();
            for (int k = 0; k < 3; k++) foes.Add(NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, kind.unitPrefab, new Loadout(), 0.6f, default, (a.transform.position + ahead * 39000f + right * (k * 1500f - 1500f) + Vector3.up * 800f).ToGlobalPosition(), Quaternion.LookRotation(-ahead, Vector3.up), -ahead * 190f, null!, enemy, "Self-test foe " + k, 0.3f, 0.3f));
            yield return new WaitForSeconds(0.5f);
            var shots = new HashSet<Missile>(); float t0 = Time.time, seen = 0f, next = 0f; bool shown = false, let = false; float first = 0f;
            Time.timeScale = 2f;
            while (Time.time - t0 < 200f && foes.Any(u => u != null && !u.disabled) && f.Out.Count > 0)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in foes) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && m.definition.jsonKey == Missiles.Aam && !shots.Contains(m)).ToList())
                {
                    shots.Add(m);
                    if (m.targetID.TryGetUnit(out var at) && at != null) { float far = Vector3.Distance(at.transform.position, m.transform.position); if (shots.Count == 1) first = far; Line($"  {Time.time - t0:0} s: AAM-32 {shots.Count} at one {far / 1000f:0.0} km away"); }
                }
                if (ForShow && !let && shots.FirstOrDefault(m => m != null && !m.disabled && m.timeSinceSpawn > 0.3f) is Missile fresh && fresh.owner is Aircraft from) { let = true; yield return Shows("interceptor fires", from, fresh); }
                if (!shown && shots.FirstOrDefault(m => m != null && !m.disabled && m.timeSinceSpawn > 3f) is Missile fast) { shown = true; Line($"  the first one flies {fast.speed:0} m/s after 3 s"); yield return Still("aam32", fast.transform, new Vector3(6f, 1.5f, 4f), Vector3.zero, 50f); Time.timeScale = 2f; }
                if (Time.time - t0 > next) { next += 25f; Line($"    {Time.time - t0:0} s: {foes.Count(u => u != null && !u.disabled)} left; {List(f)}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            int gone = foes.Count(u => u == null || u.disabled);
            Line($"  {gone} of {foes.Count} shot down with {shots.Count} AAM-32 in {Time.time - t0:0} s; the first launched from {first / 1000f:0.0} km");
            if (gone < 2) Fail($"the Interceptors shot down only {gone} of {foes.Count}");
            if (first < 25000f) Fail($"the first AAM-32 was launched from only {first / 1000f:0.0} km");
            foreach (var u in foes) if (u != null) { foreach (var p in u.partLookup) if (p != null) Destroy(p.gameObject); Destroy(u.gameObject); }
            Release();
        }

        private static readonly AccessTools.FieldRef<BulletSim, Unit> Shooter = AccessTools.FieldRefAccess<BulletSim, Unit>("owner");
        /// <summary>Away with a unit, and with what its guns still have in the air: the game looks for who fired it.</summary>
        private static void Sweep(Unit unit)
        {
            foreach (var shells in FindObjectsByType<BulletSim>(FindObjectsSortMode.None)) if (Shooter(shells) == unit) Destroy(shells.gameObject);
            Destroy(unit.gameObject);
        }

        private IEnumerator DecoyTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var kind = (VehicleDefinition)Encyclopedia.Lookup["RadarSAM1"];
            var results = new List<(int mother, int decoy, float first)>(); bool ahead_ = false;
            foreach (bool with in new[] { true, false })
            {
                Aircraft? made = null;
                Release();
                yield return Spawn(def, _player, hq, home, with ? Pods(sets, Hammerheads.Decoy, Hammerheads.Decoy) : Pods(sets), x => made = x, new Vector3(0f, 1800f, 0f));
                if (made == null) { Fail("no Mercator for the Decoys"); yield break; }
                var a = made;
                Hold(a);
                TestPilot.Take(a).Speed = 170f;
                yield return Level(3f);
                Vector3 ahead = default, right = default; GlobalPosition middle = default;
                yield return Landward(a, 42000f, (m, x, y) => (middle, ahead, right) = (m, x, y));
                var drones = new List<Aircraft>();
                if (with)
                {
                    yield return Out(a, drones);
                    Line($"  Decoys: radar signature {string.Join(", ", drones.Select(d => $"{d.RCS:0.###}"))} (the Mercator's {a.RCS:0.0}), a Hammerhead has {drones[0].definition.radarSize}; {Arms(drones[0]).arms}");
                    yield return Underneath(drones[0], "decoy");
                }
                var f = Flight.Of(a);
                Time.timeScale = 2.5f;
                float outSince = Time.time; var on = new Dictionary<Aircraft, float>();
                void Fits()
                {
                    foreach (var d in drones) if (d != null && !d.disabled && d.RCS > 1f && !on.ContainsKey(d))
                    {
                        on[d] = Time.time - outSince;
                        float far = Vector3.Distance(d.transform.position, a.transform.position), other = drones.Where(o => o != null && o != d && on.ContainsKey(o)).Select(o => Vector3.Distance(o.transform.position, d.transform.position)).DefaultIfEmpty(float.MaxValue).Min();
                        Line($"  after {on[d]:0} s a Decoy puts its disguise on, {far / 1000f:0.0} km from the Mercator{(other < 1e6f ? $", {other / 1000f:0.0} km from the other one" : "")}");
                        if (far < 3900f || other < 1400f) Fail("two C-75s on top of each other");
                    }
                }
                Fits();
                for (float t1 = Time.time; Time.time - t1 < 55f;) { Fits(); yield return new WaitForSeconds(0.2f); }
                var sams = new List<GroundVehicle>();
                for (int ring = 0; ring < 120 && sams.Count < 2; ring++)
                {
                    float angle = ring * 2.4f, away = 330f * Mathf.Sqrt(ring);
                    if (Land(middle.ToLocalPosition() + ahead * (Mathf.Cos(angle) * away) + right * (Mathf.Sin(angle) * away), out var hit)
                        && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(-ahead, Vector3.up), Vector3.zero, enemy, "Self-test SAM " + ring, 1f, true, null!) is GroundVehicle one && one != null) sams.Add(one);
                }
                if (sams.Count == 0) { Fail("no ground for the air defence"); yield break; }
                Line($"  {(with ? "With two Decoys" : "Without")}: {sams.Count} {kind.unitName} {Vector3.Distance(sams[0].transform.position, a.transform.position) / 1000f:0} km ahead{(with ? "; " + string.Join("; ", f!.Out.Select(d => $"{d.Number} {d.Now} {Rel(a, d.Craft)}")) : "")}");
                var shots = new HashSet<Missile>(); int mother = 0, decoy = 0; float t0 = Time.time, first = -1f, next = 0f;
                while (Time.time - t0 < 170f && a != null && !a.disabled && Vector3.Distance(a.transform.position, sams[0] != null ? sams[0].transform.position : a.transform.position) > 6000f)
                {
                    foreach (var p in a.partLookup) if (p != null) p.hitPoints = 1e7f;
                    Fits();
                    foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && m.NetworkHQ == enemy && !shots.Contains(m) && m.targetID.IsValid).ToList())
                    {
                        shots.Add(m);
                        if (m.targetID.Equals(a.persistentID)) { mother++; if (first < 0f) { first = Vector3.Distance(m.transform.position, a.transform.position); Line($"  {Time.time - t0:0} s: the first at the Mercator, from {first / 1000f:0.0} km"); } }
                        else if (drones.Any(d => d != null && m.targetID.Equals(d.persistentID))) { decoy++; if (decoy == 1) ahead_ = mother == 0 && Vector3.Distance(m.transform.position, a.transform.position) > 17000f; if (decoy == 1) Line($"  {Time.time - t0:0} s: the first at a Decoy, the Mercator is {Vector3.Distance(m.transform.position, a.transform.position) / 1000f:0.0} km away"); }
                    }
                    if (Time.time - t0 > next) { next += 40f; Line($"    {Time.time - t0:0} s: at the Mercator {mother}, at Decoys {decoy}; {(f == null ? "" : List(f))}"); }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                results.Add((mother, decoy, first));
                Line($"  {(with ? "With two Decoys" : "Without")}: {mother} missiles at the Mercator{(first >= 0f ? $", the first from {first / 1000f:0.0} km" : "")}, {decoy} at the Decoys");
                foreach (var u in sams) if (u != null) Destroy(u.gameObject);
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled).ToList()) Away(m);
                yield return new WaitForSeconds(2f);
            }
            // what is promised: they are shot at first, while the Mercator is still out of reach, and the first missiles are gone. Later it is shot at as ever.
            if (results.Count == 2 && results[0].decoy < 2) Fail($"only {results[0].decoy} missiles went at the Decoys");
            if (results.Count == 2 && !ahead_) Fail("the Decoys weren't shot at first, with the Mercator still far away");
            Release();
        }

        /// <summary>The drones in the liveries there are: they have to wear what the Mercator wears.</summary>
        private IEnumerator DroneLiveryTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var options = new List<(LiveryKey key, string label)>();
            LoadoutSelector.GetLiveryOptions(options, def, hq.faction.factionName, true);
            var all = def.aircraftParameters.liveries.Select((l, i) => (key: new LiveryKey(i), label: l.name)).Concat(options.Where(o => o.key.Type != LiveryKey.KeyType.Builtin)).Take(5).ToList();
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the drones' liveries"); yield break; }
            var a = made;
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(3f);
            void Say(string s) => Line("    " + s);
            PaintShop.Done += Say;
            // they come out painted: in the first second of each, no picture in the game's own paint
            var bare = new Dictionary<Aircraft, (float since, int pictures, int dark)>(); bool look = true;
            IEnumerator Watch()
            {
                var before = new HashSet<Aircraft>(UnitRegistry.allAircraft);
                while (look)
                {
                    yield return new WaitForEndOfFrame();
                    foreach (var x in UnitRegistry.allAircraft)
                    {
                        if (x == null || before.Contains(x) || x.definition.jsonKey != Plugin.DroneKey) continue;
                        if (!bare.TryGetValue(x, out var b)) b = (Time.time, 0, 0);
                        if (Time.time - b.since < 1f) bare[x] = (b.since, b.pictures + 1, b.dark + (DronePaint.Unpainted(x) > 0 ? 1 : 0));
                    }
                }
            }
            StartCoroutine(Watch());
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            yield return new WaitForSeconds(1.5f);
            look = false;
            Line($"  pictures in the game's own paint, of those in the first second: {string.Join(", ", bare.Values.Select(b => $"{b.dark} of {b.pictures}"))}");
            if (bare.Count == 0 || bare.Values.Any(b => b.dark > 0)) Fail("a drone comes out in the game's own paint");
            var f = Flight.Of(a)!;
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            Time.timeScale = 2f;
            yield return new WaitForSeconds(45f);
            Time.timeScale = 1f;
            var seen = new HashSet<Texture>();
            for (int k = 0; k < all.Count; k++)
            {
                a.SetLiveryKey(all[k].key);
                float t0 = Time.realtimeSinceStartup;
                Texture? Wears(Aircraft d) => d.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.name.StartsWith("UCAV1_skin") && m.HasProperty("_Livery")).Select(m => m.GetTexture("_Livery")).FirstOrDefault();
                yield return new WaitForSecondsRealtime(1.5f);
                for (; Time.realtimeSinceStartup - t0 < 20f && !drones.All(d => d == null || (Wears(d) is Texture t && t.name.StartsWith("Mercator pod 4") && !seen.Contains(t)));) yield return null;
                var worn = drones.Where(d => d != null).Select(Wears).Distinct().ToList();
                Line($"  \"{all[k].label}\": the drones wear {string.Join(", ", worn.Select(t => t == null ? "nothing" : t.name))} after {Time.realtimeSinceStartup - t0:0.0} s; painted: {DronePaint.Painted}");
                if (worn.Count != 1 || worn[0] == null || !worn[0]!.name.StartsWith("Mercator pod 4") || !seen.Add(worn[0]!)) Fail($"the drones don't wear \"{all[k].label}\"");
                var one = f.Out.OrderBy(d => d.Slot).First().Craft;
                yield return new WaitForSecondsRealtime(0.5f);
                Line($"    on it: {Markings.On(one)}; how light: {Markings.Tones(one)}");
                yield return Still($"drone livery {k} above", one.transform, new Vector3(4.5f, 5.5f, 6.5f), new Vector3(0f, 0f, -0.5f), 48f);
                yield return Still($"drone livery {k} below", one.transform, new Vector3(-4f, -5f, 6f), new Vector3(0f, 0f, -0.5f), 48f);
                yield return Still($"drone livery {k} tail", one.transform, new Vector3(-2.6f, 2.2f, -7.5f), new Vector3(0f, 0f, -2.2f), 42f);
                yield return Still($"drone livery {k} beside", a.transform, new Vector3(250f, 45f, 125f), new Vector3(150f, 20f, 70f), 40f);
            }
            Release();
            yield return new WaitForSeconds(1f);

            // and without any pods: what the drones in the bays wear is not the Mercator's livery
            var podless = Loadout(sets, full: true);
            for (int i = StealthPods.StockSets; i < podless.mounts.Count; i++) podless.mounts[i] = NuclearOption.SavedMission.Loadout.Mount.Empty;
            yield return Spawn(def, _player, hq, home, podless, x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator without pods"); yield break; }
            Hold(made);
            var desert = all[Mathf.Min(1, all.Count - 1)];
            made.SetLiveryKey(desert.key);
            yield return new WaitForSecondsRealtime(6f);
            var inside = made.GetComponent<Deck>().Bays.Where(b => b.Unit != null).SelectMany(b => b.Unit.GetComponentsInChildren<MeshRenderer>(true)).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.name.StartsWith("UCAV1_skin")).Select(m => m.GetTexture("_Livery").name).Distinct().ToList();
            Line($"  without pods, \"{desert.label}\": the {made.GetComponent<Deck>().Bays.Count(b => b.Unit != null)} drones in the bays wear {string.Join(", ", inside)}");
            if (inside.Count != 1 || !inside[0].StartsWith($"{PaintShop.Ours}{DronePaint.Place}: ") || inside[0].Contains("UCAV1")) Fail("drones in a Mercator without pods don't wear its livery");
            PaintShop.Done -= Say;
            Release();
        }

        /// <summary>
        /// "settings": what a player changes while the game runs counts at once, for everything there is, and goes back to what it was. And the drones' paint: a drone that
        /// was hit still shows it, and one that has lost its Mercator still wears it.
        /// </summary>
        private IEnumerator SettingsTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Release();
            // the cinematic graphics are on when the game reads the player's settings, or when he changes one in its menu
            LightProfile.Rest(true);
            yield return new WaitForSecondsRealtime(1f);
            bool quick = CinemaProfile.Quick;
            CinemaProfile.Quick = true;
            var menu = HarmonyLib.AccessTools.Field(typeof(GraphicsHelper), "_mipmapLevel");
            int level = PlayerSettings.graphics.MipmapLevel; float shapes = QualitySettings.lodBias;
            QualitySettings.lodBias = 1.3f;
            Plugin.Cinematic.Value = true;
            yield return new WaitForSecondsRealtime(1.5f);
            float on = QualitySettings.lodBias;
            QualitySettings.lodBias = 2.7f;
            yield return new WaitForSecondsRealtime(1.5f);
            float again = QualitySettings.lodBias;
            Plugin.Cinematic.Value = false;
            yield return new WaitForSecondsRealtime(1f);
            Line($"Shapes at 1.3, {on} with the cinematic graphics; set to 2.7 meanwhile: {again} with them, {QualitySettings.lodBias} afterwards");
            if (on != 14f || again != 14f || QualitySettings.lodBias != 2.7f) Fail("switching the cinematic graphics off doesn't bring back what the player has set");
            QualitySettings.lodBias = shapes;
            // (to the very value it has here: that can't be told from the value itself)
            menu.SetValue(PlayerSettings.graphics, 2); GraphicsHelper.SetMipmapLimit(2);
            Plugin.Cinematic.Value = true;
            yield return new WaitForSecondsRealtime(1.5f);
            int best = QualitySettings.globalTextureMipmapLimit;
            menu.SetValue(PlayerSettings.graphics, best); GraphicsHelper.SetMipmapLimit(best);
            yield return new WaitForSecondsRealtime(1f);
            Plugin.Cinematic.Value = false;
            yield return new WaitForSecondsRealtime(1f);
            Line($"  textures at 2, {best} with the cinematic graphics; the player chooses {best} meanwhile: {QualitySettings.globalTextureMipmapLimit} afterwards");
            if (best == 2 || QualitySettings.globalTextureMipmapLimit != best) Fail("what the player chooses in the menu is lost when the cinematic graphics go off");
            menu.SetValue(PlayerSettings.graphics, level);
            HarmonyLib.AccessTools.Method(typeof(GraphicsHelper), "ApplyAll").Invoke(PlayerSettings.graphics, null);
            QualitySettings.lodBias = shapes;
            CinemaProfile.Quick = quick;
            LightProfile.Rest(false);

            // the computer's motherships
            var ours = def.aircraftParameters.StandardLoadouts.Where(l => l.Name.StartsWith("Mothership")).ToList();
            bool before = ours.All(l => !l.disabled);
            Plugin.ComputerCarriers.Value = false;
            bool none = ours.All(l => l.disabled);
            Plugin.ComputerCarriers.Value = true;
            Line($"The computer's {ours.Count} motherships: there {before}, switched off {none}, on again {ours.All(l => !l.disabled)}");
            if (ours.Count != 3 || !before || !none || ours.Any(l => l.disabled)) Fail("ComputerCarriers doesn't count while the game runs");

            // the paint
            Aircraft? made = null;
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => made = x, new Vector3(0f, 1500f, 0f));
            if (made == null) { Fail("no Mercator for the drones' paint"); yield break; }
            var a = made;
            Hold(a);
            TestPilot.Take(a).Speed = 170f;
            yield return Level(3f);
            var drones = new List<Aircraft>();
            yield return Out(a, drones);
            var f = Flight.Of(a)!;
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            IEnumerable<Material> Skins(Aircraft d) => d.partLookup.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<MeshRenderer>(true)).Concat(d.GetComponentsInChildren<MeshRenderer>(true)).Distinct().SelectMany(r => r.sharedMaterials).Where(m => m != null && m.name.StartsWith(DronePaint.Skin));
            bool Ours(Material m) => m.GetTexture(PodSkin.Livery) is Texture t && t != null && t.name.StartsWith($"{PaintShop.Ours}{DronePaint.Place}: ");
            string Told() => string.Join(", ", drones.Select(d => d == null || d.disabled ? "gone" : $"{Skins(d).Count(Ours)} of {Skins(d).Count()}"));
            bool All(bool painted) => drones.All(d => d == null || d.disabled || Skins(d).All(m => Ours(m) == painted));
            IEnumerator Until(bool painted, float most) { for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < most && !All(painted);) yield return null; }
            yield return Until(true, 40f);
            yield return new WaitForSeconds(5f);
            Line($"The drones' parts in the Mercator's livery: {Told()}; copies of their own: {drones.Where(d => d != null).Sum(d => Skins(d).Count(m => m.name.EndsWith("(Instance)")))}");
            if (!All(true)) Fail("the drones don't wear the Mercator's livery");
            var hit = drones.First(d => d != null && !d.disabled);
            foreach (var p in hit.partLookup.Where(p => p != null).ToList()) p.ApplyDamage(35f, 0f, 0f, 0f);
            int shown = Skins(hit).Count(m => m.HasProperty("_HitPoints") && m.GetFloat("_HitPoints") < 70f);
            yield return new WaitForSecondsRealtime(6f);
            int still = Skins(hit).Count(m => m.HasProperty("_HitPoints") && m.GetFloat("_HitPoints") < 70f);
            Line($"One is hit: {shown} parts show it at once, {still} six seconds later; its parts in the livery: {Skins(hit).Count(Ours)} of {Skins(hit).Count()}");
            if (shown == 0 || still < shown || !Skins(hit).All(Ours)) Fail("a drone that was hit doesn't show it, or not in its livery");
            yield return Still("settings hit", hit.transform, new Vector3(4.5f, 5.5f, 6.5f), new Vector3(0f, 0f, -0.5f), 48f);
            Plugin.DroneLivery.Value = false;
            yield return Until(false, 5f);
            yield return new WaitForSecondsRealtime(3f);
            Line($"DronesWearLivery off: {Told()}; the one that was hit still shows it on {Skins(hit).Count(m => m.HasProperty("_HitPoints") && m.GetFloat("_HitPoints") < 70f)} parts");
            if (!All(false)) Fail("with DronesWearLivery off some still wear it");
            Plugin.DroneLivery.Value = true;
            yield return Until(true, 20f);
            Line($"  on again: {Told()}");
            if (!All(true)) Fail("with DronesWearLivery on again some don't wear it");

            // without their Mercator, and with nobody else in that livery
            (int keep, float unworn) = (PaintShop.Keep, PaintShop.Unworn);
            (PaintShop.Keep, PaintShop.Unworn) = (0, 3f);
            a.pilots[0].ApplyDamage(1000f, 0f, 0f, 0f);
            a.DisableUnit();
            yield return new WaitForSecondsRealtime(25f);
            Line($"25 s after their Mercator was lost ({(a == null ? "gone" : a.disabled ? "disabled" : "still there")}): {Told()}");
            if (drones.All(d => d == null || d.disabled)) Fail("no drone is left to look at");
            else if (!All(true)) Fail("drones without their Mercator have lost their livery");
            (PaintShop.Keep, PaintShop.Unworn) = (keep, unworn);
            Release();
        }

        /// <summary>
        /// A Hive. First at a column it knows of: tanks and trucks, each with the tip that suits it. Then sent to a place where nobody is known to be, but is.
        /// Then told to attack two of six: not one Wasp may go to another.
        /// </summary>
        private IEnumerator HiveTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var soft = (VehicleDefinition)Encyclopedia.Lookup["HLT-FT"]; var hard = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null).OrderByDescending(v => v.armorTier).First();
            Line($"A Wasp: {WaspModel.Told}; against {soft.unitName} (tier {soft.armorTier}, takes {soft.damageTolerance}) {Wasp.Fit(Missiles.Piercing, soft.unitPrefab.GetComponent<Unit>()):0.00}/{Wasp.Fit(Missiles.Bursting, soft.unitPrefab.GetComponent<Unit>()):0.00}, against {hard.unitName} (tier {hard.armorTier}, takes {hard.damageTolerance})");
            string only = Plugin.SelfTestParts.Value;
            Clearance.Waits = !only.Contains("nowait");                         // ("nowait": as it was in the first 1.2 builds, to compare)
            foreach (string what in new[] { "known", "hidden", "told", "defended", "many" })
            {
                if (only.Contains("hive ") && !only.Contains("hive " + what)) continue;
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                yield return Airborne(def, hq, home, what == "known" ? Pods(sets, Hammerheads.Hive) : what == "many" ? new Loadout(sets.Select((s, i) => new Loadout.Mount(StealthPods.Is(s) ? StealthPods.Mounts.First(m => m.jsonKey == Hammerheads.Hive + StealthPods.KeySuffix) : s.name == "Rear Drop Bays" ? Mount(Hammerheads.Hive) : null!)).ToList()) : Pods(sets, Hammerheads.Hive, Hammerheads.Hive), Height(900f), (x, y, z) => (a, f, drones) = (x, y, z));
                if (f == null) yield break;
                if (what == "known")
                {
                    Line($"  a Hive has {Arms(drones[0]).arms}, {drones[0].weaponStations.Sum(s => s.Weapons.Count)} in {drones[0].weaponStations.Count} groups; it weighs {drones[0].GetMass():0} kg");
                    if (drones[0].weaponStations.Sum(s => s.Weapons.Count) != 12) Fail("a Hive hasn't twelve");
                    yield return Underneath(drones[0], "hive");
                }
                if (only.Contains("desert")) { a.SetLiveryKey(new LiveryKey(Enumerable.Range(0, def.aircraftParameters.liveries.Count).First(i => def.aircraftParameters.liveries[i].name.Contains("Desert")))); yield return new WaitForSecondsRealtime(4f); }
                foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
                Vector3 ahead = default, right = default; GlobalPosition middle = default;
                yield return Landward(a, 30000f, (m, x, y) => (middle, ahead, right) = (m, x, y));
                var units = new List<GroundVehicle>();
                int wanted = what == "many" ? 30 : 6; var sam = (VehicleDefinition)Encyclopedia.Lookup["RadarSAM1"]; var guns = (VehicleDefinition)Encyclopedia.Lookup["SPAAG1"];
                for (int ring = 0; ring < 900 && units.Count < wanted; ring++)
                {
                    var type = what == "defended" ? new[] { sam, sam, guns, soft, soft, hard }[units.Count] : units.Count % 3 == 2 ? hard : soft;
                    float angle = ring * 2.4f, away = 170f * Mathf.Sqrt(ring);
                    if (Land(middle.ToLocalPosition() + ahead * (Mathf.Cos(angle) * away) + right * (Mathf.Sin(angle) * away), out var hit) && units.All(u => Vector3.Distance(u.transform.position, hit.point) > 90f)
                        && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(type.unitPrefab, (hit.point + Vector3.up * type.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, enemy, $"Self-test prey {ring}", 0.2f, true, null!) is GroundVehicle one && one != null) units.Add(one);
                }
                if (units.Count < wanted) { Fail("no ground for the Wasps' targets"); yield break; }
                var chosen = what == "told" ? new List<Unit> { units[1], units[2] } : units.Cast<Unit>().ToList();
                void See() { if (what != "hidden") foreach (var u in units) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                See(); yield return new WaitForFixedUpdate();
                float up = middle.ToLocalPosition().y;
                foreach (var d in f.Out)
                    if (what == "known" || what == "defended" || what == "many") f.Do(d, Order.Hunt, new List<Unit>(), a.GlobalPosition());
                    else if (what == "hidden") f.Do(d, Order.Hunt, new List<Unit>(), new GlobalPosition(middle.x + 1500f, a.GlobalPosition().y, middle.z - 1200f), "", false, true);
                    else f.Do(d, Order.Attack, chosen, a.GlobalPosition());
                Line($"  {what}: {units.Count(u => u.definition == soft)} {soft.unitName} and {units.Count(u => u.definition == hard)} {hard.unitName}, {Vector3.Distance(units[0].transform.position, a.transform.position) / 1000f:0} km away; {List(f)}");
                var all = new Dictionary<Missile, (string kind, Unit? at)>(); var gone = new Dictionary<Unit, float>(); var wrong = new HashSet<Missile>(); var free = new Dictionary<Missile, bool>();
                var ways = new List<(float rises, float near, string told)>();
                float t0 = Time.time, seen = 0f, next = 0f, first = -1f, done = -1f; int most = 0, turned = Wasp.Turned; var frames = new Dictionary<int, List<float>>(); bool measures = what == "many";
                // what the game does for a picture, from its start until it is drawn: how long the whole picture takes is up to the screen, or the driver
                IEnumerator Work()
                {
                    while (measures)
                    {
                        yield return new WaitForEndOfFrame();
                        int tens = Wasp.Flying.Count / 20;
                        if (!frames.TryGetValue(tens, out var had)) frames[tens] = had = new List<float>();
                        had.Add((float)(Time.realtimeSinceStartupAsDouble - Time.unscaledTimeAsDouble) * 1000f);
                    }
                }
                if (measures) StartCoroutine(Work());
                bool shown = false, spread = false, searching = false; var filmed = new HashSet<string>();
                if (Taking) { shown = spread = true; Hour(17.2f); IEnumerator Seeing() { while (filmed.Count < 9) { See(); yield return new WaitForSeconds(1.5f); } } StartCoroutine(Seeing()); }
                Time.timeScale = 2.5f;
                while (Time.time - t0 < 330f)
                {
                    if (Time.time > seen) { seen = Time.time + 1.5f; See(); }
                    foreach (var w in Wasp.Flying)
                    {
                        if (w == null) continue;
                        var m = w.GetComponent<Missile>();
                        if (!all.ContainsKey(m)) { if (first < 0f) first = Time.time - t0; if (!Taking && m.owner is Aircraft its) StartCoroutine(Leaves(m, its, ways)); }
                        all[m] = (m.definition.jsonKey == Missiles.Pierce ? "P" : "E", w.At);
                        if (what != "told") continue;
                        // on its own again a Hive may defend the Mercator, but only once it is back beside it
                        if (!free.ContainsKey(m)) free[m] = !w.Told && m.owner is Aircraft of && f.Out.FirstOrDefault(d => d.Craft == of) is Drone by && by.Targets.Count == 0 && by.Joined;
                        if (free[m]) continue;
                        if (w.At != null && !chosen.Contains(w.At)) wrong.Add(m);
                        if (UnitRegistry.TryGetUnit(m.targetID, out var locked) && locked is GroundVehicle && !chosen.Contains(locked)) wrong.Add(m);
                    }
                    most = Mathf.Max(most, Wasp.Flying.Count);
                    foreach (var u in units) if ((u == null || u.disabled) && !gone.ContainsKey(u!)) { gone[u!] = Time.time - t0; Line($"  {Time.time - t0:0} s: {(u is object && u != null ? u.definition.unitName : "one")} destroyed"); }
                    if (!shown && what != "many" && Wasp.Flying.FirstOrDefault(w => w != null && w.GetComponent<Missile>().timeSinceSpawn is > 0.3f and < 0.8f) is Wasp fresh && fresh.GetComponent<Missile>().owner is Aircraft from) { shown = true; float was = Time.timeScale; yield return Shows("hive lets go", from, fresh.GetComponent<Missile>()); if (fresh != null) yield return Still("wasp leaving", fresh.transform, new Vector3(1.5f, 0.5f, 1.9f), Vector3.zero, 45f); Time.timeScale = was; }
                    if (!spread && what != "many" && Wasp.Flying.FirstOrDefault(w => w != null && w.GetComponent<Missile>().timeSinceSpawn > 9f) is Wasp fast)
                    {
                        spread = true; float was = Time.timeScale; Time.timeScale = 1f; yield return new WaitForSeconds(0.3f);
                        var fm = fast.GetComponent<Missile>(); Line($"  one on its way: {fm.radarAlt:0} m over the ground at {fm.speed:0} m/s, {Wasp.Flying.Count} fly");
                        yield return Still("wasp above", fast.transform, new Vector3(1.0f, 0.9f, 1.3f), Vector3.zero, 48f);
                        if (fast != null) yield return Still("wasp behind", fast.transform, new Vector3(-0.9f, 0.6f, -1.5f), Vector3.zero, 48f);
                        if (fast != null) yield return Still("wasps", fast.transform, new Vector3(9f, 5f, -16f), new Vector3(0f, -2f, 25f), 55f);
                        Time.timeScale = was;
                    }
                    if (Taking)
                    {
                        float was = Time.timeScale;
                        if (!filmed.Contains("go") && f.Out.FirstOrDefault(d => d.Craft != null && chosen.Any(u => u != null && !u.disabled && Flight.Across(d.Craft.GlobalPosition(), u.GlobalPosition()) < Wasp.Range + 160f)) is Drone first_) { filmed.Add("go"); Time.timeScale = 1f; yield return HiveLetsGo(first_.Craft); Time.timeScale = was; }
                        if (!filmed.Contains("low") && Wasp.Flying.Count(w => w != null && w.At != null && w.GetComponent<Missile>().radarAlt < 260f) >= 6) { filmed.Add("low"); Time.timeScale = 1f; yield return WaspsOnTheirWay(); Time.timeScale = was; }
                        if (!filmed.Contains("hit") && Wasp.Flying.FirstOrDefault(w => w != null && w.At != null && Vector3.Distance(w.transform.position, w.At.transform.position) < 380f) is Wasp near_) { filmed.Add("hit"); yield return Arrives("wasps_hit", near_.At!, near_.transform.position, 6f, 0.45f); Time.timeScale = was; }
                    }
                    if (!searching && Wasp.Flying.Count(w => w != null && w.Searches) > 3) { searching = true; Line($"  {Time.time - t0:0} s: {Wasp.Flying.Count(w => w.Searches)} search"); }
                    if (Time.time - t0 > next) { next += 25f; Line($"    {Time.time - t0:0} s: {all.Count} let go, {Wasp.Flying.Count} fly ({Wasp.Flying.Count(w => w != null && w.Searches)} search), {chosen.Count(u => u != null && !u.disabled)} targets left; {List(f)}; {string.Join(" ", Wasp.Flying.Where(w => w != null).Take(6).Select(w => w.GetComponent<Missile>()).Select(m => $"{m.speed:0}m/s@{m.radarAlt:0}m"))}"); }
                    if (chosen.All(u => u == null || u.disabled)) { if (done < 0f) done = Time.time; if (Time.time - done > (what == "told" ? 25f : 6f)) break; }
                    if (all.Count > 0 && Wasp.Flying.Count == 0 && f.Out.All(d => d.Craft == null || Arms(d.Craft).rounds == 0)) { if (done < 0f) done = Time.time; if (Time.time - done > 8f) break; }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                for (int i = 0; i < 9; i++) filmed.Add("over " + i);
                int left = chosen.Count(u => u != null && !u.disabled);
                Line($"  {what}: {chosen.Count - left} of {chosen.Count} destroyed after {(gone.Count > 0 ? gone.Values.Max() : 0f):0} s with {all.Count} Wasps ({all.Values.Count(v => v.kind == "P")} piercing, {all.Values.Count(v => v.kind == "E")} bursting), the first let go after {first:0} s, at most {most} in the air, {Wasp.Turned - turned} took another target on the way; at the {hard.unitName}: {string.Join("", all.Values.Where(v => v.at is GroundVehicle g && g != null && g.definition == hard).Select(v => v.kind))}{(wrong.Count > 0 ? $"; {wrong.Count} WENT FOR OTHERS" : "")}");
                Left(what, ways);
                if (what == "many")
                {
                    measures = false;
                    Line($"  the game works on a picture for {string.Join(", ", frames.OrderBy(k => k.Key).Select(k => { k.Value.Sort(); return $"{k.Value[k.Value.Count / 2]:0.0} ms (one in twenty over {k.Value[k.Value.Count * 19 / 20]:0.0}) with {k.Key * 20} to {k.Key * 20 + 19} in the air ({k.Value.Count})"; }))}");
                }
                if (left > (what == "told" ? 0 : what == "many" ? 6 : what == "defended" ? 3 : what == "known" ? 2 : 1)) Fail($"{what}: the Wasps left {left} of {chosen.Count}");
                if (what == "told")
                {
                    int others = units.Where(u => !chosen.Contains(u)).Count(u => u == null || u.disabled), defending = free.Values.Count(x => x);
                    Line($"  told: {wrong.Count} Wasps went for what wasn't selected, {others} others destroyed; {defending} let go beside the Mercator later, on their own; the Mercator is {Vector3.Distance(units[0] != null ? units[0].transform.position : middle.ToLocalPosition(), a.transform.position) / 1000f:0.0} km away; {List(f)}");
                    if (wrong.Count > 0 || (others > 0 && defending == 0)) Fail("Wasps went for what wasn't selected");
                }
                if (what == "hidden" && !searching) Fail("they didn't search");
                foreach (var u in units) if (u != null) Destroy(u.gameObject);
                foreach (var w in Wasp.Flying.ToList()) if (w != null) Away(w.GetComponent<Missile>());
                yield return new WaitForSeconds(2f);
            }
            Clearance.Waits = true;
            Release();
        }

        /// <summary>A Wasp's first four seconds, as its Hive sees them: how far it came up again towards it, and how near.</summary>
        private IEnumerator Leaves(Missile m, Aircraft from, List<(float, float, string)> to)
        {
            float rises = 0f, low = 99f, near = 99f, next = 0f; bool clear = false; string way = "", why = "";
            var hive = from.transform; if (Vector3.Distance(m.transform.position, hive.position) > 40f) yield break;       // (it left long ago)
            float climbs = from.rb.linearVelocity.y, bank = Mathf.DeltaAngle(0f, hive.eulerAngles.z), nose = -Mathf.DeltaAngle(0f, hive.eulerAngles.x), slope = Mathf.Asin(Mathf.Clamp(climbs / Mathf.Max(from.speed, 1f), -1f, 1f)) * Mathf.Rad2Deg; float fast = from.speed;
            for (float s = 0f; s < 4f && m != null && !m.disabled && from != null && !from.disabled; s += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                if (m == null || from == null) break;
                var d = m.transform.position - hive.position; var there = hive.InverseTransformPoint(m.transform.position); float far = d.magnitude;
                if (s >= next) { next += 0.25f; way += $" ({there.x:0.0} {there.y:0.0} {there.z:0.0}; {from.rb.linearVelocity.y - climbs:+0;-0;0}/{m.rb.linearVelocity.y - climbs:+0;-0;0})"; }
                low = Mathf.Min(low, d.y);
                // (beside it: as near as anybody would still see as one picture)
                if (far < 15f) rises = Mathf.Max(rises, d.y - low);
                if (why == "" && from.rb.linearVelocity.y - climbs < -5f && s < 1.2f) why = $" [down at {s:0.0} s: {from.pilots[0].currentState?.GetType().Name}, {(from.GetMissileWarningSystem() is MissileWarning mw ? mw.knownMissiles.Count : 0)} missiles after it, {(Flight.Find(from, out _, out var its) ? $"gives way {its.Clear.Now}{(its.Clear.Hurries ? " at once" : "")}" : "nobody's")}, {from.radarAlt:0} m, {from.partLookup.Count(p => p != null && p.IsDetached())} parts off]";
                if (far > 4f) clear = true;
                if (clear) near = Mathf.Min(near, far);
            }
            to.Add((rises, near, $"{fast:0} m/s, nose {nose:0.0}, flies {slope:0.0}, banks {bank:0} deg; every quarter second (where it is; how much faster up its Hive goes / it goes):{way}{why}"));
        }

        /// <summary>Out of the belly and away below: none may come up again beside its Hive, or through it.</summary>
        private void Left(string what, List<(float rises, float near, string told)> ways)
        {
            if (ways.Count == 0) { Fail($"{what}: no Wasp was watched as it left"); return; }
            var worst = ways.OrderByDescending(x => x.rises).First(); var close = ways.OrderBy(x => x.near).First(); int over = ways.Count(x => x.rises > 1.5f), back = ways.Count(x => x.near < 3f);
            Line($"  {what}: {ways.Count} Wasps watched as they left: {over} came up beside their Hive (the worst one {worst.rises:0.0} m), {back} came back to it (the nearest {close.near:0.0} m)");
            foreach (var x in ways.OrderByDescending(x => x.rises).Take(3).Append(close)) Line($"      {x.told}");
            if (over > 0 || back > 0) Fail($"{what}: {over} Wasps came up beside their Hive, {back} came back to it");
        }

        private IEnumerator SwarmTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.Swarm, Hammerheads.Swarm), 900f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line($"  each with {Arms(drones[0]).arms}, {drones[0].weaponStations.Sum(s => s.Weapons.Count)} in {drones[0].weaponStations.Count} groups; the drone weighs {drones[0].GetMass():0} kg");
            if (drones[0].weaponStations.Sum(s => s.Weapons.Count) != 12) Fail("a Swarm hasn't twelve");
            yield return Underneath(drones[0], "swarm");
            // a column on a road's worth of flat ground
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            Vector3 ahead = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized, right = Vector3.Cross(Vector3.up, ahead);
            var column = new List<GroundVehicle>();
            for (int tries = 0; tries < 60 && column.Count < 10; tries++)
            {
                foreach (var u in column) if (u != null) Destroy(u.gameObject);
                column.Clear();
                var start = a.transform.position + ahead * (9000f + tries / 6 * 700f) + right * ((tries % 6 - 2.5f) * 900f);
                for (int k = 0; k < 10; k++)
                    if (Physics.Raycast(start + right * (k * 55f) + Vector3.up * 3000f, Vector3.down, out var hit, 9000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) && hit.normal.y > 0.95f && hit.point.y > Datum.LocalSeaY + 2f
                        && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, enemy, $"Self-test column {tries}-{k}", 0.5f, true, null!) is GroundVehicle one && one != null) column.Add(one);
            }
            Line($"  a column of {column.Count} {kind.unitName}, {Vector3.Distance(column[0].transform.position, a.transform.position) / 1000f:0.0} km ahead");
            Line("  " + f.Give(Order.Hunt));
            int rounds = drones.Sum(d => Arms(d).rounds), last = rounds;
            float seen = 0f, next = 0f, t0 = Time.time; bool shown = false, hits = false;
            Time.timeScale = 2f;
            while (Time.time - t0 < 200f && column.Any(u => u != null && !u.disabled) && f.Out.Count > 0)
            {
                if (Time.time > seen) { seen = Time.time + 1.5f; foreach (var u in column) if (u != null && !u.disabled) hq.RpcUpdateTrackingInfo(u.persistentID); }
                int now = f.Out.Where(d => d.Craft != null).Sum(d => Arms(d.Craft).rounds);
                if (Taking)
                {
                    var subs = UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled && m.definition.unitName == "GS25").ToList();
                    if (!shown && subs.FirstOrDefault(m => m.owner is Aircraft) is Missile fresh) { shown = true; Time.timeScale = 1f; yield return Fires("swarm_release", (Aircraft)fresh.owner, fresh); Time.timeScale = 2f; continue; }
                    if (!hits && column.Where(u => u != null && !u.disabled).ToList() is { Count: > 0 } left && subs.FirstOrDefault(m => Vector3.Distance(m.transform.position, left[left.Count / 2].transform.position) < 700f) is Missile near_) { hits = true; yield return Arrives("swarm_hit", left[left.Count / 2], near_.transform.position, 7f, 0.6f, 2f); Time.timeScale = 2f; continue; }
                }
                if (now < last && column.FirstOrDefault(u => u != null) is GroundVehicle head)
                {
                    var by = f.Out.Where(d => d.Craft != null).OrderBy(d => Vector3.Distance(d.Craft.transform.position, head.transform.position)).First().Craft;
                    Line($"  {Time.time - t0:0} s: {last - now} let go, {now} left, {by.radarAlt:0} m up at {by.speed:0} m/s, {Vector3.Distance(by.transform.position, head.transform.position) / 1000f:0.0} km away");
                    last = now;
                    var falling = UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled && m.definition.unitName == "GS25" && m.owner == by).OrderBy(m => m.timeSinceSpawn).ToList();
                    if (!shown && falling.Count >= 4 && falling[3].timeSinceSpawn < 3f)
                    {
                        shown = true;
                        Time.timeScale = 0f;
                        yield return null; yield return null;
                        Vector3 along = Vector3.ProjectOnPlane(by.transform.forward, Vector3.up).normalized, beside = Vector3.Cross(Vector3.up, along), centre = Vector3.Lerp(by.transform.position, falling[1].transform.position, 0.45f);
                        float room = Mathf.Max(11f, Vector3.Distance(by.transform.position, falling[1].transform.position) * 0.8f);
                        yield return Picture("swarm letting go", centre + beside * room + along * room * 0.75f + Vector3.up * room * 0.12f, centre, 52f);
                        Time.timeScale = 2f;
                    }
                }
                if (Time.time - t0 > next) { next += 20f; Line($"    {Time.time - t0:0} s: {column.Count(u => u != null && !u.disabled)} left; {string.Join("; ", f.Out.Select(d => $"{d.Arms} {How(d)}"))}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            yield return new WaitForSeconds(3f);
            int gone = column.Count(u => u == null || u.disabled);
            Line($"  {gone} of {column.Count} destroyed with {rounds - last} GS25 in {Time.time - t0:0} s");
            if (gone < 6) Fail($"the Swarm destroyed only {gone} of {column.Count}");
            Line($"  kills counted: {f.Score}, by {string.Join(", ", Enumerable.Range(1, 6).Where(n => f.KillsOf(n) > 0).Select(n => $"{n}: {f.KillsOf(n)}"))}");
            if (Mathf.Abs(f.Score - gone) > 1) Fail($"{f.Score} kills counted, {gone} destroyed");
            foreach (var u in column) if (u != null) Destroy(u.gameObject);
            Release();
        }

        /// <summary>The ground's height at the places tools/showcase.py asks for (a line "x|z|" for each, in BepInEx/heights.txt).</summary>
        private void Heights()
        {
            string path = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "heights.txt");
            if (!System.IO.File.Exists(path)) { Fail("no heights.txt in BepInEx"); return; }
            var lines = new List<string>();
            foreach (var line in System.IO.File.ReadAllLines(path))
            {
                var p = line.Split('|');
                if (p.Length < 2 || !float.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z)) continue;
                if (Physics.Raycast(new GlobalPosition(x, 9000f, z).ToLocalPosition(), Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask)) { lines.Add(System.FormattableString.Invariant($"{x:0}|{z:0}|{hit.point.ToGlobalPosition().y:0.00}")); Line($"  {x:0},{z:0}: {hit.point.ToGlobalPosition().y:0.0} m, {Mathf.Acos(hit.normal.y) * Mathf.Rad2Deg:0} degrees steep, {hit.collider.name}"); }
                else Fail($"no ground at {x:0},{z:0}");
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(_dir, "heights.txt"), lines);
        }

        /// <summary>For making missions: the heights of the map every kilometre, how flat it is there, and the bases.</summary>
        private IEnumerator Survey()
        {
            var text = new System.Text.StringBuilder();
            foreach (var b in FactionRegistry.airbaseLookup.Values.Where(b => b != null && b.center != null)) { var g = b.center.GlobalPosition(); text.AppendLine($"base|{b.SavedAirbase?.DisplayName}|{b.SavedAirbase?.UniqueName}|{(b.CurrentHQ != null ? b.CurrentHQ.faction.factionName : "")}|{g.x:0}|{g.y:0}|{g.z:0}|{(b.AttachedAirbase ? "ship" : "")}"); }
            for (int z = -60; z <= 60; z++)
            {
                for (int x = -60; x <= 60; x++)
                {
                    float up = float.NaN, flat = 0f;
                    if (Physics.Raycast(new GlobalPosition(x * 1000f, 9000f, z * 1000f).ToLocalPosition(), Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask)) (up, flat) = (hit.point.ToGlobalPosition().y, hit.normal.y);
                    text.Append(float.IsNaN(up) ? "-;" : System.FormattableString.Invariant($"{up:0}/{flat * 100f:0};"));
                }
                text.AppendLine();
                if (z % 10 == 0) yield return null;
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(_dir, "map.txt"), text.ToString());
            Line("The map is in map.txt");
        }

        /// <summary>
        /// The sea skimmers alone, at a ship that can't defend itself: eight of the game's AGM-99, three times eight of ours. Who hits, who hits the water. It varies: about
        /// one in five misses (28 of 144; 11 of 112 of the game's), and which is a matter of chance, so eight alone say little. ("heights": ours also higher up, to compare.)
        /// </summary>
        private IEnumerator SkimTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var kind = Encyclopedia.Lookup["LandingCraft1"];
            var place = new GlobalPosition(-2680f, 0f, -7680f);                 // open water on this map
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Pods(sets), x => made = x, new Vector3(-9000f, 1500f, 0f));
            if (made == null) { Fail("no Mercator to look on from"); yield break; }
            var a = made;
            Hold(a);
            (TestPilot.Take(a).Speed, TestPilot.Take(a).Bank) = (170f, 20f);
            var height = AccessTools.Field(typeof(OpticalSeekerCruiseMissile), "altitudeTarget");
            int hits = 0, flown = 0;
            var salvos = new List<(string, float)> { ("AShM2", 0f), (Missiles.Agm, 0f), (Missiles.Agm, 0f), (Missiles.Agm, 0f) };
            if (Plugin.SelfTestParts.Value.Contains("heights")) { salvos.Add((Missiles.Agm, 9f)); salvos.Add((Missiles.Agm, 12f)); }
            foreach (var (key, up_) in salvos)
            {
                yield return new WaitForSeconds(2f);
                float own = 0f;
                Vector3 At() { var p = place.ToLocalPosition(); p.y = Datum.LocalSeaY + kind.spawnOffset.y; return p; }
                var ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(kind.unitPrefab, At().ToGlobalPosition(), Quaternion.identity, enemy, "Self-test skimmed " + key, 0f, true);
                for (int k = 0; k < 3; k++)
                {
                    ship.transform.SetPositionAndRotation(At(), Quaternion.identity);
                    if (ship.rb != null) { (ship.rb.position, ship.rb.rotation) = (At(), Quaternion.identity); (ship.rb.linearVelocity, ship.rb.angularVelocity) = (Vector3.zero, Vector3.zero); ship.rb.isKinematic = true; }       // (or the first hit blows it away)
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                }
                hq.RpcUpdateTrackingInfo(ship.persistentID);
                yield return new WaitForSeconds(0.5f);
                foreach (var p in ship.partLookup) if (p != null) p.hitPoints = 1e8f;
                var way = Vector3.forward; var side = Vector3.right;
                var ends = new Dictionary<Missile, (float far, float up, float speed)>(); var lowest = new Dictionary<Missile, float>();
                for (int k = 0; k < 8; k++)
                {
                    var from = ship.transform.position + way * 20000f + side * (k * 220f - 770f) + Vector3.up * 900f;
                    var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[key], from, Quaternion.LookRotation(-way, Vector3.up), -way * 200f, ship, a);
                    if (up_ > 0f) height.SetValue(m.GetComponent<OpticalSeekerCruiseMissile>(), up_);
                    own = (float)height.GetValue(m.GetComponent<OpticalSeekerCruiseMissile>());
                    ends[m] = (20000f, 900f, 200f); lowest[m] = 900f;
                }
                Time.timeScale = 2f;
                float t0 = Time.time, seen = 0f; var speeds = new List<float>();
                while (Time.time - t0 < 130f && ends.Keys.Any(m => m != null && !m.disabled))
                {
                    if (Time.time > seen) { seen = Time.time + 1.5f; hq.RpcUpdateTrackingInfo(ship.persistentID); foreach (var p in ship.partLookup) if (p != null) p.hitPoints = 1e8f; }
                    foreach (var m in ends.Keys.ToList()) if (m != null && !m.disabled) { float far = Vector3.Distance(m.transform.position, ship.transform.position), up = m.GlobalPosition().y; ends[m] = (far, up, m.speed); if (far > 300f && m.timeSinceSpawn > 15f) lowest[m] = Mathf.Min(lowest[m], up); if (far > 9000f && far < 10000f) speeds.Add(m.speed); }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                int hit = ends.Values.Count(e => e.far < 60f), wet = ends.Values.Count(e => e.far >= 60f && e.up < 3f);
                Line($"  8 {Encyclopedia.Lookup[key].unitName} at {own:0.#} m from 20 km: {hit} hit, {wet} in the water; {speeds.DefaultIfEmpty().Average():0} m/s at 10 km; ends (m from the ship, m up): {string.Join("; ", ends.Values.OrderBy(e => e.far).Select(e => $"{e.far:0} {e.up:0}"))}; lowest on the way: {string.Join(", ", lowest.Values.OrderBy(v => v).Select(v => $"{v:0.0}"))} m");
                if (key == Missiles.Agm && up_ == 0f) { hits += hit; flown += 8; }
                Sweep(ship);
            }
            Line($"  AGM-59 in all: {hits} of {flown}");
            if (hits < flown * 0.56f) Fail($"only {hits} of {flown} AGM-59 hit a ship that can't defend itself");
            Release();
        }

        /// <summary>From how far the ARAD-58 and the game's ARAD-116 still reach a radar that nobody defends: four each from four distances.</summary>
        private IEnumerator ReachTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var kind = (VehicleDefinition)Encyclopedia.Lookup["HLT-R"];
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Pods(sets), x => made = x, new Vector3(-9000f, 1500f, 0f));
            if (made == null) { Fail("no Mercator to look on from"); yield break; }
            var a = made;
            Hold(a);
            (TestPilot.Take(a).Speed, TestPilot.Take(a).Bank) = (170f, 20f);
            foreach (string key in new[] { Missiles.Arad, "ARM1" })
                foreach (float far in new[] { 13000f, 20000f, 26000f, 32000f })
                {
                    if (!Physics.Raycast(new GlobalPosition(20000f, 9000f, 13000f).ToLocalPosition(), Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask)) { Fail("no ground for the radar"); yield break; }
                    var radar = NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.identity, Vector3.zero, enemy, "Self-test reach " + key + far, 1f, true, null!);
                    yield return new WaitForSeconds(3f);
                    hq.RpcUpdateTrackingInfo(radar.persistentID);
                    foreach (var p in radar.partLookup) if (p != null) p.hitPoints = 1e8f;
                    var ends = new Dictionary<Missile, (float least, float speed, float time)>();
                    var way = Quaternion.Euler(0f, 202f, 0f) * Vector3.forward; var side = Vector3.Cross(Vector3.up, way);
                    for (int k = 0; k < 4; k++)
                    {
                        var from = radar.transform.position + way * far + side * (k * 160f - 240f) + Vector3.up * 2600f;
                        ends[NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[key], from, Quaternion.LookRotation(radar.transform.position - from, Vector3.up), -way * 220f, radar, a)] = (far, 0f, 0f);
                    }
                    Time.timeScale = 3f;
                    float t0 = Time.time, seen = 0f;
                    while (Time.time - t0 < 150f && ends.Keys.Any(m => m != null && !m.disabled))
                    {
                        if (Time.time > seen) { seen = Time.time + 1.5f; hq.RpcUpdateTrackingInfo(radar.persistentID); foreach (var p in radar.partLookup) if (p != null) p.hitPoints = 1e8f; }
                        foreach (var m in ends.Keys.ToList()) if (m != null && !m.disabled) { float d = Vector3.Distance(m.transform.position, radar.transform.position); if (d < ends[m].least) ends[m] = (d, m.speed, m.timeSinceSpawn); }
                        yield return new WaitForFixedUpdate();
                    }
                    Time.timeScale = 1f;
                    Line($"  {Encyclopedia.Lookup[key].unitName} from {far / 1000f:0} km: {ends.Values.Count(e => e.least < 30f)} of 4 hit; {string.Join("; ", ends.Values.Select(e => $"to {e.least:0} m at {e.speed:0} m/s after {e.time:0} s"))}");
                    Destroy(radar.gameObject);
                    yield return new WaitForSeconds(1f);
                }
            Release();
        }

        /// <summary>Sixteen at once of the game's AGM-99 and of the AGM-59, at a corvette and a patrol boat that shoot back: what gets through.</summary>
        private IEnumerator SalvoTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var place = new GlobalPosition(-2680f, 0f, -7680f);                 // open water on this map
            Aircraft? made = null;
            Release();
            yield return Spawn(def, _player, hq, home, Pods(sets), x => made = x, new Vector3(-9000f, 1500f, 0f));
            if (made == null) { Fail("no Mercator to look on from"); yield break; }
            var a = made;
            Hold(a);
            (TestPilot.Take(a).Speed, TestPilot.Take(a).Bank) = (170f, 20f);
            foreach (var (which, count) in new[] { ("PatrolBoat1", 4), ("Corvette1", 16), ("Destroyer1", 16) })
                foreach (string key in new[] { "AShM2", Missiles.Agm })
                {
                    var kind = Encyclopedia.Lookup[which];
                    yield return new WaitForSeconds(2f);
                    Vector3 At() { var p = place.ToLocalPosition(); p.y = Datum.LocalSeaY + kind.spawnOffset.y; return p; }
                    var ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(kind.unitPrefab, At().ToGlobalPosition(), Quaternion.identity, enemy, $"Self-test salvo {which} {key}", 1f, true);
                    for (int k = 0; k < 3; k++)
                    {
                        ship.transform.SetPositionAndRotation(At(), Quaternion.identity);
                        if (ship.rb != null) { (ship.rb.position, ship.rb.rotation) = (At(), Quaternion.identity); (ship.rb.linearVelocity, ship.rb.angularVelocity) = (Vector3.zero, Vector3.zero); }
                        Physics.SyncTransforms();
                        yield return new WaitForFixedUpdate();
                    }
                    yield return new WaitForSeconds(4f);
                    hq.RpcUpdateTrackingInfo(ship.persistentID);
                    float Whole_() => ship.partLookup.Where(p => p != null).Sum(p => Mathf.Max(p.hitPoints, 0f));
                    float whole = Whole_(); var ends = new Dictionary<Missile, float>();
                    var way = Vector3.forward; var side = Vector3.right;
                    for (int k = 0; k < count; k++)
                    {
                        // as four drones would, four each, a second and a half between one's shots
                        var from = ship.transform.position + way * (20000f + (k / 4) * 330f) + side * (k % 4 * 260f - 390f) + Vector3.up * 900f;
                        ends[NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[key], from, Quaternion.LookRotation(-way, Vector3.up), -way * 200f, ship, a)] = 20000f;
                    }
                    Time.timeScale = 2f;
                    float t0 = Time.time, seen = 0f;
                    while (Time.time - t0 < 140f && ends.Keys.Any(m => m != null && !m.disabled) && ship != null)
                    {
                        if (Time.time > seen) { seen = Time.time + 1.5f; if (!ship.disabled) hq.RpcUpdateTrackingInfo(ship.persistentID); }
                        foreach (var m in ends.Keys.ToList()) if (m != null && !m.disabled) ends[m] = Vector3.Distance(m.transform.position, ship.transform.position);
                        yield return new WaitForFixedUpdate();
                    }
                    yield return new WaitForSeconds(6f);
                    Time.timeScale = 1f;
                    bool sunk = ship == null || ship.disabled;
                    Line($"  {count} {Encyclopedia.Lookup[key].unitName} at a {kind.unitName}: {(sunk ? "sunk" : $"{Whole_() / whole:P0} left")}; {ends.Values.Count(e => e < 70f)} got through; they ended {string.Join(", ", ends.Values.OrderBy(e => e).Select(e => $"{e:0}"))} m from it");
                    if (which == "PatrolBoat1" && key == Missiles.Agm && !sunk) Fail("four AGM-59 don't sink a patrol boat");
                    if (ship != null) Sweep(ship);
                }
            Release();
        }

        private IEnumerator ShipsTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            // open water, as near as there is, and a Mercator 22 km short of it
            Vector3 forward = home != null ? Vector3.ProjectOnPlane(home.transform.forward, Vector3.up).normalized : Vector3.forward, side = Vector3.Cross(Vector3.up, forward), from = home != null ? home.transform.position : Vector3.zero;
            bool Water(Vector3 at) { at.y = Datum.LocalSeaY + 4000f; return !Physics.Raycast(at, Vector3.down, 4060f, (int)PhysicsLayers.StaticsMask); }
            Vector3? sea = null;
            foreach (var (x, z) in Enumerable.Range(-20, 41).SelectMany(i => Enumerable.Range(-20, 41).Select(k => (i * 2500f, k * 2500f))).OrderBy(p => p.Item1 * p.Item1 + p.Item2 * p.Item2))
            {
                var at = from + side * x + forward * z;
                if (Enumerable.Range(0, 8).All(k => Water(at + Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward * 2500f)) && Water(at)) { sea = new Vector3(at.x, Datum.LocalSeaY, at.z); break; }
            }
            if (sea == null) { Line("  no sea on this map"); Fail("no sea for the ships"); yield break; }
            Line($"Ships: open water {Vector3.Distance(from, sea.Value) / 1000f:0} km from the base");
            var place = sea.Value.ToGlobalPosition();                           // (the game moves its origin along with the player)
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            foreach (string which in Taking ? new[] { "Corvette1" } : new[] { "Corvette1", "Destroyer1" })
            {
                Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
                Release();
                Aircraft? made = null;
                var rel = sea.Value - from - forward * 24000f;
                yield return Spawn(def, _player, hq, home, Pods(sets, Hammerheads.Ships, Hammerheads.Ships, Hammerheads.Ships, Hammerheads.Ships), x => made = x, new Vector3(Vector3.Dot(rel, side), -400f, Vector3.Dot(rel, forward) + 1500f));
                if (made == null) { Fail("no Mercator for the ships"); yield break; }
                a = made;
                Hold(a);
                TestPilot.Take(a).Speed = 170f;
                yield return Level(2f);
                drones = new List<Aircraft>();
                yield return Out(a, drones);
                f = Flight.Of(a)!;
                yield return new WaitForSeconds(3f);
                if (which == "Corvette1")
                {
                    Line($"  each with {Arms(drones[0]).arms}; the drone weighs {drones[0].GetMass():0} kg");
                    if (drones[0].weaponStations.Sum(s => s.Weapons.Count) != 4) Fail("a Ship Killer hasn't four");
                    yield return Underneath(drones[0], "shipkiller");
                }
                Encyclopedia.Lookup.TryGetValue(which, out var kind);
                var shipAt = place.ToLocalPosition(); shipAt.y = Datum.LocalSeaY + kind.spawnOffset.y;
                var ship = NetworkSceneSingleton<Spawner>.i.SpawnShip(kind.unitPrefab, shipAt.ToGlobalPosition(), Quaternion.LookRotation(side, Vector3.up), enemy, "Self-test " + which, 0.5f, true);
                // (its body is still where the game's origin is: it would go back there with the first step)
                for (int k = 0; k < 3; k++)
                {
                    shipAt = place.ToLocalPosition(); shipAt.y = Datum.LocalSeaY + kind.spawnOffset.y;
                    ship.transform.SetPositionAndRotation(shipAt, Quaternion.LookRotation(side, Vector3.up));
                    if (ship.rb != null) { (ship.rb.position, ship.rb.rotation) = (shipAt, Quaternion.LookRotation(side, Vector3.up)); (ship.rb.linearVelocity, ship.rb.angularVelocity) = (Vector3.zero, Vector3.zero); }
                    Physics.SyncTransforms();
                    yield return new WaitForFixedUpdate();
                }
                yield return new WaitForSeconds(1f);
                // beside the Mercator first, as in play: from there the order reaches them all at once
                f.Give(Order.Escort);
                Time.timeScale = 2f;
                for (float t1 = Time.time; Time.time - t1 < 60f && !f.Out.All(d => d.Craft != null && d.Craft.pilots[0].currentState is EscortPilot p && p.Off < 250f);) yield return new WaitForFixedUpdate();
                Time.timeScale = 1f;
                hq.RpcUpdateTrackingInfo(ship.persistentID);
                yield return new WaitForSeconds(0.3f);
                Flight.Salvos = 0;
                a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(ship);
                Line($"  the water is at {place}, the ship at {ship.GlobalPosition()}, the Mercator at {a.GlobalPosition()}, the base at {home!.transform.GlobalPosition()}");
                Line($"  {kind.unitName}, {Vector3.Distance(ship.transform.position, a.transform.position) / 1000f:0.0} km away; {f.Give(Order.Attack)}");
                var ends = new Dictionary<Missile, (float far, float speed, float up, int after)>();
                var shots = new HashSet<Missile>(); var hits = new List<string>(); bool shown = false, let = false, ran = false;
                int parts = ship.partLookup.Count(p => p != null && !p.IsDetached()); float hp = ship.partLookup.Where(p => p != null).Sum(p => Mathf.Max(p.hitPoints, 0f));
                float t0 = Time.time, seen = 0f, next = 0f, done = -1f;
                Time.timeScale = 2f;
                while (Time.time - t0 < 260f && ship != null && !ship.disabled)
                {
                    if (Time.time > seen) { seen = Time.time + 1.5f; hq.RpcUpdateTrackingInfo(ship.persistentID); }
                    foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && m.definition.jsonKey == Missiles.Agm && !shots.Contains(m)).ToList())
                    {
                        shots.Add(m);
                        if (shots.Count == 1) Line($"  {Time.time - t0:0} s: the first AGM-59, {Vector3.Distance(m.transform.position, ship.transform.position) / 1000f:0.0} km from the ship");
                    }
                    // where each of them ends: at the ship, or before it, and what was after it
                    foreach (var m in shots) if (m != null && !m.disabled) ends[m] = (Vector3.Distance(m.transform.position, ship.transform.position), m.speed, m.radarAlt, UnitRegistry.allUnits.Count(u => u is Missile x && !x.disabled && x.targetID.Equals(m.persistentID)));
                    if (Taking && !ran && shots.FirstOrDefault(m => m != null && !m.disabled && ship != null && Vector3.Distance(m.transform.position, ship.transform.position) < 1900f) is Missile near_) { ran = true; Time.timeScale = 1f; yield return Skims(near_, ship!); }
                    if (ForShow && !let && shots.FirstOrDefault(m => m != null && !m.disabled && m.timeSinceSpawn > 0.4f) is Missile fresh && fresh.owner is Aircraft from_) { let = true; yield return Shows($"ship killer fires {which}", from_, fresh); }
                    if (!shown && shots.FirstOrDefault(m => m != null && !m.disabled && m.timeSinceSpawn > 25f && m.radarAlt < 40f) is Missile low) { shown = true; float was = Time.timeScale; Time.timeScale = 1f; yield return Still($"agm59 {which}", low.transform, new Vector3(8f, 2f, 4f), Vector3.zero, 50f); Line($"  one on its way: {low.radarAlt:0} m over the water at {low.speed:0} m/s"); Time.timeScale = was; }
                    if (Time.time - t0 > next) { next += 25f; Line($"    {Time.time - t0:0} s: {shots.Count} away, {shots.Count(m => m != null && !m.disabled)} flying; the ship has {ship.partLookup.Where(p => p != null).Sum(p => Mathf.Max(p.hitPoints, 0f)) / hp * 100f:0}% left; {List(f)}"); }
                    if (f.Out.All(d => d.Craft == null || Arms(d.Craft).rounds == 0) && shots.All(m => m == null || m.disabled)) { if (done < 0f) done = Time.time; if (Time.time - done > 25f) break; }
                    yield return new WaitForFixedUpdate();
                }
                Time.timeScale = 1f;
                bool sunk = ship == null || ship.disabled;
                Line($"  {kind.unitName} {(sunk ? "destroyed" : "still there")} after {shots.Count} AGM-59, {Time.time - t0:0} s; {(ship == null ? 0f : ship.partLookup.Where(p => p != null).Sum(p => Mathf.Max(p.hitPoints, 0f)) / hp * 100f):0}% of it left, {f.Out.Count} of {InPods} drones");
                Line($"  in {Flight.Salvos} salvos; the game reckons with {Missiles.AntiShip.CalcAttacksNeeded(ship):0.0} for one like that");
                Line($"  where they ended (m from the ship, m/s, m up, missiles after them): {string.Join("; ", ends.Values.OrderBy(e => e.far).Select(e => $"{e.far:0} {e.speed:0} {e.up:0} {e.after}"))}");
                if (shots.Count == 0) Fail($"no AGM-59 at the {kind.unitName}");
                if (which == "Corvette1" && !sunk) Fail("four Ship Killers don't sink a corvette");
                if (ship != null) Sweep(ship);
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled).ToList()) Away(m);      // (what it still had in the air looks for its target when that is gone)
                yield return new WaitForSeconds(3f);
            }
            Release();
        }

        private IEnumerator ScoutTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Pods(sets, Hammerheads.Scout, Hammerheads.Scout), 900f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            Line($"  each with {Arms(drones[0]).arms}; the drone weighs {drones[0].GetMass():0} kg");
            yield return Underneath(drones[0], "scout");
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            // nobody tells its side of these: out there where there is land, and the Mercator turns that way
            var kind = Encyclopedia.i.vehicles.Where(v => v != null && v.unitPrefab != null && v.unitPrefab.GetComponent<GroundVehicle>() != null && v.roleIdentity.antiAir < 0.1f).OrderBy(v => v.armorTier).First();
            Vector3 ahead = default, right = default; GlobalPosition middle = default;
            yield return Landward(a, 31000f, (m, x, y) => (middle, ahead, right) = (m, x, y));
            var hidden = new List<GroundVehicle>();
            for (int ring = 0; ring < 120 && hidden.Count < 6; ring++)
            {
                float angle = ring * 2.4f, away = 330f * Mathf.Sqrt(ring);
                if (Land(middle.ToLocalPosition() + ahead * (Mathf.Cos(angle) * away) + right * (Mathf.Sin(angle) * away), out var hit)
                    && NetworkSceneSingleton<Spawner>.i.SpawnVehicle(kind.unitPrefab, (hit.point + Vector3.up * kind.spawnOffset.y).ToGlobalPosition(), Quaternion.LookRotation(right, Vector3.up), Vector3.zero, enemy, "Self-test hidden " + ring, 0.5f, true, null!) is GroundVehicle one && one != null) hidden.Add(one);
            }
            Line($"  {hidden.Count} {kind.unitName} {(hidden.Count > 0 ? Vector3.Distance(hidden[0].transform.position, a.transform.position) / 1000f : 0f):0} km ahead, seen from {hidden.Select(u => u.GetVisibility()).DefaultIfEmpty().Average() / 1000f:0.0} km by plain eyes; known now: {hidden.Count(hq.IsTargetBeingTracked)}");
            if (hidden.Count < 3) { Fail("no ground for the scouts' targets"); yield break; }
            Time.timeScale = 2.5f;
            var eyes = new HashSet<Missile>(); var found = new HashSet<Unit>(); float t0 = Time.time, next = 0f, first = -1f;
            while (Time.time - t0 < 260f && f.Out.Count > 0 && (found.Count < hidden.Count || Time.time - first < 20f))
            {
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && m.definition.jsonKey == "AGM_scanner1" && !eyes.Contains(m)).ToList()) { eyes.Add(m); Line($"  {Time.time - t0:0} s: Eyeball {eyes.Count} away, {Vector3.Dot(m.transform.position - a.transform.position, ahead) / 1000f:0.0} km ahead of the Mercator"); if (eyes.Count == 1) { Time.timeScale = 1f; yield return new WaitForSeconds(0.45f); if (m != null && m.owner is Aircraft scout) yield return Shows("scout sends", scout, m); yield return new WaitForSeconds(0.2f); if (m != null) yield return Still("eyeball", m.transform, new Vector3(4f, 1f, 5f), Vector3.zero, 50f); Time.timeScale = 2.5f; } }
                foreach (var u in hidden) if (u != null && hq.IsTargetBeingTracked(u) && found.Add(u)) { if (first < 0f) first = Time.time; Line($"  {Time.time - t0:0} s: found one, {Vector3.Distance(u.transform.position, a.transform.position) / 1000f:0.0} km from the Mercator, {f.Out.Where(d => d.Craft != null).Select(d => Vector3.Distance(d.Craft.transform.position, u.transform.position) / 1000f).DefaultIfEmpty(999f).Min():0.0} km from a scout"); }
                if (Time.time - t0 > next) { next += 25f; Line($"    {Time.time - t0:0} s: {string.Join("; ", f.Out.Select(d => $"{d.Number} {d.Now} {Rel(a, d.Craft)} {d.Craft.radarAlt:0} m up, {d.Arms}"))}"); }
                yield return new WaitForFixedUpdate();
            }
            Time.timeScale = 1f;
            Line($"  {found.Count} of {hidden.Count} found with {eyes.Count} Eyeballs");
            if (found.Count == 0 || eyes.Count == 0) Fail("the scouts found nothing, or sent no Eyeball");
            // told to look at one: one Eyeball there, and on with scouting
            var at = hidden.FirstOrDefault(u => u != null && !u.disabled && found.Contains(u));
            if (at != null && f.Out.Count > 0)
            {
                hq.RpcUpdateTrackingInfo(at.persistentID);
                yield return new WaitForSeconds(0.3f);
                a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(at);
                int left = f.Out.Sum(d => Arms(d.Craft).rounds);
                Line("  " + f.Give(Order.Attack));
                Time.timeScale = 2.5f;
                for (float t1 = Time.time; Time.time - t1 < 120f && f.Out.Any(d => d.Targets.Count > 0);) { if (Time.time > next) next = Time.time; hq.RpcUpdateTrackingInfo(at.persistentID); yield return new WaitForSeconds(0.5f); }
                Time.timeScale = 1f;
                Line($"  told to look at one: {left - f.Out.Sum(d => Arms(d.Craft).rounds)} Eyeballs used by {f.Out.Count}; now {List(f)}");
                if (f.Out.Any(d => d.Targets.Count > 0)) Fail("a scout didn't get done with the one it was sent to look at");
            }
            foreach (var u in hidden) if (u != null) Destroy(u.gameObject);
            Release();
        }
    }
}

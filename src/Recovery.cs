// Hammerheads come home to their Mercator. When a drone's AI pilot is done (nothing left to shoot, nothing to shoot at, or
// low on fuel) the game sends it to land at an air base. A drone a Mercator launched goes back to a Mercator instead:
//   1. it flies to a spot behind and below, matching the Mercator's speed (RecoveryPilot.cs);
//   2. a bay, or the wing pod it came from, opens and its arrestor arm comes down (RecoveryArm.cs);
//   3. the drone closes in, holds still under the arm, the clamp shuts on it, its wings fold, it is drawn in, the doors shut;
//   4. it is refuelled and rearmed there, and can be launched again.
// Supplies: each drop bay has two such reloads aboard, each pod one. A pod whose reload has been used is let go with the
// launch after it (PodRelease.cs). With none left a drone is still taken aboard, but stays there until the Mercator has
// been rearmed at a base: that brings all of it back, the pods too.
// Five at a time can be taken: one into each of the four wing pods, and one into the drop bays, which are nearer to each other than
// a drone is wide. The others wait behind. When no place with supplies is free (the pods are gone after their second launch),
// a bay's drone is moved inside the Mercator, which has room for four behind the bays, and an emptied bay is filled again
// from there. Six launched, six back. A drone that can't be taken (no room, its Mercator lost or on the ground, a wing
// missing) lands at an air base as before.
//
// Decided by the host; other players' games are told through the game's own "rearmed" message, marked as ours.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace MercatorStealthPods
{
    /// <summary>A Mercator's drop bays and wing pods as a flight deck.</summary>
    internal sealed class Deck : MonoBehaviour
    {
        internal const int HoldRoom = 4;
        /// <summary>Times a drone can be refuelled and rearmed in each before the Mercator itself has to.</summary>
        internal const int BaySupplies = 2, PodSupplies = 1;
        /// <summary>The self-test doesn't wait a whole minute.</summary>
        internal static float TestReload;
        private const int Mark = 0x4D52;                                        // our messages among the game's re-arm ones
        private enum Do { Lower = 1, PutAway, Catch, Ready, IntoHold, OutOfHold, Close, LetGo, DropPod }

        internal sealed class Bay
        {
            public Hardpoint Hardpoint = null!;
            public MountedUnit Unit = null!;
            public RecoveryArm Arm = null!;
            public Deck Deck = null!;
            public PodRelease? Pod;                                             // null: a drop bay
            public int Supplies;                                                // reloads left in it
            public int Full => Pod != null ? PodSupplies : BaySupplies;
            public string Name => Pod != null ? "pod" : "bay";
            /// <summary>Still there: the pod not let go, the wing not shot off.</summary>
            public bool Usable => Unit != null && Arm != null && Hardpoint.part != null && !Hardpoint.part.IsDetached() && (Pod == null || !Pod.Gone);
            public bool Loading;                                                // a recovered drone is in it, being made ready
            public float ReadyAt, Since, EmptySince;                            // ready never: nothing left to rearm it with
            public float Weight;                                                // of that drone, on the bay
            public bool Free => Usable && !Loading && Unit.ammo <= 0 && !Unit.gameObject.activeSelf && !Arm.Out;
            public bool Loaded => Unit.ammo > 0;
        }

        private static readonly Dictionary<Aircraft, (Aircraft mother, MountedUnit? from)> Home = new Dictionary<Aircraft, (Aircraft, MountedUnit?)>();
        private static readonly Dictionary<Aircraft, float> Refused = new Dictionary<Aircraft, float>();
        private static readonly AccessTools.FieldRef<WeaponStation, int> Next = AccessTools.FieldRefAccess<WeaponStation, int>("weaponIndex");

        internal Aircraft Mother = null!;
        internal readonly List<Bay> Bays = new List<Bay>();
        internal readonly List<float> Hold = new List<float>();                 // when each drone in the hold is ready
        internal readonly List<RecoveryPilot> Coming = new List<RecoveryPilot>();
        /// <summary>One way in: to a wing pod, or to the drop bays. Each takes one drone at a time, all of them at once.</summary>
        internal sealed class Lane
        {
            public bool Pods;
            public RecoveryPilot? Active;                                       // whose turn it is
            public Bay? For;                                                    // where to; for a moment longer than the drone itself flies, until it is stowed
        }
        internal readonly Lane[] Lanes = { new Lane { Pods = true }, new Lane { Pods = true }, new Lane { Pods = true }, new Lane { Pods = true }, new Lane() };
        private Lane ToBays => Lanes[Lanes.Length - 1];
        internal int Recovered { get; private set; }
        private float _steadySince, _check;

        internal static bool Server => NetworkManagerNuclearOption.i != null && NetworkManagerNuclearOption.i.Server.Active;

        /// <summary>A Hammerhead was hung in one of a Mercator's drop bays or pods: it gets its arm, and its supplies.</summary>
        internal static void Fit(Aircraft aircraft, Hardpoint hardpoint, MountedUnit unit, GameObject arm, PodRelease? pod)
        {
            var deck = aircraft.GetComponent<Deck>();
            if (deck == null) { deck = aircraft.gameObject.AddComponent<Deck>(); deck.Mother = aircraft; }
            deck.Bays.RemoveAll(b => b.Unit == null || b.Hardpoint == hardpoint);
            var a = Instantiate(arm, hardpoint.transform, false);
            a.name = "Arrestor arm";
            var bay = new Bay { Hardpoint = hardpoint, Unit = unit, Arm = a.GetComponent<RecoveryArm>(), Deck = deck, Pod = pod };
            bay.Supplies = bay.Full;
            if (pod != null) pod.Bay = bay;
            bay.Arm.Attach(hardpoint, unit);
            deck.Bays.Add(bay);
            var rail = unit.gameObject.GetComponent<RailEnd>() ?? unit.gameObject.AddComponent<RailEnd>();
            (rail.Unit, rail.Bay) = (unit, bay);
        }

        internal static void Launched(Aircraft drone, Aircraft mother)
        {
            foreach (var k in Home.Keys.Where(k => k == null || k.disabled).ToList()) Home.Remove(k);
            foreach (var k in Refused.Keys.Where(k => k == null || k.disabled).ToList()) Refused.Remove(k);
            Gone.RemoveWhere(k => k == null);
            var from = mother.GetComponent<Deck>()?.Bays.Where(b => b.Usable && b.Unit.ammo <= 0).OrderBy(b => Vector3.Distance(b.Unit.transform.position, drone.transform.position)).FirstOrDefault();
            Home[drone] = (mother, from?.Unit);
            GrabPoint.Fit(drone.transform);
            if (from != null) Handover.Begin(drone, from.Unit);
        }

        // ---------- which drones ----------

        /// <summary>The Mercator to go back to, if there is one that can take the drone: its own first, then the nearest.</summary>
        internal static Deck? For_(Aircraft drone)
        {
            if (!Plugin.Recovery.Value || !Server || !Home.TryGetValue(drone, out var own) || (Refused.TryGetValue(drone, out float until) && Time.timeSinceLevelLoad < until)) return null;
            if (drone.partLookup.Any(p => p != null && p.IsDetached())) return null;
            return UnitRegistry.allAircraft.Where(a => a != null && !a.disabled && a.NetworkHQ == drone.NetworkHQ && Vector3.Distance(a.transform.position, drone.transform.position) < 60000f)
                               .Select(a => a.GetComponent<Deck>()).Where(d => d != null && d.CanTakeAnother)
                               .OrderBy(d => d.Mother == own.mother ? 0 : 1).ThenBy(d => Vector3.Distance(d.Mother.transform.position, drone.transform.position)).FirstOrDefault();
        }

        /// <summary>Taken aboard: only a shell, until it is removed.</summary>
        internal static readonly HashSet<Aircraft> Gone = new HashSet<Aircraft>();

        internal static void Refuse(Aircraft drone, float seconds) => Refused[drone] = Time.timeSinceLevelLoad + seconds;

        internal bool Flying => Mother != null && !Mother.disabled && Mother.radarAlt > 60f && Mother.speed > 70f;
        internal int Aboard => Hold.Count + Bays.Count(b => b.Usable && !b.Free);
        /// <summary>Reloads left in all of it.</summary>
        internal int Supplies => Bays.Where(b => b.Usable).Sum(b => b.Supplies);
        internal bool CanTakeAnother => Flying && Aboard + Coming.Count(c => !(LaneOf(c)?.For is Bay b) || b.Free) < Bays.Count(b => b.Usable) + (Bays.Any(b => b.Usable && b.Pod == null) ? HoldRoom : 0);
        /// <summary>The way in this drone has been given, if it is its turn.</summary>
        internal Lane? LaneOf(RecoveryPilot pilot) => Lanes.FirstOrDefault(l => l.Active == pilot);
        internal bool Waiting(RecoveryPilot pilot) => LaneOf(pilot) == null;

        /// <summary>How far to the side of the Mercator that way in is far out (m): the drones come in in the order of their places, side by side.</summary>
        internal float Side(Lane lane)
        {
            var to = lane.For ?? (lane.Active != null ? Own(lane.Active.Drone) ?? (lane.Pods ? SparePod(lane.Active.Drone) : null) : null);
            return to?.Pod == null ? 0f : Wing(to) * (Outer(to) ? 130f : 65f);
        }

        private bool Outer(Bay bay) => Mathf.Abs(Mother.transform.InverseTransformPoint(bay.Hardpoint.transform.position).x) > 28f;

        /// <summary>
        /// How far to the side of its place a drone comes in (m), 75 m behind and 14 m behind: two under one wing are side by side
        /// with two metres between their wingtips, and close up only at the end.
        /// </summary>
        internal Vector2 Fan(Bay bay) => bay.Pod == null ? Vector2.zero : Wing(bay) * (Outer(bay) ? new Vector2(11f, 3f) : new Vector2(-8f, -2f));

        /// <summary>Flying smoothly enough to take a drone.</summary>
        internal bool Steady => Flying && Mother.radarAlt > 100f && Mother.speed > 85f && Time.timeSinceLevelLoad - _steadySince > 1f;
        internal Vector3 Velocity => Mother.rb.linearVelocity;
        /// <summary>What was too much the last time it wasn't.</summary>
        internal string Unsteady = "";

        private WeaponStation? Station(Bay bay) => Mother.weaponStations.FirstOrDefault(s => s.Weapons.Contains(bay.Unit));

        // ---------- the host's part ----------

        private void FixedUpdate()
        {
            if (Mother == null) return;
            Bays.RemoveAll(b => b.Unit == null || b.Hardpoint.part == null);
            foreach (var b in Bays) if (b.Loading && b.Unit.ammo > 0) Clear(b);  // re-armed at a base meanwhile
            if (!Server || Mother.disabled) return;
            var t = Mother.transform;
            if (Mathf.Abs(Mathf.DeltaAngle(0f, t.eulerAngles.z)) > 32f || Mathf.Abs(Mother.rb.linearVelocity.y) > 28f || Mother.gForce > 1.5f)
            {
                _steadySince = Time.timeSinceLevelLoad;
                Unsteady = $"bank {Mathf.DeltaAngle(0f, t.eulerAngles.z):0}, climbing {Mother.rb.linearVelocity.y:0} m/s, g {Mother.gForce:0.0}";
            }
            Coming.RemoveAll(c => !c.Alive);
            foreach (var lane in Lanes) Work(lane);

            if (Time.timeSinceLevelLoad < _check) return;
            _check = Time.timeSinceLevelLoad + 1f;
            foreach (var b in Bays.Where(b => b.Loading && !b.Arm.Out && Time.timeSinceLevelLoad >= b.ReadyAt)) { Tell(Do.Ready, b); return; }
            // an empty bay nobody is coming for is filled from the hold
            if (Hold.Count > 0 && Hold.Min() <= Time.timeSinceLevelLoad)
            {
                var empty = Bays.Where(b => b.Pod == null && b.Free && b != ToBays.For && Shut(b)).ToList();
                foreach (var b in Bays) if (!b.Free) b.EmptySince = Time.timeSinceLevelLoad;
                var next = empty.FirstOrDefault(b => Time.timeSinceLevelLoad - b.EmptySince > 8f);
                if (next != null && empty.Count > Coming.Count(c => Way(c.Drone, false))) { Hold.Remove(Hold.Min()); Tell(Do.OutOfHold, next); return; }
                // and one that can't be rearmed any more makes way for one that was: they change places
                var spent = Bays.FirstOrDefault(b => b.Pod == null && b.Usable && b != ToBays.For && b.Loading && float.IsInfinity(b.ReadyAt) && !b.Arm.Out && Shut(b) && Time.timeSinceLevelLoad - b.Since > 8f);
                if (spent != null)
                {
                    Hold.Remove(Hold.Min());
                    Hold.Add(float.PositiveInfinity);
                    Tell(Do.IntoHold, spent);
                    Tell(Do.OutOfHold, spent);
                }
            }
        }

        private static bool Shut(Bay b) => b.Hardpoint.bayDoors.All(d => d == null || !d.IsOpen());

        /// <summary>One way in: whose turn it is, where to, and the arm there.</summary>
        private void Work(Lane lane)
        {
            if (lane.Active != null && !Coming.Contains(lane.Active)) lane.Active = null;
            // its own place first, then the nearest
            if (lane.Active == null && Flying)
                lane.Active = Coming.Where(c => Waiting(c) && Way(c.Drone, lane.Pods)).OrderBy(c => Own(c.Drone) != null ? 0 : 1).ThenBy(c => c.Distance).FirstOrDefault();

            if (lane.For != null && !lane.For.Usable) lane.For = null;                          // shot off meanwhile
            if (lane.For != null && !lane.For.Arm.Out && lane.For.Loading) lane.For = null;     // taken aboard: the next one may come
            if (lane.Active != null && lane.For == null && lane.Active.Distance < 1500f && Steady)
            {
                lane.For = Place(lane.Active.Drone, lane.Pods);
                if (lane.For == null && !Way(lane.Active.Drone, lane.Pods)) lane.Active = null; // its place went to another meanwhile
            }
            if (lane.For != null && lane.Active != null && !lane.For.Arm.Out && !lane.For.Loading && Behind(lane.Active)) Tell(Do.Lower, lane.For, lane.Active.Drone);
            if (lane.For != null && lane.Active == null && !lane.For.Loading) { if (lane.For.Arm.Out) Tell(Do.PutAway, lane.For); lane.For = null; }
        }

        /// <summary>It has joined up: near, behind, and flying along; not just passing by. Once guided it is close, and waits for the arm.</summary>
        private bool Behind(RecoveryPilot pilot) => pilot.Guided || pilot.Distance < 700f && Vector3.Dot(pilot.Drone.transform.position - Mother.transform.position, Mother.transform.forward) < -120f && (pilot.Drone.rb.linearVelocity - Velocity).magnitude < 60f;

        /// <summary>The place the drone was launched from, if it is still empty and has supplies.</summary>
        private Bay? Own(Aircraft drone)
        {
            if (!Home.TryGetValue(drone, out var home) || home.from == null) return null;
            var own = Bays.FirstOrDefault(b => b.Unit == home.from);
            if (own == null || !own.Usable || own.Supplies <= 0) return null;
            return own.Free || Lanes.Any(l => l.For == own && l.Active != null && l.Active.Drone == drone) ? own : null;
        }

        /// <summary>An empty pod with supplies, for a drone without a place of its own; not one whose own drone is on its way too.</summary>
        private Bay? SparePod(Aircraft drone) =>
            Bays.Where(b => b.Pod != null && b.Free && b.Supplies > 0 && !Lanes.Any(l => l.For == b && (l.Active == null || l.Active.Drone != drone)) && !Coming.Any(c => c.Drone != drone && Own(c.Drone) == b))
                .OrderBy(b => Kin(drone, b)).FirstOrDefault();

        /// <summary>First those for the same kind of drone as this one.</summary>
        private static int Kin(Aircraft drone, Bay b) => Home.TryGetValue(drone, out var home) && home.from != null && b.Unit.info == home.from.info ? 0 : 1;

        /// <summary>Whether that is the drone's way in: to its own place; without one, to a spare pod, or else to the bays.</summary>
        private bool Way(Aircraft drone, bool pods)
        {
            var own = Own(drone);
            if (own != null) return own.Pod != null == pods;
            return pods ? SparePod(drone) != null : SparePod(drone) == null && Bays.Any(b => b.Pod == null && b.Usable);
        }

        /// <summary>
        /// A place for the drone: the one it was launched from, or another with supplies left, if need be by moving the drone in
        /// a bay inside; one without only if there is nothing else.
        /// </summary>
        private Bay? Place(Aircraft drone, bool pods)
        {
            var own = Own(drone);
            if (own != null) return own.Pod != null == pods ? own : null;
            if (pods) return SparePod(drone);
            var free = Bays.Where(b => b.Pod == null && b.Free).OrderBy(b => Kin(drone, b)).ToList();
            var place = free.FirstOrDefault(b => b.Supplies > 0);
            if (place != null) return place;
            var move = Hold.Count >= HoldRoom ? new List<Bay>() : Bays.Where(b => b.Pod == null && b.Usable && !b.Arm.Out && Shut(b) && (b.Loading ? Time.timeSinceLevelLoad - b.Since > 4f : b.Loaded)).OrderBy(b => b.Loaded ? 1 : 0).ToList();
            var moved = move.FirstOrDefault(b => b.Supplies > 0);
            if (moved == null && free.Count > 0) return free[0];
            moved ??= move.FirstOrDefault();
            if (moved == null) return null;
            Hold.Add(moved.Loading ? moved.ReadyAt : 0f);
            Tell(Do.IntoHold, moved);
            return moved;
        }

        /// <summary>The drone holds still under the arm: the clamp may close on it. Or open again.</summary>
        internal void Close(RecoveryPilot pilot) { if (LaneOf(pilot)?.For is Bay b) Tell(Do.Close, b, pilot.Drone); }
        internal void LetGo(RecoveryPilot pilot) { if (LaneOf(pilot)?.For is Bay b) Tell(Do.LetGo, b); }

        /// <summary>
        /// Another arm is out right beside it: for a drop bay the other bay's, for a pod that of the other pod under the same wing.
        /// Nothing may fall from it then: not its drone, and not the pod itself.
        /// </summary>
        internal bool InTheWay(Bay bay) => Bays.Any(b => b != bay && b.Usable && b.Arm.Out && b.Pod != null == (bay.Pod != null) && (bay.Pod == null || Wing(b) == Wing(bay)));
        private float Wing(Bay bay) => Mathf.Sign(Mother.transform.InverseTransformPoint(bay.Hardpoint.transform.position).x);

        /// <summary>The pod's reload is used and its drone gone: away with it.</summary>
        internal void Drop(Bay bay) => Tell(Do.DropPod, bay);

        /// <summary>Rearmed at a base: every place that got its drone back, or had it, has its supplies again.</summary>
        private void Restock(RearmEventArgs args)
        {
            bool any = false;
            foreach (var b in Bays)
            {
                if (b.Unit == null) continue;
                var station = Station(b);
                int s = station == null ? -1 : Mother.weaponStations.IndexOf(station);
                if (s < 0 || args.Stations == null || s >= args.Stations.Length || args.Stations[s] < 0) continue;      // not enough money, or not enough left there
                any |= b.Supplies < b.Full;
                b.Supplies = b.Full;
            }
            if (!any) return;
            Hold.Clear();                                                       // those go to the base; the Mercator has all of its own again
            Report($"Hammerhead supplies restocked: {Bays.Where(b => b.Unit != null).Sum(b => b.Supplies)} reloads aboard");
        }

        /// <summary>The clamp has the drone.</summary>
        internal void Catch(RecoveryPilot pilot)
        {
            var drone = pilot.Drone;
            var lane = LaneOf(pilot)!;
            var bay = lane.For!;
            Coming.Remove(pilot);
            lane.Active = null;
            Home.Remove(drone);
            KeepWatching(drone);
            drone.NetworkunitState = Unit.UnitState.Returned;                    // home, not lost
            drone.Networkdisabled = true;
            Tell(Do.Catch, bay, drone);
            Recovered++;
        }

        private void Tell(Do what, Bay bay, Unit? drone = null)
        {
            var station = Station(bay);
            int s = station == null ? -1 : Mother.weaponStations.IndexOf(station), w = station == null ? -1 : station.Weapons.IndexOf(bay.Unit);
            Act(what, bay, drone);
            if (s < 0) return;
            Mother.RpcRearm(new RearmEventArgs { Rearmer = drone != null ? drone : Mother, Stations = new[] { Mark, (int)what, s, w } });
        }

        // ---------- every machine's part ----------

        internal static bool Heard(Unit unit, RearmEventArgs args)
        {
            var deck = unit.GetComponent<Deck>();
            if (args.Stations == null || args.Stations.Length != 4 || args.Stations[0] != Mark) { if (deck != null) deck.Restock(args); return false; }
            if (Server) return true;                                            // done already
            if (deck == null || args.Stations[2] >= deck.Mother.weaponStations.Count) return true;
            var weapons = deck.Mother.weaponStations[args.Stations[2]].Weapons;
            var bay = args.Stations[3] < weapons.Count ? deck.Bays.FirstOrDefault(b => b.Unit == weapons[args.Stations[3]]) : null;
            if (bay != null) deck.Act((Do)args.Stations[1], bay, args.Rearmer);
            return true;
        }

        private void Act(Do what, Bay bay, Unit? drone)
        {
            var station = Station(bay);
            bay.Since = Time.timeSinceLevelLoad;
            switch (what)
            {
                case Do.Lower: bay.Arm.Lower(); if (drone != null) GrabPoint.Fit(drone.transform).Set(true); Report("Hammerhead on approach: arrestor arm down"); break;
                case Do.PutAway: bay.Arm.PutAway(); break;
                case Do.Catch:
                    bay.Arm.CatchPoint(out var at, out var turn);
                    if (drone != null) { (at, turn) = (drone.transform.position, drone.transform.rotation); KeepWatching(drone); TakeAway(drone); }
                    bay.Loading = true;
                    bool stocked = bay.Supplies > 0;
                    if (stocked) bay.Supplies--;
                    bay.ReadyAt = !stocked ? float.PositiveInfinity : Time.timeSinceLevelLoad + (TestReload > 0f ? TestReload : Plugin.ReloadSeconds.Value);
                    bay.Weight = bay.Unit.definition.unitPrefab.GetComponent<Unit>().GetPrefabMass();
                    bay.Hardpoint.ModifyMass(bay.Weight);
                    bay.Arm.Catch(at, turn);
                    Report(!stocked ? "Hammerhead recovered; nothing left to rearm it with: rearm at a base"
                         : bay.Pod != null ? "Hammerhead back in its pod, rearming with the pod's supplies"
                         : $"Hammerhead recovered, rearming; {Left(bay)}");
                    break;
                case Do.Ready:
                    Clear(bay);
                    bay.Unit.Rearm(1, station!);
                    Count(station);
                    Report($"Hammerhead rearmed and ready ({station?.WeaponInfo.weaponName}); {(Supplies > 0 ? $"{Supplies} reload{(Supplies == 1 ? "" : "s")} left aboard" : "that was the last reload")}");
                    break;
                case Do.Close: bay.Arm.Close(drone); break;
                case Do.LetGo: bay.Arm.LetGo(); break;
                case Do.DropPod: if (bay.Pod != null) { bay.Pod.LetGo(); Report("Empty stealth pod released"); } break;
                case Do.IntoHold:
                    if (bay.Loading) { Clear(bay); bay.Unit.gameObject.SetActive(false); }
                    else bay.Unit.ForceRemoval();
                    Count(station);
                    Report("Hammerhead moved to the hold");
                    break;
                case Do.OutOfHold:
                    bay.Unit.Rearm(1, station!);
                    Count(station);
                    Report($"Hammerhead brought up from the hold ({station?.WeaponInfo.weaponName})");
                    break;
            }
        }

        private static string Left(Bay bay) => bay.Supplies == 0 ? $"none left in this {bay.Name}" : $"{bay.Supplies} left in this {bay.Name}";

        private static void Clear(Bay bay)
        {
            if (!bay.Loading) return;
            bay.Loading = false;
            bay.Hardpoint.ModifyMass(-bay.Weight);
        }

        private static void Count(WeaponStation? station)
        {
            if (station == null) return;
            station.AccountAmmo();
            Line(station);
            station.Updated();
        }

        /// <summary>
        /// The next to go is the first that is loaded (the game only counts up: a reloaded bay would never fire again), and has
        /// nothing in its way, if there is one.
        /// </summary>
        internal static void Line(WeaponStation station, System.Predicate<Weapon>? blocked = null)
        {
            int next = blocked == null ? -1 : station.Weapons.FindIndex(w => w != null && w.ammo > 0 && !blocked(w));
            if (next < 0) next = station.Weapons.FindIndex(w => w != null && w.ammo > 0);
            Next(station) = next < 0 ? station.Weapons.Count : next;
        }

        /// <summary>
        /// Someone watching the drone from outside goes on watching it, now from the Mercator. The game hangs its camera on
        /// what it follows and leaves it standing in the air when that is gone; switched off with the drone, it would go dark.
        /// </summary>
        private void KeepWatching(Unit drone)
        {
            var camera = SceneSingleton<CameraStateManager>.i;
            if (camera != null && camera.followingUnit == drone) camera.SetFollowingUnit(Mother);
        }

        /// <summary>
        /// The real drone is out of the world the moment the bay's own takes its place, all of it at once. Hiding it isn't
        /// enough: ten times a second, switched off or not, the game looks whether an aircraft near the camera should have
        /// full physics, and would build it up again there on the hook as a heap of loose, solid parts, clattering through
        /// the Mercator in a shower of sparks. So it may not (KeepSimplePatch). The host removes it in this very frame, before
        /// anything is drawn; the others switch it off until they are told so.
        /// </summary>
        private static void TakeAway(Unit drone)
        {
            if (drone is Aircraft a) Gone.Add(a);
            if (Server)
            {
                // with its parts, which fly beside it: the game itself takes them a frame later, and an engine whose clock strikes in
                // between looks for an aircraft that is gone
                foreach (var p in drone.partLookup) if (p != null) Destroy(p.gameObject);
                Destroy(drone.gameObject);
                return;
            }
            foreach (var p in drone.partLookup) if (p != null && !p.transform.IsChildOf(drone.transform)) p.gameObject.SetActive(false);
            drone.gameObject.SetActive(false);
        }

        internal void Report(string text)
        {
            if (SceneSingleton<CombatHUD>.i != null && SceneSingleton<CombatHUD>.i.aircraft == Mother && SceneSingleton<AircraftActionsReport>.i != null)
                SceneSingleton<AircraftActionsReport>.i.ReportText(text, 4f);
        }
    }

    [HarmonyPatch(typeof(Hardpoint), nameof(Hardpoint.SpawnMount))]
    internal static class ArmFittedPatch
    {
        private static void Postfix(Hardpoint __instance, Aircraft aircraft, NuclearOption.SavedMission.Loadout.Mount mount, GameObject __result)
        {
            if (__result == null || StealthPods.Arm == null || StealthPods.PodArm == null || aircraft == null || aircraft.definition == null || aircraft.definition.jsonKey != Plugin.MercatorKey) return;
            var units = __result.GetComponentsInChildren<MountedUnit>(true);
            var pod = __result.GetComponent<PodRelease>();
            if (units.Length == 1 && units[0].definition is AircraftDefinition d && d.jsonKey == "UCAV1") Deck.Fit(aircraft, __instance, units[0], pod != null ? StealthPods.PodArm : StealthPods.Arm, pod);
        }
    }

    [HarmonyPatch(typeof(Unit), nameof(Unit.UserCode_RpcRearm_1512805087))]
    internal static class DeckMessagePatch
    {
        private static bool Prefix(Unit __instance, RearmEventArgs args) => !Deck.Heard(__instance, args);
    }

    /// <summary>A drone's pilot turning for an air base turns for its Mercator instead.</summary>
    [HarmonyPatch]
    internal static class HomewardPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            new[] { nameof(Pilot.SwitchState), "SwitchStateNew" }.Select(n => (System.Reflection.MethodBase)AccessTools.Method(typeof(Pilot), n)).Where(m => m != null);

        private static void Prefix(Pilot __instance, ref PilotBaseState state)
        {
            if (!(state is AIPilotLandingState) || __instance.aircraft == null) return;
            var deck = Deck.For_(__instance.aircraft);
            if (deck != null) state = new RecoveryPilot(deck);
        }
    }

    /// <summary>
    /// Launches the first loaded drone of the station; none from a drop bay while one is being taken aboard by the other, or
    /// from a pod while one is taken into the pod beside it (it would fall on the one below).
    /// </summary>
    [HarmonyPatch(typeof(WeaponStation), nameof(WeaponStation.LaunchMount))]
    internal static class LaunchOrderPatch
    {
        private static bool Prefix(WeaponStation __instance, Unit owner)
        {
            var deck = owner != null ? owner.GetComponent<Deck>() : null;
            if (deck == null || !__instance.Weapons.Any(w => w is MountedUnit)) return true;
            bool Blocked(Weapon w) => deck.Bays.FirstOrDefault(b => b.Unit == w) is Deck.Bay from && deck.InTheWay(from);
            Deck.Line(__instance, Blocked);
            var loaded = __instance.Weapons.Where(w => w != null && w.ammo > 0).ToList();
            if (owner!.LocalSim && loaded.Count > 0 && loaded.All(Blocked)) { deck.Report("Hammerhead coming aboard: wait to launch"); return false; }
            return true;
        }
    }
}

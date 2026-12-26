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
    internal sealed partial class Deck : MonoBehaviour
    {
        internal const int HoldRoom = 4;
        /// <summary>Times a drone can be refuelled and rearmed in each before the Mercator itself has to.</summary>
        internal const int BaySupplies = 2, PodSupplies = 1;
        /// <summary>The self-test doesn't wait a whole minute.</summary>
        internal static float TestReload;
        private const int Mark = 0x4D52;                                        // our messages among the game's re-arm ones
        private enum Do { Lower = 1, PutAway, Catch, Ready, IntoHold, OutOfHold, Close, LetGo, DropPod, Launch }

        internal sealed class Bay
        {
            public int Id;                                                      // the same on every machine: its place among the aircraft's stations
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
            public Unit? Coming;                                                // the one its arm came down for
            public float ReadyAt, Since, EmptySince;                            // ready never: nothing left to rearm it with
            public float Weight;                                                // of that drone, on the bay
            public int Number;                                                  // the drone's own on its pilot's list, which it keeps while it is aboard; 0: none yet
            public int Planned;                                                 // none yet: the one it will have, and has painted on
            public string Came = "", Next = "";                                 // the class of the one being rearmed; what it goes out as, "": the same
            public Duty? Duty;                                                  // what it goes out again for by itself (Relaunch.cs)
            public bool Queued;                                                 // "launch all": it goes as soon as it is its turn, and until it is out
            public List<Unit>? SentAt;                                          // the targets selected then
            public string Kind => Hammerheads.KeyOf(Unit.info);
            public bool Free => Usable && !Loading && Unit.ammo <= 0 && !Unit.gameObject.activeSelf && !Arm.Out;
            public bool Loaded => Unit.ammo > 0;
        }

        private static readonly Dictionary<Aircraft, (Aircraft mother, MountedUnit? from)> Home = new Dictionary<Aircraft, (Aircraft, MountedUnit?)>();
        private static readonly Dictionary<Aircraft, float> Refused = new Dictionary<Aircraft, float>();
        private static readonly AccessTools.FieldRef<WeaponStation, int> Next = AccessTools.FieldRefAccess<WeaponStation, int>("weaponIndex");

        internal Aircraft Mother = null!;
        internal readonly List<Bay> Bays = new List<Bay>();
        internal readonly List<Stored> Hold = new List<Stored>();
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
        /// <summary>How full its tanks were when the computer took it over as a mothership.</summary>
        internal float SetOutWith;
        private float _steadySince, _check;

        internal static bool Server => NetworkManagerNuclearOption.i != null && NetworkManagerNuclearOption.i.Server.Active;

        /// <summary>A Hammerhead was hung in one of a Mercator's drop bays or pods: it gets its arm, and its supplies.</summary>
        internal static void Fit(Aircraft aircraft, Hardpoint hardpoint, MountedUnit unit, GameObject arm, PodRelease? pod)
        {
            var deck = aircraft.GetComponent<Deck>();
            if (deck == null) { deck = aircraft.gameObject.AddComponent<Deck>(); deck.Mother = aircraft; Flight.Make(aircraft); }
            deck.Bays.RemoveAll(b => b.Unit == null || b.Hardpoint == hardpoint);
            var a = Instantiate(arm, hardpoint.transform, false);
            a.name = "Arrestor arm";
            var sets = aircraft.weaponManager.hardpointSets;
            int set = System.Array.FindIndex(sets, s => s != null && s.hardpoints.Contains(hardpoint));
            var bay = new Bay { Id = set * 8 + sets[set].hardpoints.IndexOf(hardpoint), Hardpoint = hardpoint, Unit = unit, Arm = a.GetComponent<RecoveryArm>(), Deck = deck, Pod = pod };
            deck._sorted = false;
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
            RecoveryPilot.GuidedNow.RemoveWhere(k => k == null);
            var from = mother.GetComponent<Deck>()?.Bays.Where(b => b.Usable && b.Unit.ammo <= 0).OrderBy(b => Vector3.Distance(b.Unit.transform.position, drone.transform.position)).FirstOrDefault();
            Home[drone] = (mother, from?.Unit);
            GrabPoint.Fit(drone.transform);
            Flight.Make(mother).Launched(drone, from?.Unit);
            if (from == null) return;
            Handover.Begin(drone, from.Unit);
            from.Deck._tellPlaces = 0f;                                          // the others hear of the drone and of its place in one go
            from.Deck.TellPlaces();
        }

        // ---------- which drones ----------

        /// <summary>
        /// The Mercator to go back to, if there is one that can take the drone now: its own as long as that has a place for it (if it is too low
        /// or too slow just then, none: the drone waits for it); without that, the nearest.
        /// </summary>
        internal static Deck? For_(Aircraft drone)
        {
            if (!Plugin.Recovery.Value || !Server || !Home.TryGetValue(drone, out var own) || Damaged(drone)) return null;
            if (Never(drone, own.mother) == null) { var hers = own.mother.GetComponent<Deck>(); return hers.CanTakeAnother ? hers : null; }
            if (Refused.TryGetValue(drone, out float until) && Time.timeSinceLevelLoad < until) return null;
            return UnitRegistry.allAircraft.Where(a => a != null && !a.disabled && a.NetworkHQ == drone.NetworkHQ && Vector3.Distance(a.transform.position, drone.transform.position) < 60000f)
                               .Select(a => a.GetComponent<Deck>()).Where(d => d != null && d.CanTakeAnother)
                               .OrderBy(d => Vector3.Distance(d.Mother.transform.position, drone.transform.position)).FirstOrDefault();
        }

        private static bool Damaged(Aircraft drone) => drone.partLookup.Any(p => p != null && p.IsDetached());

        /// <summary>Why that Mercator will not take the drone, now or later; null if it will.</summary>
        internal static string? Never(Aircraft drone, Aircraft? mother)
        {
            if (Server && !Plugin.Recovery.Value) return "lands at a base, recovery is switched off";
            if (Damaged(drone)) return "is damaged and lands at a base";
            var deck = mother != null && !mother.disabled ? mother.GetComponent<Deck>() : null;
            // (a bay whose arm is down for this very drone isn't taken: that is its own)
            int others = deck == null ? 0 : deck.Aboard - (deck.Bays.Any(b => b.Usable && !b.Loading && b.Arm.Out && ReferenceEquals(b.Coming, drone)) ? 1 : 0);
            return deck == null || !deck.Bays.Any(b => b.Usable) || others >= deck.Capacity ? "lands at a base, there is no place left aboard" : null;
        }

        /// <summary>What keeps a Mercator from taking a drone aboard just now, for its pilot; nothing if it can. By what everybody can see of it.</summary>
        internal static string NotNow(Aircraft mother) => Snag(mother).what;

        /// <summary>Taken aboard: only a shell, until it is removed.</summary>
        internal static readonly HashSet<Aircraft> Gone = new HashSet<Aircraft>();

        internal static void Refuse(Aircraft drone, float seconds) => Refused[drone] = Time.timeSinceLevelLoad + seconds;

        /// <summary>The self-test plays a Mercator too low to take a drone.</summary>
        internal static bool TestLow;
        internal bool Flying => !TestLow && Mother != null && !Mother.disabled && Mother.radarAlt > 60f && Mother.speed > 70f;
        internal int Aboard => Hold.Count + Bays.Count(b => b.Usable && !b.Free);
        /// <summary>Reloads left in all of it.</summary>
        internal int Supplies => Bays.Where(b => b.Usable).Sum(b => b.Supplies);
        /// <summary>Drones it has room for, with the hold behind its drop bays.</summary>
        internal int Capacity => Bays.Count(b => b.Usable) + (Bays.Any(b => b.Usable && b.Pod == null) ? HoldRoom : 0);
        internal bool CanTakeAnother => Flying && Aboard + Coming.Count(c => !(LaneOf(c)?.For is Bay b) || b.Free) < Capacity;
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
        internal Vector3 Velocity { get { if (!Far) return Mother.rb.linearVelocity; Follow(); return Mother.rb.linearVelocity + _more; } }
        /// <summary>What was too much the last time it wasn't.</summary>
        internal string Unsteady = "";

        // Another player's Mercator, as the host has it. The game moves it once a picture, to where that player's game said it would be by now,
        // and that is a metre or two off its way, back and forth: nothing could hold still under it. What a drone follows is its way
        // smoothed. On that player's screen, in turn, the drone would be a tenth of a second behind, which at this speed is twenty metres:
        // so the host tells everybody where it is under the arm, and there it is drawn (Place).
        internal bool Far => Mother != null && Mother.remoteSim;
        private GlobalPosition _way, _shown;
        private Vector3 _steadier, _flown, _change, _more;                       // ..; what it does more than the speed the game gives it here
        private float _stepAt = -1f, _shownAt = -1f;

        /// <summary>From where the Mercator seems to be, at this physics step, to where it is on its way smoothed; nothing for one flown here.</summary>
        internal Vector3 Steadier { get { Follow(); return _steadier; } }
        /// <summary>How hard it turns or climbs, smoothed (m/s²): the game's own reading jumps about for such an aircraft.</summary>
        internal float Pulling { get { Follow(); return _change.magnitude; } }

        private void Follow()
        {
            if (!Far) { _steadier = _change = _more = Vector3.zero; return; }
            float dt = Time.fixedTime - _stepAt;
            if (dt == 0f) return;
            var at = Mother.transform.GlobalPosition();
            var v = Mother.rb.linearVelocity;
            float since = Time.fixedTime - _shownAt;
            var now = _shownAt < 0f || Mathf.Abs(since) > 0.3f ? at : _shown + v * since;      // from where it was drawn last to this step
            if (_stepAt < 0f || dt > 0.3f || dt < 0f) (_way, _flown, _change, _more) = (now, v, Vector3.zero, Vector3.zero);
            else
            {
                _way += (v + _more) * dt;
                var off = now - _way;
                if (off.sqrMagnitude > 900f) (_way, _more) = (now, Vector3.zero);
                else
                {
                    float keep = Mathf.Exp(-dt / 3f);
                    _way += off * (1f - keep * keep);
                    _more = Vector3.ClampMagnitude(_more + off * ((1f - keep) * (1f - keep) / dt), 12f);
                }
                _change = Vector3.Lerp(_change, Vector3.ClampMagnitude((v - _flown) / dt, 60f), Mathf.Min(1f, dt / 0.6f));
                _flown = v;
            }
            _stepAt = Time.fixedTime;
            _steadier = _way - at;
        }

        private void OnEnable() => Application.onBeforeRender += Drawn;
        private void OnDisable() => Application.onBeforeRender -= Drawn;
        private void LateUpdate() { if (GameManager.IsHeadless) Drawn(); }      // a server without a screen draws no pictures

        /// <summary>Everything is where this picture will show it.</summary>
        private void Drawn()
        {
            if (Mother == null) return;
            if (!Server) Place();
            foreach (var b in Bays) if (b.Arm != null) b.Arm.Drawn();
            if (Server && Far) (_shown, _shownAt) = (Mother.transform.GlobalPosition(), Time.time);
        }

        // ---------- the drones near that Mercator, on the other players' screens ----------

        /// <summary>Where the host says a drone is, in the frame of an arm: the one it comes to, or the one it has just left.</summary>
        private sealed class Spot { public Bay Bay = null!; public Vector3 At, Pace, Rel, Vel; public float Time = -9f, Weight; }
        private const int PlaceMark = 0x4D54;
        private const float LeftFor = 4.5f;                                     // seconds a launched one is shown that way
        private readonly Dictionary<Unit, Spot> _spots = new Dictionary<Unit, Spot>();
        private float _tellPlaces;

        /// <summary>The host: the drones on their way in, and those just launched (mm).</summary>
        private void TellPlaces()
        {
            if (!Far || Time.time < _tellPlaces) return;                        // (both flown on this machine, they are drawn together everywhere)
            _tellPlaces = Time.time + 0.1f;
            var l = new List<int> { PlaceMark };
            void Add(Unit drone, Bay bay, Vector3 at, bool leaving)
            {
                l.AddRange(new[] { unchecked((int)drone.persistentID.Id), bay.Id, Mathf.RoundToInt(at.x * 1000f), Mathf.RoundToInt(at.y * 1000f), Mathf.RoundToInt(at.z * 1000f), leaving ? 1 : 0 });
            }
            foreach (var c in Coming) if (c.Under(out var bay, out var at)) Add(c.Drone, bay, at, false);
            if (Flight.Of(Mother) is Flight flight)
                foreach (var d in flight.Out)
                    if (Time.timeSinceLevelLoad - d.LaunchedAt < LeftFor && d.Craft != null && Home.TryGetValue(d.Craft, out var home) && Bays.FirstOrDefault(b => b.Unit == home.from) is Bay from && from.Arm != null)
                        Add(d.Craft, from, from.Arm.transform.InverseTransformPoint(d.Craft.rb.position - Steadier), true);
            if (l.Count > 1) Mother.RpcRearm(new RearmEventArgs { Rearmer = Mother, Stations = l.ToArray() });
        }

        private void Places(int[] s)
        {
            for (int i = 1; i + 5 < s.Length; i += 6)
            {
                if (!UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i]) }, out var u) || u == null || !(Bays.FirstOrDefault(b => b.Id == s[i + 1]) is Bay bay)) continue;
                var at = new Vector3(s[i + 2], s[i + 3], s[i + 4]) / 1000f;
                float dt = 0f;
                if (!_spots.TryGetValue(u, out var spot) || spot.Bay != bay) _spots[u] = spot = new Spot { Bay = bay, Rel = at, Weight = s[i + 5] == 1 ? 1f : 0f };     // one that is launched is there at once
                else dt = Time.time - spot.Time;
                if (dt > 0.02f) spot.Pace = Vector3.ClampMagnitude(Vector3.Lerp(spot.Pace, (at - spot.At) / dt, 0.5f), 60f);
                (spot.At, spot.Time) = (at, Time.time);
            }
        }

        /// <summary>
        /// Just before a picture, after the game has put the drones where the network has them: from there to where they are beside the
        /// Mercator, gradually; and back again when the host says no more of them.
        /// </summary>
        private void Place()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            foreach (var u in _spots.Keys.ToList())
            {
                var spot = _spots[u];
                if (u == null || u.disabled || spot.Bay.Arm == null) { _spots.Remove(u!); continue; }
                float old = Time.time - spot.Time;
                spot.Weight = Mathf.MoveTowards(spot.Weight, old < 0.8f ? 1f : 0f, dt / 3.5f);
                if (spot.Weight <= 0f && old > 1f) { _spots.Remove(u); continue; }
                spot.Rel = Vector3.SmoothDamp(spot.Rel, spot.At + spot.Pace * Mathf.Min(old, 4f), ref spot.Vel, 0.2f, 80f, Mathf.Max(dt, 0.0001f));
                var arm = spot.Bay.Arm.transform;
                u.transform.position = Vector3.Lerp(u.transform.position, arm.TransformPoint(spot.Rel), Mathf.SmoothStep(0f, 1f, spot.Weight));
            }
        }

        private WeaponStation? Station(Bay bay) => Mother.weaponStations.FirstOrDefault(s => s.Weapons.Contains(bay.Unit));

        // ---------- the host's part ----------

        private void FixedUpdate()
        {
            if (Mother == null) return;
            Bays.RemoveAll(b => b.Unit == null || b.Hardpoint.part == null);
            foreach (var b in Bays) if (b.Loading && b.Unit.ammo > 0) Clear(b);  // re-armed at a base meanwhile
            if (Server) foreach (var b in Bays) if (b.Number > 0 && b.Loading && !b.Usable) { Flight.Of(Mother)?.Report($"{Who(b)} lost with its {b.Name}"); b.Number = 0; }
            SortOnce();
            Plan();
            Hints();
            if (!Server || Mother.disabled) return;
            var t = Mother.transform;
            if (Mathf.Abs(Mathf.DeltaAngle(0f, t.eulerAngles.z)) > 32f || Mathf.Abs(Mother.rb.linearVelocity.y) > 28f || (!Far && Mother.gForce > 1.5f))
            {
                _steadySince = Time.timeSinceLevelLoad;
                Unsteady = $"bank {Mathf.DeltaAngle(0f, t.eulerAngles.z):0}, climbing {Mother.rb.linearVelocity.y:0} m/s, g {Mother.gForce:0.0}";
            }
            if (Far && Pulling > 1.5f * 9.81f) { _steadySince = Time.timeSinceLevelLoad; Unsteady = $"turning or climbing with {Pulling / 9.81f:0.0} g"; }
            Coming.RemoveAll(c => !c.Alive);
            foreach (var lane in Lanes) Work(lane);
            TellPlaces();
            TellTable();
            GoAgain();

            if (Time.timeSinceLevelLoad < _check) return;
            _check = Time.timeSinceLevelLoad + 1f;
            foreach (var b in Bays.Where(b => b.Loading && !b.Arm.Out && Time.timeSinceLevelLoad >= b.ReadyAt)) { Tell(Do.Ready, b, arg: Outfit(b.Came, b.Next)); return; }
            // an empty bay nobody is coming for is filled from the hold
            if (Hold.Where(h => h.ReadyAt <= Time.timeSinceLevelLoad).OrderBy(h => h.Queued || h.Duty != null ? 0 : 1).ThenBy(h => h.ReadyAt).FirstOrDefault() is Stored ready)
            {
                void Up(Bay to) { Hold.Remove(ready); (to.Number, to.Duty, to.Queued, to.SentAt) = (ready.Number, ready.Duty, ready.Queued, ready.SentAt); Tell(Do.OutOfHold, to, arg: Outfit(ready.Kind, ready.Next) | ready.Number << 24); }
                var empty = Bays.Where(b => b.Pod == null && b.Free && b != ToBays.For && Shut(b)).ToList();
                foreach (var b in Bays) if (!b.Free) b.EmptySince = Time.timeSinceLevelLoad;
                var next = empty.FirstOrDefault(b => Time.timeSinceLevelLoad - b.EmptySince > 8f);
                if (next != null && empty.Count > Coming.Count(c => Way(c.Drone, false))) { Up(next); return; }
                // and one that can't be rearmed any more makes way for one that was: they change places
                var spent = Bays.FirstOrDefault(b => b.Pod == null && b.Usable && b != ToBays.For && b.Loading && float.IsInfinity(b.ReadyAt) && !b.Arm.Out && Shut(b) && Time.timeSinceLevelLoad - b.Since > 8f);
                if (spent != null)
                {
                    Hold.Add(Put(spent));
                    Tell(Do.IntoHold, spent);
                    Up(spent);
                    return;
                }
                // one that is to go out, and nobody in the bays is: it changes places with one that stays
                if ((!ready.Queued && ready.Duty == null) || !Flying || NotNow(Mother) != "" || Bays.Any(b => b.Pod == null && b.Usable && (b.Queued || b.Duty != null) && (b.Loaded || Leaving(b)))) return;
                var idle = Bays.Where(b => b.Pod == null && b.Usable && b != ToBays.For && (b.Loaded || b.Loading) && !b.Queued && b.Duty == null && !b.Arm.Out && Shut(b) && Time.timeSinceLevelLoad - b.Since > 8f).OrderBy(b => b.Loading ? 0 : 1).FirstOrDefault();
                if (idle == null) return;
                Hold.Add(Put(idle));
                Tell(Do.IntoHold, idle);
                Up(idle);
            }
        }

        private static bool Shut(Bay b) => b.Hardpoint.bayDoors.All(d => d == null || !d.IsOpen());

        /// <summary>One way in: whose turn it is, where to, and the arm there.</summary>
        private void Work(Lane lane)
        {
            if (lane.Active != null && (!Coming.Contains(lane.Active) || lane.Active.CalledOff)) lane.Active = null;
            // its own place first, then the nearest
            if (lane.Active == null && Flying)
                lane.Active = Coming.Where(c => Waiting(c) && !c.CalledOff && Way(c.Drone, lane.Pods)).OrderBy(c => Own(c.Drone) != null ? 0 : 1).ThenBy(c => c.Distance).FirstOrDefault();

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
            Hold.Add(Put(moved));
            Tell(Do.IntoHold, moved);
            return moved;
        }

        /// <summary>The drone in that bay, as it goes into the hold.</summary>
        private static Stored Put(Bay bay) => new Stored { ReadyAt = bay.Loading ? bay.ReadyAt : 0f, Kind = bay.Loading ? bay.Came : bay.Kind, Next = bay.Loading ? bay.Next : "", Number = bay.Number > 0 ? bay.Number : bay.Planned, Duty = bay.Duty, Queued = bay.Queued, SentAt = bay.SentAt };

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

        private const int AtBase = 0x200;

        /// <summary>The Mercator's own, whose Mercator was lost.</summary>
        internal static void Adopt(Aircraft drone, Aircraft mother) => Home[drone] = (mother, null);

        /// <summary>
        /// The host, just before a base fills up what is missing: to the game a drone being rearmed is an empty place, and it would sell its pilot a
        /// new one. Those aboard are made ready there, as what they are or are to be; those in the hold take the places that are free, and what
        /// is left of them stays at the base, for what they cost.
        /// </summary>
        internal void AtTheBase()
        {
            int ready = 0;
            foreach (var b in Bays.Where(b => b.Usable && b.Loading && b.Unit.ammo <= 0).ToList()) { Tell(Do.Ready, b, arg: Outfit(b.Came, b.Next) | AtBase); ready++; }
            foreach (var h in Hold.OrderBy(h => h.ReadyAt).ToList())
            {
                if (!(Bays.FirstOrDefault(b => b.Pod == null && b.Free) is Bay to)) break;
                Hold.Remove(h);
                (to.Number, to.Duty) = (h.Number, h.Duty);
                Tell(Do.OutOfHold, to, arg: Outfit(h.Kind, h.Next) | AtBase | h.Number << 24);
                ready++;
            }
            float back = HoldWorth();
            int left = Hold.Count;
            Hold.Clear();
            _tellTable = 0f;
            if (Mother.Player != null && back > 0f) Mother.Player.AddAllocation(back);
            if (ready + left > 0) Flight.Of(Mother)?.Report($"{(ready > 0 ? $"{ready} Hammerhead{(ready == 1 ? "" : "s")} made ready by the base" : "")}{(ready > 0 && left > 0 ? "; " : "")}{(left > 0 ? $"{left} from the hold stay{(left == 1 ? "s" : "")} here, {UnitConverter.ValueReading(back)} back" : "")}");
        }
        private float HoldWorth() => Hold.Sum(h => Hammerheads.Price(h.Kind));

        /// <summary>What the game doesn't count when a Mercator is handed back: the drones that aren't ready, and those in the hold.</summary>
        internal float Uncounted() => HoldWorth() + Bays.Where(b => b.Usable && b.Loading && b.Unit.ammo <= 0).Sum(b => Hammerheads.Price(b.Came != "" ? b.Came : b.Kind));

        /// <summary>Rearmed at a base: every place that got its drone back, or had it, has its supplies again.</summary>
        private void Restock(RearmEventArgs args)
        {
            bool any = false;
            foreach (var b in Bays)
            {
                if (b.Unit == null) continue;
                var station = Station(b);
                int s = station == null ? -1 : Mother.weaponStations.IndexOf(station);
                if (s < 0 || args.Stations == null || s >= args.Stations.Length || (args.Stations[s] < 0 && station!.Ammo < station.FullAmmo)) continue;      // not enough money, or not enough left there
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

        private void Tell(Do what, Bay bay, Unit? drone = null, int arg = 0)
        {
            Act(what, bay, drone, arg);
            Mother.RpcRearm(new RearmEventArgs { Rearmer = drone != null ? drone : Mother, Stations = new[] { Mark, (int)what, bay.Id, arg } });
            if (what != Do.Close && what != Do.LetGo) _tellTable = 0f;
        }

        // ---------- every machine's part ----------

        internal static bool Heard(Unit unit, RearmEventArgs args)
        {
            var deck = unit.GetComponent<Deck>();
            if (Flight.Told(unit, args)) return true;
            if (args.Stations != null && args.Stations.Length > 0 && args.Stations[0] == PlaceMark) { if (!Server && deck != null) deck.Places(args.Stations); return true; }
            if (args.Stations != null && args.Stations.Length > 0 && args.Stations[0] == Disguise.Mark) { Disguise.Hear(args.Stations); return true; }
            if (args.Stations != null && args.Stations.Length > 0 && args.Stations[0] == Flight.TextMark) { if (!Server && deck != null) deck.Report(Flight.Unpack(args.Stations)); return true; }
            if (args.Stations != null && args.Stations.Length > 0 && args.Stations[0] == TableMark) { if (!Server && deck != null) deck.HearTable(args.Stations); return true; }
            if (args.Stations == null || args.Stations.Length != 4 || args.Stations[0] != Mark) { if (deck != null) deck.Restock(args); return false; }
            if (Server) return true;                                            // done already
            var bay = deck != null ? deck.Bays.FirstOrDefault(b => b.Id == args.Stations[2]) : null;
            if (bay != null) deck!.Act((Do)args.Stations[1], bay, args.Rearmer, args.Stations[3]);
            return true;
        }

        private void Act(Do what, Bay bay, Unit? drone, int arg = 0)
        {
            if (what == Do.Ready || what == Do.OutOfHold) Refit(bay, arg);
            var station = Station(bay);
            bay.Since = Time.timeSinceLevelLoad;
            switch (what)
            {
                case Do.Lower: bay.Coming = drone; bay.Arm.Lower(); if (drone != null) GrabPoint.Fit(drone.transform).Set(true); Report($"{(Flight.Find(drone as Aircraft, out var its_, out var that) && its_.Mother == Mother ? $"Hammerhead {that.Number}" : "Hammerhead")} on approach: arrestor arm down"); break;
                case Do.PutAway: bay.Arm.PutAway(); break;
                case Do.Catch:
                    bay.Arm.CatchPoint(out var at, out var turn);
                    (bay.Number, bay.Came, bay.Next, bay.Duty) = (0, bay.Kind, "", null);
                    (bay.Queued, bay.SentAt) = (false, null);
                    if (drone is Aircraft craft && Flight.Find(craft, out var of, out var its)) (bay.Number, bay.Came, bay.Next) = (of.Mother == Mother ? its.Number : Flight.Of(Mother)?.FreeNumber() ?? 0, its.Kind != "" ? its.Kind : bay.Kind, its.Next);
                    // its own Mercator was lost: it stays what it was, and gets a number here
                    else if (drone is Aircraft stray) (bay.Number, bay.Came) = (Flight.Of(Mother)?.FreeNumber() ?? 0, Flight.ClassOf(stray) is { Length: > 0 } was ? was : bay.Kind);
                    if (drone is Aircraft guest && Flight.Find(guest, out var others, out var brought) && others.Mother != Mother) Flight.Of(Mother)?.Carry(bay.Number, brought.Kills);
                    if (drone is Aircraft one && Flight.Find(one, out var hers, out var mine) && hers.Mother == Mother && mine.Again) bay.Duty = Duty.Of(mine);
                    if (drone != null) { (at, turn) = (drone.transform.position, drone.transform.rotation); KeepWatching(drone); RunDown.Take(drone, bay.Arm.Clamp); Scars.Put(drone, bay.Unit); TakeAway(drone); }
                    bay.Loading = true;
                    bool stocked = bay.Supplies > 0;
                    if (stocked) bay.Supplies--;
                    bay.ReadyAt = !stocked ? float.PositiveInfinity : Time.timeSinceLevelLoad + (TestReload > 0f ? TestReload : Plugin.ReloadSeconds.Value);
                    bay.Weight = bay.Unit.definition.unitPrefab.GetComponent<Unit>().GetPrefabMass();
                    bay.Hardpoint.ModifyMass(bay.Weight);
                    bay.Arm.Catch(at, turn);
                    Report(!stocked ? $"{Who(bay)} recovered; nothing left to rearm it with: rearm at a base"
                         : bay.Pod != null ? $"{Who(bay)} back in its pod, rearming with the pod's supplies"
                         : $"{Who(bay)} recovered, rearming; {Left(bay)}");
                    break;
                case Do.Ready:
                    Clear(bay);
                    bay.Unit.Rearm(1, station!);
                    Count(station);
                    string wanted = (arg & Poor) != 0 ? $", not enough money for a {Hammerheads.ShortName(Hammerheads.KeyAt(arg >> 16 & 0xFF))}" : bay.Came != bay.Kind && bay.Came != "" ? $", was {Hammerheads.ShortName(bay.Came)}" : "";
                    (bay.Came, bay.Next) = ("", "");
                    if ((arg & AtBase) != 0) break;                             // (the base says so for all of them)
                    Report($"{Who(bay)} rearmed and ready ({station?.WeaponInfo.weaponName}{wanted}); {(Supplies > 0 ? $"{Supplies} reload{(Supplies == 1 ? "" : "s")} left aboard" : "that was the last reload")}");
                    break;
                case Do.Close: bay.Arm.Close(drone); break;
                case Do.LetGo: bay.Arm.LetGo(); break;
                case Do.Launch: Go(bay, station, arg == 1); break;
                case Do.DropPod: if (bay.Pod != null) { bay.Pod.LetGo(); Report("Empty stealth pod released"); } break;
                case Do.IntoHold:
                    string stowed = Who(bay);
                    if (bay.Loading) { Clear(bay); bay.Unit.gameObject.SetActive(false); }
                    else bay.Unit.ForceRemoval();
                    (bay.Number, bay.Planned, bay.Came, bay.Next, bay.Duty) = (0, 0, "", "", null);
                    (bay.Queued, bay.SentAt) = (false, null);
                    Count(station);
                    Report($"{stowed} moved to the hold");
                    break;
                case Do.OutOfHold:
                    bay.Unit.Rearm(1, station!);
                    Count(station);
                    if ((arg >> 24 & 0x7F) is int up && up > 0) bay.Number = up;
                    if ((arg & AtBase) == 0) Report($"{Who(bay)} brought up from the hold ({station?.WeaponInfo.weaponName})");
                    break;
            }
        }

        private static string Who(Bay bay) => bay.Number > 0 || bay.Planned > 0 ? $"Hammerhead {(bay.Number > 0 ? bay.Number : bay.Planned)}" : "Hammerhead";
        private static string Left(Bay bay) => bay.Supplies == 0 ? $"none left in this {bay.Name}" : $"{bay.Supplies} left in this {bay.Name}";

        private static void Clear(Bay bay)
        {
            if (!bay.Loading) return;
            bay.Loading = false;
            Scars.Clear(bay.Unit);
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
            if (text == "" || SceneSingleton<CombatHUD>.i == null || SceneSingleton<CombatHUD>.i.aircraft != Mother) return;
            if (SceneSingleton<AircraftActionsReport>.i != null) SceneSingleton<AircraftActionsReport>.i.ReportText(text, 4f);
            Wheel.Say(text);                                                    // over the map and from outside that can't be seen
        }
    }

    /// <summary>A base fills up a Mercator: its own drones first, that it has already.</summary>
    [HarmonyPatch(typeof(Rearmer), nameof(Rearmer.ProcessRearmRequest))]
    internal static class BaseRearmPatch
    {
        private static void Prefix(Unit unitToRearm) { if (Deck.Server && unitToRearm != null && !unitToRearm.disabled && unitToRearm.TryGetComponent<Deck>(out var deck)) deck.AtTheBase(); }
    }

    /// <summary>A Mercator is handed back at a base: what is aboard is paid back, also what isn't ready.</summary>
    [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.ReturnWeapons))]
    internal static class HandedBackPatch
    {
        private static readonly AccessTools.FieldRef<WeaponManager, Aircraft> Of = AccessTools.FieldRefAccess<WeaponManager, Aircraft>("aircraft");
        private static void Prefix(WeaponManager __instance)
        {
            var a = Of(__instance);
            if (Deck.Server && a != null && a.Player != null && a.TryGetComponent<Deck>(out var deck) && deck.Uncounted() is float worth && worth > 0f) a.Player.AddAllocation(worth);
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

    [HarmonyPatch]
    internal static class DeckMessagePatch
    {
        private static System.Reflection.MethodBase TargetMethod() => Plugin.Generated(typeof(Unit), "UserCode_RpcRearm_");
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
            if ((state is AIPilotTransportState || state is AIPilotCombatModes) && CarrierPilot.Takes(__instance.aircraft)) { state = new CarrierPilot(); return; }      // one of the computer's
            if (!(state is AIPilotLandingState) || __instance.aircraft == null) return;
            if (Flight.Keep(__instance.aircraft, out var keep)) { state = keep; return; }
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
        private static bool Prefix(WeaponStation __instance, Unit owner, Unit target)
        {
            var deck = owner != null ? owner.GetComponent<Deck>() : null;
            if (deck == null || !__instance.Weapons.Any(w => w is MountedUnit)) return true;
            bool Blocked(Weapon w) => deck.Bays.FirstOrDefault(b => b.Unit == w) is Deck.Bay from && deck.InTheWay(from);
            Deck.Line(__instance, Blocked);
            var loaded = __instance.Weapons.Where(w => w != null && w.ammo > 0).ToList();
            if (owner!.LocalSim && loaded.Count > 0 && loaded.All(Blocked)) { deck.Report("Hammerhead coming aboard: wait to launch"); return false; }
            if (Deck.Server) deck.ByHand();
            // (on its way out from now on: an order can still reach it)
            if ((loaded.FirstOrDefault(w => !Blocked(w)) ?? loaded.FirstOrDefault()) is Weapon goes && deck.Bays.FirstOrDefault(b => b.Unit == goes) is Deck.Bay its) its.Since = Time.timeSinceLevelLoad;
            // launched at a target: that is its first order
            if (Deck.Server && loaded.FirstOrDefault(w => !Blocked(w)) is Weapon first) { if (target != null && target.NetworkHQ != owner.NetworkHQ) Flight.FiredAt[first] = target; else Flight.FiredAt.Remove(first); }
            return true;
        }
    }
}

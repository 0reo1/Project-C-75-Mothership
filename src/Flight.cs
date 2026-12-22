// The Hammerheads a Mercator has out, and what its pilot tells them to do.
//   Hunt      they look for targets themselves, as in the game, but not further from the Mercator than the setting says
//   Attack    the targets the pilot has selected; then on with what they did before
//   Escort    beside the Mercator, and at what threatens it
//   Hold      circling where the Mercator was when it was told, and at what comes near
//   Home      back aboard
// A drone that is out of weapons or low on fuel comes home whatever its orders. One launched with a target selected attacks that
// first. Orders are carried out where the drones are flown (the host): it looks at each of them a few times a second and gives its
// pilot the state it should be in. The game's own combat pilot does the fighting; only its choice of targets is narrowed down.
// Another player's orders reach the host, and the host's reports that player, inside messages the game has anyway.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal enum Order { Hunt, Attack, Escort, Hold, Home }
    internal enum Doing { Launching, Hunting, Attacking, Escorting, Holding, Returning, Approach, Landing }

    internal sealed class Drone
    {
        public Aircraft Craft = null!;
        public int Number;                                                      // on the list, from 1
        public string Kind = "", Name = "";                                     // its class: the mount's key, and as it is shown
        public Order Standing;                                                  // Hunt, Escort or Hold: what it does when nothing else is asked of it
        public bool Homeward, Fresh;                                            // ordered home; an order not yet acted on
        public readonly List<Unit> Targets = new List<Unit>();                  // to attack
        public GlobalPosition Point;                                            // where to hold
        public int Slot;                                                        // its place beside the Mercator, or on the circle
        public float LaunchedAt, Quiet, Away, Lost;                             // seconds without a target; until then it lets one be that is too far; seconds the one it was told to attack can't be found
        // for the list on the screen
        public Doing Now;
        public Unit? After;
        public string Arms = "";
        public float Fuel = 1f;
        private LaserBall[]? _lasers;
        /// <summary>A Guardian's two, once they are there.</summary>
        public LaserBall[] Lasers
        {
            get
            {
                if (_lasers != null || Kind != Hammerheads.Guardian || Craft == null) return _lasers ?? System.Array.Empty<LaserBall>();
                var l = Craft.GetComponentsInChildren<LaserBall>(true);
                if (l.Length > 0) _lasers = l;
                return l;
            }
        }
    }

    internal sealed class Flight : MonoBehaviour
    {
        private const int Mark = 0x4D53, Call = 0xE0;                           // our reports among the game's re-arm messages; our orders among its launches
        private const float Patience = 45f;                                     // seconds
        private const float AirGuard = 20000f, CloseGuard = 7000f, GroundGuarded = 12000f, HoldGuard = 12000f;
        private static readonly Dictionary<Aircraft, (Flight flight, Drone drone)> All = new Dictionary<Aircraft, (Flight, Drone)>();
        private static readonly AccessTools.FieldRef<AIPilotCombatModes, Unit> Prey = AccessTools.FieldRefAccess<AIPilotCombatModes, Unit>("currentTarget");
        private static readonly System.Reflection.MethodInfo Assess = AccessTools.Method(typeof(AIPilotCombatModes), "AssessHQTargets");

        private static readonly AccessTools.FieldRef<PowerSupply, float> Charge = AccessTools.FieldRefAccess<PowerSupply, float>("charge"), Most = AccessTools.FieldRefAccess<PowerSupply, float>("maxCharge"), Extra = AccessTools.FieldRefAccess<PowerSupply, float>("extraCapacitance");

        internal Aircraft Mother = null!;
        internal Shield Shield { get; }
        public Flight() { Shield = new Shield(this); }
        internal readonly List<Drone> Out = new List<Drone>();
        private float _next, _tell;
        private int _turn;

        internal static Flight? Of(Aircraft? mother) => mother != null && mother.TryGetComponent<Flight>(out var f) ? f : null;
        internal static bool Find(Aircraft? craft, out Flight flight, out Drone drone)
        {
            if (craft != null && All.TryGetValue(craft, out var f) && f.flight != null) { (flight, drone) = f; return true; }
            (flight, drone) = (null!, null!);
            return false;
        }

        internal static Flight Make(Aircraft mother)
        {
            if (mother.TryGetComponent<Flight>(out var f)) return f;
            f = mother.gameObject.AddComponent<Flight>();
            f.Mother = mother;
            return f;
        }

        private void OnDestroy() { foreach (var k in All.Where(k => k.Value.flight == this || k.Key == null).Select(k => k.Key).ToList()) All.Remove(k); }

        // ---------- who is out ----------

        /// <summary>The mounts' targets when they were fired: the drone that comes out of one goes for it.</summary>
        internal static readonly Dictionary<Weapon, Unit> FiredAt = new Dictionary<Weapon, Unit>();

        internal void Launched(Aircraft craft, MountedUnit? from)
        {
            foreach (var k in All.Keys.Where(k => k == null).ToList()) All.Remove(k);
            string key = from != null && from.info != null ? Hammerheads.KeyOf(from.info) : "";
            var d = new Drone { Craft = craft, Number = Enumerable.Range(1, 99).First(n => Out.All(o => o.Number != n)), Kind = key, Name = Hammerheads.ShortName(key), LaunchedAt = Time.timeSinceLevelLoad, Fresh = true };
            d.Standing = key == Hammerheads.Guardian ? Order.Escort : Order.Hunt;
            if (d.Standing == Order.Escort) d.Slot = FreeSlot(d);
            if (from != null && FiredAt.TryGetValue(from, out var at))
            {
                FiredAt.Remove(from);
                if (at != null && !at.disabled && key != Hammerheads.Guardian && CanHurt(d, at)) d.Targets.Add(at);
            }
            Out.Add(d);
            All[craft] = (this, d);
        }

        /// <summary>Beside the Mercator: the first place free, on the side it is on if there is a choice.</summary>
        private int FreeSlot(Drone d)
        {
            bool right = d.Craft == null || Vector3.Dot(d.Craft.transform.position - Mother.transform.position, Mother.transform.right) >= 0f;
            for (int row = 0; ; row++)
                foreach (int side in right ? new[] { 0, 1 } : new[] { 1, 0 })
                    if (Out.All(o => o == d || o.Slot != 2 * row + side || o.Standing == Order.Hunt)) return 2 * row + side;
        }

        // ---------- orders, where they are given ----------

        /// <summary>Which drones the next order is for: 0 all of them, then one class after the other, then one drone after the other.</summary>
        internal int Pick;
        private List<(string label, System.Func<Drone, bool> of)> Picks()
        {
            var l = new List<(string, System.Func<Drone, bool>)> { ("ALL", _ => true) };
            var kinds = Out.GroupBy(d => d.Kind).ToList();
            if (kinds.Count > 1) foreach (var k in kinds) l.Add((k.First().Name + (k.Count() > 1 ? " x" + k.Count() : ""), d => d.Kind == k.Key));
            if (Out.Count > 1) foreach (var o in Out.OrderBy(o => o.Number)) l.Add(($"{o.Number} {o.Name}", d => d == o));
            return l;
        }
        internal string PickName { get { var l = Picks(); return l[Pick % l.Count].label; } }
        internal bool Picked(Drone d) { var l = Picks(); return l[Pick % l.Count].of(d); }
        internal void PickNext() => Pick = (Pick + 1) % Picks().Count;

        /// <summary>The pilot's order to the drones picked. What came of it, for the pilot.</summary>
        internal string Give(Order order)
        {
            var to = Out.Where(d => d.Craft != null && !d.Craft.disabled && Picked(d)).ToList();
            bool all = Pick == 0;
            Pick = 0;
            if (to.Count == 0) return "No Hammerheads out";
            var targets = new List<Unit>();
            if (order == Order.Attack)
            {
                targets = Mother.weaponManager.GetTargetList().Where(t => t != null && !t.disabled && t.NetworkHQ != Mother.NetworkHQ).Take(12).ToList();
                if (targets.Count == 0) return "Hammerheads: select a target first";
                // told to all of them, the escort stays with the Mercator, and those that can do nothing to it are not sent
                int asked = to.Count;
                if (all) to.RemoveAll(d => d.Kind == Hammerheads.Guardian);
                to.RemoveAll(d => !targets.Any(t => CanHurt(d, t)));
                if (to.Count == 0) return asked == 1 ? "That Hammerhead has nothing to hurt it with" : "No Hammerhead out has anything to hurt it with";
            }
            var here = Mother.GlobalPosition();
            if (Deck.Server) foreach (var d in to) Do(d, order, targets, here);
            else Send(order, Mask(to), targets, (station, about, at) => Mother.CmdLaunchMissile(station, about, at));
            string who = to.Count == 1 ? $"Hammerhead {to[0].Number}" : $"{to.Count} Hammerheads";
            return order switch
            {
                Order.Attack => $"{who}: attack {(targets.Count == 1 ? Hammerheads.Called(targets[0]) : targets.Count + " targets")}",
                Order.Escort => $"{who}: escort me",
                Order.Hold => $"{who}: hold here",
                Order.Home => $"{who}: come home",
                _ => $"{who}: hunt freely",
            };
        }

        /// <summary>Whether one of its weapons is made for that.</summary>
        internal static bool CanHurt(Drone d, Unit target)
        {
            if (d.Craft == null || target == null || target.definition == null) return false;
            foreach (var s in d.Craft.weaponStations)
                if (s.Ammo > 0 && s.WeaponInfo != null && target.definition.GetOpportunity(s.WeaponInfo.effectiveness) > 0.05f && s.WeaponInfo.armorTierEffectiveness >= target.definition.armorTier) return true;
            return false;
        }

        // ---------- orders, where they are carried out ----------

        /// <summary>The drones by their numbers on the list, which is the same for the host and for the pilot, as bits: 1 to 23, what a float holds exactly.</summary>
        internal static int Mask(IEnumerable<Drone> drones) => drones.Where(d => d.Number > 0 && d.Number < 24).Aggregate(0, (m, d) => m | 1 << d.Number);

        /// <summary>
        /// An order on its way to the host: one message, or one for each target, however many drones it is for (the game lets a player send
        /// only so many in a second). The place to hold is where the host has the Mercator when it arrives.
        /// </summary>
        internal static void Send(Order order, int mask, List<Unit> targets, System.Action<byte, Unit?, GlobalPosition> send)
        {
            if (order != Order.Attack) send((byte)(Call | (int)order), null, new GlobalPosition(mask, 0f, 1f));
            else for (int i = 0; i < targets.Count; i++) send((byte)(Call | (int)order), targets[i], new GlobalPosition(mask, 0f, i == 0 ? 1f : 0f));
        }

        /// <summary>Another player's order arrives at the host.</summary>
        internal static bool Heard(Aircraft mother, byte station, Unit? about, GlobalPosition at)
        {
            if ((station & Call) != Call) return false;
            var flight = Of(mother);
            var order = (Order)(station & 0x1F);
            if (flight == null || order > Order.Home || !(at.x >= 0f && at.x < 1 << 24)) return true;
            if (order == Order.Attack && (about == null || about.disabled || about.NetworkHQ == mother.NetworkHQ)) return true;
            int mask = (int)at.x;
            foreach (var d in flight.Out.Where(d => d.Number < 24 && (mask >> d.Number & 1) != 0).ToList())
            {
                var targets = new List<Unit>();
                if (order == Order.Attack) { if (at.z < 0.5f) targets.AddRange(d.Targets); if (targets.Count < 12) targets.Add(about!); }
                flight.Do(d, order, targets, mother.GlobalPosition());
            }
            return true;
        }

        internal void Do(Drone d, Order order, List<Unit> targets, GlobalPosition at)
        {
            d.Homeward = order == Order.Home;
            d.Fresh = true;
            d.Quiet = d.Away = d.Lost = 0f;
            d.Targets.Clear();
            if (order == Order.Attack) { d.Targets.AddRange(targets); return; }
            if (order == Order.Home) return;
            d.Standing = order;
            if (order == Order.Hunt) return;
            d.Point = at;
            d.Slot = FreeSlot(d);
        }

        private void FixedUpdate()
        {
            if (Mother == null || Out.Count == 0) return;
            if (Mother.disabled) { foreach (var o in Out) if (!ReferenceEquals(o.Craft, null)) All.Remove(o.Craft); Out.Clear(); return; }     // lost: they fight on by themselves
            for (int i = Out.Count - 1; i >= 0; i--)
            {
                var c = Out[i].Craft;
                if (c != null && !c.disabled) continue;
                if (!ReferenceEquals(c, null)) All.Remove(c);
                Out.RemoveAt(i);
            }
            if (!Deck.Server || Out.Count == 0) return;
            Shield.Tick();
            if (Time.timeSinceLevelLoad < _next && Time.timeSinceLevelLoad > _next - 1f) return;
            // one after the other, each about four times a second
            _next = Time.timeSinceLevelLoad + 0.25f / Out.Count;
            _turn = (_turn + 1) % Out.Count;
            var d = Out[_turn];
            Think(d, 0.25f);
            Look(d);
            if (Mother.Player != null && !Mother.LocalSim && Time.timeSinceLevelLoad >= _tell) { _tell = Time.timeSinceLevelLoad + 1f; Tell(); }
        }

        /// <summary>The pilot's state for what it should be doing.</summary>
        private void Think(Drone d, float dt)
        {
            var craft = d.Craft;
            var pilot = craft.pilots != null && craft.pilots.Length > 0 ? craft.pilots[0] : null;
            if (pilot == null || pilot.dead || pilot.currentState == null || Time.timeSinceLevelLoad - d.LaunchedAt < 4.2f) return;     // (the game locks its stick for four seconds)
            d.Targets.RemoveAll(t => t == null || t.disabled);
            var state = pilot.currentState;
            // what it was told to attack isn't where it was last seen, or nobody ever saw it again: it doesn't look for it for ever
            var prey = state is AIPilotCombatModes c ? Prey(c) : null;
            bool lost = d.Targets.Count > 0 && (prey == null || (!craft.NetworkHQ.IsTargetBeingTracked(prey) && craft.NetworkHQ.TryGetKnownPosition(prey, out var known) && FastMath.InRange(known, craft.GlobalPosition(), 6000f)));
            d.Lost = lost ? d.Lost + dt : 0f;
            if (d.Lost > Patience)
            {
                if (prey == null || !d.Targets.Remove(prey)) d.Targets.Clear();
                (d.Lost, d.Fresh) = (0f, true);
                if (d.Targets.Count == 0) Report($"Hammerhead {d.Number}: target not found");
            }
            var homing = state as RecoveryPilot;
            if (d.Homeward || Done(craft))
            {
                // (the way to a base is the way to the Mercator, if it has room: HomewardPatch)
                if (homing == null && !(state is AIPilotLandingState)) pilot.SwitchState(pilot.AILandingState ??= new AIPilotLandingState());
                d.Fresh = false;
                return;
            }
            // on its way back by its own choice, there being nothing to do out there: until told otherwise
            if ((homing != null || state is AIPilotLandingState) && !d.Fresh) return;
            if (homing != null && !homing.CallOff()) return;                    // first out from under the Mercator
            bool fight = d.Targets.Count > 0 || d.Standing == Order.Hunt;
            var combat = state as AIPilotCombatModes;
            if (fight) { if (combat == null || d.Fresh) Fight(d, pilot); d.Fresh = false; return; }
            // beside the Mercator, or on its circle; away from it only for a target near enough, and no further
            bool alarmed = craft.GetMissileWarningSystem() is MissileWarning w && w.knownMissiles.Count > 0;
            if (combat != null)
            {
                d.Quiet = Prey(combat) == null && !alarmed ? d.Quiet + dt : 0f;
                bool far = Strayed(d);
                if (far) d.Away = Time.timeSinceLevelLoad + 20f;
                if (d.Quiet > 1.5f || far || d.Fresh) pilot.SwitchState(new EscortPilot(this, d));
            }
            else if (!(state is EscortPilot)) pilot.SwitchState(new EscortPilot(this, d));
            else if (alarmed || (Time.timeSinceLevelLoad > d.Away && Choose(d, craft.bravery, craft.weaponStations).target != null)) Fight(d, pilot);
            d.Fresh = false;
        }

        /// <summary>A combat pilot with a clear head, that looks for its target at once.</summary>
        private static void Fight(Drone d, Pilot pilot)
        {
            d.Quiet = 0f;
            var combat = pilot.AICombatState = new AIPilotCombatModes(d.Craft);
            pilot.SwitchState(combat);
            Assess?.Invoke(combat, null);
        }

        /// <summary>Out of weapons, or low on fuel.</summary>
        internal static bool Done(Aircraft craft)
        {
            if (craft.GetFuelLevel() < craft.GetAircraftParameters().lowFuelThreshold) return true;
            bool any = false, armed = false;
            foreach (var s in craft.weaponStations)
            {
                if (GuardLaser.Is(s.WeaponInfo)) return false;                  // there is always the laser
                if (s.WeaponInfo == null || s.WeaponInfo.jammer || s.WeaponInfo.energy || s.Cargo) continue;
                any = true;
                armed |= s.Ammo > 0;
            }
            return any && !armed;
        }

        private bool Strayed(Drone d) => d.Standing == Order.Hold ? FastMath.Distance(d.Craft.GlobalPosition(), d.Point) > HoldGuard * 1.6f
                                       : d.Standing == Order.Escort && Vector3.Distance(d.Craft.transform.position, Mother.transform.position) > (d.Kind == Hammerheads.Guardian ? CloseGuard : AirGuard) * 1.3f;

        /// <summary>Whether a drone may go for that, by its orders.</summary>
        private bool Allowed(Drone d, Unit u)
        {
            if (d.Targets.Count > 0) return d.Targets.Contains(u);
            float from = Vector3.Distance(u.transform.position, Mother.transform.position);
            switch (d.Standing)
            {
                case Order.Escort: return u is Aircraft ? from < (d.Kind == Hammerheads.Guardian ? CloseGuard : AirGuard) : !(u is Missile) && from < GroundGuarded && u.definition.roleIdentity.antiAir > 0.1f;
                case Order.Hold: return !(u is Missile) && FastMath.Distance(u.GlobalPosition(), d.Point) < HoldGuard;
                default: return Plugin.HuntRadius.Value <= 0f || from < Plugin.HuntRadius.Value * 1000f;
            }
        }

        private static readonly List<(Unit unit, TrackingInfo info, float range)> Seen = new List<(Unit, TrackingInfo, float)>();

        /// <summary>The game's own choice of target (CombatAI.ChooseHQTarget), among those the drone may have.</summary>
        internal CombatAI.TargetSearchResults Choose(Drone d, float bravery, List<WeaponStation> stations)
        {
            var craft = d.Craft;
            bool told = d.Targets.Count > 0, empty = stations.Count == 0, waiting = false;
            float opportunity = 0f, best = 0f, range = 0f;
            Unit? target = null;
            WeaponStation? with = null;
            Seen.Clear();
            foreach (var item in craft.NetworkHQ.trackingDatabase)
                if (item.Value.TryGetUnit(out var u) && u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != craft.NetworkHQ && Allowed(d, u)) Seen.Add((u, item.Value, FastMath.Distance(item.Value.GetPosition(), craft.GlobalPosition())));
            foreach (var s in stations)
            {
                if (GuardLaser.Is(s.WeaponInfo)) continue;                      // that works by itself
                if (s.Ammo <= 0 || (s.WeaponInfo.energy && craft.GetPowerSupply().GetCharge() < 0.6f)) { empty = true; continue; }
                if (s.Cargo) continue;
                foreach (var (u, info, far) in Seen)
                {
                    var found = CombatAI.AnalyzeTarget(s, craft, info, out bool wait, 0f, far, 100f);
                    waiting |= wait;
                    opportunity = Mathf.Max(opportunity, found.opportunity);
                    float score = found.opportunity * (1f + found.threat) / far;
                    if (far > s.WeaponInfo.targetRequirements.maxRange * 1.2f) score *= 0.5f;
                    if (score > best && (told || craft.NetworkHQ.IsTargetPositionAccurate(u, 1000f))) (target, best, with, range) = (u, score, s, far);
                }
            }
            // left to itself it may think better of it; an order is an order
            if (!told && target != null && opportunity * bravery * 2f < 0.35f && craft.NetworkHQ.GetAircraftThreat(target.persistentID) > opportunity * bravery * 2f && range > with!.WeaponInfo.targetRequirements.maxRange * 2f) (target, opportunity) = (null, 0f);
            return new CombatAI.TargetSearchResults(target!, with!, opportunity, empty, waiting);
        }

        /// <summary>A pilot about to leave for a base for want of a target: one that escorts or holds goes back to that instead.</summary>
        internal static bool Keep(Aircraft? craft, out PilotBaseState state)
        {
            state = null!;
            if (!Deck.Server || !Find(craft, out var f, out var d) || d.Homeward || f.Mother == null || f.Mother.disabled || Done(craft!) || (d.Standing == Order.Hunt && d.Targets.Count == 0)) return false;
            state = new EscortPilot(f, d);
            return true;
        }

        // ---------- what they are doing ----------

        /// <summary>"500+2": what is left for each of its weapons; a laser's battery in percent, "L85".</summary>
        private static string ArmsOf(Aircraft craft)
        {
            var l = new List<string>();
            foreach (var s in craft.weaponStations)
                if (s.WeaponInfo == null || s.WeaponInfo.jammer || s.Cargo || s.WeaponInfo == GuardLaser.Upper) continue;
                else l.Add(GuardLaser.Is(s.WeaponInfo) ? $"L{craft.GetPowerSupply().GetCharge() * 100f:0}" : s.Ammo.ToString());
            return string.Join("+", l);
        }

        private void Look(Drone d)
        {
            var craft = d.Craft;
            var state = craft.pilots != null && craft.pilots.Length > 0 ? craft.pilots[0]?.currentState : null;
            d.After = null;
            if (Time.timeSinceLevelLoad - d.LaunchedAt < 4.2f) d.Now = Doing.Launching;
            else if (state is RecoveryPilot r) d.Now = r.Guided ? Doing.Approach : Doing.Returning;
            else if (state is EscortPilot) d.Now = d.Standing == Order.Hold ? Doing.Holding : Doing.Escorting;
            else if (state is AIPilotCombatModes c) { d.After = Prey(c); d.Now = d.After != null ? Doing.Attacking : Doing.Hunting; }
            else d.Now = Doing.Landing;
            d.Arms = ArmsOf(craft);
            d.Fuel = craft.GetFuelLevel();
        }

        /// <summary>To the pilot of this Mercator, if that is another player: every drone, where it is numbered and what it does.</summary>
        private void Tell()
        {
            var l = new List<int> { Mark };
            foreach (var d in Out)
            {
                Look(d);
                l.Add(unchecked((int)d.Craft.persistentID.Id));
                l.Add(d.Number | (Hammerheads.IndexOf(d.Kind) & 0xFF) << 8 | (int)d.Now << 16 | (int)d.Standing << 20 | Mathf.RoundToInt(d.Fuel * 100f) << 24);
                l.Add(d.After != null ? unchecked((int)d.After.persistentID.Id) : 0);
                l.Add(Mathf.RoundToInt(d.Craft.GetPowerSupply() is PowerSupply power && power != null ? power.GetCharge() * 1000f : 0f));
            }
            Mother.RpcRearm(new RearmEventArgs { Rearmer = Mother, Stations = l.ToArray() });
        }

        internal static bool Told(Unit unit, RearmEventArgs args)
        {
            if (args.Stations == null || args.Stations.Length == 0 || args.Stations[0] != Mark) return false;
            if (Deck.Server || !(unit is Aircraft mother)) return true;
            var f = Make(mother);
            var s = args.Stations;
            var here = new HashSet<Aircraft>();
            for (int i = 1; i + 3 < s.Length; i += 4)
            {
                if (!UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i]) }, out var u) || !(u is Aircraft craft)) continue;
                here.Add(craft);
                var d = f.Out.FirstOrDefault(o => o.Craft == craft);
                if (d == null) { f.Out.Add(d = new Drone { Craft = craft }); All[craft] = (f, d); }
                int w = s[i + 1];
                d.Number = w & 0xFF;
                d.Kind = Hammerheads.KeyAt(w >> 8 & 0xFF);
                d.Name = Hammerheads.ShortName(d.Kind);
                d.Now = (Doing)(w >> 16 & 0xF);
                d.Standing = (Order)(w >> 20 & 0xF);
                d.Fuel = (w >> 24 & 0x7F) / 100f;
                d.After = s[i + 2] != 0 && UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i + 2]) }, out var t) ? t : null;
                // the game doesn't run another's generator here: the lasers' battery is as full as the host says
                if (d.Kind == Hammerheads.Guardian && craft.GetPowerSupply() is PowerSupply power && power != null) { power.enabled = true; Charge(power) = s[i + 3] / 1000f * (Most(power) + Extra(power)); }
                d.Arms = ArmsOf(craft);
            }
            f.Out.RemoveAll(o => o.Craft == null || !here.Contains(o.Craft));
            return true;
        }

        // ---------- the pilot's side ----------

        internal void Report(string text) { if (TryGetComponent<Deck>(out var deck)) deck.Report(text); }

        private void Update()
        {
            if (Mother == null) return;
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud.aircraft == Mother) StatusPanel.Show(this);
        }
    }

    [HarmonyPatch(typeof(CombatAI), nameof(CombatAI.ChooseHQTarget))]
    internal static class TargetChoicePatch
    {
        private static bool Prefix(Unit searcher, float bravery, List<WeaponStation> stationList, ref CombatAI.TargetSearchResults __result)
        {
            if (!(searcher is Aircraft craft) || !Flight.Find(craft, out var flight, out var drone) || flight.Mother == null || flight.Mother.disabled || craft.NetworkHQ == null) return true;
            __result = flight.Choose(drone, bravery, stationList);
            return false;
        }
    }

    /// <summary>A launch of a station no aircraft has is an order for the drones.</summary>
    [HarmonyPatch]
    internal static class OrderMessagePatch
    {
        private static System.Reflection.MethodBase TargetMethod() => Plugin.Generated(typeof(Aircraft), "UserCode_CmdLaunchMissile_");
        private static bool Prefix(Aircraft __instance, byte stationIndex, Unit target, GlobalPosition aimpoint) => stationIndex < __instance.weaponStations.Count || !Flight.Heard(__instance, stationIndex, target, aimpoint);
    }
}

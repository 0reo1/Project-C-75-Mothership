// The Hammerheads a Mercator has out, and what its pilot tells them to do.
//   Hunt      they look for targets themselves, as in the game, but not further from the Mercator than the setting says; told to, they
//             stay out ahead of it also when there are none
//   Attack    the targets the pilot has selected, and nothing else: not one shot at what stands beside them. Then on with what they were
//             told before; one that had no order comes back beside the Mercator and holds its fire until it gets one
//   Escort    beside the Mercator, and at what comes near it
//   Hold      circling where the Mercator was when it was told, and at what comes near
//   Home      back aboard; if the Mercator can't take them just now, they wait beside it. With a class, that is what they go out as next
//             time; those being rearmed can be told that too (Refit.cs)
// An order counts, always, and until the next one: over what a drone was doing, over the dangers on its way, over being out of weapons
// or low on fuel. Only with its last fuel it comes home by itself; and one told to hunt when it has nothing left to hunt with. What it
// can't do it says at once. Without an order it comes home when it is out of weapons, low on fuel or has nothing to do. One launched
// with a target selected has that for its first order.
// Orders are carried out where the drones are flown (the host): it looks at each of them a few times a second and gives its
// pilot the state it should be in. The game's own combat pilot does the fighting; only its choice of targets is narrowed down.
// Another player's orders reach the host, and the host's reports that player, inside messages the game has anyway.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace MercatorStealthPods
{
    internal enum Order { Hunt, Attack, Escort, Hold, Home }
    internal enum Doing { Launching, Hunting, Attacking, Escorting, Holding, Returning, Approach, Landing, Waiting, Patrolling, Searching, StandingBy }

    internal sealed class Drone
    {
        public Aircraft Craft = null!;
        public int Number;                                                      // on the list, from 1
        public string Kind = "", Name = "";                                     // its class: the mount's key, and as it is shown
        public int Kills;                                                       // under this number, since the Mercator took off
        public bool Again;                                                      // non-stop: rearmed, it goes out again for the same
        public readonly List<Unit> Unfinished = new List<Unit>();               // the targets it had left when it was out of weapons, for then
        public float Over;                                                      // seconds above its target without a chance to drop anything on it
        public Unit? Around;                                                    // flying out from that one, to come in again
        public int Eyes, Rounds;                                                // a Scout's Eyeballs, a Ship Killer's or a Radar Hunter's missiles, a moment ago
        public float NextShot;                                                  // in a salvo
        public float Leaves, Slope, Above;                                      // a Hive: until then (s) a Wasp is still right below it; how steeply it flew when it let it go, and how high over the ground
        public int Wave;                                                        // a Hive: how many of its Wasps went to search since the last ones
        public float NextWave;
        public int Fights;                                                      // for the tests: how often its pilot was sent into a fight anew
        public bool TooFar;                                                     // a Radar Hunter: nearer first, before it fires at what can shoot back
        public float NextEye;                                                   // when it may send the next one on ahead
        public string Next = "";                                                // the class it goes out as after it was rearmed; "": the same
        public Order Standing;                                                  // Hunt, Escort or Hold: what it does when nothing else is asked of it
        public bool Homeward, Fresh;                                            // on its way home, told to or for want of anything else to do; an order not yet acted on
        public List<Unit>? For;                                                 // a Hive: what the Wasp it let go last may attack; null: whatever it finds
        public bool Turned;                                                     // its pilot knows that it is on its way home
        public bool Told, Joined;                                               // what it does it was told to do; it has been in its place since
        public bool Noted;                                                      // its pilot knows that it is out of weapons
        public bool Sent;                                                       // after the targets it was given, a moment ago at least
        public bool StandBy;                                                    // it has done what it was sent for: beside the Mercator, at nobody, until the next order
        public readonly List<Unit> Targets = new List<Unit>();                  // to attack
        public GlobalPosition Point;                                            // where to hold, or to hunt
        public bool Area;                                                       // hunting round that point, not round the Mercator
        public readonly Clearance Clear = new Clearance();                      // how it keeps out of the others' way
        public bool Tumbles; public float TumblesSince;                         // it flies far off its nose, and has to come round first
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
        // escorts take on aircraft and air defences so near to the Mercator, those that hold what is so near to their circle; and how far they go for it
        private const float AirGuard = 15000f, CloseGuard = 7000f, GroundGuarded = 8000f, HoldGuard = 10000f, Leash = 11000f, HoldLeash = 13000f;
        private const float FarGuard = 45000f, FarLeash = 25000f;                // an Interceptor shoots further, and needn't go so near for it
        internal const float AreaSize = 12000f;                                 // "hunt there": what is so near to that point
        private const float LastFuel = 0.06f;                                   // with that it comes home, whatever it was told
        private static readonly Dictionary<Aircraft, (Flight flight, Drone drone)> All = new Dictionary<Aircraft, (Flight, Drone)>();
        private static readonly AccessTools.FieldRef<AIPilotCombatModes, Unit> Prey = AccessTools.FieldRefAccess<AIPilotCombatModes, Unit>("currentTarget");
        private static readonly System.Reflection.MethodInfo Assess = AccessTools.Method(typeof(AIPilotCombatModes), "AssessHQTargets");

        private static readonly AccessTools.FieldRef<PowerSupply, float> Charge = AccessTools.FieldRefAccess<PowerSupply, float>("charge"), Most = AccessTools.FieldRefAccess<PowerSupply, float>("maxCharge"), Extra = AccessTools.FieldRefAccess<PowerSupply, float>("extraCapacitance");

        internal Aircraft Mother = null!;
        internal Shield Shield { get; }
        public Flight() { Shield = new Shield(this); }
        internal readonly List<Drone> Out = new List<Drone>();
        private float _next, _tell, _tellAgain, _tellDecoys;
        private int _turn;
        private readonly HashSet<int> _kept = new HashSet<int>();                // the number of one that was aboard before: its kills go on
        private const int Place_ = 16, Launch_ = 17;                            // among the orders' messages: a place on the map; "launch all"
        private GlobalPosition _there;

        /// <summary>All the Motherships there are, whoever flies them.</summary>
        internal static readonly List<Flight> Flights = new List<Flight>();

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
            Flights.Add(f);
            return f;
        }

        /// <summary>On every machine, when the Mercator is lost: nobody looks after its Decoys' disguise any more, and they go to another one, or home.</summary>
        private void Unmask() { foreach (var o in Out) if (o.Kind == Hammerheads.Decoy && o.Craft != null) Disguise.TakeOff(o.Craft); }

        private void OnDestroy() { Unmask(); Flights.Remove(this); foreach (var k in All.Where(k => k.Value.flight == this || k.Key == null).Select(k => k.Key).ToList()) All.Remove(k); }

        // ---------- who is out ----------

        /// <summary>The mounts' targets when they were fired: the drone that comes out of one goes for it.</summary>
        internal static readonly Dictionary<Weapon, Unit> FiredAt = new Dictionary<Weapon, Unit>();

        internal void Launched(Aircraft craft, MountedUnit? from)
        {
            foreach (var k in All.Keys.Where(k => k == null).ToList()) All.Remove(k);
            string key = from != null && from.info != null ? Hammerheads.KeyOf(from.info) : "";
            // one that was out before has its number still
            var bay = from != null && TryGetComponent<Deck>(out var deck) ? deck.Bays.FirstOrDefault(b => b.Unit == from) : null;
            int had = bay == null ? 0 : bay.Number > 0 ? bay.Number : bay.Planned;
            if (bay != null) bay.Planned = 0;
            int number = had > 0 && Out.All(o => o.Number != had) ? had : FreeNumber();
            if (bay != null) { if (bay.Number == number) _kept.Add(number); bay.Number = 0; }
            var d = new Drone { Craft = craft, Number = number, Kind = key, Name = Hammerheads.ShortName(key), LaunchedAt = Time.timeSinceLevelLoad, Fresh = true };
            d.Standing = key == Hammerheads.Guardian ? Order.Escort : Order.Hunt;
            if (key == Hammerheads.Scout) { d.Told = true; Sharpen(craft); }     // nothing to attack is no reason for it to come home
            if (key == Hammerheads.Decoy) d.Told = true;
            if (d.Standing == Order.Escort) d.Slot = FreeSlot(d);
            if (from != null && FiredAt.TryGetValue(from, out var at))
            {
                FiredAt.Remove(from);
                if (at != null && !at.disabled && key != Hammerheads.Guardian && CanHurt(d, at)) d.Targets.Add(at);
            }
            // one of those that were all to go: at what was selected then
            if (bay != null)
            {
                if (bay.SentAt != null && d.Targets.Count == 0 && key != Hammerheads.Guardian) d.Targets.AddRange(Of_(d, bay.SentAt.Where(t => t != null && !t.disabled && CanHurt(d, t)).ToList()));
                (bay.Queued, bay.SentAt) = (false, null);
            }
            // one that keeps going: on with what it was told
            var duty = bay?.Duty;
            if (bay != null) bay.Duty = null;
            if (duty != null && Deck.Server)
            {
                (d.Standing, d.StandBy, d.Point, d.Area, d.Told, d.Again) = (duty.Standing, duty.StandBy, duty.Point, duty.Area, true, !duty.Once);
                if (d.Targets.Count == 0) d.Targets.AddRange(duty.Targets.Where(t => t != null && !t.disabled && CanHurt(d, t)));
                if (d.Standing != Order.Hunt) d.Slot = FreeSlot(d);
                if (duty.Back) (d.Homeward, d.Again) = (true, false);
            }
            if (bay == null || bay.Number == 0 && number != 0 && !_kept.Remove(number)) _kills.Remove(number);
            d.Kills = KillsOf(number);
            Known[craft.persistentID] = (this, number, key);
            Credit(craft);
            Out.Add(d);
            All[craft] = (this, d);
            // the others hear of it at once; and once more, if it wasn't there yet on their machines
            (_next, _tell, _tellAgain) = (0f, 0f, Time.timeSinceLevelLoad + 0.6f);
        }

        /// <summary>What it destroys is its pilot's work, to the game too: the points, the money, and the line that says so.</summary>
        private void Credit(Aircraft craft) { if (Mother.Player != null && UnitRegistry.TryGetPersistentUnit(craft.persistentID, out var known)) known.player = Mother.Player; }

        /// <summary>A Scout's own eyes: better than the Mercator's (a Hammerhead's are a third as good).</summary>
        private static void Sharpen(Aircraft craft)
        {
            foreach (var eyes in craft.GetComponentsInChildren<TargetDetector>(true)) if (!(eyes is Radar)) (Magnification(eyes), Sight(eyes)) = (2.5f, 16000f);
        }
        private static readonly AccessTools.FieldRef<TargetDetector, float> Magnification = AccessTools.FieldRefAccess<TargetDetector, float>("magnification"), Sight = AccessTools.FieldRefAccess<TargetDetector, float>("visualRange");

        // ---------- what they have shot down ----------

        private static readonly Dictionary<PersistentID, (Flight flight, int number, string kind)> Known = new Dictionary<PersistentID, (Flight, int, string)>();
        internal static void Forget() { Known.Clear(); Left.Clear(); }
        /// <summary>The host: one of ours, whoever flies its Mercator, also when that is gone (then there is no flight).</summary>
        internal static bool Ours(Aircraft? craft, out Flight? flight)
        {
            bool ours = Known.TryGetValue(craft != null ? craft.persistentID : default, out var k) && craft != null;
            flight = ours && k.flight != null ? k.flight : null;
            return ours;
        }
        internal static bool IsKnown(PersistentID id) => Known.ContainsKey(id);
        /// <summary>The class of a drone, also when its Mercator is gone; "" if it isn't one of ours.</summary>
        internal static string ClassOf(Aircraft craft) => Known.TryGetValue(craft.persistentID, out var k) ? k.kind : "";
        private readonly Dictionary<int, int> _kills = new Dictionary<int, int>();
        /// <summary>By all of its drones; and by the one with that number, also while it is aboard.</summary>
        internal int Score { get; private set; }
        internal int KillsOf(int number) => _kills.TryGetValue(number, out int n) ? n : 0;

        /// <summary>The host: something is destroyed, and most of it was that unit's work. (The drone itself may be aboard again by then.)</summary>
        internal static void Killed(Unit victim, PersistentID by)
        {
            if (!Known.TryGetValue(by, out var k) || k.flight == null || victim.NetworkHQ == null || victim.NetworkHQ == k.flight.Mother.NetworkHQ || victim is Scenery) return;
            if (victim is Missile && k.kind != Hammerheads.Guardian) return;
            k.flight.Score++;
            k.flight._kills[k.number] = k.flight.KillsOf(k.number) + 1;
            foreach (var d in k.flight.Out) if (d.Number == k.number) d.Kills = k.flight._kills[k.number];
        }

        /// <summary>The first that no drone has, out there or aboard.</summary>
        internal int FreeNumber()
        {
            var aboard = TryGetComponent<Deck>(out var deck) ? deck.Numbers.ToList() : new List<int>();
            // (nor one lost a moment ago: that is still on the list)
            Fallen.RemoveAll(o => Time.timeSinceLevelLoad > o.until);
            int free = Enumerable.Range(1, 99).First(n => Out.All(o => o.Number != n) && !aboard.Contains(n) && Fallen.All(o => o.number != n));
            _kills.Remove(free);                                                 // whoever had it before took his with him
            return free;
        }

        /// <summary>One that comes from another Mercator brings its kills along.</summary>
        internal void Carry(int number, int kills) { if (number > 0) _kills[number] = kills; }

        /// <summary>Beside the Mercator: the first place free, on the side it is on if there is a choice.</summary>
        private int FreeSlot(Drone d)
        {
            bool right = d.Craft == null || Vector3.Dot(d.Craft.transform.position - Mother.transform.position, Mother.transform.right) >= 0f;
            for (int row = 0; ; row++)
                foreach (int side in right ? new[] { 0, 1 } : new[] { 1, 0 })
                    if (Out.All(o => o == d || o.Slot != 2 * row + side || o.Standing == Order.Hunt)) return 2 * row + side;
        }

        // ---------- orders, where they are given ----------

        // Which drones the next order is for: all of them ("ALL"), a class (its key), or a drone (its number). Kept as what it is, not as a
        // place in a list: that changes with every drone that comes or goes. Forgotten after a while, or the next order would reach only one.
        private const string Everyone = "ALL", Some = "SOME";
        private readonly HashSet<int> _some = new HashSet<int>();               // those clicked on the map
        private int _clicked; private float _clickedAt = -1f;
        private const float Remember = 30f;
        private string _pick = Everyone;
        private float _pickedAt;
        /// <summary>Changes with every change of the pick.</summary>
        internal int Picks_ { get; private set; }
        private List<(string pick, string label)> Picks()
        {
            var l = new List<(string, string)> { (Everyone, Everyone) };
            // also those aboard that are being rearmed (they can still become another class), or about to go out again
            var all = Out.Select(o => (number: o.Number, kind: o.Kind, name: o.Name)).Concat(InWork.Concat(OnTheWay).Select(w => (w.number, w.kind, name: Hammerheads.ShortName(w.kind)))).GroupBy(o => o.number).Select(g => g.First()).ToList();
            var kinds = all.GroupBy(d => d.kind).ToList();
            if (kinds.Count > 1) foreach (var k in kinds) l.Add((k.Key, k.First().name + (k.Count() > 1 ? " x" + k.Count() : "")));
            _some.RemoveWhere(n => all.All(o => o.number != n));
            if (_some.Count > 0) l.Add((Some, _some.Count == 1 ? $"{all.First(o => _some.Contains(o.number)).number} {all.First(o => _some.Contains(o.number)).name}" : $"{_some.Count} DRONES"));
            if (all.Count > 1) foreach (var o in all.OrderBy(o => o.number)) l.Add((o.number.ToString(), $"{o.number} {o.name}"));
            return l;
        }
        private int Place(List<(string pick, string label)> among) => Time.unscaledTime - _pickedAt > Remember ? 0 : Mathf.Max(0, among.FindIndex(p => p.pick == _pick));
        /// <summary>Where that is in the row of all choices: 0 for all of them.</summary>
        internal int Pick { get => Place(Picks()); set { var l = Picks(); (_pick, _pickedAt) = (l[value % l.Count].pick, Time.unscaledTime); Picks_++; } }
        internal string PickName { get { var l = Picks(); return l[Place(l)].label; } }
        internal bool Picked(Drone d) => Picked(d.Number, d.Kind);
        internal bool Picked(int number, string kind) { string pick = Picks()[Pick].pick; return pick == Everyone || (pick == Some ? _some.Contains(number) : kind == pick || number.ToString() == pick); }
        internal void PickNext() => Pick++;
        /// <summary>One more for the next order, or one less: clicked on the map.</summary>
        internal void Toggle(int number)
        {
            // (a click can arrive twice, as the mouse's and as the button's)
            if (number == _clicked && Time.unscaledTime - _clickedAt < 0.2f) return;
            (_clicked, _clickedAt) = (number, Time.unscaledTime);
            if (Time.unscaledTime - _pickedAt > Remember || _pick != Some) _some.Clear();
            if (!_some.Remove(number)) _some.Add(number);
            Picks_++;
            (_pick, _pickedAt) = (_some.Count > 0 ? Some : Everyone, Time.unscaledTime);
        }
        /// <summary>While the map is open, those clicked there stay picked.</summary>
        internal void KeepPick() { if (_pick == Some && _some.Count > 0 && Time.unscaledTime - _pickedAt < Remember) _pickedAt = Time.unscaledTime; }
        private Deck? _deck;
        private Deck? Aboard => _deck != null ? _deck : _deck = GetComponent<Deck>();
        internal IEnumerable<(int number, string kind, string next, float left, bool again)> InWork => Aboard != null ? _deck!.InWork : Enumerable.Empty<(int, string, string, float, bool)>();
        private IEnumerable<(int number, string kind, string next, float left, bool again)> OnTheWay => Aboard != null ? _deck!.OnTheWay : Enumerable.Empty<(int, string, string, float, bool)>();
        /// <summary>Somebody among those picked could go out as another class next time.</summary>
        internal bool Refits => Out.Any(d => d.Craft != null && Picked(d)) || InWork.Any(w => Picked(w.number, w.kind));

        /// <summary>
        /// The pilot's order to the drones picked. What came of it, for the pilot; also who can't do it, and why. "Come home" can have a class
        /// with it, for those that come and for those being rearmed. Again: non-stop, also after they have been rearmed; those aboard go out for it.
        /// </summary>
        /// (There: at that place on the map, to hold or to hunt; else where the Mercator is.)
        internal string Give(Order order, string kind = "", bool again = false, GlobalPosition? there = null)
        {
            var asked = Out.Where(d => d.Craft != null && !d.Craft.disabled && Picked(d)).OrderBy(d => d.Number).ToList();
            var inside = (Aboard != null ? _deck!.InReach : InWork).Where(w => Picked(w.number, w.kind)).ToList();
            // as another class: only those still being rearmed
            var refit = InWork.Where(w => kind != "" && Picked(w.number, w.kind)).ToList();
            // (somebody was picked and nobody of those is left: not everybody instead)
            bool chosen = _pick != Everyone && Time.unscaledTime - _pickedAt <= Remember;
            if (chosen && !Out.Any(o => Chosen(o.Number, o.Kind)) && !InWork.Concat(OnTheWay).Any(w => Chosen(w.number, w.kind))) { Pick = 0; _some.Clear(); return "Those Hammerheads are gone: choose again"; }
            bool all = Pick == 0 && !chosen;
            var was = (pick: _pick, some: _some.ToList());
            bool Picked_(int number, string its) => !chosen || (was.pick == Some ? was.some.Contains(number) : its == was.pick || number.ToString() == was.pick);
            // nothing came of the order: whoever it was for is still picked for the next one
            string Not(string why) { if (chosen) { (_pick, _pickedAt) = (was.pick, Time.unscaledTime); _some.UnionWith(was.some); Picks_++; } return why; }
            Pick = 0;
            _some.Clear();
            if (order != Order.Hold && order != Order.Hunt) there = null;
            if (kind != "" && !Deck.Offered(Mother).Contains(kind)) return Not($"No {Hammerheads.ShortName(kind)} in this mission");
            // those aboard that go out by themselves, or are to from now on: they go for this then. (Told to all of them, the escort stays with the Mercator.)
            var later = inside.Where(w => kind == "" && (again || w.again)).ToList();
            bool escort = order == Order.Attack && all && later.RemoveAll(w => StaysBy(w.next != "" ? w.next : w.kind)) > 0;
            // (called home as another class: one that only waits to be launched stays aboard, as what it is; one that is out there non-stop goes on with that)
            if (kind != "" && Aboard != null) later = OnTheWay.Where(w => Picked_(w.number, w.kind) && _deck!.Once(w.number)).ToList();
            var done = kind != "" ? inside.Where(w => !float.IsInfinity(w.left) && later.All(l => l.number != w.number) && refit.All(r => r.number != w.number)).Select(w => w.number).OrderBy(n => n).ToList() : new List<int>();
            if (asked.Count == 0 && refit.Count == 0 && later.Count == 0) return Not(escort ? Escorts : done.Count > 0 ? $"Hammerhead {string.Join(", ", done)}: {Rearmed}" : inside.Count > 0 ? $"Hammerhead {string.Join(", ", inside.Select(w => w.number).OrderBy(n => n))}: being rearmed" : Out.Count == 0 ? "No Hammerheads out" : "That Hammerhead is gone");
            var targets = new List<Unit>();
            if (order == Order.Attack)
            {
                targets = Mother.weaponManager.GetTargetList().Where(t => t != null && !t.disabled && t.NetworkHQ != Mother.NetworkHQ).Take(12).ToList();
                if (targets.Count == 0) return Not("Hammerheads: select a target first");
            }
            var to = new List<Drone>();
            var not = new List<(int number, string why)>();
            var empty = new List<int>();
            foreach (int n in done) not.Add((n, Rearmed));
            if (order == Order.Attack) foreach (var w in later.ToList()) if (!targets.Any(t => Fits(w.next != "" ? w.next : w.kind, t))) { later.Remove(w); not.Add((w.number, "nothing against that target")); }
            foreach (var d in asked)
            {
                string why = "";
                bool first = RearmsFirst(d, order, again);
                if (Landed(d.Craft)) why = "has landed";
                else if (order == Order.Attack && all && StaysBy(d.Kind)) continue;       // told to all of them, the escort stays with the Mercator
                else if (order == Order.Attack) why = targets.Select(t => WhyNot(d, t, first)).OrderBy(w => w.Length).First();
                else if (order == Order.Home) why = Deck.Never(d.Craft, Mother) ?? "";
                else if (order == Order.Hunt && Unarmed(d.Craft) && !first) why = "out of weapons";
                if (why == "") to.Add(d); else not.Add((d.Number, why));
                if (why == "" && first) empty.Add(d.Number);
            }
            string cant = string.Join("\n", not.GroupBy(n => n.why).Select(g => $"Hammerhead {string.Join(", ", g.Select(n => n.number))}: {g.Key}"));
            // those that can't do it do the next best: out of weapons, or without a way aboard, they are on their way already
            if (to.Count == 0 && refit.Count == 0 && later.Count == 0) return Not(cant != "" ? cant : Escorts);
            string but = Short(order, kind, again, to, refit.Select(w => w.kind));
            if (but != "") cant += (cant != "" ? "\n" : "") + but;
            var here = there is GlobalPosition spot ? Over(spot) : Mother.GlobalPosition();
            var numbers = to.Select(d => d.Number).Concat(refit.Select(w => w.number)).Concat(later.Select(w => w.number)).ToList();
            if (Deck.Server) { foreach (var d in to) Do(d, order, targets, here, kind, again, there != null); foreach (var w in refit) Aboard!.Wish(w.number, kind); foreach (var w in later) Aboard!.Redirect(w.number, order, targets, here, again, there != null); }
            else Send(order, Mask(numbers), targets, (station, about, at) => Mother.CmdLaunchMissile(station, about, at), kind, again, there);
            // (those that wait for a base to be rearmed hear it too, but nobody sees them do it)
            var told = numbers.Where(n => !later.Any(w => w.number == n && float.IsInfinity(w.left))).ToList();
            if (told.Count == 0) told = numbers;
            string who = told.Count == 1 ? $"Hammerhead {told[0]}" : $"{told.Count} Hammerheads";
            if (kind != "" && later.Count > 0)
            {
                string stay = $"Hammerhead{(later.Count == 1 ? "" : "s")} {string.Join(", ", later.Select(w => w.number).OrderBy(n => n))}: {(later.Count == 1 ? "stays" : "stay")} aboard";
                told = to.Select(d => d.Number).Concat(refit.Select(w => w.number)).ToList();
                if (told.Count == 0) return stay + (cant != "" ? "\n" + cant : "");
                cant += (cant != "" ? "\n" : "") + stay;
                who = told.Count == 1 ? $"Hammerhead {told[0]}" : $"{told.Count} Hammerheads";
            }
            if (kind != "") return $"{who}: {(to.Count > 0 ? "come home, " : "")}rearm as {Hammerheads.ShortName(kind)}" + (cant != "" ? "\n" + cant : "");
            return (order switch
            {
                Order.Attack => $"{who}: attack {(targets.Count == 1 ? Hammerheads.Called(targets[0]) : targets.Count + " targets")}",
                Order.Escort => $"{who}: escort me",
                Order.Hold => there != null ? $"{who}: hold there" : $"{who}: hold here",
                Order.Home => $"{who}: come home",
                _ => there != null ? $"{who}: hunt there" : $"{who}: hunt freely",
            }) + (again && order != Order.Home ? ", non-stop" : "") + (empty.Count > 0 ? $"\nHammerhead {string.Join(", ", empty)}: {(empty.Count == 1 ? "rearms" : "rearm")} first" : "") + (cant != "" ? "\n" + cant : "");
        }

        /// <summary>
        /// Everybody that stands ready aboard goes, one after the other, as if its pilot had fired them: at the targets selected, if there are any.
        /// What comes of it, for the pilot. Whom the next order is for has nothing to do with it.
        /// </summary>
        internal string LaunchAll()
        {
            if (Aboard == null) return "No Hammerheads aboard";
            int ready = _deck!.Ready, rearming = InWork.Count();
            if (ready == 0) return "No Hammerhead is ready to launch" + (rearming > 0 ? $": {rearming} being rearmed" : "");
            if (Mother.radarAlt < 3f) return "Take off before you launch Hammerheads";
            var targets = Mother.weaponManager.GetTargetList().Where(t => t != null && !t.disabled && t.NetworkHQ != Mother.NetworkHQ).Take(12).ToList();
            if (Deck.Server) _deck.SendAll(targets);
            else for (int i = 0; i < Mathf.Max(1, targets.Count); i++) Mother.CmdLaunchMissile((byte)(Call | Launch_), i < targets.Count ? targets[i] : null, new GlobalPosition(0f, 0f, i == 0 ? 1f : 0f));
            var (what, by) = Deck.Snag(Mother);
            return (ready == 1 ? "Launching the last Hammerhead" : $"Launching {ready} Hammerheads") + (targets.Count == 0 ? "" : targets.Count == 1 ? $" at {Hammerheads.Called(targets[0])}" : $" at {targets.Count} targets")
                 + (what != "" ? $"\nThey go as soon as you {what}{(by != "" ? $" ({by})" : "")}" : "") + (rearming > 0 ? $"\n{rearming} being rearmed: not yet" : "");
        }
        /// <summary>How many "launch all" would launch.</summary>
        internal int Ready => Aboard != null ? _deck!.Ready : 0;

        /// <summary>What another class would cost for those picked, or bring back.</summary>
        internal string Costs(string kind)
        {
            float more = Out.Where(d => d.Craft != null && Picked(d)).Select(d => d.Kind).Concat(InWork.Where(w => Picked(w.number, w.kind)).Select(w => w.kind)).Sum(k => Hammerheads.Price(kind) - Hammerheads.Price(k));
            return Mathf.Abs(more) < 0.05f ? "same price" : more > 0f ? $"costs ${more:0.#}m" : $"${-more:0.#}m back";
        }

        private bool Chosen(int number, string kind) => _pick == Some ? _some.Contains(number) : kind == _pick || number.ToString() == _pick;

        /// <summary>What they can be rearmed with isn't enough for that: said at once, not when they are aboard.</summary>
        private string Short(Order order, string kind, bool again, List<Drone> to, IEnumerable<string> refit)
        {
            if (Aboard == null) return "";
            int left = _deck!.Supplies;
            if (order == Order.Home && kind != "" && to.Count > left) return left == 0 ? "No reloads left: they stay aboard until you rearm at a base" : $"Only {left} reload{(left == 1 ? "" : "s")} left: the others stay aboard until you rearm at a base";
            if (order == Order.Home && kind != "" && Mother.Player is Player player && player != null && to.Select(d => d.Kind).Concat(refit).Sum(k => Mathf.Max(0f, Hammerheads.Price(kind) - Hammerheads.Price(k))) > player.Allocation) return "Not enough money for all of them: the rest stay what they are";
            return again && order != Order.Home && left == 0 ? "No reloads left: they go out this once" : "";
        }

        private const string Escorts = "Guardians stay with you: choose them to send them", Rearmed = "is rearmed already";
        private static bool StaysBy(string kind) => kind == Hammerheads.Guardian || kind == Hammerheads.Decoy;

        /// <summary>Whether a class has anything against that at all; for one that is aboard, and can't be asked as <see cref="WhyNot"/> does.</summary>
        internal static bool Fits(string kind, Unit target)
        {
            var arms = Deck.Arms(kind);
            return arms.Count == 0 || target.definition == null || arms.Any(w => !GuardLaser.Is(w) && target.definition.GetOpportunity(w.effectiveness) > 0.05f && w.armorTierEffectiveness >= target.definition.armorTier);
        }

        /// <summary>Above a place on the map: as high as the Mercator, and clear of the ground there.</summary>
        private GlobalPosition Over(GlobalPosition spot)
        {
            float up = Mother.GlobalPosition().y;
            if (Physics.Raycast(new GlobalPosition(spot.x, 9000f, spot.z).ToLocalPosition(), Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) up = Mathf.Max(up, hit.point.ToGlobalPosition().y + 800f);
            return new GlobalPosition(spot.x, Mathf.Max(up, 800f), spot.z);
        }

        /// <summary>Whether a weapon can do anything to that, as fast and as high as it is now. (What the game's pilot asks before it picks a target.)</summary>
        private static bool Able(WeaponStation s, Unit target, float far, bool full = false)
        {
            var w = s.WeaponInfo;
            if (w == null || (s.Ammo <= 0 && !full) || s.Cargo || GuardLaser.Is(w) || target.definition.GetOpportunity(w.effectiveness) <= 0.05f || w.armorTierEffectiveness < target.definition.armorTier) return false;
            var r = w.targetRequirements;
            return target.speed <= r.maxSpeed && target.radarAlt <= r.maxAltitude && target.radarAlt >= r.minAltitude * Mathf.Min(far / Mathf.Max(r.maxRange, 1f), 1f)
                && (r.minIR <= 0f || target.HasIRSignature()) && (r.minRadar <= 0f || target.HasRadarEmission());
        }

        /// <summary>
        /// Told something non-stop, it doesn't matter that it has just nothing left: it comes home, is rearmed, and goes for it then. If it can
        /// still be rearmed, that is.
        /// </summary>
        private bool RearmsFirst(Drone d, Order order, bool again) =>
            again && order != Order.Home && d.Craft != null && Unarmed(d.Craft) && Deck.Never(d.Craft, Mother) == null && Aboard is Deck deck && deck.Supplies > 0;

        internal static bool CanHurt(Drone d, Unit target, bool full = false) => WhyNot(d, target, full) == "";

        /// <summary>Why it can't attack that; nothing if it can. (Full: with all it has when it is armed.)</summary>
        internal static string WhyNot(Drone d, Unit target, bool full = false)
        {
            if (d.Craft == null || target == null || target.definition == null) return "no such target";
            if (!full && Unarmed(d.Craft)) return "out of weapons";
            float far = Vector3.Distance(d.Craft.transform.position, target.transform.position);
            if (d.Craft.weaponStations.Any(s => Able(s, target, far, full))) return "";
            bool flies = target is Aircraft && target.radarAlt > 5f, made = d.Craft.weaponStations.Any(s => (full || s.Ammo > 0) && s.WeaponInfo != null && !GuardLaser.Is(s.WeaponInfo) && target.definition.GetOpportunity(s.WeaponInfo.effectiveness) > 0.05f);
            return flies ? "nothing against aircraft" : !made ? "nothing against that target" : target is Aircraft ? "can't hit it on the ground" : target.speed > 20f ? "it is too fast" : d.Craft.weaponStations.All(s => (s.Ammo <= 0 && !full) || s.WeaponInfo == null || s.WeaponInfo.armorTierEffectiveness < target.definition.armorTier) ? "its armour is too thick" : "its radar is off";
        }

        /// <summary>What it is after (the self-test looks).</summary>
        /// <summary>What it is after; nothing if that has been taken out of the game meanwhile (to C# such a one is still there).</summary>
        internal static Unit? PreyOf(Aircraft craft) => craft.pilots[0]?.currentState is AIPilotCombatModes c && Prey(c) is Unit prey && prey != null ? prey : null;

        /// <summary>Down at a base: the game has it now.</summary>
        internal static bool Landed(Aircraft craft) => craft != null && craft.radarAlt < 3f && craft.speed < 60f;

        // ---------- orders, where they are carried out ----------

        /// <summary>The drones by their numbers on the list, which is the same for the host and for the pilot, as bits: 1 to 23, what a float holds exactly.</summary>
        internal static int Mask(IEnumerable<int> numbers) => numbers.Where(n => n > 0 && n < 24).Aggregate(0, (m, n) => m | 1 << n);

        /// <summary>
        /// An order on its way to the host: one message, or one for each target, however many drones it is for (the game lets a player send
        /// only so many in a second). The place to hold is where the host has the Mercator when it arrives.
        /// </summary>
        internal static void Send(Order order, int mask, List<Unit> targets, System.Action<byte, Unit?, GlobalPosition> send, string kind = "", bool again = false, GlobalPosition? there = null)
        {
            if (there is GlobalPosition spot) send((byte)(Call | Place_), null, spot);          // where: a message of its own, just before
            if (order != Order.Attack) send((byte)(Call | (int)order), null, new GlobalPosition(mask, Hammerheads.IndexOf(kind), 1f + (again ? 2f : 0f) + (there != null ? 4f : 0f)));
            else for (int i = 0; i < targets.Count; i++) send((byte)(Call | (int)order), targets[i], new GlobalPosition(mask, 0f, (i == 0 ? 1f : 0f) + (again ? 2f : 0f)));
        }

        /// <summary>Another player's order arrives at the host.</summary>
        internal static bool Heard(Aircraft mother, byte station, Unit? about, GlobalPosition at)
        {
            if ((station & Call) != Call) return false;
            var flight = Of(mother);
            if ((station & 0x1F) == Place_) { if (flight != null && Mathf.Abs(at.x) < 500000f && Mathf.Abs(at.z) < 500000f) flight._there = flight.Over(at); return true; }
            if ((station & 0x1F) == Launch_)
            {
                bool enemy = about != null && !about.disabled && about.NetworkHQ != mother.NetworkHQ;
                if (flight == null || !(flight.Aboard is Deck ship)) return true;
                if (at.z > 0.5f) ship.SendAll(enemy ? new List<Unit> { about! } : new List<Unit>()); else if (enemy) ship.AlsoAt(about!);
                return true;
            }
            var order = (Order)(station & 0x1F);
            if (flight == null || order > Order.Home || !(at.x >= 0f && at.x < 1 << 24)) return true;
            if (order == Order.Attack && (about == null || about.disabled || about.NetworkHQ == mother.NetworkHQ)) return true;
            int mask = (int)at.x;
            string kind = order == Order.Home && at.y >= 1f && at.y < 256f ? Hammerheads.KeyAt((int)at.y) : "";
            if (kind != "" && !Deck.Offered(mother).Contains(kind)) return true;
            // (the third number: 1 the first or only message of an order, 2 non-stop, 4 at the place told just before)
            int flags = at.z >= 0f && at.z < 8f ? Mathf.RoundToInt(at.z) : 1;
            bool first = (flags & 1) != 0, again = (flags & 2) != 0, area = (flags & 4) != 0;
            var where = area ? flight._there : mother.GlobalPosition();
            if (kind == "" && flight.Aboard is Deck hers)
                foreach (var w in hers.InReach.Where(w => w.number < 24 && (mask >> w.number & 1) != 0).ToList())
                    hers.Redirect(w.number, order, order == Order.Attack ? (first ? new List<Unit>() : hers.DutyTargets(w.number)).Append(about!).Take(12).ToList() : new List<Unit>(), where, again, area);
            if (kind != "" && flight.Aboard is Deck waits) foreach (var w in waits.OnTheWay.Where(w => w.number < 24 && (mask >> w.number & 1) != 0 && waits.Once(w.number)).ToList()) waits.Redirect(w.number, Order.Home, new List<Unit>(), where, false, false);
            if (kind != "" && flight.Aboard is Deck deck) foreach (var w in deck.InWork.ToList()) if ((mask >> w.number & 1) != 0) deck.Wish(w.number, kind);
            foreach (var d in flight.Out.Where(d => d.Craft != null && d.Number < 24 && (mask >> d.Number & 1) != 0 && !Landed(d.Craft)).ToList())
            {
                var targets = new List<Unit>();
                if (order == Order.Attack) { if (!first) targets.AddRange(d.Targets.Concat(d.Unfinished).Distinct()); if (targets.Count < 12) targets.Add(about!); }
                flight.Do(d, order, targets, where, kind, again, area);
            }
            return true;
        }

        /// <summary>A Scout has only four Eyeballs, and one shows all that is around: each goes to look at one of them. The others are after all.</summary>
        private List<Unit> Of_(Drone d, List<Unit> targets) => d.Kind == Hammerheads.Scout && targets.Count > 1 ? new List<Unit> { targets[Out.Count(o => o.Kind == d.Kind && o.Number < d.Number) % targets.Count] } : targets;

        internal void Do(Drone d, Order order, List<Unit> targets, GlobalPosition at, string kind = "", bool again = false, bool area = false)
        {
            bool first = RearmsFirst(d, order, again);
            if (order == Order.Attack)
            {
                targets = targets.Where(t => CanHurt(d, t, first)).ToList();    // of several, those it can do something to
                if (targets.Count == 0) { d.Targets.Clear(); return; }
                targets = Of_(d, targets);
            }
            d.Homeward = order == Order.Home;
            d.Turned = false;
            d.Next = kind == d.Kind ? "" : kind;
            if (order != Order.Home) { d.Again = again; d.Unfinished.Clear(); }
            else if (kind == "") d.Again = false;                               // home is home; but as another class it goes on with what it was at
            (d.Around, d.Over) = (null, 0f);
            d.Fresh = true;
            d.Joined = false;
            d.Quiet = d.Away = d.Lost = 0f;
            d.Targets.Clear();
            if (order == Order.Attack)
            {
                (first ? d.Unfinished : d.Targets).AddRange(targets);           // (what it goes out for when it is armed again)
                if (!d.Told && d.Standing == Order.Hunt) (d.Standing, d.StandBy, d.Slot) = (Order.Escort, true, FreeSlot(d));
                return;
            }
            if (order == Order.Home) return;
            (d.Standing, d.Told, d.StandBy) = (order, true, false);
            d.Area = area && order == Order.Hunt;
            if (order == Order.Hunt) { if (area) d.Point = at; return; }
            d.Point = at;
            d.Slot = FreeSlot(d);
        }

        private void FixedUpdate()
        {
            if (Mother == null) return;
            if (!Mother.disabled) { if (Mother.Player != null) _pilot = Mother.Player; if (Left.Count > 0) TakeOver(); }
            if (Out.Count == 0) return;
            if (Mother.disabled) { LeaveBehind(); Unmask(); foreach (var o in Out) if (!ReferenceEquals(o.Craft, null)) All.Remove(o.Craft); Out.Clear(); return; }     // lost: they fight on by themselves
            for (int i = Out.Count - 1; i >= 0; i--)
            {
                var c = Out[i].Craft;
                if (c != null && !c.disabled) continue;
                var was = Out[i];
                Out.RemoveAt(i);
                if (!ReferenceEquals(c, null)) { All.Remove(c); Ended(was, c); }
            }
            if (_turning.Count > 0 && Time.timeSinceLevelLoad >= _turnedAt)
            {
                Report($"Hammerhead{(_turning.Count > 1 ? "s" : "")} {string.Join(", ", _turning.OrderBy(n => n))} returning");
                _turning.Clear();
            }
            if (!Deck.Server || Out.Count == 0) return;
            foreach (var o in Out) if (o.Craft != null && o.Craft.rb != null) o.Clear.Follow(o.Craft.rb.linearVelocity, Time.fixedDeltaTime);
            Shield.Tick();
            if (Time.timeSinceLevelLoad < _next && Time.timeSinceLevelLoad > _next - 1f) return;
            // one after the other, each about four times a second
            _next = Time.timeSinceLevelLoad + 0.25f / Out.Count;
            _turn = (_turn + 1) % Out.Count;
            Stand();
            var d = Out[_turn];
            Think(d, 0.25f);
            if (Time.timeSinceLevelLoad >= _tellDecoys && GameManager.gameState == GameState.Multiplayer) { _tellDecoys = Time.timeSinceLevelLoad + 4f; Disguise.Tell(Mother, Out.Where(o => o.Kind == Hammerheads.Decoy)); }
            Look(d);
            // its pilot every second; and everybody else now and then: whose drones those are, and how full a Guardian's battery is
            if ((Time.timeSinceLevelLoad >= _tell || (_tellAgain > 0f && Time.timeSinceLevelLoad >= _tellAgain)) && GameManager.gameState == GameState.Multiplayer) { if (Time.timeSinceLevelLoad >= _tellAgain) _tellAgain = 0f; _tell = Time.timeSinceLevelLoad + (Mother.Player != null && !Mother.LocalSim ? 1f : 3f); Tell(); }
        }

        // ---------- the end of one, and of a Mercator ----------

        /// <summary>Shot down or crashed a moment ago: still on the list, so that its pilot sees which one.</summary>
        internal readonly List<(int number, string name, float until)> Fallen = new List<(int, string, float)>();
        private const float FallenFor = 12f;

        /// <summary>It is no more: lost, landed at a base, or back aboard (then all has been said).</summary>
        private void Ended(Drone d, Aircraft craft)
        {
            if (Deck.Gone.Contains(craft)) return;
            if (craft.unitState != Unit.UnitState.Returned)
            {
                Fallen.Add((d.Number, d.Name, Time.timeSinceLevelLoad + FallenFor));
                if (!Deck.Server) return;
                string by = KillPatch.By(craft) is string name ? $" to {name}" : "";
                Report($"Hammerhead {d.Number} ({d.Name}) lost{by}");
                Plugin.Log.LogInfo($"Hammerhead {d.Number} ({d.Name}) lost{by}{(craft != null ? $", {Vector3.Distance(craft.transform.position, Mother.transform.position) / 1000f:0.0} km off" : ", gone at once")}");
                return;
            }
            if (!Deck.Server) return;
            // the base has it: its pilot gets back what it cost
            float worth = Hammerheads.Price(d.Kind);
            if (Mother.Player != null) Mother.Player.AddAllocation(worth);
            Report($"Hammerhead {d.Number} landed at a base{(Mother.Player != null && worth > 0f ? $", {UnitConverter.ValueReading(worth)} back" : "")}");
        }

        /// <summary>It turned for home: those that do so within a moment are named together.</summary>
        internal void Turned(int number)
        {
            if (_turning.Count == 0) _turnedAt = Time.timeSinceLevelLoad + 1f;
            if (!_turning.Contains(number)) _turning.Add(number);
        }
        private readonly List<int> _turning = new List<int>();
        private float _turnedAt;

        // Drones whose Mercator is gone fight on by themselves. When the same player is in the air again in another one, they are that one's.
        private static readonly List<(Drone drone, Player player)> Left = new List<(Drone, Player)>();
        private Player? _pilot;
        private float _takeOver;

        private void LeaveBehind()
        {
            if (!Deck.Server || _pilot == null) return;
            foreach (var d in Out) if (d.Craft != null && !d.Craft.disabled && !Landed(d.Craft)) Left.Add((d, _pilot));
        }

        private void TakeOver()
        {
            if (!Deck.Server || Mother.Player == null || Mother.radarAlt < 60f || Time.timeSinceLevelLoad < _takeOver) return;
            _takeOver = Time.timeSinceLevelLoad + 2f;
            Left.RemoveAll(l => l.player == null || l.drone.Craft == null || l.drone.Craft.disabled || Landed(l.drone.Craft));
            var numbers = new List<int>();
            foreach (var (d, player) in Left.ToList())
            {
                var craft = d.Craft;
                // (one on its way to another Mercator already, or down to a base, is let go on)
                if (player != Mother.Player || craft.NetworkHQ != Mother.NetworkHQ || !(craft.pilots[0]?.currentState is PilotBaseState state) || state is RecoveryPilot || state is AIPilotLandingState) continue;
                Left.Remove((d, player));
                d.Number = FreeNumber();
                (d.Standing, d.Told, d.StandBy, d.Homeward, d.Area, d.Again, d.Fresh, d.Joined, d.Sent, d.Next, d.Around) = (d.Kind == Hammerheads.Guardian ? Order.Escort : Order.Hunt, d.Kind == Hammerheads.Scout || d.Kind == Hammerheads.Decoy, false, false, false, false, true, false, false, "", null);
                d.Targets.Clear(); d.Unfinished.Clear();
                if (d.Standing == Order.Escort) d.Slot = FreeSlot(d);
                _kills[d.Number] = d.Kills;
                Known[craft.persistentID] = (this, d.Number, d.Kind);
                Out.Add(d);
                All[craft] = (this, d);
                Deck.Adopt(craft, Mother);
                numbers.Add(d.Number);
            }
            if (numbers.Count > 0) Report($"{(numbers.Count == 1 ? "A Hammerhead" : numbers.Count + " Hammerheads")} of your last Mercator {(numbers.Count == 1 ? "is" : "are")} with you again: {string.Join(", ", numbers)}");
        }

        /// <summary>The pilot's state for what it should be doing: looked at a few times a second, so that nothing else can come of it for long.</summary>
        private void Think(Drone d, float dt)
        {
            var craft = d.Craft;
            var pilot = craft.pilots != null && craft.pilots.Length > 0 ? craft.pilots[0] : null;
            if (pilot == null || pilot.dead || pilot.currentState == null || Time.timeSinceLevelLoad - d.LaunchedAt < 4.2f || Landed(craft)) return;     // (the game locks its stick for four seconds)
            if (d.Kind == Hammerheads.Decoy && Disguise.Fit(craft)) _tellDecoys = 0f;
            d.Targets.RemoveAll(t => t == null || t.disabled);
            if (d.Targets.Count > 0 && Unarmed(craft))
            {
                if (d.Again) d.Unfinished.AddRange(d.Targets.Where(t => !d.Unfinished.Contains(t)));
                if (!d.Targets.Any(t => craft.NetworkHQ.GetTrackingData(t.persistentID)?.missileAttacks > 0)) Report($"Hammerhead {d.Number}: out of weapons, target still there");
                d.Targets.Clear();
            }
            // a Scout only looks: with an Eyeball on its way there it is done with that one
            int eyes = d.Kind == Hammerheads.Scout ? Eyes(craft)?.Ammo ?? 0 : 0;
            if (eyes < d.Eyes && d.Targets.Count > 0 && !(d.Targets[0] is Aircraft))
            {
                var at = PreyOf(craft) is Unit prey && d.Targets.Contains(prey) ? prey : d.Targets[0];
                d.Targets.Remove(at);
                Report($"Hammerhead {d.Number}: Eyeball on its way to {Hammerheads.Called(at)}");
            }
            d.Eyes = eyes;
            if (d.Kind == Hammerheads.Ships) Salvo(d, Missiles.AntiShip); else if (d.Kind == Hammerheads.Hunter) { Salvo(d, Missiles.AntiRadar); d.TooFar = TooFar(d); }
            else if (d.Kind == Hammerheads.Hive) Release(d);
            // done with them, one way or the other: away from there at once, and back in its place before it looks at anything else
            if (d.Targets.Count > 0) d.Sent = true;
            else if (d.Sent) (d.Sent, d.Fresh, d.Joined) = (false, true, false);
            if (d.Told && !d.Noted && Unarmed(craft)) { d.Noted = true; Report($"Hammerhead {d.Number}: out of weapons{(d.Standing == Order.Hunt || d.Again ? ", coming home" : "")}"); }
            var state = pilot.currentState;
            var combat = state as AIPilotCombatModes;
            var homing = state as RecoveryPilot;
            bool alarmed = craft.GetMissileWarningSystem() is MissileWarning w && w.knownMissiles.Count > 0;

            if (GoesHome(d))
            {
                if (homing != null || (alarmed && combat != null)) { d.Fresh = false; return; }      // there already; or getting out of a missile's way first
                var deck = Deck.For_(craft);
                if (deck != null) pilot.SwitchState(new RecoveryPilot(deck));
                else if (Waits(d)) { if (!(state is EscortPilot)) pilot.SwitchState(new EscortPilot(this, d)); }
                else if (!(state is AIPilotLandingState))
                {
                    string why = Deck.Never(craft, Mother) ?? (Parked && craft.GetFuelLevel() > LastFuel * 0.4f ? "lands at a base, as you did" : "is out of fuel and lands at a base");
                    Report($"Hammerhead {d.Number} {why}");
                    Plugin.Log.LogInfo($"Hammerhead {d.Number} ({d.Name}) {why}: fuel {craft.GetFuelLevel() * 100f:0} %, {craft.partLookup.Count(p => p != null && p.IsDetached())} of its parts gone, {craft.speed:0} m/s, {craft.radarAlt:0} m over the ground");
                    pilot.SwitchState(pilot.AILandingState ??= new AIPilotLandingState());
                }
                d.Fresh = false;
                return;
            }
            if (homing != null && !homing.CallOff()) return;                    // first out from under the Mercator
            if (RunIn(d, pilot, alarmed, dt)) return;

            if (d.Targets.Count > 0)
            {
                var found = Choose(d, craft.bravery, craft.weaponStations).target;
                // what it was told to attack isn't where it was last seen, or can't be got at: it doesn't wait for that for ever
                bool lost = found == null || (!craft.NetworkHQ.IsTargetBeingTracked(found) && craft.NetworkHQ.TryGetKnownPosition(found, out var known) && FastMath.InRange(known, craft.GlobalPosition(), 6000f));
                d.Lost = lost ? d.Lost + dt : 0f;
                if (d.Lost > Patience)
                {
                    if (found == null || !d.Targets.Remove(found)) d.Targets.Clear();
                    d.Lost = 0f;
                    if (d.Targets.Count == 0) Report($"Hammerhead {d.Number}: target not found");
                    return;                                                     // (on with the rest a quarter of a second later)
                }
                if (found == null) { if (!(state is EscortPilot)) pilot.SwitchState(new EscortPilot(this, d)); }
                else if (combat == null || d.Fresh || (Prey(combat) != found && !d.Targets.Contains(Prey(combat)))) Fight(d, pilot);
                d.Fresh = false;
                return;
            }
            if (alarmed) { if (combat == null) Fight(d, pilot); d.Fresh = false; return; }           // a missile is after it: it may dodge, whatever it was told

            if (d.Kind == Hammerheads.Scout && (d.Standing == Order.Hunt || (d.Standing == Order.Hold && d.Joined))) LookAhead(d);
            if (d.Standing == Order.Hunt)
            {
                if (!d.Told) { if (combat == null || d.Fresh) Fight(d, pilot); d.Fresh = false; return; }
                bool prey = Choose(d, craft.bravery, craft.weaponStations).target != null;
                d.Quiet = prey ? 0f : d.Quiet + dt;
                if (prey ? combat == null || d.Fresh : !(state is EscortPilot) && (d.Quiet > 2f || combat == null)) { if (prey) Fight(d, pilot); else pilot.SwitchState(new EscortPilot(this, d)); }
                d.Fresh = false;
                return;
            }
            // beside the Mercator, or on its circle; away from it only once it has been there, for a target near enough, and no further
            if (combat != null)
            {
                d.Quiet = Prey(combat) == null ? d.Quiet + dt : 0f;
                bool far = Strayed(d);
                if (far) d.Away = Time.timeSinceLevelLoad + 20f;
                if (d.Quiet > 1.5f || far || d.Fresh || !d.Joined) pilot.SwitchState(new EscortPilot(this, d));
            }
            else if (!(state is EscortPilot)) pilot.SwitchState(new EscortPilot(this, d));
            else if (d.Joined && !Unarmed(craft) && Time.timeSinceLevelLoad > d.Away && Choose(d, craft.bravery, craft.weaponStations).target != null) Fight(d, pilot);
            d.Fresh = false;
        }

        private static WeaponStation? Eyes(Aircraft craft) => craft.weaponStations.FirstOrDefault(s => s.WeaponInfo == Missiles.Eye);

        /// <summary>A Scout out ahead sends an Eyeball on in front: one at a time, and only where nobody is known yet.</summary>
        private void LookAhead(Drone d)
        {
            var craft = d.Craft;
            var eyes = Eyes(craft);
            float now = Time.timeSinceLevelLoad;
            if (eyes == null || eyes.Ammo <= 0 || now < d.NextEye || !(craft.pilots[0].currentState is EscortPilot) || craft.radarAlt < 120f) return;
            var ahead = Vector3.ProjectOnPlane(craft.transform.forward, Vector3.up).normalized;
            if (d.Area || d.Standing == Order.Hold ? Across(craft.GlobalPosition(), d.Point) > 9000f : Vector3.Dot(craft.transform.position - Mother.transform.position, ahead) < 3000f) return;
            if (Vector3.Angle(craft.transform.forward, ahead) > 6f || Mathf.Abs(Mathf.DeltaAngle(0f, craft.transform.eulerAngles.z)) > 20f) return;
            d.NextEye = now + 5f;
            foreach (var item in craft.NetworkHQ.trackingDatabase)
                if (item.Value.TryGetUnit(out var u) && u != null && !u.disabled && !(u is Aircraft) && !(u is Missile) && u.NetworkHQ != null && u.NetworkHQ != craft.NetworkHQ && craft.NetworkHQ.IsTargetPositionAccurate(u, 500f))
                {
                    var way = u.transform.position - craft.transform.position;
                    way.y = 0f;
                    if (way.magnitude < 11000f && Vector3.Angle(way, ahead) < 35f) return;
                }
            foreach (var o in Out) if (o.Kind == Hammerheads.Scout) o.NextEye = Mathf.Max(o.NextEye, now + (o == d ? 75f : 25f));
            eyes.LaunchMount(craft, null, craft.GlobalPosition() + craft.transform.forward * 50000f);
            eyes.AccountAmmo();
            Report($"Hammerhead {d.Number}: Eyeball away, {eyes.Ammo} left");
        }

        /// <summary>
        /// A Hive lets its Wasps go, four a second: at what is known and in reach, as many as it takes, each tip at what it is good for. With nothing known where
        /// it was told to hunt, half of them go to search the place, the others when those are used up.
        /// </summary>
        private void Release(Drone d)
        {
            var craft = d.Craft; var hq = craft.NetworkHQ;
            // (a Wasp falls for a second before it flies: from a Hive that comes down there has to be room for that, too)
            if (craft.speed < 110f || craft.radarAlt + 2f * Mathf.Min(craft.rb.linearVelocity.y, 0f) < 60f || Departure.Turning(craft) || Mathf.Abs(Mathf.DeltaAngle(0f, craft.transform.eulerAngles.z)) > (Clearance.Waits ? 35f : 60f)) return;
            // (it would come down on it; or it climbs steeply, and would have to go on like that until it is clear: in a moment)
            // (its nose under its way: it is about to go down, before one sees it in its speed)
            var goes = craft.rb.linearVelocity;
            if (d.Clear.Sinks || goes.y > craft.speed * 0.26f || (Clearance.Waits && Vector3.Dot(goes, craft.transform.up) > craft.speed * 0.012f)) return;
            var tips = craft.weaponStations.Where(s => s.Ammo > 0 && Wasp.Is(s.WeaponInfo)).ToList();
            if (tips.Count == 0) return;
            var here = craft.GlobalPosition(); bool told = d.Targets.Count > 0;
            // on the way home it lets none go; and after what it was sent at it is back in its place first, before it looks at anything else, as they all are
            if (GoesHome(d) || (!told && (d.Sent || (d.Standing != Order.Hunt && !d.Joined)))) return;
            var near = new List<Unit>();
            if (told) near.AddRange(d.Targets);
            else foreach (var item in hq.trackingDatabase) if (item.Value.TryGetUnit(out var u) && u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != hq && Wasp.Prey(u) && Allowed(d, u) && hq.IsTargetPositionAccurate(u, 300f)) near.Add(u);
            near.RemoveAll(u => u == null || !hq.TryGetKnownPosition(u, out var at) || Across(at, here) > Wasp.Range || Across(at, here) < 1200f);
            Unit? target = null; WeaponStation? with = null; float most = 0f;
            foreach (var s in tips)
            {
                var u = Wasp.Choose(hq, s.WeaponInfo, here, near, told ? 2f : 1f);
                if (u != null && Wasp.Fit(s.WeaponInfo, u) is float fit && fit > most) (target, with, most) = (u, s, fit);
            }
            if (target != null) { d.Wave = 0; Let(with!, target, target.GlobalPosition()); return; }
            // nothing is known there: they look for themselves
            float now = Time.timeSinceLevelLoad;
            if (told || !d.Area || d.Standing != Order.Hunt || near.Count > 0 || now < d.NextWave || Across(here, d.Point) > 11000f) return;
            if (d.Wave == 0) { if (Wasp.Out(craft) > 1) return; Report($"Hammerhead {d.Number}: Wasps away, to search"); }
            Let(tips.OrderByDescending(s => s.Ammo).First(), null, d.Point);
            if (++d.Wave >= 6) (d.Wave, d.NextWave) = (0, now + 30f);

            void Let(WeaponStation s, Unit? at, GlobalPosition where)
            {
                d.For = told ? d.Targets.ToList() : null;                       // (the next one goes a quarter of a second later: long after this one has looked)
                s.LaunchMount(craft, at, where);
                s.AccountAmmo();
                (d.Leaves, d.Slope, d.Above) = (Time.timeSinceLevelLoad + Clearance.Below, craft.rb.linearVelocity.y / Mathf.Max(craft.speed, 100f), craft.radarAlt);
            }
        }

        private sealed class Volley { public Unit? At; public float Ends; }     // what they are firing at together, and until when
        private readonly Volley _atShips = new Volley(), _atSites = new Volley();
        /// <summary>It can shoot missiles down: a ship, a SAM site.</summary>
        private static bool ShootsBack(Unit? u) => u is Ship || (u is GroundVehicle && u.definition != null && (u.definition.roleIdentity.antiMissile > 0.05f || u.definition.roleIdentity.antiAir > 0.3f));

        /// <summary>
        /// A ship or a SAM site shoots down what comes one by one, and the game's pilot fires one every two and a half seconds, and none while the
        /// others' are on their way. So when one Ship Killer fires at a ship, all that goes there goes in one go: its other missiles half a second
        /// apart, and with them those of the others that were sent at it, or picked it, and have it in front of them and in range. The same for
        /// Radar Hunters and what can shoot at their ARAD-58.
        /// </summary>
        private void Salvo(Drone d, WeaponInfo with)
        {
            var craft = d.Craft;
            bool ships = d.Kind == Hammerheads.Ships;
            var all = ships ? _atShips : _atSites;
            var station = craft.weaponStations.FirstOrDefault(s => s.WeaponInfo == with);
            int left = station?.Ammo ?? 0;
            float now = Time.timeSinceLevelLoad;
            var after = PreyOf(craft) is Unit prey && ShootsBack(prey) && prey is Ship == ships ? prey : null;
            if (left < d.Rounds && after != null) { if (all.At != after || now > all.Ends) Salvos++; (all.At, all.Ends, d.NextShot) = (after, now + 6f, now + 0.5f); }
            d.Rounds = left;
            if (left <= 0 || all.At == null || all.At.disabled || now > all.Ends || now < all.Ends - 10f || now < d.NextShot) return;
            if (after != all.At && !d.Targets.Contains(all.At)) return;
            var need = station!.WeaponInfo.targetRequirements;
            if (!(craft.pilots[0].currentState is AIPilotCombatModes) || craft.speed < need.minOwnerSpeed) return;
            // as many as the game reckons it takes, and half as many again; all of them if that is what their pilot told them to destroy
            if (!d.Targets.Contains(all.At) && craft.NetworkHQ.GetTrackingData(all.At.persistentID) is TrackingInfo info && info.missileAttacks > station.WeaponInfo.CalcAttacksNeeded(all.At) * 1.5f) return;
            if (!craft.NetworkHQ.TryGetKnownPosition(all.At, out var at)) return;
            var way = at - craft.GlobalPosition();
            if (way.magnitude > (ships ? need.maxRange : Mathf.Min(need.maxRange, SiteRange * 1.4f)) || Vector3.Angle(way, craft.transform.forward) > Mathf.Clamp(need.minAlignment, 15f, 45f)) return;
            if (!station.WeaponInfo.overHorizon && !all.At.LineOfSight(craft.transform.position, 1000f)) return;
            station.LaunchMount(craft, all.At, at);
            station.AccountAmmo();
            (d.Rounds, d.NextShot, all.Ends) = (station.Ammo, now + 0.5f, now + 6f);
        }
        /// <summary>For the tests: how many there were.</summary>
        internal static int Salvos;

        /// <summary>So near a Radar Hunter goes to something that can shoot its missiles down, or stands beside such a thing (m).</summary>
        internal static float SiteRange = 11000f;

        /// <summary>
        /// From the end of its range an ARAD-58 flies for forty seconds and comes in slowly: a SAM site has time to shoot down eight of them, one by one.
        /// From near by it hardly has time for one shot at each. (A Hammerhead is hard to see for its radar; the missile is what it sees.)
        /// </summary>
        private static bool TooFar(Drone d)
        {
            var craft = d.Craft;
            if (!(PreyOf(craft) is Unit prey) || prey == null || !craft.NetworkHQ.TryGetKnownPosition(prey, out var at) || FastMath.InRange(at, craft.GlobalPosition(), SiteRange)) return false;
            if (ShootsBack(prey)) return true;
            foreach (var item in craft.NetworkHQ.trackingDatabase)
                if (item.Value.TryGetUnit(out var u) && u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != craft.NetworkHQ && ShootsBack(u) && FastMath.InRange(item.Value.GetPosition(), at, 5000f)) return true;
            return false;
        }

        private static readonly System.Reflection.FieldInfo Mode = AccessTools.Field(typeof(AIPilotCombatModes), "attackMode");

        /// <summary>
        /// The game's pilot has to have its target in front to let a glide bomb go, from far enough. Once it is above the target it only circles
        /// there. So it flies out first, and then comes in again.
        /// </summary>
        private bool RunIn(Drone d, Pilot pilot, bool alarmed, float dt)
        {
            if (d.Around == null) d.Around = null;                              // (destroyed is not the same as none)
            if (d.Around != null && (alarmed || d.Around.disabled || (d.Targets.Count > 0 && !d.Targets.Contains(d.Around)) || (pilot.currentState is EscortPilot out_ && out_.Off < 1200f)))
            {
                d.Around = null;
                Fight(d, pilot);
                return true;
            }
            if (d.Around != null) { if (!(pilot.currentState is EscortPilot)) pilot.SwitchState(new EscortPilot(this, d)); return true; }
            bool over = false;
            if (pilot.currentState is AIPilotCombatModes combat && Prey(combat) is Unit prey && prey != null && Mode.GetValue(combat).ToString() == "GlideBombing")
            {
                var way = prey.transform.position - d.Craft.transform.position;
                over = new Vector2(way.x, way.z).magnitude < 4000f && Vector3.Angle(way, d.Craft.transform.forward) > 32f;
                if (over && d.Over + dt > 5f) d.Around = prey;
            }
            d.Over = over ? d.Over + dt : 0f;
            return d.Around != null;
        }

        /// <summary>Told to come home, or with nothing to do; with its last fuel always; out of weapons or low on fuel only if it wasn't told to be out there.</summary>
        internal static bool GoesHome(Drone d) =>
            d.Homeward || d.Craft.GetFuelLevel() < LastFuel || (d.Targets.Count == 0 && (!d.Told || d.Again ? Done(d.Craft) : d.Standing == Order.Hunt && Unarmed(d.Craft)));

        /// <summary>The Mercator can't take it now, but will: too low, too slow, or on the ground. With its last fuel gone it can't wait any more.</summary>
        private bool Waits(Drone d) => !Parked && Deck.Never(d.Craft, Mother) == null && d.Craft.GetFuelLevel() > LastFuel * 0.4f;

        /// <summary>It has been standing at a base for longer than it takes to fill it up: those that would come aboard land there too.</summary>
        internal bool Parked { get; private set; }
        private float _stoodSince = -1f;
        private const float Stop = 90f;
        private void Stand()
        {
            bool stands = Mother.radarAlt < 3f && Mother.speed < 15f && Mother.NetworkHQ != null && Mother.NetworkHQ.AnyNearAirbase(Mother.transform.position, out _);
            if (!stands) _stoodSince = -1f; else if (_stoodSince < 0f) _stoodSince = Time.timeSinceLevelLoad;
            Parked = stands && Time.timeSinceLevelLoad - _stoodSince > Stop;
        }

        /// <summary>A combat pilot with a clear head, that looks for its target at once.</summary>
        private static void Fight(Drone d, Pilot pilot)
        {
            d.Quiet = 0f; d.Fights++;
            var combat = pilot.AICombatState = new AIPilotCombatModes(d.Craft);
            pilot.SwitchState(combat);
            Assess?.Invoke(combat, null);
        }

        /// <summary>Out of weapons, or low on fuel.</summary>
        internal static bool Done(Aircraft craft) => craft.GetFuelLevel() < craft.GetAircraftParameters().lowFuelThreshold || Unarmed(craft);

        internal static bool Unarmed(Aircraft craft)
        {
            if (Eyes(craft) is WeaponStation eyes) return eyes.Ammo <= 0;       // that is what a Scout is out there for
            if (Find(craft, out _, out var its) && its.Kind == Hammerheads.Decoy) return false;       // and a Decoy only to be there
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

        /// <summary>
        /// How far apart two places are on the map. Not through the air: a Mercator may be ten kilometres above what its drones are to look
        /// after, and nothing down there would be near enough to it.
        /// </summary>
        internal static float Across(GlobalPosition a, GlobalPosition b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private bool Strayed(Drone d) => d.Standing == Order.Hold ? Across(d.Craft.GlobalPosition(), d.Point) > HoldLeash
                                       : d.Standing == Order.Escort && Across(d.Craft.GlobalPosition(), Mother.GlobalPosition()) > (d.Kind == Hammerheads.Guardian ? CloseGuard * 1.3f : d.Kind == Hammerheads.Interceptor ? FarLeash : Leash);

        /// <summary>Whether a drone may go for that, by its orders.</summary>
        private bool Allowed(Drone d, Unit u)
        {
            if (d.Targets.Count > 0) return d.Targets.Contains(u);
            if (d.StandBy) return false;
            if (d.Kind == Hammerheads.Scout || d.Kind == Hammerheads.Decoy) return u is Aircraft && d.Craft != null && Vector3.Distance(u.transform.position, d.Craft.transform.position) < 8000f;
            float from = Across(u.GlobalPosition(), Mother.GlobalPosition());
            switch (d.Standing)
            {
                case Order.Escort: return u is Aircraft ? from < (d.Kind == Hammerheads.Guardian ? CloseGuard : d.Kind == Hammerheads.Interceptor ? FarGuard : AirGuard) : !(u is Missile) && from < GroundGuarded && u.definition.roleIdentity.antiAir > 0.1f;
                case Order.Hold: return !(u is Missile) && Across(u.GlobalPosition(), d.Point) < (d.Kind == Hammerheads.Interceptor && u is Aircraft ? FarGuard : HoldGuard);
                default: if (d.Area) return Across(u.GlobalPosition(), d.Point) < AreaSize; return Plugin.HuntRadius.Value <= 0f || from < Plugin.HuntRadius.Value * 1000f;
            }
        }

        /// <summary>
        /// Once it has a target the game's pilot looks for more within a kilometre of it, and gives them the rest of its missiles in the same
        /// salvo. Of those only what the drone may have: with an order to attack, what its pilot selected and nothing else.
        /// </summary>
        internal static void OnlyAllowed(Aircraft craft, List<Unit> shots, ref int count)
        {
            if (!Strict || !Find(craft, out var f, out var d) || f.Mother == null || f.Mother.disabled) return;
            if (craft.weaponManager.currentWeaponStation is WeaponStation now && ((d.TooFar && now.WeaponInfo == Missiles.AntiRadar) || Wasp.Is(now.WeaponInfo))) { shots.Clear(); count = 0; return; }      // (Wasps are let go by Release)
            if (shots.RemoveAll(u => u == null || !f.Allowed(d, u)) > 0) count = shots.Count;
        }
        /// <summary>The self-test switches it off, to compare.</summary>
        internal static bool Strict = true;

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
                    // an order: whatever the game's pilot thinks of it, as long as the weapon can do something to it. And it doesn't shy away from
                    // what else is there: the pilot weighs the dangers on its way against that number
                    if (told) { if (!Able(s, u, far)) continue; found = new OpportunityThreat(Mathf.Max(found.opportunity, 0.01f) + 1000f, 0f); }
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

        /// <summary>
        /// A pilot about to leave for a base, for want of a target or of fuel: one with an order goes back to that instead, the others go to
        /// their Mercator, and wait beside it if it can't take them yet.
        /// </summary>
        internal static bool Keep(Aircraft? craft, out PilotBaseState state)
        {
            state = null!;
            if (!Deck.Server || !Find(craft, out var f, out var d) || f.Mother == null || f.Mother.disabled || Landed(craft!)) return false;
            if (!GoesHome(d) && d.Targets.Count == 0 && d.Standing == Order.Hunt && !d.Told) d.Homeward = true;
            if (GoesHome(d) && (Deck.For_(craft!) != null || !f.Waits(d))) return false;
            state = new EscortPilot(f, d);
            return true;
        }

        // ---------- what they are doing ----------

        /// <summary>"500+2": what is left for each of its weapons; a laser's battery in percent, "L85".</summary>
        internal static string ArmsNow(Aircraft craft) => ArmsOf(craft);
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
            else if (state is EscortPilot && d.Around != null) (d.After, d.Now) = (d.Around, Doing.Attacking);
            else if (state is EscortPilot) d.Now = GoesHome(d) ? Doing.Waiting : d.Targets.Count > 0 ? Doing.Searching : d.Standing == Order.Hold ? Doing.Holding : d.Standing == Order.Hunt ? Doing.Patrolling : d.StandBy ? Doing.StandingBy : Doing.Escorting;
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
                l.Add(d.Number | (Hammerheads.IndexOf(d.Kind) & 0xFF) << 8 | (int)d.Now << 16 | (int)d.Standing << 20 | Mathf.RoundToInt(d.Fuel * 100f) << 24 | (d.Again ? 1 : 0) << 31);
                l.Add(d.After != null ? unchecked((int)d.After.persistentID.Id) : 0);
                l.Add(Mathf.RoundToInt(d.Craft.GetPowerSupply() is PowerSupply power && power != null ? power.GetCharge() * 1000f : 0f) | Hammerheads.IndexOf(d.Next) << 16 | (d.Area ? 1 : 0) << 24);
                l.Add(Mathf.RoundToInt(d.Point.x));
                l.Add(Mathf.RoundToInt(d.Point.z) );
                l.Add(d.Kills | Mathf.Min(Score, 0xFFFF) << 8);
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
            for (int i = 1; i + 6 < s.Length; i += 7)
            {
                if (!UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i]) }, out var u) || !(u is Aircraft craft)) continue;
                here.Add(craft);
                var d = f.Out.FirstOrDefault(o => o.Craft == craft);
                if (d == null) { f.Out.Add(d = new Drone { Craft = craft }); All[craft] = (f, d); f.Credit(craft); }
                int w = s[i + 1];
                d.Number = w & 0xFF;
                d.Kind = Hammerheads.KeyAt(w >> 8 & 0xFF);
                d.Name = Hammerheads.ShortName(d.Kind);
                d.Next = Hammerheads.KeyAt(s[i + 3] >> 16 & 0xFF);
                (d.Area, d.Point) = ((s[i + 3] >> 24 & 1) != 0, new GlobalPosition(s[i + 4], 0f, s[i + 5]));
                d.Kills = f._kills[d.Number] = s[i + 6] & 0xFF;
                f.Score = s[i + 6] >> 8 & 0xFFFF;
                d.Now = (Doing)(w >> 16 & 0xF);
                d.Standing = (Order)(w >> 20 & 0xF);
                d.Fuel = (w >> 24 & 0x7F) / 100f;
                d.Again = w < 0;
                d.After = s[i + 2] != 0 && UnitRegistry.TryGetUnit(new PersistentID { Id = unchecked((uint)s[i + 2]) }, out var t) ? t : null;
                // the game doesn't run another's generator here: the lasers' battery is as full as the host says
                if (d.Kind == Hammerheads.Guardian && craft.GetPowerSupply() is PowerSupply power && power != null) { power.enabled = true; Charge(power) = (s[i + 3] & 0xFFFF) / 1000f * (Most(power) + Extra(power)); }
                d.Arms = ArmsOf(craft);
            }
            f.Out.RemoveAll(o => o.Craft == null || !here.Contains(o.Craft));
            return true;
        }

        // ---------- the pilot's side ----------

        /// <summary>For its pilot, on this machine or, when the host has something to say, on his own.</summary>
        internal void Report(string text)
        {
            if (Deck.Server && Mother != null && Mother.Player != null && !Mother.LocalSim) { Mother.RpcRearm(new RearmEventArgs { Rearmer = Mother, Stations = Pack(text) }); return; }
            if (TryGetComponent<Deck>(out var deck)) deck.Report(text);
        }

        internal const int TextMark = 0x4D57;
        /// <summary>A line of text as numbers, four letters in each.</summary>
        internal static int[] Pack(string text)
        {
            var b = System.Text.Encoding.UTF8.GetBytes(text.Length > 200 ? text.Substring(0, 200) : text);
            var s = new int[2 + (b.Length + 3) / 4];
            (s[0], s[1]) = (TextMark, b.Length);
            for (int i = 0; i < b.Length; i++) s[2 + i / 4] |= b[i] << 8 * (i % 4);
            return s;
        }
        internal static string Unpack(int[] s)
        {
            if (s.Length < 2 || s[1] < 0 || s[1] > 4 * (s.Length - 2)) return "";
            var b = new byte[s[1]];
            for (int i = 0; i < b.Length; i++) b[i] = (byte)(s[2 + i / 4] >> 8 * (i % 4));
            return System.Text.Encoding.UTF8.GetString(b);
        }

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

    /// <summary>The game numbers its units from one again with every mission: what goes by those numbers is forgotten with them.</summary>
    [HarmonyPatch(typeof(UnitRegistry), nameof(UnitRegistry.Clear))]
    internal static class NewMissionPatch { private static void Postfix() { Flight.Forget(); KillPatch.Done.Clear(); } }

    /// <summary>Who did most of the damage gets the kill, as in the game.</summary>
    [HarmonyPatch(typeof(Unit), nameof(Unit.ReportKilled), new[] { typeof(KillCause) })]
    internal static class KillPatch
    {
        private static readonly AccessTools.FieldRef<Unit, Dictionary<PersistentID, float>> Credit = AccessTools.FieldRefAccess<Unit, Dictionary<PersistentID, float>>("damageCredit");
        internal static readonly HashSet<PersistentID> Done = new HashSet<PersistentID>();
        /// <summary>The enemy that did most of the damage to it; null: nobody, it flew into something.</summary>
        internal static string? By(Unit lost)
        {
            var credit = Credit(lost);
            if (credit == null) return null;
            foreach (var c in credit.OrderByDescending(c => c.Value))
                if (UnitRegistry.TryGetPersistentUnit(c.Key, out var by) && by.GetHQ() != null && by.GetHQ() != lost.NetworkHQ) return by.definition != null && !string.IsNullOrEmpty(by.definition.unitName) ? by.definition.unitName : by.unitName;
            return null;
        }
        private static void Prefix(Unit __instance)
        {
            var credit = Credit(__instance);
            if (credit == null || credit.Count == 0 || !Deck.Server) return;
            // (a player who has gone over to the other side meanwhile gets nothing for it: the game would stumble over that)
            foreach (var c in credit) if (Flight.IsKnown(c.Key) && UnitRegistry.TryGetPersistentUnit(c.Key, out var by) && !ReferenceEquals(by.player, null) && (by.player == null || by.player.HQ == null || by.player.HQ != by.GetHQ())) by.player = null;
            if (Done.Count > 4000) Done.Clear();
            if (Done.Add(__instance.persistentID)) Flight.Killed(__instance, credit.OrderByDescending(c => c.Value).First().Key);
        }
    }

    [HarmonyPatch]
    internal static class ShotsPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() =>
            new[] { nameof(CombatAI.LookForMissileTargets), nameof(CombatAI.LookForBombingTargets), nameof(CombatAI.LookForJammingTargets) }.Select(n => (System.Reflection.MethodBase)AccessTools.Method(typeof(CombatAI), n)).Where(m => m != null);
        private static void Postfix(Aircraft aircraft, List<Unit> outTargets, ref int __result) => Flight.OnlyAllowed(aircraft, outTargets, ref __result);
    }

    /// <summary>A launch of a station no aircraft has is an order for the drones.</summary>
    [HarmonyPatch]
    internal static class OrderMessagePatch
    {
        private static System.Reflection.MethodBase TargetMethod() => Plugin.Generated(typeof(Aircraft), "UserCode_CmdLaunchMissile_");
        private static bool Prefix(Aircraft __instance, byte stationIndex, Unit target, GlobalPosition aimpoint) => stationIndex < __instance.weaponStations.Count || !Flight.Heard(__instance, stationIndex, target, aimpoint);
    }
}

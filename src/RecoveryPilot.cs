// A Hammerhead's way back to its Mercator, flown on the host.
// Far out, the drone's own autopilot flies it to a spot 350 m behind and up to 70 m under the bay, at the Mercator's speed plus
// what closes the distance. From there on it is guided: a point slides along the way in (from behind, under the tail, then
// gently up to a place right under the arm) and the drone is kept on it with the accelerations a drone can pull, banking as
// it corrects, settling to the Mercator's own attitude as it gets near. There it only has to hold still, in steady flight,
// while the clamp comes down to it and shuts. If the Mercator turns hard, the jaws open, it sinks away, falls back and waits.
// The game's simple flight model (one body, as it uses for distant aircraft) is used while guided.
using System.Collections.Generic;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class RecoveryPilot : PilotBaseState
    {
        private readonly Deck _deck;
        internal Aircraft Drone => aircraft;
        internal bool Alive => aircraft != null && !aircraft.disabled && pilot != null && _inState;
        internal float Distance => aircraft == null ? float.MaxValue : Vector3.Distance(aircraft.transform.position, _deck.Mother.transform.position);
        internal bool Guided { get; private set; }
        internal int Leg => _leg;
        /// <summary>How far it is from where it should be (m).</summary>
        internal float Off { get; private set; }
        internal string LastRelease = "";
        /// <summary>Told to do something else: no way in for it any more.</summary>
        internal bool CalledOff { get; private set; }

        /// <summary>Not home after all. True once it can go: one under the Mercator is led back out first, one the clamp reaches for stays.</summary>
        internal bool CallOff()
        {
            if (Guided && _leg == Hold && _bay != null && _bay.Arm.Now == RecoveryArm.Phase.Closing) return false;
            CalledOff = true;
            return !Guided;
        }

        // the way in, from the place where the clamp takes it (metres right, up, ahead); the last two are that place: getting
        // there, and holding still while the clamp shuts
        private static readonly Vector3[] Way = { new Vector3(0f, -16f, -75f), new Vector3(0f, -2.4f, -14f), Vector3.zero, Vector3.zero };
        private static readonly Vector2[] Pace = { new Vector2(4f, 26f), new Vector2(2.4f, 11f), new Vector2(0.25f, 2.5f), new Vector2(0.25f, 0.5f) };   // slowest, fastest
        private const int Hold = 3;
        internal static readonly HashSet<Aircraft> GuidedNow = new HashSet<Aircraft>();

        private bool _inState;
        private readonly float _seed = Random.value * 500f;
        private Deck.Bay? _bay;
        private int _leg;
        private float _pace, _lost, _queued;
        private float _waited, _still, _pause;                                  // at the end of a leg, for the drone to be close enough; how long it has held still; before it moves off
        private Vector3 _slip;                                                  // how fast it moves off its place
        private Vector3 _over, _spin, _hooks, _follow;                          // error added up; its turning; the arm's velocity and how that changes
        private Vector3 _at, _velocity, _lean;                                  // the sliding point; the drone's velocity; its smoothed sideways pull
        private readonly List<(Collider, Collider)> _ignored = new List<(Collider, Collider)>();

        internal RecoveryPilot(Deck deck) { _deck = deck; }

        public override void EnterState(Pilot pilot)
        {
            this.pilot = pilot;
            Initialize(pilot);
            _inState = true;
            stateDisplayName = "Returning to the Mercator";
            pilot.flightInfo.HasTakenOff = true;
            if (aircraft.gearState == LandingGear.GearState.LockedExtended) aircraft.SetGear(deployed: false);
            aircraft.SetFlightAssist(enabled: true);
            Departure.Forget(aircraft);
            _deck.Coming.Add(this);
            if (Flight.Find(aircraft, out var flight, out var its) && flight.Mother == _deck.Mother) { if (!its.Turned) flight.Turned(its.Number); its.Turned = true; }      // (not once more after it has dodged a missile)
            else Flight.Of(_deck.Mother)?.Report("Another Mercator's Hammerhead comes to you");
        }

        public override void LeaveState()
        {
            _inState = false;
            _deck.Coming.Remove(this);
            Release("another state");
        }

        public override void UpdateState(Pilot pilot) { }

        public override void FixedUpdateState(Pilot pilot)
        {
            if (aircraft == null || aircraft.disabled) return;
            bool there = _deck != null && _deck.Mother != null && !_deck.Mother.disabled && _deck.Bays.Exists(b => b.Usable);
            if (Guided && there) { Guide(); return; }                           // (from under one that gets too low or too slow it is led out first)
            if (!there || !_deck!.Flying) { Leave(); return; }
            _queued = _deck.Waiting(this) ? _queued + Time.fixedDeltaTime : 0f;
            if (_queued > 400f) { Leave(); return; }
            if (missileWarningSystem != null && missileWarningSystem.knownMissiles.Count > 0 && aircraft.radarAlt > 30f && pilot.AICombatState != null) { pilot.SwitchState(pilot.AICombatState); return; }
            Join();
        }

        /// <summary>The Mercator can't take it now: it waits beside it until it can. To a base only if it never will.</summary>
        private void Leave()
        {
            if (Flight.Find(aircraft, out var flight, out var drone) && flight.Mother != null && !flight.Mother.disabled && Deck.Never(aircraft, flight.Mother) == null) pilot.SwitchState(new EscortPilot(flight, drone));
            else ToBase();
        }

        private void ToBase()
        {
            Deck.Refuse(aircraft, 120f);
            if (pilot.AILandingState == null) pilot.AILandingState = new AIPilotLandingState();
            pilot.SwitchState(pilot.AILandingState);
        }

        // ---------- far out: the autopilot ----------

        private void Join()
        {
            var mother = _deck.Mother;
            Vector3 v = _deck.Velocity, ahead = new Vector3(v.x, 0f, v.z).normalized, right = Vector3.Cross(Vector3.up, ahead);
            // five may be on their way in, each on its own line; the others wait further back
            var lane = _deck.LaneOf(this);
            int place = lane != null ? 0 : 1 + Mathf.Max(0, _deck.Coming.FindAll(_deck.Waiting).IndexOf(this));
            var spot = mother.transform.position - ahead * (350f + 160f * place) - Vector3.up * (Mathf.Clamp(mother.radarAlt * 0.35f, 25f, 70f) + 20f * place) + right * (lane != null ? _deck.Side(lane) : (place % 2 == 1 ? 1f : -1f) * 110f * ((place + 1) / 2));
            Vector3 rel = spot - aircraft.transform.position;
            float far = rel.magnitude, along = Vector3.Dot(rel, ahead);
            Vector3 aim;
            float want;
            if (far > 3000f && (along > -1500f || far > 5000f))
            {
                // meet it: where it will be when the drone gets there (one that is ahead of it and near slows down instead, until it comes)
                aim = EscortPilot.Meet(aircraft, rel, v, out want);
            }
            else
            {
                // (it can't slow down by more than some 1.2 m/s², or it shoots past and has to fall back again)
                var u = v + ahead * Mathf.Clamp(Mathf.Sign(along) * Mathf.Min(Mathf.Abs(along) * 0.07f, Mathf.Sqrt(2.2f * Mathf.Abs(along))), -60f, 80f);
                var side = rel - ahead * along;
                u += Vector3.ClampMagnitude(new Vector3(side.x, 0f, side.z) * 0.09f, 70f) + Vector3.up * Mathf.Clamp(side.y * 0.12f, -30f, 30f);
                aim = u * 6f;
                want = Mathf.Max(u.magnitude, 115f);
            }
            controlInputs.throttle = Mathf.Clamp01(0.6f + (want - aircraft.speed) * 0.05f);
            controlInputs.customAxis1 = 1f;
            bool low = far > 2500f && EscortPilot.AlongGround(aircraft, ref aim, rel.y);
            EscortPilot.NotTooFast(aircraft, ref aim);
            aircraft.autopilot.AutoAim((aircraft.transform.position + aim).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 120f, followTerrain: low, low ? 200f : 0f, Vector3.zero);

            if (lane?.For != null && _deck.Steady && far < 260f && (aircraft.rb.linearVelocity - v).magnitude < 55f && Clear(lane, right)) Take(lane.For);
        }

        /// <summary>The others on their way in are each on their own side of this one, or far off: their ways don't cross.</summary>
        private bool Clear(Deck.Lane lane, Vector3 right)
        {
            foreach (var l in _deck.Lanes)
            {
                if (l == lane || l.Active == null || !l.Active.Guided) continue;
                var apart = aircraft.transform.position - l.Active.Drone.transform.position;
                if (apart.magnitude < 30f) return false;
                if (apart.magnitude < 160f && Vector3.Dot(apart, right) * (_deck.Side(lane) - _deck.Side(l)) < 0f) return false;
            }
            return true;
        }

        // ---------- close in: guided ----------

        private Quaternion Frame(float near, Quaternion bay)
        {
            var v = _deck.Velocity;
            return Quaternion.Slerp(v.sqrMagnitude > 100f ? Quaternion.LookRotation(v, Vector3.up) : bay, bay, near);
        }

        private void Take(Deck.Bay bayFor)
        {
            Guided = true;
            GuidedNow.Add(aircraft);
            aircraft.SetSimplePhysics();
            // (in full physics an aircraft's parts aren't under it: asked for one by one)
            var hers = new HashSet<Collider>();
            foreach (var p in _deck.Mother.partLookup) if (p != null) hers.UnionWith(p.GetComponentsInChildren<Collider>(true));
            foreach (var c in aircraft.GetComponentsInChildren<Collider>(true)) foreach (var h in hers) { if (c == null || h == null || c.isTrigger || h.isTrigger) continue; Physics.IgnoreCollision(c, h, true); _ignored.Add((c, h)); }
            _velocity = aircraft.rb.linearVelocity;
            _bay = bayFor;
            _bay.Arm.CatchPoint(out var hook, out var bay);
            hook += _deck.Steadier;
            _at = Quaternion.Inverse(Frame(0f, bay)) * (aircraft.rb.position - hook);
            _pace = Mathf.Clamp(Vector3.Dot(_velocity - _deck.Velocity, _deck.Velocity.normalized), 0f, 26f);
            _leg = 0;
            _lost = 0f;
            _lean = _over = _hooks = _follow = Vector3.zero;
            _spin = aircraft.rb.angularVelocity;
            _waited = _still = _pause = 0f;
        }

        private void Release(string why)
        {
            if (!Guided) return;
            LastRelease = $"{Time.time:0.0} s: {why}, leg {_leg}, off by {Off:0.0} m, {(aircraft == null ? "gone" : $"{aircraft.speed:0} m/s, {(aircraft.simplePhysics ? "simple" : "FULL")} physics")}";
            if (Plugin.SelfTestRun.Value) SelfTest.Note($"let go of the drone at {LastRelease}");
            Guided = false;
            GuidedNow.Remove(aircraft!);
            if (!Deck.Gone.Contains(aircraft!)) foreach (var (a, b) in _ignored) if (a != null && b != null) Physics.IgnoreCollision(a, b, false);
            _ignored.Clear();
        }

        /// <summary>The place it is heading for, and where it is now in that place's arm's frame.</summary>
        internal bool Under(out Deck.Bay bay, out Vector3 at)
        {
            (bay, at) = (_bay!, Vector3.zero);
            if (!Guided || _bay == null || _bay.Unit == null || aircraft == null) return false;
            at = _bay.Arm.transform.InverseTransformPoint(aircraft.rb.position - _deck.Steadier);
            return true;
        }

        /// <summary>Away from the others coming in, should they get near each other further out.</summary>
        private Vector3 Apart(float near)
        {
            var push = Vector3.zero;
            foreach (var c in _deck.Coming)
            {
                if (c == this || !c.Guided || c.Drone == null) continue;
                var from = aircraft.rb.position - c.Drone.rb.position;
                push += from.normalized * (Mathf.Clamp(13f - from.magnitude, 0f, 8f) * 1.2f);
            }
            return push * (1f - near);
        }

        /// <summary>-1 to 1, slowly and without a pattern; every drone its own.</summary>
        private float Waver(float speed, float row) => Mathf.Clamp((Mathf.PerlinNoise(Time.time * speed + _seed, row + 0.37f) - 0.5f) * 2.4f, -1f, 1f);

        private void Guide()
        {
            float dt = Time.fixedDeltaTime;
            // the bay it was heading for, also when it isn't its turn any more: then it is led back out from under the
            // Mercator before its own autopilot has it again
            var lane = _deck.LaneOf(this);
            bool on = lane?.For != null;
            if (on) _bay = lane!.For;
            var bayFor = _bay != null && _bay.Unit != null ? _bay : null;
            if (!on && bayFor != null && _at.magnitude > 60f) { Release("called off"); return; }
            if (bayFor == null || aircraft.radarAlt < 25f) { Release(bayFor == null ? "no bay" : "too low"); return; }
            bayFor.Arm.CatchPoint(out var hook, out var bay);
            hook += _deck.Steadier;
            var rb = aircraft.rb;

            // the point it follows
            var arm = bayFor.Arm;
            if ((!on || !_deck.Steady) && _leg > 0)                                       // back off and wait
            {
                if (Plugin.SelfTestRun.Value) SelfTest.Note($"backing off at {Time.time:0.0} s from leg {_leg}: {_deck.Unsteady}");
                if (_leg == Hold) { if (on) _deck.LetGo(this); _pause = 0.5f; }              // the jaws open first
                _leg = 0;
                _pace = 0f;
            }
            if (_leg == Hold && arm.Now != RecoveryArm.Phase.Closing) { _leg = Hold - 1; _still = 0f; }
            int leg = _leg;
            if (leg > 0 && !arm.Ready) leg = 0;                                  // not without the arm
            var goal = Way[leg];
            if (leg < 2) { var fan = _deck.Fan(bayFor); goal.x += leg == 0 ? fan.x : fan.y; }
            // out from under the clamp it goes straight down first
            bool down = leg == 0 && _at.z > -5f && _at.y > -2f;
            if (down) goal = new Vector3(_at.x, -2.1f, _at.z);
            var left = goal - _at;
            var pace = Pace[leg];
            float next = leg + 1 < Pace.Length ? Pace[leg + 1].y : 0f;
            float want = Mathf.Clamp(pace.x + left.magnitude * 0.22f, pace.x, Mathf.Max(pace.y, next));
            if (down) want = 1.2f;
            _pause = Mathf.Max(0f, _pause - dt);
            _pace = Mathf.MoveTowards(_pace, left.magnitude < 0.01f || _pause > 0f ? 0f : want, 7f * dt);
            var before = _at;
            _at = Vector3.MoveTowards(_at, goal, _pace * dt);

            float near = 1f - Mathf.SmoothStep(0f, 1f, (_at.magnitude - 14f) / 45f);
            var frame = Frame(near, bay);
            // the last metres to its place under the clamp: 0 before, 1 there
            float up = leg == Hold ? 1f : leg == Hold - 1 ? 1f - Mathf.SmoothStep(0f, 1f, (left.magnitude - 0.2f) / 5f) : 0f;
            // no aircraft stands still in the air: it wanders about its place, less and less the nearer it gets
            float loose = Mathf.Lerp(1.4f, Mathf.Lerp(0.3f, 0.03f, up), near);
            var drift = new Vector3(Waver(0.31f, 0f), 0.7f * Waver(0.37f, 20f), 1.3f * Waver(0.19f, 40f)) * loose;
            var target = hook + frame * (_at + drift);
            var part = bayFor.Hardpoint.part;
            var hooks = Vector3.Lerp(_deck.Velocity, part.rb != null && !_deck.Far ? part.rb.GetPointVelocity(hook) : _deck.Velocity, near);
            var its = hooks + frame * ((_at - before) / dt);

            // kept on it, with no more than a drone can pull; it sees the Mercator turn, and follows a moment later
            if (_hooks == Vector3.zero) _hooks = hooks;
            _follow = Vector3.Lerp(_follow, Vector3.ClampMagnitude((hooks - _hooks) / dt, 25f), 2.2f * dt);
            _hooks = hooks;
            var error = target - rb.position;
            Off = error.magnitude;
            float w = Mathf.Lerp(1.1f, Mathf.Lerp(1.8f, 3.2f, up), near);
            // what stays over is added up: in a steady turn it would hang a foot outside its place for ever
            _over = near > 0.95f ? Vector3.ClampMagnitude(_over + error * (0.3f * w * w * w * dt), 10f) : Vector3.MoveTowards(_over, Vector3.zero, 5f * dt);
            var pull = Vector3.ClampMagnitude(_follow + error * (w * w) + (its - _velocity) * (2f * w) + _over + Apart(near), Mathf.Lerp(25f, 40f, near));
            _velocity += pull * dt;
            rb.linearVelocity = _velocity;

            // pointing where it flies and leaning into its own turns, as any aircraft; only on the last metres does it
            // line up with the bay. It turns with the weight of an aircraft, never at once.
            var ahead = _velocity.normalized;
            _lean = Vector3.Lerp(_lean, Vector3.ProjectOnPlane(pull, ahead), 2.5f * dt);
            var free = Quaternion.LookRotation(ahead, Vector3.up * 9.81f + _lean) * Quaternion.Euler(-2.5f + 0.5f * loose * Waver(0.43f, 60f), 0f, 2.2f * Mathf.Min(loose, 1f) * Waver(0.29f, 80f));
            var turn = Quaternion.Slerp(free, bay, up);
            (turn * Quaternion.Inverse(rb.rotation)).ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) angle -= 360f;
            var off = Mathf.Abs(angle) < 0.01f || float.IsInfinity(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad);
            float quick = Mathf.Lerp(1.5f, 2.6f, up);
            var twist = Vector3.ClampMagnitude(off * (quick * quick) - _spin * (1.9f * quick), 1.6f);
            _spin = Vector3.ClampMagnitude(_spin + twist * dt, 1.1f);
            rb.angularVelocity = _spin;

            // the stick moves as a pilot's would for that (the game's pitch + is nose down)
            var stick = Quaternion.Inverse(rb.rotation) * twist;
            controlInputs.throttle = Mathf.Clamp(0.62f + Vector3.Dot(pull, ahead) * 0.03f, 0.35f, 0.95f);
            controlInputs.pitch = Mathf.MoveTowards(controlInputs.pitch, Mathf.Clamp(stick.x * 0.8f, -0.4f, 0.4f), 2f * dt);
            controlInputs.roll = Mathf.MoveTowards(controlInputs.roll, Mathf.Clamp(-stick.z * 0.8f, -0.4f, 0.4f), 2f * dt);
            controlInputs.yaw = Mathf.MoveTowards(controlInputs.yaw, Mathf.Clamp(stick.y * 0.8f, -0.3f, 0.3f), 2f * dt);

            // carried off by a hard turn: join up again
            _lost = error.magnitude > 45f ? _lost + dt : 0f;
            if (_lost > 1.5f) { Release("left behind"); return; }

            if (leg != _leg || down || (goal - _at).magnitude > 0.02f || !on || !_deck.Steady) { _waited = _still = 0f; return; }
            _waited += dt;
            if (_leg < Hold - 1)
            {
                if (error.magnitude < (_leg == 0 ? 6f : 1.2f)) { _leg++; _waited = 0f; }
                return;
            }
            // in its place: steady there for a moment, then the clamp comes down (to where it is; the longer it takes in rough
            // air, the less still it has to be). It does nothing more itself.
            float slack = Mathf.Clamp(1f + (_waited - 3f) * 0.2f, 1f, 2.5f), angleOff = Quaternion.Angle(rb.rotation, bay);
            if (_deck.Far) slack = 2.5f;                                        // (its way is known less well)
            _slip = _deck.Far ? Vector3.Lerp(_slip, its - _velocity, dt / 0.5f) : its - _velocity;
            bool still = error.magnitude < (_deck.Far ? 0.4f : 0.12f * slack) && _slip.magnitude < 0.4f * slack && angleOff < 3f * slack;
            if (_leg < Hold)
            {
                _still = still ? _still + dt : 0f;
                if (_still < 0.8f || arm.Now != RecoveryArm.Phase.Down) return;
                _deck.Close(this);
                _leg = Hold;
                _waited = 0f;
            }
            else if (error.magnitude > (_deck.Far ? 0.8f : 0.33f) || angleOff > 9f) { _deck.LetGo(this); _leg = Hold - 1; _waited = _still = 0f; }    // blown off it: jaws open, once more
            else if (arm.Closed) { _deck.Catch(this); Release("in the clamp"); }
        }
    }

    /// <summary>While guided, a drone keeps the simple flight model the game would swap near the camera; once aboard, for good.</summary>
    [HarmonyLib.HarmonyPatch(typeof(Aircraft), nameof(Aircraft.SetComplexPhysics))]     // the switch itself: one asked for just before still comes through
    internal static class KeepSimplePatch
    {
        // (and one that is out of the world already: asked for just before it was taken aboard, it came through right after, and the game put an error in its log)
        private static bool Prefix(Aircraft __instance) => __instance != null && !RecoveryPilot.GuidedNow.Contains(__instance) && !Deck.Gone.Contains(__instance);
    }
}

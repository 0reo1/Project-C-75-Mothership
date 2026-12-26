// A Hammerhead beside its Mercator, or circling where it was told to hold; flown on the host by the drone's own autopilot. Also one that
// can't do what it was told yet: it waits beside the Mercator until that can take it aboard, circles a target out of its reach, or
// flies out ahead while there is nothing to hunt.
// The places beside the Mercator are abeam and a little above, out where its pilot can see them: behind and below is where
// those come in that are on their way back aboard, and the first 130 m are kept clear (Departure.cs). When the Mercator is on
// the ground, or flies too slowly for a drone to stay beside it, it circles above instead.
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class EscortPilot : PilotBaseState
    {
        private enum Job { Escort, Hold, Patrol, Search, Wait }
        internal const float Radius = 2500f;
        private const float Around = 7000f, Cruise = 155f, Slowest = 95f, Apart = 5f;
        private readonly Flight _flight;
        private readonly Drone _drone;
        private float _trim = 0.55f, _turn, _heading = float.NaN, _alone = -1f, _height;
        private Vector3 _on;
        private Job _job;
        private float _look;
        private int _among;                                                     // a Decoy's place: which of the Decoys it is
        /// <summary>How far it is from its place beside the Mercator (m); from the circle, when it flies one.</summary>
        internal float Off { get; private set; }

        internal EscortPilot(Flight flight, Drone drone) { (_flight, _drone) = (flight, drone); }

        public override void EnterState(Pilot pilot)
        {
            this.pilot = pilot;
            Initialize(pilot);
            pilot.flightInfo.HasTakenOff = true;
            if (aircraft.gearState == LandingGear.GearState.LockedExtended) aircraft.SetGear(deployed: false);
            aircraft.SetFlightAssist(enabled: true);
            aircraft.weaponManager.ClearTargetList();
        }

        public override void LeaveState() { }
        public override void UpdateState(Pilot pilot) { }

        /// <summary>Its place beside the Mercator: metres right, up, ahead.</summary>
        internal static Vector3 Spot(int slot)
        {
            int row = slot / 2;
            return new Vector3((slot % 2 == 0 ? 1f : -1f) * (180f + 85f * row), 25f + 12f * row, 90f - 70f * row);
        }

        /// <summary>Out ahead of the Mercator, and wide, while there is nothing to hunt.</summary>
        private static Vector3 Ahead(int slot, string kind)
        {
            int row = slot / 2;
            if (kind == Hammerheads.Decoy) return new Vector3((slot % 2 == 0 ? 1f : -1f) * (1200f + 1700f * row), 300f + 50f * row, 6500f - 500f * row);      // (further apart than Disguise.Apart)
            if (kind == Hammerheads.Scout) return new Vector3((slot % 2 == 0 ? 1f : -1f) * (2500f + 1500f * row), 500f + 60f * row, 8500f - 600f * row);
            return new Vector3((slot % 2 == 0 ? 1f : -1f) * (1300f + 500f * row), 250f + 40f * row, 2600f - 300f * row);
        }

        public override void FixedUpdateState(Pilot pilot)
        {
            if (aircraft == null || aircraft.disabled) return;
            var mother = _flight != null ? _flight.Mother : null;
            if (mother == null || mother.disabled) { Alone(pilot); return; }
            if (_drone.Fresh || Time.timeSinceLevelLoad >= _look || Time.timeSinceLevelLoad < _look - 1f)      // (a new order counts at once)
            {
                _look = Time.timeSinceLevelLoad + 0.3f;
                _job = Flight.GoesHome(_drone) ? Job.Wait : _drone.Around != null || _drone.Targets.Count > 0 ? Job.Search : _drone.Standing == Order.Hold ? Job.Hold : _drone.Standing == Order.Hunt ? Job.Patrol : Job.Escort;
                if (_drone.Kind == Hammerheads.Decoy) { _among = 0; foreach (var o in _flight!.Out) if (o.Kind == Hammerheads.Decoy && o.Number < _drone.Number) _among++; }
                stateDisplayName = _job switch { Job.Wait => "Waiting for the Mercator", Job.Search => "Searching its target", Job.Hold => "Holding", Job.Patrol => "Patrolling", _ => "Escorting the Mercator" };
            }
            // each in a place of its own: escorts nearest, those that wait outside of them
            int place = _job == Job.Escort || _job == Job.Hold ? _drone.Slot : _drone.Number - 1;
            if (_job == Job.Patrol && _drone.Area) Circle(_drone.Point, _drone.Point.y + 40f * place, _drone.Kind == Hammerheads.Scout ? Radius * 1.8f : Radius);
            else if (_job == Job.Hold) Circle(_drone.Point, _drone.Point.y + 40f * place, Radius);
            else if (_job == Job.Search && (_drone.Around != null ? _drone.Around : _drone.Targets.Find(t => t != null)) is Unit about && aircraft.NetworkHQ.TryGetKnownPosition(about, out var known)) Circle(known, known.y + 1500f + 60f * place, Around);
            else if (mother.speed < Slowest || mother.radarAlt < 30f) Circle(mother.GlobalPosition(), mother.GlobalPosition().y + 450f + 40f * place, Radius);
            else Beside(mother, _job == Job.Patrol ? Ahead(_drone.Kind == Hammerheads.Decoy ? _among : place, _drone.Kind) : Spot(_job == Job.Escort ? place : 10 + place));
        }

        /// <summary>
        /// Its Mercator is lost: from now on it is one of the game's own again. Not all of them in the same moment: they would turn for the
        /// same base together, and the game's pilots don't look out for each other. Until its turn it flies straight on.
        /// </summary>
        private void Alone(Pilot pilot)
        {
            var at = aircraft.GlobalPosition();
            if (_alone < 0f)
            {
                var v = aircraft.rb.linearVelocity;
                (_alone, _on, _height, stateDisplayName) = (Time.timeSinceLevelLoad, new Vector3(v.x, 0f, v.z).normalized, at.y, "On its own");
            }
            if (Time.timeSinceLevelLoad - _alone >= Apart * _drone.Slot) { pilot.SwitchState(pilot.AICombatState = new AIPilotCombatModes(aircraft)); return; }
            Steer((_on * Cruise + Vector3.up * Mathf.Clamp((_height - at.y) * 0.1f, -25f, 25f)) * 6f, Cruise, true);
        }

        private void Beside(Aircraft mother, Vector3 place)
        {
            Vector3 v = mother.rb.linearVelocity, ahead = new Vector3(v.x, 0f, v.z).normalized, right = Vector3.Cross(Vector3.up, ahead);
            Vector3 rel = mother.transform.position + right * place.x + Vector3.up * place.y + ahead * place.z - aircraft.transform.position;
            float along = Vector3.Dot(rel, ahead), far = rel.magnitude;
            Off = far;
            if (far < 400f && _job == Job.Escort) _drone.Joined = true;
            // how fast the Mercator turns (rad/s, to the right), to fly the same curve beside it
            float heading = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            if (!float.IsNaN(_heading)) _turn = Mathf.Lerp(_turn, Mathf.Clamp(Mathf.DeltaAngle(_heading, heading) * Mathf.Deg2Rad / Time.fixedDeltaTime, -0.15f, 0.15f), Time.fixedDeltaTime * 1.5f);
            _heading = heading;
            if (far > 3000f)
            {
                Steer(Meet(aircraft, rel, v, out float speed), speed, true, rel.y);
                return;
            }
            var side = rel - ahead * along;
            // its place moves with the turn; the drone answers some three seconds late; and it can't slow down by more than some 1.2 m/s²
            var moving = Quaternion.AngleAxis(_turn * Mathf.Rad2Deg * 2.8f, Vector3.up) * (v + Vector3.Cross(Vector3.up * _turn, right * place.x + ahead * place.z));
            float close = Mathf.Sign(along) * Mathf.Min(Mathf.Abs(along) * 0.09f, Mathf.Sqrt(2.4f * Mathf.Abs(along)));
            var u = moving + ahead * Mathf.Clamp(close, -50f, 80f) + Vector3.ClampMagnitude(new Vector3(side.x, 0f, side.z) * 0.12f, 65f) + Vector3.up * Mathf.Clamp(side.y * 0.15f, -30f, 30f);
            Steer(u * 6f, Mathf.Max(u.magnitude, Slowest), false);
        }

        private void Circle(GlobalPosition centre, float height, float radius)
        {
            var at = aircraft.GlobalPosition();
            var from = at - centre;
            from.y = 0f;
            float far = from.magnitude, speed = far > 3f * radius ? 260f : Cruise;
            Off = Mathf.Abs(far - radius);
            if (Off < 900f && (_job == Job.Escort || _job == Job.Hold)) _drone.Joined = true;
            // towards a point on the circle some way ahead of it: from outside that is where it joins, on it that turns it along
            float turn = far > 1.6f * radius ? 75f : Mathf.Clamp(7f * Cruise / radius * Mathf.Rad2Deg, 9f, 35f);
            var on = far > 1f ? from / far : Vector3.forward;
            var aim = centre + Quaternion.Euler(0f, turn, 0f) * on * radius - at;
            aim.y = 0f;
            float up = Mathf.Clamp((height - at.y) * 0.1f, -25f, 25f);
            Steer(aim.normalized * speed * 6f + Vector3.up * up * 6f, speed, false);
        }

        /// <summary>
        /// To a place that moves with the Mercator: where that will be when the drone gets there, and how fast. As fast as it can, but no faster
        /// than what it can still lose on the way (it slows down by some 1.2 m/s²), or it would shoot past and have to fall back again.
        /// </summary>
        internal static Vector3 Meet(Aircraft craft, Vector3 rel, Vector3 v, out float speed)
        {
            float mine = Mathf.Max(craft.speed, 230f), a = v.sqrMagnitude - mine * mine, b = 2f * Vector3.Dot(rel, v), c = rel.sqrMagnitude, d = b * b - 4f * a * c;
            float t = Mathf.Clamp(a < -1f && d > 0f ? (-b - Mathf.Sqrt(d)) / (2f * a) : 25f, 5f, 180f);
            speed = v.magnitude + Slowing * t;
            return rel + v * t;
        }
        internal static float Slowing = 1.7f;                                   // (m/s for each second left; the self-test changes it, to compare)

        private const float Low = 500f, AsLow = 400f;                           // over the ground; and the Mercator so little higher

        /// <summary>
        /// Low over the ground, with some way to go: along the ground, if its Mercator is down there as well. (The game's autopilot then flies
        /// there at one height over it, wherever it is going: under one that is up high it would stay for ever.) Else up first, clear of the hills.
        /// </summary>
        internal static bool AlongGround(Aircraft craft, ref Vector3 aim, float up)
        {
            if (craft.radarAlt >= Low) return false;
            if (up < AsLow) return true;
            aim.y = Mathf.Max(aim.y, new Vector2(aim.x, aim.z).magnitude * 0.25f);
            return false;
        }

        /// <summary>
        /// Down after its Mercator no faster than it can still level off from, gently, 40 m over the ground. (One that had been shot down it
        /// followed into a valley: at the last moment it pulled up over the ground there, and into a bridge.)
        /// </summary>
        internal static void NotTooFast(Aircraft craft, ref Vector3 aim)
        {
            float flat = new Vector2(aim.x, aim.z).magnitude, speed = Mathf.Max(craft.speed, 60f), most = Mathf.Sqrt(10f * Mathf.Max(craft.radarAlt - 40f, 0f)) + 3f;
            if (aim.y < 0f && flat > 1f) aim.y = Mathf.Max(aim.y, -flat * Mathf.Tan(Mathf.Asin(Mathf.Min(most / speed, 0.95f))));
        }

        private void Steer(Vector3 aim, float speed, bool far, float up = 0f)
        {
            _trim = Mathf.Clamp(_trim + (speed - aircraft.speed) * 0.006f * Time.fixedDeltaTime, 0.2f, 0.95f);
            controlInputs.throttle = Mathf.Clamp01(_trim + (speed - aircraft.speed) * 0.05f);
            controlInputs.customAxis1 = 1f;
            controlInputs.brake = 0f;
            bool low = far && AlongGround(aircraft, ref aim, up);
            NotTooFast(aircraft, ref aim);
            aircraft.autopilot.AutoAim((aircraft.transform.position + aim).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 120f, followTerrain: low, low ? 200f : 0f, Vector3.zero);
        }
    }
}

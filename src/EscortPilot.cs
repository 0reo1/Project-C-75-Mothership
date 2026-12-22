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
        private const float Radius = 2500f, Around = 7000f, Cruise = 155f, Slowest = 95f, Apart = 5f;
        private readonly Flight _flight;
        private readonly Drone _drone;
        private float _trim = 0.55f, _turn, _heading = float.NaN, _alone = -1f, _height;
        private Vector3 _on;
        private Job _job;
        private float _look;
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
        private static Vector3 Ahead(int slot)
        {
            int row = slot / 2;
            return new Vector3((slot % 2 == 0 ? 1f : -1f) * (1300f + 500f * row), 250f + 40f * row, 2600f - 300f * row);
        }

        public override void FixedUpdateState(Pilot pilot)
        {
            if (aircraft == null || aircraft.disabled) return;
            var mother = _flight != null ? _flight.Mother : null;
            if (mother == null || mother.disabled) { Alone(pilot); return; }
            if (Time.timeSinceLevelLoad >= _look || Time.timeSinceLevelLoad < _look - 1f)
            {
                _look = Time.timeSinceLevelLoad + 0.3f;
                _job = Flight.GoesHome(_drone) ? Job.Wait : _drone.Targets.Count > 0 ? Job.Search : _drone.Standing == Order.Hold ? Job.Hold : _drone.Standing == Order.Hunt ? Job.Patrol : Job.Escort;
                stateDisplayName = _job switch { Job.Wait => "Waiting for the Mercator", Job.Search => "Searching its target", Job.Hold => "Holding", Job.Patrol => "Patrolling", _ => "Escorting the Mercator" };
            }
            // each in a place of its own: escorts nearest, those that wait outside of them
            int place = _job == Job.Escort || _job == Job.Hold ? _drone.Slot : _drone.Number - 1;
            if (_job == Job.Hold) Circle(_drone.Point, _drone.Point.y + 40f * place, Radius);
            else if (_job == Job.Search && _drone.Targets.Count > 0 && aircraft.NetworkHQ.TryGetKnownPosition(_drone.Targets[0], out var known)) Circle(known, known.y + 1500f + 60f * place, Around);
            else if (mother.speed < Slowest || mother.radarAlt < 30f) Circle(mother.GlobalPosition(), mother.GlobalPosition().y + 450f + 40f * place, Radius);
            else Beside(mother, _job == Job.Patrol ? Ahead(place) : Spot(_job == Job.Escort ? place : 10 + place));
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
                // meet it: where it will be when the drone gets there
                float speed = Mathf.Max(aircraft.speed, 230f), a = v.sqrMagnitude - speed * speed, b = 2f * Vector3.Dot(rel, v), c = rel.sqrMagnitude, d = b * b - 4f * a * c;
                Steer(rel + v * Mathf.Clamp(a < -1f && d > 0f ? (-b - Mathf.Sqrt(d)) / (2f * a) : 25f, 5f, 180f), 1000f, far > 2500f);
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

        private void Steer(Vector3 aim, float speed, bool far)
        {
            _trim = Mathf.Clamp(_trim + (speed - aircraft.speed) * 0.006f * Time.fixedDeltaTime, 0.2f, 0.95f);
            controlInputs.throttle = Mathf.Clamp01(_trim + (speed - aircraft.speed) * 0.05f);
            controlInputs.customAxis1 = 1f;
            controlInputs.brake = 0f;
            bool low = aircraft.radarAlt < 500f && far;
            aircraft.autopilot.AutoAim((aircraft.transform.position + aim).ToGlobalPosition(), aimVelocity: true, ignoreCollisions: false, runwayAlign: false, 0.9f, 120f, followTerrain: low, low ? 200f : 0f, Vector3.zero);
        }
    }
}

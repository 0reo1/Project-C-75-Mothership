// Out of each other's way. The game's autopilot looks out for the ground, but not for other aircraft; and Hammerheads are let go close behind
// each other, sent at the same target, and called home together. Some of them met in the air: right after their launch, or on their way to
// the Mercator from the same side.
// So each looks where the others will be in the next seconds. Where two would come too near each other both give way, each to its own side; if
// it says nothing which side that is, one goes over the other, and from ahead each to its right. The same with the Mercator itself.
// And the same with those of the other Motherships on its side: they are often after the same target.
// Close in, on the way to the arms, each has its lane instead (RecoveryPilot.cs). In a fight only what would really meet gives way: there they aim.
using System.Collections.Generic;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Clearance
    {
        /// <summary>How near two of them may come (m), in a fight and else; and to the Mercator.</summary>
        private const float Fight = 32f, Room = 48f, Berth = 85f;
        // how fast away from the other one it goes at least, whatever it was going to do (m/s); how much of its own way it gives up for that at most
        // (m/s); and how soon (m/s a second): a jerk throws it out of the wind
        private const float Strong = 32f, Most = 80f, Gently = 36f;
        /// <summary>The self-test switches it off, to compare.</summary>
        internal static bool On = true, Others = true;
        private const float Turns = 2.5f;                                       // for so long (s) it takes them to go on turning as they do; then straight on
        private const float Quick = 50f;                                        // (m/s) they come at each other fast
        private const float Faster = 0.25f;                                     // so much more room (m) for each m/s they come at each other: it is less sure then where they will be
        private const float Firmly = 6f;                                        // from so much on (m/s) it steers for that alone
        private const float Late = 0.6f;                                        // so much of what it still flies wrongly is added to what it is to fly: its autopilot turns the slower the less it has to
        /// <summary>For so long (s) after it let go a Wasp its Hive doesn't fly steeper down than it does: the Wasp only falls, and it would come up beside it, or through it.</summary>
        internal const float Below = 2f;
        /// <summary>The self-test switches it off, to compare.</summary>
        internal static bool Waits = true;
        /// <summary>It gives way to somebody, or bends down by itself faster than what it lets go would fall away from it.</summary>
        internal bool Hurries => _soon;
        internal bool Sinks => Waits && (_soon || _push.sqrMagnitude > Firmly * Firmly || _bend.y < -3f);
        private float _look;
        private bool _soon;                                                     // it is about to happen: no time to do it gently
        private Vector3 _way, _push;
        /// <summary>What it does for that just now (m/s; the self-test writes it down).</summary>
        internal Vector3 Now => _push;
        /// <summary>How its way bends just now (m/s²), and what it flew like a moment ago.</summary>
        private Vector3 _bend, _was;
        private bool _known;

        /// <summary>With every step of the physics, whoever steers it.</summary>
        internal void Follow(Vector3 v, float dt)
        {
            if (_known) _bend = Vector3.Lerp(_bend, Vector3.ClampMagnitude((v - _was) / dt, 90f), Mathf.Min(6f * dt, 1f));
            (_was, _known) = (v, true);
        }
        private readonly Dictionary<Aircraft, (Vector3 way, float at)> _side = new Dictionary<Aircraft, (Vector3, float)>();      // which way it gives way to whom, for a few seconds

        /// <summary>
        /// Where the autopilot was to fly to, and a bit to the side of that if somebody is in the way. Then it steers by where it flies, not by where
        /// its nose points, and not along the ground: the game's autopilot banks only 17 degrees for less than ten to the side, and along the
        /// ground it doesn't go up or down for anybody. It was told to give way, and for two seconds hardly did.
        /// </summary>
        internal static void Steer(Aircraft craft, ref GlobalPosition to, ref bool aimVelocity, ref bool followTerrain, ref float bankAllowed, ref float altitudeHold, ref Vector3 targetVel)
        {
            if (!On || craft == null || craft.rb == null || !Flight.Find(craft, out var flight, out var drone)) return;
            var at = craft.transform.position;
            var aim = to.ToLocalPosition() - at;
            var wants = aim.normalized * Mathf.Max(craft.speed, 100f);          // how it would fly there
            var push = drone.Clear.Push(craft, flight, drone.Number, Flight.PreyOf(craft) != null, wants);     // (without a target it only circles, as all of them do right after the launch)
            // (away from another one it goes first of all, and out of a missile's way)
            bool below = Waits && Time.timeSinceLevelLoad < drone.Leaves && !drone.Clear._soon && push.sqrMagnitude < Firmly * Firmly && !(craft.GetMissileWarningSystem() is MissileWarning w && w.knownMissiles.Count > 0);
            // (low over the ground it goes on following it, only not any nearer to it)
            if (below && followTerrain && craft.radarAlt < 250f) { altitudeHold = Mathf.Max(altitudeHold, drone.Above); below = false; }
            if (push == Vector3.zero && !below) return;
            var goes = wants + push;
            if (push.sqrMagnitude > Firmly * Firmly)
            {
                (aimVelocity, bankAllowed, targetVel) = (true, Mathf.Max(bankAllowed, 80f), Vector3.zero);
                if (followTerrain && craft.radarAlt < 250f) goes.y = Mathf.Max(goes.y, 0.03f * goes.magnitude);
                followTerrain = false;
            }
            if (below)
            {
                bankAllowed = Mathf.Min(bankAllowed, 30f);                      // (on its side it would come down as well)
                // (told to follow the ground it goes down to the height it is to have over it, wherever it was sent: so not that either)
                bool down = goes.normalized.y < drone.Slope;
                if (down) { goes.y = 0f; goes = goes.normalized + Vector3.up * drone.Slope; }
                if (down || followTerrain) (aimVelocity, followTerrain, targetVel) = (true, false, Vector3.zero);
                else if (push == Vector3.zero) return;
            }
            to = (at + goes.normalized * Mathf.Max(aim.magnitude, 400f)).ToGlobalPosition();
        }

        /// <summary>What to add to its way (m/s): nothing, as long as nobody is in it.</summary>
        private Vector3 Push(Aircraft craft, Flight flight, int number, bool fights, Vector3 wants)
        {
            if (Time.timeSinceLevelLoad >= _look || Time.timeSinceLevelLoad < _look - 1f)
            {
                _look = Time.timeSinceLevelLoad + 0.1f;
                _soon = false;
                var goes = wants;
                float room = fights ? Fight : Room, ahead = fights ? 6f : 9f;
                foreach (var d in flight.Out)
                    if (d.Craft != null && d.Craft != craft && !d.Craft.disabled) goes = Past(goes, craft, d.Craft, From(craft, d.Craft, _bend - d.Clear._bend, room, ahead, number > d.Number));
                if (flight.Mother != null && !flight.Mother.disabled) goes = Past(goes, craft, flight.Mother, From(craft, flight.Mother, _bend, Berth, 9f, craft.transform.position.y > flight.Mother.transform.position.y));
                // (their numbers say nothing between two flights: there the one that came into the world later goes over)
                if (Others)
                    foreach (var f in Flight.Flights)
                    {
                        if (f == null || f == flight || f.Mother == null || f.Mother.NetworkHQ != craft.NetworkHQ) continue;
                        foreach (var d in f.Out)
                            if (d.Craft != null && !d.Craft.disabled) goes = Past(goes, craft, d.Craft, From(craft, d.Craft, _bend - d.Clear._bend, room, ahead, craft.persistentID.Id > d.Craft.persistentID.Id));
                        if (!f.Mother.disabled) goes = Past(goes, craft, f.Mother, From(craft, f.Mother, _bend, Berth, 9f, craft.transform.position.y > f.Mother.transform.position.y));
                    }
                _way = Vector3.ClampMagnitude(goes - wants, Most);
            }
            return _push = Vector3.MoveTowards(_push, _way, Gently * (_soon ? 2.5f : 1f) * Time.fixedDeltaTime);
        }

        /// <summary>
        /// So that it gets away from that one, at least so fast. (Only added to its way it would be lost in it: one that dives at its target went on
        /// diving, into the one below it.)
        /// </summary>
        private static Vector3 Past(Vector3 goes, Aircraft craft, Aircraft other, Vector3 away)
        {
            float fast = away.magnitude;
            if (fast < 0.1f) return goes;
            var way = away / fast; var its = other.rb.linearVelocity;
            float will = Vector3.Dot(goes - its, way), does = Vector3.Dot(craft.rb.linearVelocity - its, way);
            return goes + way * (Mathf.Max(fast - will, 0f) + Late * Mathf.Clamp(fast - does, 0f, Most));
        }

        /// <summary>Which way from that one, and how fast (m/s); nothing if they won't come near each other.</summary>
        private Vector3 From(Aircraft craft, Aircraft other, Vector3 bend, float room, float ahead, bool over)
        {
            if (other.rb == null) return Vector3.zero;
            Vector3 rel = craft.transform.position - other.transform.position;
            if (rel.sqrMagnitude > 2500f * 2500f) return Vector3.zero;
            Vector3 v = craft.rb.linearVelocity, closing = v - other.rb.linearVelocity;
            // where it is, seen from the other one, when they are nearest
            float t = 0f, miss = rel.sqrMagnitude; Vector3 least = rel;
            for (float s = 0.25f; s <= ahead; s += 0.25f)
            {
                float k = Mathf.Min(s, Turns); var then = rel + closing * s + bend * (k * (s - 0.5f * k)); float m = then.sqrMagnitude;
                if (m < miss) (t, miss, least) = (s, m, then);
            }
            // (and between those steps: in a quarter of a second two that come at each other are fifty metres further, and which side is which would be lost in that)
            var pass = closing + bend * Mathf.Min(t, Turns);
            if (pass.sqrMagnitude > 1f)
            {
                float more = Mathf.Clamp(-Vector3.Dot(least, pass) / pass.sqrMagnitude, t > 0f ? -0.25f : 0f, 0.25f);
                (t, least) = (t + more, least + pass * more);
            }
            miss = least.magnitude;
            room += Faster * Mathf.Min(closing.magnitude, 120f);
            if (miss > room) return Vector3.zero;
            _soon |= t < 2.5f && miss < room * 0.6f;
            Vector3 right = Vector3.Cross(Vector3.up, v).normalized, way;
            // fast at each other: one over, the other under, whoever is there already; that is quicker than any turn
            if (closing.magnitude > Quick) way = (Vector3.up * (Mathf.Abs(least.y) > 2f ? Mathf.Sign(least.y) : over ? 1f : -1f) + Vector3.ClampMagnitude(new Vector3(least.x, 0f, least.z) / room, 0.4f)).normalized;
            else if (miss > 6f) way = least / miss;
            else way = (Vector3.up * (over ? 1f : -1f) + right * (over || Vector3.Dot(v, other.rb.linearVelocity) < 0f ? 1f : -1f)).normalized;
            if (way.y < 0f && craft.radarAlt < 250f)                            // (not down, where there is little room)
            {
                way.y = 0f;
                way = way.sqrMagnitude > 0.04f ? way.normalized : right * (over ? 1f : -1f);
            }
            // (not to and fro: the side it has chosen it keeps to until they are past each other; then it is simply away from there)
            float now = Time.timeSinceLevelLoad;
            if (t > 0.3f && _side.TryGetValue(other, out var had) && now - had.at < 3f && now >= had.at && Vector3.Dot(had.way, way) < 0.2f) way = had.way;
            _side[other] = (way, now);
            if (_side.Count > 48) _side.Clear();
            return way * (Strong * Mathf.Clamp01(1.25f * (1f - miss / room) + 0.1f) * Mathf.Clamp01(1.35f - t / ahead));
        }
    }
}

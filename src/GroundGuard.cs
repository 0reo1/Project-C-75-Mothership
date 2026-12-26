// Keeps Hammerheads out of the ground. The game's pilot looks along its path five seconds ahead and steers off by degrees; diving
// at a target among hills, that can be too late. Ten times a second this works out where a drone would come out if it levelled its
// wings and pulled up now, and looks at the ground under that path. Is there not enough room, it has to do just that, until there is.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class GroundGuard
    {
        private sealed class Watch { public float Next, Since; public bool Up; }
        private static readonly Dictionary<Aircraft, Watch> Watched = new Dictionary<Aircraft, Watch>();
        /// <summary>How often it has stepped in (the self-test counts).</summary>
        internal static int Saves;
        /// <summary>The self-test leaves some without it, to compare.</summary>
        internal static readonly HashSet<Aircraft> Without = new HashSet<Aircraft>();
        internal static bool Busy(Aircraft craft) => Watched.TryGetValue(craft, out var w) && w.Up;
        private const float Room = 22f, Pull = 8f, Wide = 9f;                              // metres it must keep; g it can count on at speed

        internal static bool Up(Aircraft craft, out GlobalPosition to)
        {
            to = default;
            if (!Plugin.Guard.Value || craft == null || Without.Contains(craft) || craft.rb == null || !Flight.Find(craft, out _, out _) || (craft.pilots[0]?.currentState is AIPilotLandingState && craft.gearState != LandingGear.GearState.LockedRetracted)) return false;      // (with its wheels out it is to go down)
            if (!Watched.TryGetValue(craft, out var w))
            {
                foreach (var k in Watched.Keys.Where(k => k == null || k.disabled).ToList()) Watched.Remove(k);
                Watched[craft] = w = new Watch();
            }
            float now = Time.timeSinceLevelLoad;
            if (now >= w.Next || now < w.Next - 1f)
            {
                w.Next = now + 0.1f;
                bool close = TooClose(craft, w.Up ? 1.8f : 1f);
                if (close && !w.Up) { Saves++; w.Since = now; }
                w.Up = close || (w.Up && now - w.Since < 0.6f);
            }
            if (!w.Up) return false;
            var v = craft.rb.linearVelocity;
            var flat = new Vector3(v.x, 0f, v.z);
            if (flat.sqrMagnitude < 25f) flat = new Vector3(craft.transform.forward.x, 0f, craft.transform.forward.z);
            to = (craft.transform.position + (flat.normalized + Vector3.up * 1.3f) * 1000f).ToGlobalPosition();
            return true;
        }

        private static bool TooClose(Aircraft craft, float more)
        {
            var v = craft.rb.linearVelocity;
            float speed = v.magnitude;
            if (speed < 40f || craft.radarAlt < 0.5f || craft.radarAlt > 200f + speed * 12f) return false;
            var flat = new Vector3(v.x, 0f, v.z);
            var ahead = flat.sqrMagnitude > 1f ? flat.normalized : craft.transform.forward;
            float path = Mathf.Asin(Mathf.Clamp(v.y / speed, -1f, 1f));
            float turn = (Mathf.Clamp(Pull * speed * speed / (170f * 170f), 1.6f, Pull) - 0.9f) * 9.81f / speed;         // radians a second
            float wait = 0.4f + Vector3.Angle(craft.transform.up, Vector3.ProjectOnPlane(Vector3.up, v / speed)) / 200f; // to see it, and to level the wings
            var at = craft.transform.position;
            float room = Room * more, end = wait + Mathf.Max(0.5f - path, 0f) / turn + 2.5f * more;
            const float dt = 0.2f;
            for (float t = 0f; t < end; t += dt)
            {
                if (t > wait) path = Mathf.Min(path + turn * dt, 0.6f);
                var step = (ahead * Mathf.Cos(path) + Vector3.up * Mathf.Sin(path)) * (speed * dt);
                // (a mast or a radar on a hill is narrower than one step)
                if (Physics.SphereCast(at, Wide, step, out _, step.magnitude, (int)PhysicsLayers.StaticsMask)) return true;
                at += step;
                if (Physics.Raycast(at + Vector3.up * 1500f, Vector3.down, out var hit, 1500f + room, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask) || at.y - Datum.LocalSeaY < room) return true;
            }
            return false;
        }
    }
}

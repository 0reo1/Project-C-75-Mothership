// The missiles on their way to a Mercator, or to one of its drones, while it has Guardians out: how long each has left, for their
// lasers to choose by (GuardLaser.cs), and kept known to its side, so that the turrets may aim at them. Tells its pilot of those
// shot down. On the host, where the turrets choose.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Shield
    {
        private sealed class Threat { public string Name = ""; public Unit For = null!; public Drone? By; public float Left, Told = -9f, Burnt = -9f; }
        private const float Notice = 14000f;                                    // how far off a missile is noticed

        private readonly Flight _flight;
        private readonly Dictionary<Missile, Threat> _threats = new Dictionary<Missile, Threat>();
        private float _next;
        /// <summary>Missiles shot down on their way (the self-test counts).</summary>
        internal int Stopped { get; private set; }

        internal Shield(Flight flight) { _flight = flight; }

        /// <summary>Seconds until that missile is there; null: it isn't after us.</summary>
        internal float? Left(Missile m) => _threats.TryGetValue(m, out var t) ? t.Left : (float?)null;

        /// <summary>A missile on its way to that aircraft, near enough to do something about it.</summary>
        internal static bool Inbound(Aircraft mother) => UnitRegistry.allUnits.Any(u => u is Missile m && !m.disabled && m.NetworkHQ != null && m.NetworkHQ != mother.NetworkHQ && m.targetID.Equals(mother.persistentID) && Vector3.Distance(m.transform.position, mother.transform.position) < Notice * 1.6f);

        internal void Tick()
        {
            float now = Time.timeSinceLevelLoad;
            if (now < _next && now > _next - 1f) return;
            _next = now + 0.1f;
            var mother = _flight.Mother;
            var guards = _flight.Out.Where(d => d.Lasers.Length > 0).ToList();
            foreach (var m in _threats.Keys.ToList())
            {
                var t = _threats[m];
                if (m != null && !m.disabled && t.For != null && !t.For.disabled && m.targetID.Equals(t.For.persistentID)) continue;
                _threats.Remove(m!);
                if (ReferenceEquals(m, null) || (m != null && !m.disabled) || now - t.Burnt > 0.5f || t.By == null) continue;
                Stopped++;
                _flight.Report($"Hammerhead {t.By.Number}: {t.Name} shot down");
            }
            if (guards.Count == 0 || mother.NetworkHQ == null) return;
            foreach (var u in UnitRegistry.allUnits)
            {
                if (!(u is Missile m) || m.disabled || m.NetworkHQ == null || m.NetworkHQ == mother.NetworkHQ || m.targetID.NotValid) continue;
                Unit? aim = m.targetID.Equals(mother.persistentID) ? mother : _flight.Out.FirstOrDefault(d => d.Craft != null && m.targetID.Equals(d.Craft.persistentID))?.Craft;
                float far = aim == null ? 0f : Vector3.Distance(m.transform.position, aim.transform.position);
                if (aim == null || far > Notice) continue;
                if (!_threats.TryGetValue(m, out var t)) _threats[m] = t = new Threat { Name = Hammerheads.Called(m) };
                t.For = aim;
                float closing = Vector3.Dot(m.rb.linearVelocity - aim.rb.linearVelocity, (aim.transform.position - m.transform.position).normalized);
                t.Left = far / Mathf.Max(closing, 60f);
                if (now - t.Told > 1f) { t.Told = now; mother.NetworkHQ.RpcUpdateTrackingInfo(m.persistentID); }
                foreach (var g in guards) foreach (var l in g.Lasers) if (l != null && l.Firing && l.Laser.GetTarget() == m) (t.By, t.Burnt) = (g, now);
            }
        }
    }
}

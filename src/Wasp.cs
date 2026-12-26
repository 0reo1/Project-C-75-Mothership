// The Wasps: twelve small jets out of a Hive's bays, for one flight each. Six have a tip that goes through armour, six one that bursts. They fly with the
// game's own seeker for cruise missiles: low, round the hills, apart from each other. What is ours is where it is to go:
//   * each has a target of its own. It takes the one that needs it most: that its tip can hurt, near, and that not enough others are after yet;
//   * is its target gone before it is there, it takes another one;
//   * with none known it searches: it circles over the place it was sent to, and sees what is there with the Eyeball's eyes. What one sees they all know,
//     and the rest of its side;
//   * told by their pilot to attack what he selected, they go for that and for nothing else.
// With its fuel gone it comes down, without a bang if it hasn't found anything. On the host; the others are told by the game where they are.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Wasp : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<OpticalSeekerCruiseMissile, GlobalPosition> Known = AccessTools.FieldRefAccess<OpticalSeekerCruiseMissile, GlobalPosition>("knownPos"), Way = AccessTools.FieldRefAccess<OpticalSeekerCruiseMissile, GlobalPosition>("aimPos");
        private static readonly AccessTools.FieldRef<OpticalSeekerCruiseMissile, bool> Diving = AccessTools.FieldRefAccess<OpticalSeekerCruiseMissile, bool>("terminalMode");
        private static readonly AccessTools.FieldRef<OpticalSeekerCruiseMissile, float> Height = AccessTools.FieldRefAccess<OpticalSeekerCruiseMissile, float>("altitudeTarget");
        private static readonly AccessTools.FieldRef<OpticalSeekerCruiseMissile, FactionHQ> Whose = AccessTools.FieldRefAccess<OpticalSeekerCruiseMissile, FactionHQ>("targetHQAtLaunch");
        private static readonly AccessTools.FieldRef<MissileSeeker, Unit> Target = AccessTools.FieldRefAccess<MissileSeeker, Unit>("targetUnit");
        private static readonly AccessTools.FieldRef<Missile, Missile.Warhead> Head = AccessTools.FieldRefAccess<Missile, Missile.Warhead>("warhead");

        private const float Low = 25f, Up = 110f;                               // m over the ground: on its way, and to look about
        private const float Around = 9000f;                                     // from the first target; from a place it was sent to it is Flight.AreaSize
        internal const float Range = 17000f;                                    // from which a Hive lets them go
        /// <summary>All that fly, here on the host.</summary>
        internal static readonly HashSet<Wasp> Flying = new HashSet<Wasp>();

        private Missile _missile = null!;
        private OpticalSeekerCruiseMissile _seeker = null!;
        private bool _painted, _ready;
        private float _next, _rest, _phase, _ring;
        private Unit? _at;
        private List<Unit>? _only;                                              // what its pilot selected; null: it chooses for itself
        private GlobalPosition _centre;
        private float _reach;
        internal Aircraft? From { get; private set; }
        internal bool Searches => _ready && _at == null;
        internal Unit? At => _at;
        /// <summary>Sent at what its pilot selected.</summary>
        internal bool Told => _only != null;
        /// <summary>For the tests: how often one took another target in flight.</summary>
        internal static int Turned;

        // ---------- what is worth one ----------

        internal static bool Is(WeaponInfo? w) => w != null && (w == Missiles.Piercing || w == Missiles.Bursting);

        /// <summary>How well a tip does against that, 0: not at all.</summary>
        internal static float Fit(WeaponInfo tip, Unit u)
        {
            if (u == null || u.definition == null || tip.armorTierEffectiveness < u.definition.armorTier || u.radarAlt > tip.targetRequirements.maxAltitude || u.speed > tip.targetRequirements.maxSpeed || u.definition.GetOpportunity(tip.effectiveness) <= 0.05f) return 0f;
            float tier = u.definition.armorTier;
            return tip == Missiles.Piercing ? Mathf.Lerp(0.45f, 1f, (tier - 1f) / 2f) : Mathf.Lerp(1f, 0.55f, (tier - 1f) / 2f);
        }

        /// <summary>How many of them it takes, by what the game reckons with.</summary>
        internal static float Needs(WeaponInfo tip, Unit u) => Mathf.Max(1f, Mathf.Ceil(tip.CalcAttacksNeeded(u) - 0.2f));

        /// <summary>What they choose for themselves: vehicles, guns and boats; not houses, and nothing it would take a dozen for.</summary>
        internal static bool Prey(Unit u) => u != null && !u.disabled && u.definition != null && (u is GroundVehicle || (u is Ship && u.definition.damageTolerance <= 6f) || (u is Building && u.definition.roleIdentity.antiAir + u.definition.roleIdentity.antiSurface > 0.05f));

        /// <summary>How many are on their way to that.</summary>
        internal static int On(Unit u) => Flying.Count(w => w != null && w._at == u);
        internal static int Out(Aircraft hive) => Flying.Count(w => w != null && ReferenceEquals(w.From, hive));

        /// <summary>The best target for that tip from there: near, dangerous first, and not spoken for.</summary>
        internal static Unit? Choose(FactionHQ hq, WeaponInfo tip, GlobalPosition from, IEnumerable<Unit> among, float more, Wasp? by = null)
        {
            Unit? best = null; float most = 0f;
            foreach (var u in among)
            {
                float fit = Fit(tip, u);
                if (fit <= 0f || !hq.TryGetKnownPosition(u, out var at)) continue;
                int on = On(u) - (by != null && by._at == u ? 1 : 0);
                if (on >= Needs(tip, u) * more) continue;
                float score = fit * (1f + u.definition.roleIdentity.antiAir) / (1500f + FastMath.Distance(at, from)) / (1f + on);
                if (score > most) (best, most) = (u, score);
            }
            return best;
        }

        // ---------- its flight ----------

        private void Awake() { _missile = GetComponent<Missile>(); _seeker = GetComponent<OpticalSeekerCruiseMissile>(); }
        private void OnDestroy() => Flying.Remove(this);

        private void FixedUpdate()
        {
            if (!_painted && _missile.owner is Aircraft of) { _painted = true; DronePaint.Dress(gameObject, of); }
            if (_missile.disabled) { Flying.Remove(this); return; }
            if (!Deck.Server || !_missile.LocalSim || _missile.timeSinceSpawn < 0.15f) return;
            if (!_ready) Begin();
            float now = Time.timeSinceLevelLoad;
            if (now < _next && now > _next - 1f) return;
            _next = now + 0.25f;
            Think(now);
        }

        private void Begin()
        {
            _ready = true;
            Flying.RemoveWhere(w => w == null);
            Flying.Add(this);
            From = _missile.owner as Aircraft;
            _phase = Random.value * 360f; _ring = Random.Range(1200f, 3800f);
            _at = Target(_seeker);
            var here = _missile.GlobalPosition();
            _centre = _at != null && _missile.NetworkHQ.TryGetKnownPosition(_at, out var known) ? known : here + transform.forward * 6000f;
            _reach = Around;
            if (!Flight.Find(From, out _, out var drone)) return;
            if (drone.For != null) _only = drone.For.ToList();
            else if (drone.Area || drone.Standing == Order.Hold) (_centre, _reach) = (drone.Point, Flight.AreaSize);
        }

        private void Think(float now)
        {
            var hq = _missile.NetworkHQ;
            if (hq == null) return;
            var here = _missile.GlobalPosition();
            // past it, or it is gone
            bool missed = _at != null && Diving(_seeker) && _missile.targetID.NotValid;
            if (missed) _rest = now + 6f;
            if (_at == null || _at.disabled || missed)
            {
                bool had = _at is object;
                _at = null;
                var next = now < _rest ? null : Next(hq, here);
                if (next != null) { Go(next, hq); if (had) Turned++; return; }
                Search(here, now);
            }
        }

        private Unit? Next(FactionHQ hq, GlobalPosition here)
        {
            var tip = _missile.GetWeaponInfo();
            if (_only != null) { _only.RemoveAll(u => u == null || u.disabled); return Choose(hq, tip, here, _only, 99f, this); }
            var known = new List<Unit>();
            foreach (var item in hq.trackingDatabase)
                if (item.Value.TryGetUnit(out var u) && u != null && !u.disabled && u.NetworkHQ != null && u.NetworkHQ != hq && Prey(u) && hq.IsTargetPositionAccurate(u, 300f) && FastMath.InRange(new GlobalPosition(u.GlobalPosition().x, _centre.y, u.GlobalPosition().z), _centre, _reach)) known.Add(u);
            // with little fuel left it doesn't wait for something of its own any more
            return Choose(hq, tip, here, known, _missile.timeSinceSpawn > Missiles.WaspTime - 35f ? 99f : 1f, this);
        }

        private void Go(Unit to, FactionHQ hq)
        {
            _at = to;
            _missile.SetTarget(to);
            Target(_seeker) = to;
            Whose(_seeker) = to.NetworkHQ;
            Diving(_seeker) = false;
            Height(_seeker) = Low;
            if (hq.TryGetKnownPosition(to, out var at)) (Known(_seeker), Way(_seeker)) = (at, at);
        }

        /// <summary>Round and round over the place, each on a ring of its own, a little higher, to see something.</summary>
        private void Search(GlobalPosition here, float now)
        {
            if (Target(_seeker) is object) { _missile.SetTarget(null); Target(_seeker) = null!; Diving(_seeker) = false; Head(_missile).Armed = false; Height(_seeker) = Up; }
            var from = new Vector3(here.x - _centre.x, 0f, here.z - _centre.z);
            var on = from.magnitude > 50f ? from.normalized : Quaternion.Euler(0f, _phase, 0f) * Vector3.forward;
            var to = _centre + Quaternion.Euler(0f, from.magnitude > _ring * 1.6f ? 60f : 1500f / _ring * Mathf.Rad2Deg, 0f) * on * _ring;
            Way(_seeker) = new GlobalPosition(to.x, _centre.y, to.z);
            Known(_seeker) = new GlobalPosition(_centre.x + 90000f, 0f, _centre.z);       // (nowhere: near that it would dive)
        }

        /// <summary>The game's own look at itself, once a second: without a target it would give up. This one only when its fuel is gone.</summary>
        internal void Check()
        {
            _missile.UpdateRadarAlt();
            if (_missile.timeSinceSpawn > 12f && _missile.speed < 75f) { _missile.Detonate(_missile.rb.linearVelocity, hitArmor: false, hitTerrain: false); return; }
            if (!_missile.IsTangible() && _missile.timeSinceSpawn > 1.5f) _missile.SetTangible(tangible: true);
        }
    }

    [HarmonyPatch(typeof(OpticalSeekerCruiseMissile), "SlowChecks")]
    internal static class WaspCheckPatch
    {
        private static bool Prefix(OpticalSeekerCruiseMissile __instance, Missile ___missile)
        {
            if (!__instance.TryGetComponent<Wasp>(out var wasp)) return true;
            if (___missile != null && !___missile.disabled) wasp.Check();
            return false;
        }
    }

    /// <summary>Its target vanished in the middle of its dive: it goes on, and takes another one a moment later.</summary>
    [HarmonyPatch(typeof(OpticalSeekerCruiseMissile), nameof(OpticalSeekerCruiseMissile.TerminalMode))]
    internal static class WaspDivePatch
    {
        private static bool Prefix(OpticalSeekerCruiseMissile __instance, Unit ___targetUnit) => ___targetUnit != null || !__instance.TryGetComponent<Wasp>(out _);
    }
}

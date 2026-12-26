// The Guardian's two lasers against missiles. The C-75 has a laser in the game, a ball in a yoke for its nose: here are two of
// that turret, a fifth as big and with a far weaker beam, hidden in the Hammerhead. Out in the air one comes out under its nose and
// one out of its back, so that between them they see all round; they go in again before the clamp takes the drone, and with the
// wheels down.
// The turret is the game's, as are aiming, beam, damage, power and what the other players see of it. Ours is only what it shoots
// at: of the missiles coming for the Mercator and its drones (Shield.cs) the one that arrives first, if nothing of ours is in the
// way. The beam feeds on the drone's battery: enough for some missiles one after the other, then it has to charge again.
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class GuardLaser
    {
        internal const string Key = "Msp_UCAV1_Laser";
        internal const float Range = 7500f;
        private const float Size = 0.2f, BeamWide = 0.16f, Bright = 30f;                  // (the game dims its beams near the camera: one this thin would begin somewhere in the air)
        private const float Draw = 100f, LeastCharge = 40f, Burn = 20f, Tick = 0.2f;        // power a second, below which charge it fades, fire damage, seconds between
        internal const float Battery = 75f, Generator = 0.0015f;                            // more charge aboard, and more a second for each engine revolution; for each of the two
        /// <summary>What is left of the beam at that distance (m, in air as thick as at sea level): a missile minds less than half of it not at all.</summary>
        private static AnimationCurve Fade => new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(4000f, 0.92f), new Keyframe(8500f, 0.45f), new Keyframe(12000f, 0f));
        /// <summary>One for each turret: so the game takes them for two weapons, each with a target of its own.</summary>
        internal static WeaponInfo Lower = null!, Upper = null!;

        internal static WeaponMount Make(Transform shelf)
        {
            WeaponMount Get(string key) => Encyclopedia.WeaponLookup.TryGetValue(key, out var m) && m != null && m.prefab != null ? m : throw new InvalidOperationException($"the game has no {key}");
            var stock = Get("laser_CargoJet1");
            var weak = Get("laser_EW1");                                                    // the Medusa's: its kind of beam
            Lower = Info(weak.info, "lower"); Upper = Info(weak.info, "upper");
            var prefab = UnityEngine.Object.Instantiate(stock.prefab, shelf);
            prefab.name = Key;
            foreach (var c in prefab.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var c in prefab.GetComponentsInChildren<ColorableMount>(true)) UnityEngine.Object.DestroyImmediate(c);
            UnityEngine.Object.DestroyImmediate(prefab.GetComponent<MeshRenderer>());       // the Mercator's own nose ring
            UnityEngine.Object.DestroyImmediate(prefab.GetComponent<MeshFilter>());
            var turret = prefab.GetComponentInChildren<Turret>(true);
            var laser = prefab.GetComponentInChildren<Laser>(true);
            var beam = ((Renderer)AccessTools.Field(typeof(Laser), "beamRenderer").GetValue(laser)).transform;
            Material? dark = null;
            // only the models are smaller: the game stretches the beam along a transform that must have its full size
            foreach (var f in new[] { turret.GetComponent<MeshFilter>(), laser.GetComponent<MeshFilter>() })
            {
                var model = new GameObject(f.name + " model") { layer = PhysicsLayers.CockpitAndExternal };
                model.transform.SetParent(f.transform, false);
                model.transform.localScale = Vector3.one * Size;
                model.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                var r = f.GetComponent<MeshRenderer>();
                model.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials.Select(m => m != null && m.HasProperty("_Livery") ? dark ??= Dark(m) : m).ToArray();
                UnityEngine.Object.DestroyImmediate(r); UnityEngine.Object.DestroyImmediate(f);
            }
            turret.transform.localPosition *= Size;
            foreach (Transform t in turret.transform) if (t == laser.transform) t.localPosition *= Size;
            foreach (Transform t in laser.transform) if (!t.name.EndsWith(" model")) { t.localPosition *= Size; if (t != beam && t.GetComponent<ParticleSystem>() != null) t.localScale *= 0.35f; }
            beam.localScale = new Vector3(BeamWide, BeamWide, 1f);

            void On(object o, string field, object value) => (AccessTools.Field(o.GetType(), field) ?? throw new MissingFieldException(o.GetType().Name, field)).SetValue(o, value);
            foreach (var (field, value) in new (string, object)[] { ("power", Draw), ("minCharge", LeastCharge), ("fireDamage", Burn), ("damageTickRate", Tick), ("nearClip", 0.5f), ("volume", 0.7f) }) On(laser, field, value);
            On(laser, "damageAtRange", Fade);
            var red = (Color)AccessTools.Field(typeof(Laser), "color").GetValue(weak.prefab.GetComponentInChildren<Laser>(true));
            On(laser, "color", new Color(red.r * Bright, red.g * Bright, red.b * Bright, red.a));
            foreach (var (field, value) in new (string, object)[] { ("traverseRate", 260f), ("elevationRate", 200f), ("minElevation", -105f), ("maxElevation", 105f), ("lockTime", 0.1f), ("targetAssessmentInterval", 0.3f) }) On(turret, field, value);
            foreach (var cone in (FiringCone[])AccessTools.Field(typeof(Turret), "firingCones").GetValue(turret)) On(cone, "coneAngle", 100f);
            laser.info = Lower;
            prefab.AddComponent<LaserBall>();

            var mount = UnityEngine.Object.Instantiate(stock);
            (mount.name, mount.jsonKey, mount.mountName, mount.prefab, mount.info, mount.dontAutomaticallyAddToEncyclopedia) = (Key, Key, "Defense Laser", prefab, Lower, true);
            (mount.emptyMass, mount.mass, mount.drag, mount.emptyDrag, mount.emptyCost) = (90f, 90f, 0f, 0f, 1f);
            Plugin.Register(mount);
            return mount;
        }

        /// <summary>The Mercator's skin, painted as dark as the Hammerhead.</summary>
        private static Material Dark(Material from)
        {
            var paint = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "Guardian laser paint", hideFlags = HideFlags.HideAndDontSave };
            paint.SetPixels32(Enumerable.Repeat(new Color32(50, 51, 54, 255), 16).ToArray());
            paint.Apply();
            var m = new Material(from) { name = "Guardian laser", hideFlags = HideFlags.HideAndDontSave };
            m.SetTexture("_Livery", paint); m.SetTexture("_Basecolor", paint);
            return m;
        }

        private static WeaponInfo Info(WeaponInfo from, string which)
        {
            var info = UnityEngine.Object.Instantiate(from);
            (info.name, info.weaponName, info.shortName, info.description, info.hideFlags) = ($"{Key}_{which}", "Defense Laser", "LASER", "Small automatic laser that shoots down missiles.", HideFlags.DontUnloadUnusedAsset);
            info.effectiveness = new RoleIdentity { antiMissile = 1f };
            var need = info.targetRequirements;
            (need.maxRange, need.minAlignment) = (Range, 180f);
            info.targetRequirements = need;
            return info;
        }

        internal static bool Is(WeaponInfo? info) => info != null && (info == Lower || info == Upper);
    }

    /// <summary>One of the two: where it sits, whether it is out, and what it may shoot at.</summary>
    internal sealed class LaserBall : MonoBehaviour
    {
        // on the skin, in the drone's frame, and which way is out: the skin's own slope there. Under the nose, ahead of its wheel; and on the
        // back over the intake, high enough to see past the fins. From there on out they clear the drone all round
        private static readonly Vector3 LowerAt = new Vector3(0f, -0.4525f, 3.15f), LowerOut = new Vector3(0f, -0.989f, 0.148f), UpperAt = new Vector3(0f, 0.537f, 0.95f), UpperOut = new Vector3(0f, 0.9988f, 0.05f);
        // how deep its pivot is under the skin when it is out, how deep when it is in. (The foot begins 2 cm out from the pivot, and the skin is not
        // quite flat: with less than 2.6 cm there is a gap somewhere round it, with less than 6 cm the foot's bevel shows. But under the upper one is the
        // roof of the intake: with more than 4.5 cm its foot comes through that)
        private const float LowerSunk = 0.06f, UpperSunk = 0.045f, Stowed = 0.41f, Seconds = 1.1f, After = 2.2f;
        private static readonly int All = ~(int)PhysicsLayers.ExclusionZonesMask;
        /// <summary>Every one there is, by its turret: the game asks about each of its own turrets too, often.</summary>
        internal static readonly Dictionary<Turret, LaserBall> Of = new Dictionary<Turret, LaserBall>();

        internal Aircraft Craft = null!;
        internal Laser Laser = null!;
        internal bool Top;
        /// <summary>0 inside the nose .. 1 out.</summary>
        internal float Out { get; private set; }
        internal bool Ready => Out >= 1f && !Hold;
        /// <summary>Told to wait (for a picture).</summary>
        internal bool Hold;
        internal Unit? Last;
        internal Vector3 Lens => Laser.transform.position;
        /// <summary>The beam is on (the self-test and the list look).</summary>
        internal bool Firing => _beam != null && _beam.enabled;
        private Renderer _beam = null!;
        private Transform _pivot = null!;
        private GrabPoint? _grab;
        private UnitPart? _nose;
        private float _since, _look;
        private bool _seen = true;

        private void Awake()
        {
            Laser = GetComponentInChildren<Laser>(true);
            _beam = (Renderer)AccessTools.Field(typeof(Laser), "beamRenderer").GetValue(Laser);
            var turret = GetComponentInChildren<Turret>(true);
            _pivot = turret.transform.parent;
            Craft = GetComponentInParent<Aircraft>();
            if (Craft == null) { enabled = false; return; }                     // the prefab itself
            foreach (var gone in Of.Keys.Where(k => k == null).ToList()) Of.Remove(gone);
            Of[turret] = this;
            _since = Time.timeSinceLevelLoad;
            Top = Craft.transform.InverseTransformPoint(transform.position).x > 0f;
            // the right one is the upper: before the game asks which weapon it is
            if (Top)
            {
                Laser.info = GuardLaser.Upper;
                foreach (var s in turret.GetWeaponStations()) s.WeaponInfo = GuardLaser.Upper;
            }
            else _nose = Craft.partLookup.FirstOrDefault(p => p != null && p.name == "nose");
            var root = Craft.transform;
            _pivot.rotation = root.rotation * Quaternion.LookRotation(Top ? UpperOut : LowerOut, Vector3.forward);
            Pose();
            if (Craft.GetPowerSupply() is PowerSupply supply && supply != null) { supply.ModifyCapacitance(GuardLaser.Battery); supply.ModifyChargeRate(GuardLaser.Generator); supply.enabled = true; }
        }

        private void Pose()
        {
            Vector3 at = Top ? UpperAt : LowerAt, way = Top ? UpperOut : LowerOut;
            // from the skin inwards by as much as it isn't out yet
            _pivot.position = Craft.transform.TransformPoint(at - way * Mathf.Lerp(Stowed, Top ? UpperSunk : LowerSunk, Mathf.SmoothStep(0f, 1f, Out)));
            if (_seen == Out > 0f) return;
            _seen = Out > 0f;
            foreach (var r in _pivot.GetComponentsInChildren<MeshRenderer>(true)) if (r != _beam) r.enabled = _seen;
        }

        private void Update()
        {
            if (Craft == null) return;
            // the lower one hangs from the bay: with the nose shot off, it would be left in the air
            if (_nose is object && (_nose == null || _nose.IsDetached())) { if (Out > 0f) { Out = 0f; Pose(); } return; }
            if (Craft.disabled) return;
            if (_grab == null && Time.time > _look) { _look = Time.time + 0.5f; _grab = Craft.GetComponentInChildren<GrabPoint>(true); }
            bool out_ = Time.timeSinceLevelLoad - _since > After && Craft.gearState == LandingGear.GearState.LockedRetracted && (_grab == null || _grab.Up <= 0f);
            float to = out_ ? 1f : 0f;
            if (Out == to) return;
            Out = Mathf.MoveTowards(Out, to, Time.deltaTime / Seconds);
            Pose();
        }

        /// <summary>Nothing of ours, and no hill, between it and that.</summary>
        internal bool Clear(Vector3 at, Unit? target)
        {
            var way = at - Lens;
            if (!Physics.Linecast(Lens + way.normalized * 0.25f, at, out var hit, All)) return true;
            var u = hit.collider.GetComponentInParent<IDamageable>()?.GetUnit();
            return u != null && (u == target || u is Missile && u.NetworkHQ != Craft.NetworkHQ);
        }

        /// <summary>How much that missile matters to it: the sooner it arrives the more; nothing if it can't reach it.</summary>
        internal float Worth(Missile m, TrackingInfo info)
        {
            if (!Ready || m.disabled || m.NetworkHQ == Craft.NetworkHQ) return 0f;
            float far = Vector3.Distance(m.transform.position, Lens);
            if (far > GuardLaser.Range) return 0f;
            float left = Flight.Find(Craft, out var flight, out _) && flight.Shield.Left(m) is float l ? l : m.targetID.Equals(Craft.persistentID) ? far / 400f : -1f;
            if (left < 0f || !Clear(m.transform.position, m)) return 0f;
            return 100f / (1f + left) / (1 + Mathf.Max(0, info.attackers)) * (m == Last ? 1.4f : 1f);
        }
    }

    /// <summary>What our turrets shoot at; all others choose as the game has it.</summary>
    [HarmonyPatch(typeof(Turret), "AssessTargetPriority")]
    internal static class LaserChoicePatch
    {
        private static bool Prefix(Turret __instance, Unit targetCandidate, ref float priorityThreshold, ref Unit ___target, FiringCone[] ___firingCones)
        {
            if (!LaserBall.Of.TryGetValue(__instance, out var ball) || ball == null) return true;
            if (!(targetCandidate is Missile m) || ball.Craft == null || ball.Craft.NetworkHQ == null) return false;
            // the host chooses; for the other players it stays the one the host has told them
            if (!Deck.Server) { if (!m.disabled && ball.Laser.GetTarget() == m) (priorityThreshold, ___target) = (1f, m); return false; }
            var info = ball.Craft.NetworkHQ.GetTrackingData(m.persistentID);
            if (info == null || !FiringConeChecker.VectorWithinFiringCones(___firingCones, m.transform.position - ball.Lens, out _)) return false;
            float worth = ball.Worth(m, info);
            if (worth <= priorityThreshold) return false;
            (priorityThreshold, ___target, ball.Last) = (worth, m, m);
            return false;
        }
    }

    /// <summary>The beam goes out the moment something of ours gets into it.</summary>
    [HarmonyPatch(typeof(Laser), "FixedUpdate")]
    internal static class LaserSafetyPatch
    {
        private static void Prefix(Laser __instance, ref bool ___fireCommanded, Unit ___currentTarget)
        {
            if (!___fireCommanded || !GuardLaser.Is(__instance.info)) return;
            var ball = __instance.GetComponentInParent<LaserBall>();
            if (ball != null && ball.Craft != null && (___currentTarget == null || ___currentTarget.disabled || !ball.Ready || !ball.Clear(___currentTarget.transform.position, ___currentTarget))) ___fireCommanded = false;
        }
    }
}

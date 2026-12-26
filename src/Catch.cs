// A Hammerhead catches itself. In a hard turn below some 180 m/s the game's steering lets its nose go far out of the wind, and now and then all
// the way round. The game's pilots leave an aircraft at once when it flies backwards, and a drone's "pilot" did the same: whole and high up in
// the air it was given up, and fell down. But nobody is in it who could be hurt. So it turns its nose back into the wind first, with all its
// power, and goes on with what it was at. Given up is only what is in pieces, under water, on the ground, or doesn't come round for a while.
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal static class Catch
    {
        /// <summary>The self-test switches it off, to compare.</summary>
        internal static bool On = true;
        /// <summary>How often one had to (the self-test counts).</summary>
        internal static int Caught;
        private const float Lost = 50f, Back = 22f;                             // degrees off its nose: out of control from here, in control again below that
        private const float Patience = 12f, Quick = 1.3f;                       // seconds; how fast it turns for each radian it is off (1/s)

        private static float Off(Aircraft craft, out Vector3 v)
        {
            v = craft.rb.linearVelocity;
            return v.sqrMagnitude > 25f * 25f ? Vector3.Angle(craft.cockpit != null ? craft.cockpit.xform.forward : craft.transform.forward, v) : 0f;
        }

        /// <summary>
        /// Whether it has to come round first; then that is what its stick does. The game's autopilot would roll first and pull then, and swing past it;
        /// this turns the nose into the wind the shortest way, the slower the nearer it is, and stops it rolling. (What the stick asks of the
        /// game's steering is how fast it turns: + is down, right, and to the right.)
        /// </summary>
        internal static bool Falls(Aircraft craft)
        {
            if (!On || craft == null || craft.rb == null || craft.radarAlt < 60f || !Flight.Find(craft, out _, out var drone)) return false;
            float off = Off(craft, out var v);
            if (drone.Tumbles) { if (off < Back) drone.Tumbles = false; }
            else if (off > Lost) { drone.Tumbles = true; drone.TumblesSince = Time.timeSinceLevelLoad; Caught++; }
            if (!drone.Tumbles) return false;
            var wind = Quaternion.Inverse(craft.rb.rotation) * v;
            var stick = craft.GetInputs();
            stick.pitch = Mathf.Clamp(Mathf.Atan2(-wind.y, wind.z) * Quick, -1f, 1f);
            stick.yaw = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(wind.x / wind.magnitude, -1f, 1f)) * Quick, -1f, 1f);
            stick.roll = 0f;
            (stick.throttle, stick.brake) = (1f, 0f);
            craft.FilterInputs();
            return true;
        }

        /// <summary>The self-test leaves some without it, to compare.</summary>
        internal static readonly System.Collections.Generic.HashSet<Aircraft> Steep = new System.Collections.Generic.HashSet<Aircraft>();
        private const float Slow = 150f, Fast = 190f, Low = 400f, High = 900f;  // m/s, m over the ground
        private const float Gentle = 42f, Hard = 100f;                          // degrees of bank
        private const float Little = 11f, Much = 90f;                           // degrees off its path that it may pull its nose for

        /// <summary>
        /// Slow and low it turns wide, until it has its speed back. The game lets it bank 90 degrees at 140 m/s, 200 m over the ground; it only gets
        /// slower in such a turn, then its nose goes round, and there is no room left to come out of that.
        /// </summary>
        internal static void Ease(Aircraft craft, ref GlobalPosition to, ref float bank)
        {
            if (!On || craft == null || craft.rb == null || craft.radarAlt < 2f || craft.radarAlt > High || craft.speed > Fast || Steep.Contains(craft)) return;
            if (craft.pilots.Length > 0 && craft.pilots[0]?.currentState is AIPilotLandingState || !Flight.Find(craft, out _, out _)) return;
            float quick = Mathf.InverseLerp(Slow, Fast, craft.speed), high = Mathf.InverseLerp(Low, High, craft.radarAlt);
            bank = Mathf.Min(bank, Mathf.Lerp(Mathf.Lerp(Gentle, Hard, quick), 180f, high));
            // and it doesn't pull its nose far off its path: that costs the speed, more than the bank does
            var at = craft.transform.position; var aim = to.ToLocalPosition() - at; var v = craft.rb.linearVelocity;
            float far = aim.magnitude, turn = Mathf.Lerp(Mathf.Lerp(Little, Much, quick), 180f, high);
            if (far < 1f || v.sqrMagnitude < 900f || Vector3.Angle(v, aim) <= turn) return;
            to = (at + Vector3.RotateTowards(v.normalized, aim / far, turn * Mathf.Deg2Rad, 0f) * Mathf.Max(far, 500f)).ToGlobalPosition();
        }

        /// <summary>Nobody has to leave it yet.</summary>
        private static bool Stays(Aircraft craft)
        {
            if (!On || craft == null || craft.rb == null || !Flight.Find(craft, out _, out var drone)) return false;
            if (craft.radarAlt < 40f || craft.partDamageTracker.GetDetachedRatio() > 0.12f || WaterManager.IsUnderWater(craft.cockpit.xform.position)) return false;
            return Off(craft, out _) > 85f && !(drone.Tumbles && Time.timeSinceLevelLoad - drone.TumblesSince > Patience);
        }

        [HarmonyPatch(typeof(AIPilotCombatModes), "EjectionCheck")]
        internal static class FightPatch { private static bool Prefix(Aircraft ___aircraft) => !Stays(___aircraft); }

        [HarmonyPatch(typeof(AIPilotLandingState), "EjectionCheck")]
        internal static class LandingPatch { private static bool Prefix(Aircraft ___aircraft) => !Stays(___aircraft); }
    }

    /// <summary>
    /// The game's fly-by-wire damps a turning nose only up to 0.25 rad/s of error; what goes beyond that it doesn't see. So after a hard pull at low
    /// speed the nose of a Hammerhead whips back at six times that, the control surfaces come too late, and it swings up and down until it
    /// falls. For the drones the same damping, as strong as the game's own, goes on beyond it.
    /// </summary>
    [HarmonyPatch(typeof(ControlsFilter.FlyByWire), nameof(ControlsFilter.FlyByWire.Filter))]
    internal static class SteadyNosePatch
    {
        /// <summary>The self-test switches it off, to compare, and counts.</summary>
        internal static bool Enabled = true;
        internal static int Steps;
        internal static float Gain = 1f;
        private const float Seen = 0.25f;                                       // rad/s, the game's own limit
        private static readonly AccessTools.FieldRef<ControlsFilter.FlyByWire, float> Damping = AccessTools.FieldRefAccess<ControlsFilter.FlyByWire, float>("dFactorFast");

        private static void Postfix(ControlsFilter.FlyByWire __instance, Aircraft aircraft, ControlInputs inputs, Vector3 localAngularVelocity)
        {
            float error = localAngularVelocity.x - __instance.GetTargetPitchAngVel(), unseen = error - Mathf.Clamp(error, -Seen, Seen);
            if (!Enabled || unseen == 0f || aircraft == null || !Flight.Find(aircraft, out _, out _) || Catch.Steep.Contains(aircraft)) return;
            // only against the way it turns: a pull it was told to make and hasn't begun is not to get any harder, or it hangs on its nose and falls behind
            float turns = localAngularVelocity.x;
            if (turns * unseen <= 0f) return;
            unseen = Mathf.Sign(turns) * Mathf.Min(Mathf.Abs(unseen), Mathf.Abs(turns));
            inputs.pitch = Mathf.Clamp(inputs.pitch - unseen * Damping(__instance) * Gain * __instance.GetRemapFactor(), -1f, 1f);
            Steps++;
        }
    }
}

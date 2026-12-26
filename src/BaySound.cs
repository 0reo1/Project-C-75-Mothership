// What a drop bay or a pod sounds like: its doors, the arm's motor while the boom moves, the jaws, the drone that drops into them and
// folds its wings, and the thud when it is locked into its place. The recordings: Recordings.cs.
//
// It listens to what the bay does (how fast the boom moves, whether the jaws are shut, whether a drone hangs in them), not to what it
// was told: what is heard fits what is seen, on every machine. Outside it carries some hundred metres; in the Mercator's own cockpit
// it comes through the airframe, on the game's channel for what is heard in there.
using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class BaySound : MonoBehaviour
    {
        private const float Far = 400f;                                         // m
        private static readonly AnimationCurve Carries = new AnimationCurve(new Keyframe(0f, 1f, 0f, 0f), new Keyframe(85f / Far, 1f, 0f, 0f), new Keyframe(180f / Far, 0.4f), new Keyframe(1f, 0f, 0f, 0f));
        private static readonly AccessTools.FieldRef<BayDoor, float> OpenAmount = AccessTools.FieldRefAccess<BayDoor, float>("openAmount");
        /// <summary>What a bay is heard doing, and whether there is a sound for it (the self-test listens).</summary>
        internal static Action<string, bool>? Heard;

        private RecoveryArm _arm = null!;
        private Hardpoint _hardpoint = null!;
        private AudioSource? _motor, _wings;
        private RecoveryArm.Phase _was;
        private float _depth, _jaws, _speed, _folding, _open;
        private bool _moving, _inside;

        internal static void Fit(RecoveryArm arm, Hardpoint hardpoint)
        {
            if (GameManager.IsHeadless) return;
            var s = arm.gameObject.AddComponent<BaySound>();
            (s._arm, s._hardpoint) = (arm, hardpoint);
        }

        internal static AudioSource Source(GameObject on, string what, float volume, float pitch, bool loop, bool inside)
        {
            var s = on.AddComponent<AudioSource>();
            (s.playOnAwake, s.loop, s.clip, s.volume, s.pitch, s.dopplerLevel, s.spatialBlend, s.spread) = (false, loop, Recordings.Get(what), volume, pitch, 0f, 1f, 70f);
            (s.minDistance, s.maxDistance, s.rolloffMode, s.outputAudioMixerGroup) = (5f, Far, AudioRolloffMode.Custom, inside ? Recordings.Inside : Recordings.Outside);
            s.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Carries);
            return s;
        }

        /// <summary>One sound, from a place that has no arm: the pylon, or a piece of its pod.</summary>
        internal static void Once(GameObject on, Hardpoint? at, string what, float volume, float pitch)
        {
            if (GameManager.IsHeadless) return;
            var s = Source(on, what, volume, pitch * UnityEngine.Random.Range(0.96f, 1.04f), false, at != null && InsideOf(at));
            Heard?.Invoke(what, s.clip != null);
            if (s.clip != null) s.Play();
            Destroy(s, s.clip != null ? s.clip.length / 0.6f + 0.3f : 0f);
        }

        /// <summary>The player sits in this Mercator's cockpit.</summary>
        private bool Inside() => InsideOf(_hardpoint);
        private static bool InsideOf(Hardpoint _hardpoint)
        {
            var cams = SceneSingleton<CameraStateManager>.i;
            return Recordings.Inside != null && cams != null && cams.currentState == cams.cockpitState && _hardpoint.part != null && cams.followingUnit == _hardpoint.part.parentUnit;
        }

        /// <summary>After the arm has moved.</summary>
        private void LateUpdate()
        {
            var now = _arm.Now;
            float open = 0f;
            foreach (var d in _hardpoint.bayDoors) if (d != null) { open = OpenAmount(d); break; }
            if (open == _open && now == RecoveryArm.Phase.Stowed && _was == now && !_moving && _folding <= 0f && (_motor == null || !_motor.isPlaying)) { _jaws = _arm.Open; return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            bool aboard = _arm.Aboard, inside = Inside();
            if (inside != _inside) { _inside = inside; foreach (var s in new[] { _motor, _wings }) if (s != null) s.outputAudioMixerGroup = inside ? Recordings.Inside : Recordings.Outside; }
            float depth = _arm.Hanging.depth, jaws = _arm.Open;

            if (open > 0.01f && _open <= 0.01f) Hit("doors open", 0.55f, 1f, Hinge);
            else if (open < 0.99f && _open >= 0.99f) Hit("doors shut", 0.55f, 1f, Hinge);
            _speed = now == RecoveryArm.Phase.Stowed ? 0f : Mathf.Lerp(_speed, Mathf.Abs(depth - _depth) / dt, 1f - Mathf.Exp(-14f * dt));
            Motor(aboard);
            Wings(_arm.Folding);
            if ((now == RecoveryArm.Phase.Closing || now == RecoveryArm.Phase.Carrying) && jaws <= 0f && _jaws > 0f) Hit("shut", 0.65f, 1f);
            else if (jaws > 0f && _jaws <= 0f && now != RecoveryArm.Phase.Stowed) Hit("open", now == RecoveryArm.Phase.Lowering && depth > 4f ? 0.7f : 0.35f, 1f);
            if (now == RecoveryArm.Phase.Carrying && _was != now) Hit("caught", 0.85f, 1f);
            if (now == RecoveryArm.Phase.Stowed && _was == RecoveryArm.Phase.Raising) { if (aboard) Hit("stowed", 0.85f, 1f); else Hit("locked", 0.4f, 0.8f); }
            (_was, _depth, _jaws, _open) = (now, depth, jaws, open);
        }

        private GameObject Hinge => _arm.Boom.gameObject;

        /// <summary>The motor runs while the boom does: faster, higher; with a drone on it, deeper.</summary>
        private void Motor(bool aboard)
        {
            bool moving = _speed > (_moving ? 0.12f : 0.2f);
            if (moving != _moving)
            {
                _moving = moving;
                Hit(moving ? "start" : "stop", aboard ? 0.6f : 0.45f, aboard ? 0.88f : 1f, Hinge);
                if (moving && _motor == null) _motor = Source(Hinge, "motor", 0f, 1f, true, _inside);
                if (moving && _motor!.clip != null && !_motor.isPlaying) { _motor.time = UnityEngine.Random.value * 0.9f * _motor.clip.length; _motor.Play(); }
            }
            if (_motor == null) return;
            float fast = Mathf.Clamp01(_speed / 2.4f);
            _motor.volume = Mathf.MoveTowards(_motor.volume, moving ? (0.35f + 0.65f * Mathf.Sqrt(fast)) * (aboard ? 0.75f : 0.6f) : 0f, Time.deltaTime / 0.15f);
            _motor.pitch = (0.85f + 0.3f * fast) * (aboard ? 0.88f : 1f);
            if (!moving && _motor.volume <= 0f && _motor.isPlaying) _motor.Stop();
        }

        private void Wings(bool folding)
        {
            _folding = Mathf.MoveTowards(_folding, folding ? 1f : 0f, Time.deltaTime / 0.18f);
            if (folding && _wings == null) _wings = Source(_arm.Clamp.gameObject, "wings", 0f, 1f, true, _inside);
            if (_wings == null) return;
            if (folding && !_wings.isPlaying && _wings.clip != null) { Heard?.Invoke("wings", true); _wings.Play(); }
            _wings.volume = 0.55f * _folding;
            _wings.pitch = 0.9f + 0.12f * _folding;
            if (_folding <= 0f && _wings.isPlaying) { _wings.Stop(); Hit("locked", 0.55f, 1f); }
        }

        /// <summary>Once, at the clamp or where else; on a source of its own, which goes when it is done, as the game does with its latches.</summary>
        private void Hit(string what, float volume, float pitch, GameObject? at = null)
        {
            var s = Source(at != null ? at : _arm.Clamp.gameObject, what, volume, pitch * UnityEngine.Random.Range(0.97f, 1.03f), false, _inside);
            Heard?.Invoke(what, s.clip != null);
            if (s.clip != null) s.Play();
            Destroy(s, s.clip != null ? s.clip.length / 0.8f + 0.3f : 0f);
        }

        private void OnDisable() { foreach (var s in new[] { _motor, _wings }) if (s != null) s.Stop(); (_moving, _folding, _speed) = (false, 0f, 0f); }
    }
}

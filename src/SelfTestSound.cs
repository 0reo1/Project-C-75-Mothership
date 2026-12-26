// The self-test's ear ("sound"): one whole catch by a pod's arm and one by a drop bay's, from outside and
// from the cockpit. What the arm was heard doing has to come in the right order; what came out of the speakers is kept as
// sound_*.wav with the times of all of it, to see how far each sound stands out from the engines.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>
        /// On an object with a listener and nothing else: all that the game plays goes through here. (On the game's own, the camera, it
        /// would hear the wind noise alone: that has a source there, and a filter takes the source before the listener.)
        /// </summary>
        private sealed class Ear : MonoBehaviour
        {
            private readonly float[] _kept = new float[48000 * 2 * 150];
            private volatile int _n, _channels = 2;
            internal int Now => _n / _channels;
            internal void Again() => _n = 0;

            private void OnAudioFilterRead(float[] data, int channels)
            {
                int n = Mathf.Min(data.Length, _kept.Length - _n);
                Array.Copy(data, 0, _kept, _n, n);
                (_channels, _n) = (channels, _n + n);
            }

            /// <summary>For each moment: how much louder it gets above 1 kHz, where the engines leave room, than the engines alone were in the first two seconds (dB).</summary>
            internal float[] Over(IEnumerable<(int at, float seconds, bool lasting)> moments)
            {
                int n = _n / _channels, rate = AudioSettings.outputSampleRate, w = rate / 20;
                var level = new float[n / w];
                double k = 2.0 * Math.PI * 1000.0 / rate, a = Math.Sin(k) / 1.4142, c = Math.Cos(k), a0 = 1.0 + a, b0 = (1.0 + c) / 2.0 / a0, b1 = -(1.0 + c) / a0, a1 = -2.0 * c / a0, a2 = (1.0 - a) / a0, s1 = 0.0, s2 = 0.0;
                for (int i = 0; i < level.Length * w; i++)
                {
                    double v = 0.0; for (int j = 0; j < _channels; j++) v += _kept[i * _channels + j] / _channels;
                    double o = b0 * v + s1; s1 = b1 * v - a1 * o + s2; s2 = b0 * v - a2 * o;
                    level[i / w] += (float)(o * o / w);
                }
                float Middle(IEnumerable<float> l) { var s = l.OrderBy(x => x).ToList(); return s.Count == 0 ? 1e-12f : s[s.Count / 2]; }
                float engines = Middle(level.Skip(6).Take(30));
                return moments.Select(m => { var part = level.Skip(m.at / w).Take(Mathf.Max(1, (int)(m.seconds * 20f))).ToList(); return 10f * Mathf.Log10((m.lasting ? Middle(part.Skip(6)) : part.DefaultIfEmpty(1e-12f).Max()) / engines); }).ToArray();
            }

            internal float Save(string path)
            {
                int n = _n, rate = AudioSettings.outputSampleRate;
                float top = 0f;
                using var w = new BinaryWriter(File.Create(path));
                w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray());
                w.Write(16); w.Write((short)1); w.Write((short)_channels); w.Write(rate); w.Write(rate * _channels * 2); w.Write((short)(_channels * 2)); w.Write((short)16);
                w.Write("data".ToCharArray()); w.Write(n * 2);
                for (int i = 0; i < n; i++) { top = Mathf.Max(top, Mathf.Abs(_kept[i])); w.Write((short)(Mathf.Clamp(_kept[i], -1f, 1f) * 32767f)); }
                return top;
            }
        }

        private static readonly string[] CatchSounds = { "doors open", "start", "open", "stop", "start", "stop", "shut", "caught", "wings", "locked", "start", "stop", "stowed", "doors shut" };

        private IEnumerator SoundTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft? a = null;
            Release();
            yield return Spawn(def, _player, hq, home, Loadout(sets, full: true), x => a = x, new Vector3(-1500f, 1500f, 0f));
            if (a == null) { Fail("no Mercator for the sounds"); yield break; }
            Hold(a);
            TestPilot.Take(a).Speed = 180f;
            yield return Level(4f);
            var deck = a.GetComponent<Deck>();
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            var its = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).FirstOrDefault(l => l.isActiveAndEnabled);
            if (its == null) { Fail("the game has no ear"); yield break; }
            its.enabled = false;
            var listener = new GameObject("Self-test ear").AddComponent<AudioListener>();
            listener.transform.SetParent(its.transform, false);
            var ear = listener.gameObject.AddComponent<Ear>();
            var now = AudioSettings.GetConfiguration();
            for (float end = Time.unscaledTime + 20f; Recordings.Made.Count < 14 && Time.unscaledTime < end;) yield return null;
            if (Recordings.Made.Count != 14) Fail($"{Recordings.Made.Count} of the bays' 14 sounds were made");
            Line($"The bays' sounds: {string.Join(", ", Recordings.Made.Select(m => $"{m.Key} {m.Value.length:0.0} s"))}. Volume: {string.Join(", ", new[] { AudioMixerVolume.Master, AudioMixerVolume.Effects, AudioMixerVolume.Internal }.Select(c => $"{c} {AudioMixerVolume.GetPref(c):0.00}"))}; {now.sampleRate} Hz, {now.numRealVoices} voices");
            var pod = deck.Bays.Where(b => b.Pod != null).OrderByDescending(b => a.transform.InverseTransformPoint(b.Hardpoint.transform.position).x).First();
            foreach (var (name, view, bay) in new[] { ("outside, pod", false, pod), ("cockpit, pod", true, pod), ("cockpit, bay", true, deck.Bays.First(b => b.Pod == null)) })
            {
                cams.SwitchState(view ? (CameraBaseState)cams.cockpitState : cams.orbitState);
                yield return new WaitForSeconds(1f);
                var marks = new List<(string what, int at)>();
                ear.Again();
                BaySound.Heard = (what, clip) => { marks.Add((what, ear.Now)); if (!clip) Fail($"the game has no sound for \"{what}\""); };
                IEnumerator While(Func<bool> not, float most) { for (float end = Time.time + most; Time.time < end && !not();) yield return null; }
                yield return While(() => false, 2f);                            // the engines alone, to compare
                bay.Unit.ForceRemoval();
                bay.Arm.Lower();
                yield return While(() => bay.Arm.Now == RecoveryArm.Phase.Down, 9f);
                yield return While(() => false, 1f);
                bay.Arm.Close(null);
                yield return While(() => bay.Arm.Closed, 5f);
                bay.Arm.CatchPoint(out var at, out var turn);
                bay.Arm.Catch(at, turn);
                yield return While(() => !bay.Arm.Out, 14f);
                yield return While(() => false, 0.6f);
                var hums = bay.Arm.GetComponentsInChildren<AudioSource>(true).Where(s => s.loop && s.isPlaying).Select(s => s.clip != null ? s.clip.name : s.name).ToList();
                if (hums.Count > 0) Fail($"the arm is stowed and still sounds: {string.Join(", ", hums)} ({name})");
                yield return While(() => false, 3.4f);
                var station = a.weaponStations.First(s => s.Weapons.Contains(bay.Unit));
                bay.Unit.Rearm(1, station);
                station.AccountAmmo();
                var ends = marks.ToList();
                string file = "sound_" + name.Replace(", ", "_");
                float top = ear.Save(Path.Combine(_dir, file + ".wav"));
                File.WriteAllLines(Path.Combine(_dir, file + ".txt"), ends.Select(m => FormattableString.Invariant($"{m.at / (float)AudioSettings.outputSampleRate:0.000} {m.what}")));
                var over = ear.Over(ends.Select(m => (m.at, m.what == "start" || m.what == "wings" ? 1.4f : 0.35f, m.what == "start" || m.what == "wings")));
                Line($"  {name}: ear {Vector3.Distance(listener.transform.position, bay.Arm.ClampAt):0} m away, loudest {top:0.00}; at .. s, .. dB over the engines: {string.Join(", ", ends.Select((m, i) => $"{m.at / (float)AudioSettings.outputSampleRate:0.0} {m.what} {over[i]:+0;-0}"))}");
                for (int i = 0; i < ends.Count; i++) if (new[] { "shut", "caught", "stowed" }.Contains(ends[i].what) && over[i] < 4f) Fail($"\"{ends[i].what}\" can't be heard over the engines ({name}: {over[i]:0.0} dB)");
                if (!ends.Select(m => m.what).SequenceEqual(CatchSounds)) Fail($"the arm's sounds didn't come as they should ({name})");
                if (top < 0.001f) Fail("nothing came out of the speakers");
            }
            // nobody came: down, and up again empty
            var heard = new List<string>();
            BaySound.Heard = (what, _) => heard.Add(what);
            pod.Unit.ForceRemoval();
            pod.Arm.Lower();
            yield return new WaitForSeconds(5f);
            pod.Arm.PutAway();
            yield return new WaitForSeconds(9f);
            Line($"  nobody came: {string.Join(", ", heard)}; sources left on the arm {pod.Arm.GetComponentsInChildren<AudioSource>(true).Length}, playing {pod.Arm.GetComponentsInChildren<AudioSource>(true).Count(s => s.isPlaying)}");
            if (string.Join(",", heard) != "doors open,start,open,stop,start,stop,locked,doors shut") Fail("an empty arm doesn't sound as it should");
            if (pod.Arm.GetComponentsInChildren<AudioSource>(true).Any(s => s.isPlaying) || pod.Arm.GetComponentsInChildren<AudioSource>(true).Length > 2) Fail("a sound stays on after the arm is done");
            BaySound.Heard = null;
            Destroy(listener.gameObject);
            its.enabled = true;
            cams.SwitchState(cams.orbitState);
            Release();
        }
    }
}

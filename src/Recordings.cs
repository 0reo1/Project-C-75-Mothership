// The sounds of the bays and their arms, made from the game's own recordings when it starts. As they are, nobody would hear them:
// four engines are louder than the Mercator's doors from thirty metres on. So each is read out of the game, slower or faster, rid of the
// rumble that the engines cover anyway, laid over others, and pressed to an even loudness. Nothing of the game's sound is in this file.
//
// Worked out on a thread of its own, a fifth of a second in all. Should a recording be missing after an update of the game, what is
// made of it stays silent; a new sound device wipes what was made, and it is made again.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Recordings : MonoBehaviour
    {
        private const int Rate = 44100;
        /// <summary>What was made: motor, start, stop, open, shut, caught, stowed, wings, locked, pod, apart, lands, doors open, doors shut.</summary>
        internal static readonly Dictionary<string, AudioClip> Made = new Dictionary<string, AudioClip>();
        /// <summary>The mixer's channels: for what is outside, and for what is heard in the cockpit.</summary>
        internal static UnityEngine.Audio.AudioMixerGroup? Outside, Inside;

        private static Dictionary<string, AudioClip?>? _from;
        private static bool _wanted;
        private Task<List<(string name, float[] sound)>>? _work;
        private float _until;

        internal static AudioClip? Get(string name) => Made.TryGetValue(name, out var c) && c != null ? c : null;

        /// <summary>Where the game keeps them: the Mercator's doors, ramp and gear, a helicopter's cargo winch, a hangar's gate.</summary>
        internal static void Find(GameObject mercator)
        {
            if (GameManager.IsHeadless) return;
            var all = Encyclopedia.i;
            var door = mercator.GetComponentsInChildren<BayDoor>(true).FirstOrDefault(d => d.GetType() == typeof(BayDoor) && Of<AudioSource>(d, typeof(BayDoor), "doorAudioSource") != null);
            var ramp = mercator.GetComponentInChildren<CargoRamp>(true);
            var gear = mercator.GetComponentInChildren<LandingGear>(true);
            var winch = all.weaponMounts.Where(m => m != null && m.prefab != null).Select(m => m.prefab.GetComponentInChildren<SlingloadHook>(true)).FirstOrDefault(h => h != null);
            var hangar = all.buildings.Where(b => b != null && b.unitPrefab != null).SelectMany(b => b.unitPrefab.GetComponentsInChildren<Hangar>(true)).FirstOrDefault(h => Of<AudioClip>(h, typeof(Hangar), "closedSound") != null);
            var source = Of<AudioSource>(door, typeof(BayDoor), "doorAudioSource");
            Outside = source != null ? source.outputAudioMixerGroup : null;
            Inside = mercator.GetComponentsInChildren<AudioSource>(true).Select(s => s.outputAudioMixerGroup).FirstOrDefault(g => g != null && g.name == "Effects_Internal");
            _from = new Dictionary<string, AudioClip?>
            {
                ["thud"] = source != null ? source.clip : null, ["door opens"] = Of<AudioClip>(door, typeof(BayDoor), "openStartSound"), ["door shuts"] = Of<AudioClip>(door, typeof(BayDoor), "closeStartSound"),
                ["ramp down"] = Of<AudioClip>(ramp, typeof(CargoRamp), "openStopSound"), ["latch"] = Of<AudioClip>(gear, typeof(LandingGear), "latchSound"), ["oil"] = Of<AudioClip>(gear, typeof(LandingGear), "foldSound"),
                ["winch"] = Of<AudioSource>(winch, typeof(SlingloadHook), "winchAudioSource")?.clip, ["winch starts"] = Of<AudioClip>(winch, typeof(SlingloadHook), "winchStartSound"), ["winch stops"] = Of<AudioClip>(winch, typeof(SlingloadHook), "winchStopSound"),
                ["hook"] = Of<AudioClip>(winch, typeof(SlingloadHook), "hookSound"), ["unhook"] = Of<AudioClip>(winch, typeof(SlingloadHook), "unhookSound"), ["gate"] = Of<AudioClip>(hangar, typeof(Hangar), "closedSound"),
            };
            string missing = string.Join(", ", _from.Where(f => f.Value == null).Select(f => f.Key));
            if (missing != "") Plugin.Log.LogWarning($"Some of the bays' sounds will be missing, the game has none for: {missing}");
            _wanted = true;
        }

        private static T? Of<T>(Component? from, Type type, string field) where T : UnityEngine.Object => from == null ? null : AccessTools.Field(type, field)?.GetValue(from) as T;

        private void OnEnable() => AudioSettings.OnAudioConfigurationChanged += Again;
        private void OnDisable() => AudioSettings.OnAudioConfigurationChanged -= Again;
        private void Again(bool device) { if (_from != null) _wanted = true; }

        private void Update()
        {
            if (_wanted && _work == null)
            {
                foreach (var c in _from!.Values) if (c != null && c.loadState == AudioDataLoadState.Unloaded) c.LoadAudioData();
                (_wanted, _until) = (false, Time.unscaledTime + 20f);
                _work = Task.FromResult<List<(string, float[])>>(null!);        // first they have to be read in
            }
            if (_work == null || !_work.IsCompleted) return;
            if (_work.Status == TaskStatus.RanToCompletion && _work.Result == null)
            {
                if (Time.unscaledTime < _until && _from!.Values.Any(c => c != null && c.loadState == AudioDataLoadState.Loading)) return;
                var read = _from!.Where(f => f.Value != null && f.Value.loadState == AudioDataLoadState.Loaded).ToDictionary(f => f.Key, f => (Read(f.Value!), f.Value!.frequency));
                _work = Task.Run(() => Make(read));
                return;
            }
            try
            {
                if (_work.IsFaulted) throw _work.Exception!.GetBaseException();
                foreach (var (name, sound) in _work.Result)
                {
                    // the same on both sides: the game plays such a one twice as loud as one with a single side
                    var both = new float[sound.Length * 2];
                    for (int i = 0; i < sound.Length; i++) both[2 * i] = both[2 * i + 1] = sound[i];
                    if (!Made.TryGetValue(name, out var clip) || clip == null || clip.samples != sound.Length) { clip = Made[name] = AudioClip.Create("Mothership " + name, sound.Length, 2, Rate, false); clip.hideFlags = HideFlags.HideAndDontSave; }
                    clip.SetData(both, 0);
                }
                Plugin.Log.LogInfo($"The bays' sounds are ready: {string.Join(", ", Made.Keys)}");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"The bays stay silent: {e}"); }
            _work = null;
        }

        private static float[] Read(AudioClip c)
        {
            var d = new float[c.samples * c.channels];
            if (!c.GetData(d, 0)) return new float[0];
            var x = new float[c.samples];
            for (int i = 0; i < x.Length; i++) { for (int k = 0; k < c.channels; k++) x[i] += d[i * c.channels + k]; x[i] /= c.channels; }
            return x;
        }

        // ---------- the mixing desk ----------

        private static List<(string, float[])> Make(Dictionary<string, (float[] sound, int rate)> read)
        {
            // a recording at another speed (and pitch), without what is below so many Hz
            float[] Take(string name, float speed, float low, float seconds = 99f)
            {
                if (!read.TryGetValue(name, out var r) || r.sound.Length < 3) return new float[0];
                double step = r.rate * (double)speed / Rate;
                var y = new float[Math.Min((int)((r.sound.Length - 2) / step), (int)(seconds * Rate))];
                for (int i = 0; i < y.Length; i++) { double p = i * step; int k = (int)p; float f = (float)(p - k); y[i] = r.sound[k] * (1f - f) + r.sound[k + 1] * f; }
                double w = 2.0 * Math.PI * low / Rate, a = Math.Sin(w) / 1.4142, c = Math.Cos(w), a0 = 1.0 + a, b0 = (1.0 + c) / 2.0 / a0, b1 = -(1.0 + c) / a0, a1 = -2.0 * c / a0, a2 = (1.0 - a) / a0, s1 = 0.0, s2 = 0.0;
                for (int i = 0; i < y.Length; i++) { double v = y[i], o = b0 * v + s1; s1 = b1 * v - a1 * o + s2; s2 = b0 * v - a2 * o; y[i] = (float)o; }
                return y;
            }
            var made = new List<(string, float[])>();
            void Add(string name, float[] sound) { if (sound.Length > 0) made.Add((name, sound)); }
            var hum = Take("oil", 0.72f, 160f);
            var winch = Even(Take("winch", 0.92f, 160f, hum.Length > 0 ? hum.Length / (float)Rate : 5f));
            Add("motor", Ring(Press(Mix((winch, 1f / Level(winch), 0f), (hum, 0.55f / Level(hum), 0f)), -11f)));
            Add("start", Press(Take("winch starts", 1.05f, 130f), -7f));
            Add("stop", Press(Take("winch stops", 1.05f, 130f), -7f));
            Add("open", Dull(Press(Take("unhook", 1f, 150f), -9f)));
            Add("shut", Dull(Press(Mix((Take("latch", 0.86f, 150f), 1f, 0f), (Take("unhook", 0.8f, 200f), 1.2f, 0.01f)), -6f)));
            Add("caught", Dull(Press(Mix((Take("thud", 0.72f, 100f), 1f, 0f), (Take("hook", 0.9f, 180f), 1.8f, 0.03f), (Take("ramp down", 0.8f, 130f), 0.5f, 0.05f)), -6f)));
            Add("stowed", Dull(Press(Mix((Take("thud", 0.8f, 100f), 1.2f, 0f), (Take("latch", 0.8f, 150f), 0.9f, 0.14f), (Take("gate", 0.9f, 150f), 0.5f, 0.05f)), -5.5f)));
            Add("wings", Ring(Press(Take("oil", 1.22f, 200f), -9f)));
            Add("locked", Dull(Press(Take("latch", 1.3f, 200f), -8f)));
            Add("pod", Dull(Press(Mix((Take("thud", 0.6f, 80f), 1.3f, 0f), (Take("unhook", 0.7f, 130f), 1.4f, 0f), (Take("latch", 0.65f, 130f), 1f, 0.05f), (Take("gate", 0.75f, 110f), 0.7f, 0.08f)), -4.5f)));
            Add("apart", Dull(Press(Mix((Take("latch", 0.55f, 120f), 1f, 0f), (Take("hook", 0.65f, 140f), 1.6f, 0.02f), (Take("latch", 0.72f, 150f), 0.9f, 0.11f), (Take("ramp down", 0.7f, 110f), 0.6f, 0.04f)), -5.5f)));
            Add("lands", Dull(Press(Mix((Take("thud", 0.5f, 60f), 1.5f, 0f), (Take("gate", 0.7f, 100f), 0.8f, 0.02f), (Take("ramp down", 0.65f, 100f), 0.6f, 0.09f)), -5f)));
            Add("doors open", Press(Take("door opens", 0.95f, 140f), -8f));
            Add("doors shut", Press(Take("door shuts", 0.95f, 140f), -8f));
            return made;
        }

        private static float Level(float[] x) { double e = 1e-12; foreach (float v in x) e += v * v; return (float)Math.Sqrt(e / Math.Max(1, x.Length)); }

        /// <summary>The loudest tenth of a second.</summary>
        private static float Loud(float[] x, float gain)
        {
            int n = Math.Min(Rate / 10, x.Length); double top = 0.0;
            for (int i = 0; i + n <= x.Length; i += Math.Max(1, n / 2)) { double e = 0.0; for (int k = i; k < i + n; k++) { double v = Math.Tanh(gain * x[k]); e += v * v; } top = Math.Max(top, e / n); }
            return (float)Math.Sqrt(top);
        }

        private static float[] Mix(params (float[] sound, float gain, float at)[] parts)
        {
            var y = new float[parts.Max(p => p.sound.Length == 0 ? 0 : p.sound.Length + (int)(p.at * Rate))];
            foreach (var (sound, gain, at) in parts) for (int i = 0, k = (int)(at * Rate); i < sound.Length; i++) y[k + i] += gain * sound[i];
            return y;
        }

        /// <summary>As loud as wanted (dB), its peaks rounded off.</summary>
        private static float[] Press(float[] x, float to)
        {
            if (x.Length == 0) return x;
            double low = 0.05, high = 300.0, aim = Math.Pow(10.0, to / 20.0);
            for (int i = 0; i < 14; i++) { double g = Math.Sqrt(low * high); if (Loud(x, (float)g) < aim) low = g; else high = g; }
            var y = new float[x.Length];
            int fade = Math.Min(400, x.Length / 4);
            for (int i = 0; i < y.Length; i++) y[i] = (float)(0.98 * Math.Tanh(low * x[i])) * Math.Min(1f, (x.Length - 1 - i) / (float)fade);
            return y;
        }

        /// <summary>As from some way off: without the sharpest of it.</summary>
        private static float[] Dull(float[] x)
        {
            double w = 2.0 * Math.PI * 4200.0 / Rate, a = Math.Sin(w) / 1.4142, c = Math.Cos(w), a0 = 1.0 + a, b0 = (1.0 - c) / 2.0 / a0, a1 = -2.0 * c / a0, a2 = (1.0 - a) / a0, s1 = 0.0, s2 = 0.0;
            for (int i = 0; i < x.Length; i++) { double v = x[i], o = b0 * v + s1; s1 = 2.0 * b0 * v - a1 * o + s2; s2 = b0 * v - a2 * o; x[i] = (float)o; }
            return x;
        }

        /// <summary>To be played round and round: its end runs into its beginning.</summary>
        private static float[] Ring(float[] x)
        {
            int n = Rate / 4;
            if (x.Length < 3 * n) return x;
            var y = new float[x.Length - n];
            Array.Copy(x, y, y.Length);
            for (int i = 0; i < n; i++) y[i] = y[i] * (float)Math.Sqrt(i / (double)n) + x[y.Length + i] * (float)Math.Sqrt(1.0 - i / (double)n);
            return y;
        }

        /// <summary>Without its own ups and downs.</summary>
        private static float[] Even(float[] x)
        {
            int n = Rate / 5;
            if (x.Length < 2 * n) return x;
            var y = new float[x.Length];
            double e = 0.0, all = Level(x);
            for (int i = 0; i < n; i++) e += x[i] * x[i];
            for (int i = 0; i < x.Length; i++)
            {
                if (i > n / 2 && i + n / 2 < x.Length) e = Math.Max(0.0, e + x[i + n / 2] * x[i + n / 2] - x[i - n / 2 - 1 < 0 ? 0 : i - n / 2 - 1] * x[i - n / 2 - 1 < 0 ? 0 : i - n / 2 - 1]);
                y[i] = (float)(x[i] * all / Math.Sqrt(e / n + 1e-9));
            }
            return y;
        }
    }
}

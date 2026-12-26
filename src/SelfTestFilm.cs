// The self-test's camera for pictures that are shown to others. It is the game's own, with the cinematic graphics (CinemaProfile.cs), but it draws into a picture of
// any size instead of on the screen. Each picture is drawn many times, each time a fraction of a pixel to the side, and the average is kept: that is what makes edges
// smooth and clouds clean. If it is given an opening, it is a lens: what is far in front of the subject or behind it is out of focus.
// It can film, too: the game's clock then goes on by the same step from one drawing to the next, however long one takes, and several drawings while the shutter is open
// make one picture of the film, so that what moves is blurred as in any film. The game's sound is kept with it.
// With "draft" among the parts it is quick and small, to find out where the camera should stand. tools/develop.py and tools/film.py make of it what is shown.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Effects.VolumetricClouds;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        /// <summary>The pictures are for others to see: drawn with the cinematic graphics. (Between them it is the light profile, as in any test.)</summary>
        internal static bool Filming => Plugin.SelfTestParts.Value.Contains("film");
        private static bool Draft => Plugin.SelfTestParts.Value.Contains("draft");
        /// <summary>Films are wanted, no pictures ("takes" among the parts).</summary>
        private static bool Taking => Filming && Plugin.SelfTestParts.Value.Contains("takes");

        /// <summary>The average of what was drawn.</summary>
        private sealed class Plate
        {
            internal readonly int W, H;
            internal readonly RenderTexture Seen, Sum;
            private readonly Material _mix;
            private int _n;

            internal Plate(int w, int h, float larger)
            {
                (W, H) = (w, h);
                Seen = new RenderTexture(Mathf.RoundToInt(w * larger), Mathf.RoundToInt(h * larger), GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.D32_SFloat_S8_UInt) { name = "Cinema, seen", antiAliasing = Draft ? 4 : 8, filterMode = FilterMode.Bilinear };
                if (!Seen.Create()) throw new InvalidOperationException($"no room for a picture of {Seen.width} x {Seen.height}");
                Sum = new RenderTexture(w, h, 0, GraphicsFormat.R32G32B32A32_SFloat) { name = "Cinema, average", filterMode = FilterMode.Point };
                Sum.Create();
                var shader = Shader.Find("UI/Default") ?? Shader.Find("Sprites/Default") ?? throw new InvalidOperationException("nothing to mix pictures with");
                _mix = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                _mix.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
            }

            internal void Begin() => _n = 0;

            /// <summary>One more: the n-th counts for a n-th part.</summary>
            internal void Add()
            {
                _n++;
                _mix.mainTexture = Seen;
                _mix.SetColor("_Color", new Color(1f, 1f, 1f, 1f / _n));
                var was = RenderTexture.active;
                Graphics.SetRenderTarget(Sum);
                if (_n == 1) GL.Clear(true, true, Color.black);
                GL.PushMatrix();
                GL.LoadOrtho();
                _mix.SetPass(0);
                GL.Begin(GL.QUADS);
                GL.Color(Color.white);
                GL.TexCoord2(0f, 0f); GL.Vertex3(0f, 0f, 0f);
                GL.TexCoord2(0f, 1f); GL.Vertex3(0f, 1f, 0f);
                GL.TexCoord2(1f, 1f); GL.Vertex3(1f, 1f, 0f);
                GL.TexCoord2(1f, 0f); GL.Vertex3(1f, 0f, 0f);
                GL.End();
                GL.PopMatrix();
                RenderTexture.active = was;
            }

            /// <summary>With all its shades, to be developed later (tools/develop.py); the light in it is linear.</summary>
            internal void Keep(string file)
            {
                var was = RenderTexture.active;
                RenderTexture.active = Sum;
                var tex = new Texture2D(W, H, TextureFormat.RGBAHalf, false, true);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                RenderTexture.active = was;
                File.WriteAllBytes(file, tex.EncodeToEXR(Texture2D.EXRFlags.CompressZIP));
                Destroy(tex);
            }

            internal void Close() { Seen.Release(); Destroy(Seen); Sum.Release(); Destroy(Sum); Destroy(_mix); if (_done != null) { _done.Release(); Destroy(_done); } if (_data.IsCreated) _data.Dispose(); }

            // ---------- a film: one after the other to the disk, while the next is drawn ----------

            private RenderTexture? _done;
            private AsyncGPUReadbackRequest _asked;
            private NativeArray<byte> _data;                                    // (its own place: what the graphics card hands over by itself is gone a drawing later)
            private bool _here, _lost;
            private string? _for;
            private int _busy;

            internal void Frame(string file, int quality)
            {
                Fetch(quality);
                if (_done == null) { _done = new RenderTexture(W, H, 0, GraphicsFormat.R8G8B8A8_SRGB) { name = "Cinema, done" }; _done.Create(); }
                Graphics.Blit(Sum, _done);
                if (!_data.IsCreated) _data = new NativeArray<byte>(W * H * 4, Allocator.Persistent);
                (_here, _lost, _for) = (false, false, file);
                _asked = AsyncGPUReadback.RequestIntoNativeArray(ref _data, _done, 0, TextureFormat.RGBA32, r => (_here, _lost) = (true, r.hasError));
            }

            /// <summary>The one before has to be there by now. (Waiting must not let the game go on: that would be missing in the film.)</summary>
            internal void Fetch(int quality)
            {
                if (_for == null) return;
                if (!_here) _asked.WaitForCompletion();
                if (!_here || _lost) throw new InvalidOperationException("a picture of the film is lost");
                var bytes = _data.ToArray();
                var (file, w, h) = (_for, (uint)W, (uint)H);
                _for = null;
                while (Volatile.Read(ref _busy) > 14) Thread.Sleep(3);
                Interlocked.Increment(ref _busy);
                Task.Run(() => { try { File.WriteAllBytes(file, ImageConversion.EncodeArrayToJPG(bytes, GraphicsFormat.R8G8B8A8_SRGB, w, h, 0, quality)); } catch (Exception e) { Plugin.Log.LogError("The film: " + e.Message); } finally { Interlocked.Decrement(ref _busy); } });
            }

            internal void Finish(int quality) { Fetch(quality); while (Volatile.Read(ref _busy) > 0) Thread.Sleep(5); }
        }

        /// <summary>Out of the cockpit: from there the game draws its displays into the picture, and only half of the world.</summary>
        private IEnumerator Outside()
        {
            var cams = SceneSingleton<CameraStateManager>.i;
            if (_player == null || _player.Aircraft == null || cams.currentState == cams.orbitState) yield break;
            cams.SetFollowingUnit(_player.Aircraft);
            cams.SwitchState(cams.orbitState);
            yield return null; yield return null;
        }

        private int _looks;
        /// <summary>From the light profile to the cinematic one, and back: a moment later, as it takes a while to fetch everything, and often the next picture comes at once.</summary>
        private void Finest(bool on, float shadows)
        {
            int mine = ++_looks;
            var look = GetComponent<CinemaProfile>();
            if (on)
            {
                LightProfile.Rest(true);
                // (ten drawings to a picture, each a fraction of a pixel aside: larger ones, or clouds at the full size, take much longer, and nobody sees it)
                if (Taking && !Draft) (CinemaProfile.Larger, CinemaProfile.Clouds) = (1f, 0.5f);
                (CinemaProfile.Shadows, CinemaProfile.Wanted) = (shadows, true);
                if (look != null) look.Apply(true);
                return;
            }
            IEnumerator Later()
            {
                yield return new WaitForSecondsRealtime(2.5f);
                if (_looks != mine) yield break;
                CinemaProfile.Wanted = false;
                if (look != null) look.Apply(Plugin.Cinematic.Value);
                LightProfile.Rest(false);
            }
            StartCoroutine(Later());
        }

        /// <summary>The game's cameras in our hands, without its displays; given back as they were.</summary>
        private sealed class Rig
        {
            internal readonly Camera Cam;
            private readonly Camera[] _cams;
            private readonly float[] _fov;
            private readonly int[] _sees;
            private readonly List<Canvas> _canvases;
            private readonly Vector3 _place;
            private readonly Quaternion _turn;
            private readonly RenderTexture? _onto;

            internal Rig(RenderTexture? onto)
            {
                Cam = SceneSingleton<CameraStateManager>.i.mainCamera;
                _cams = Cam.GetComponentsInChildren<Camera>(true);
                (_fov, _sees) = (_cams.Select(c => c.fieldOfView).ToArray(), _cams.Select(c => c.cullingMask).ToArray());
                _canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.enabled && c.isRootCanvas).ToList();
                (_place, _turn, _onto) = (Cam.transform.localPosition, Cam.transform.localRotation, Cam.targetTexture);
                TestPilot.CameraPatch.Still = true;
                foreach (var c in _cams) c.cullingMask &= ~((1 << PhysicsLayers.HUD) | (1 << PhysicsLayers.UI));
                foreach (var c in _canvases) c.enabled = false;
                Cam.targetTexture = onto;
            }

            internal void Point(Vector3 eye, Quaternion look, float fov)
            {
                Cam.transform.SetPositionAndRotation(eye, look);
                foreach (var c in _cams) if (c != null) c.fieldOfView = fov;
            }

            internal void GiveBack()
            {
                if (Cam != null) { Cam.targetTexture = _onto; (Cam.transform.localPosition, Cam.transform.localRotation) = (_place, _turn); }
                for (int i = 0; i < _cams.Length; i++) if (_cams[i] != null) (_cams[i].fieldOfView, _cams[i].cullingMask) = (_fov[i], _sees[i]);
                foreach (var c in _canvases) if (c != null) c.enabled = true;
                TestPilot.CameraPatch.Still = false;
            }
        }

        /// <summary>Evenly spread between 0 and 1, however many there will be.</summary>
        private static float Halton(int i, int of) { float f = 1f, r = 0f; for (; i > 0; i /= of) { f /= of; r += f * (i % of); } return r; }

        /// <summary>One look through the lens: from which point of its opening, and which fraction of a pixel to the side.</summary>
        private static (Vector3 eye, Quaternion look) Through(int k, Vector3 eye, Vector3 at, float fov, float roll, float opening, float focus, int height)
        {
            var look = Quaternion.LookRotation(at - eye, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            float pixel = Mathf.Atan(2f * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / height) * Mathf.Rad2Deg;
            if (opening > 0f)
            {
                float round = Halton(k + 1, 2) * 2f * Mathf.PI, out_ = Mathf.Sqrt(Halton(k + 1, 3)) * opening * 0.5f;
                var sharp = eye + look * Vector3.forward * focus;
                var from = eye + look * new Vector3(Mathf.Cos(round) * out_, Mathf.Sin(round) * out_, 0f);
                (eye, look) = (from, Quaternion.LookRotation(sharp - from, look * Vector3.up));
            }
            return (eye, look * Quaternion.Euler((Halton(k + 1, 5) - 0.5f) * pixel, (Halton(k + 1, 7) - 0.5f) * pixel, 0f));
        }

        /// <summary>A picture to show: time stands still for it. The opening of the lens in metres (0: all of it sharp), in focus is what it looks at, or what is so far away.</summary>
        private IEnumerator Still4K(string name, Vector3 eye, Vector3 at, float fov, float roll = 0f, float opening = 0f, float focus = 0f)
        {
            yield return Outside();
            float scale = Time.timeScale, began = Time.realtimeSinceStartup;
            Time.timeScale = 0f;
            int times = Draft ? 2 : opening > 0f ? 128 : 64;
            float far = Vector3.Distance(eye, at);
            if (focus <= 0f) focus = far;
            Finest(true, Mathf.Clamp(far * 9f, 90f, 3500f));
            var plate = Draft ? new Plate(1280, 720, 1f) : new Plate(3840, 2160, 1f);
            var rig = new Rig(plate.Seen);
            // the game's eye gets used to the light there
            for (int i = 0; i < 24; i++) { rig.Point(eye, Quaternion.LookRotation(at - eye, Vector3.up) * Quaternion.Euler(0f, 0f, roll), fov); for (int k = 0; k < 12; k++) ExposureController.UpdateExposure(); yield return new WaitForEndOfFrame(); }
            plate.Begin();
            for (int k = 0; k < times; k++)
            {
                var (from, to) = Through(k, eye, at, fov, roll, opening, focus, plate.H);
                rig.Point(from, to, fov);
                yield return new WaitForEndOfFrame();
                plate.Add();
            }
            plate.Keep(Path.Combine(_dir, "cine_" + name + ".exr"));
            rig.GiveBack();
            string size = $"{plate.Seen.width} x {plate.Seen.height}";
            plate.Close();
            Finest(false, 0f);
            Time.timeScale = scale;
            Line($"  picture {name}: {times} times {size}, {Time.realtimeSinceStartup - began:0.0} s");
        }

        // ---------- films ----------

        /// <summary>Where the camera is, what it looks at, how wide it sees; how far it is open (m), and what is in focus (m away; 0: what it looks at).</summary>
        private struct View
        {
            internal Vector3 Eye, At;
            internal float Fov, Roll, Opening, Focus;
            internal View(Vector3 eye, Vector3 at, float fov, float roll = 0f, float opening = 0f, float focus = 0f) => (Eye, At, Fov, Roll, Opening, Focus) = (eye, at, fov, roll, opening, focus);
        }

        /// <summary>Pictures to a second of film: as in the cinema, or what "rate 60" among the parts says.</summary>
        private static int FilmRate => Number("rate ", 24);
        /// <summary>With how many drawings the shutter is open; "open 7" where little moves.</summary>
        private static int Opened => Number("open ", 10);
        private static int Number(string word, int else_) => Plugin.SelfTestParts.Value.Split(',').Select(p => p.Trim()).Where(p => p.StartsWith(word)).Select(p => int.TryParse(p.Substring(word.Length), out int n) ? n : 0).Where(n => n > 0).DefaultIfEmpty(else_).First();

        /// <summary>
        /// Somebody holds the camera, in an aircraft of their own: the frame is never quite still, a sudden move is followed a little late and a little too far, and
        /// what explodes shakes it when the bang has come that far. Or it is bolted to an aircraft ("mount"): then it doesn't sway, it trembles.
        /// </summary>
        private sealed class Hands
        {
            private readonly float _much, _mount, _seed;
            private readonly List<(float when, float much)> _bangs = new List<(float, float)>();
            private float _yaw, _pitch, _roll, _yawing, _pitching, _was, _wantedYaw, _wantedPitch;
            private bool _on;
            internal Hands(float much, float mount) => (_much, _mount, _seed) = (much, mount, UnityEngine.Random.value * 90f);
            private float N(float t, float often, float which) => (Mathf.PerlinNoise(t * often + _seed, which * 7.7f) - 0.5f) * 2f;
            /// <summary>Something goes off so far away: the sound takes its time.</summary>
            internal void Bang(float now, float far, float yield, float slow) { float much = Mathf.Clamp(Mathf.Pow(Mathf.Max(yield, 1f), 0.33f) * 14f / Mathf.Max(far, 12f), 0f, 1.6f); if (much > 0.02f) _bangs.Add((now + far / 343f / slow, much)); }

            internal View Hold(View v, float t)
            {
                if (_much <= 0f && _mount <= 0f) return v;
                var way = v.At - v.Eye; float far = way.magnitude;
                float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, pitch = -Mathf.Asin(Mathf.Clamp(way.y / Mathf.Max(far, 0.01f), -1f, 1f)) * Mathf.Rad2Deg;
                if (!_on) (_on, _yaw, _pitch, _roll, _wantedYaw, _wantedPitch, _was) = (true, yaw, pitch, v.Roll, yaw, pitch, t);
                float dt = t - _was; _was = t;
                if (dt > 0f && dt < 0.2f && _much > 0f)
                {
                    // whoever holds it sees where it moves, and goes along; only what comes suddenly surprises them
                    float goesYaw = Mathf.DeltaAngle(_wantedYaw, yaw) / dt, goesPitch = Mathf.DeltaAngle(_wantedPitch, pitch) / dt;
                    const float quick = 8f, calm = 1.35f;
                    _yawing += (quick * quick * Mathf.DeltaAngle(_yaw, yaw) + calm * quick * (goesYaw - _yawing)) * dt;
                    _pitching += (quick * quick * Mathf.DeltaAngle(_pitch, pitch) + calm * quick * (goesPitch - _pitching)) * dt;
                    _yaw += _yawing * dt; _pitch += _pitching * dt;
                    _roll = Mathf.Lerp(_roll, v.Roll, 1f - Mathf.Exp(-dt * 5f));
                }
                else if (_much <= 0f || dt >= 0.2f) (_yaw, _pitch, _roll) = (yaw, pitch, v.Roll);
                (_wantedYaw, _wantedPitch) = (yaw, pitch);
                float wide = v.Fov / 40f, m = _much * wide, b = _mount * Mathf.Sqrt(wide);
                float sideways = m * (0.62f * N(t, 0.33f, 1f) + 0.24f * N(t, 1.15f, 2f) + 0.06f * N(t, 4.4f, 3f)) + b * (0.10f * N(t, 7f, 4f) + 0.07f * N(t, 19f, 5f));
                float upwards = m * (0.46f * N(t, 0.29f, 6f) + 0.20f * N(t, 1.35f, 7f) + 0.06f * N(t, 5.2f, 8f)) + b * (0.13f * N(t, 8f, 9f) + 0.09f * N(t, 22f, 10f));
                float tilt = _much * (0.75f * N(t, 0.22f, 11f) + 0.22f * N(t, 0.95f, 12f)) + _mount * 0.10f * N(t, 9f, 13f);
                foreach (var (when, much) in _bangs)
                {
                    float s = t - when;
                    if (s < 0f || s > 1.6f) continue;
                    float left = much * Mathf.Exp(-s / 0.26f) * wide;
                    sideways += left * 1.5f * N(t, 11f, 14f); upwards += left * 2.1f * N(t, 13f, 15f); tilt += left * 1.2f * N(t, 9f, 16f);
                }
                var look = Quaternion.Euler(_pitch + upwards, _yaw + sideways, 0f);
                float drift = _much * Mathf.Clamp(far * 0.011f, 0.03f, 2.4f);
                var eye = v.Eye + look * new Vector3(N(t, 0.24f, 17f), N(t, 0.31f, 18f), N(t, 0.19f, 19f)) * drift;
                return new View(eye, eye + look * Vector3.forward * far, v.Fov * (1f + _much * 0.012f * N(t, 0.17f, 20f)), _roll + tilt, v.Opening, v.Focus > 0f ? v.Focus : far);
            }
        }

        /// <summary>"pick 43_guardian" among the parts: of the pictures and takes only those whose names begin like that (or like one of several).</summary>
        private static bool Picked(string name)
        {
            var only = Plugin.SelfTestParts.Value.Split(',').Select(p => p.Trim()).Where(p => p.StartsWith("pick ")).Select(p => p.Substring(5)).ToList();
            return only.Count == 0 || only.Any(name.StartsWith);
        }

        /// <summary>From standing still to standing still.</summary>
        private static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * t * (t * (6f * t - 15f) + 10f); }

        /// <summary>
        /// One take: so many seconds of film, with the camera where "path" has it at each moment of them, looked up when all that moves is where it will be drawn.
        /// "slow": how fast time goes in it (1: as it is). "until": it is over sooner than that. "hand": how unsteady the hands are that hold it; "mount": or how the
        /// aircraft trembles that it is bolted to. "subject": where something is that a line of text is to point at, and a number (how far away it is).
        /// </summary>
        private IEnumerator Take(string name, float seconds, Func<float, View> path, float slow = 1f, Func<bool>? until = null, float shadows = 0f, float hand = 0f, float mount = 0f, Func<(Vector3 at, float number)?>? subject = null)
        {
            if (!Picked(name)) yield break;
            seconds = Mathf.Min(seconds, Said("most ", 999f));                  // ("most 4": not longer than that)
            yield return Outside();
            if (Listening) { yield return Listen(name, seconds, path, slow, until); yield break; }
            float scale = Time.timeScale, began = Time.realtimeSinceStartup;
            // drawings to a picture of the film, and with how many of them the shutter is open: half of the time, as in the cinema
            // ("smooth": a draft, too, where the camera moves too fast for single drawings)
            bool plain = Draft && !Plugin.SelfTestParts.Value.Contains("smooth");
            int parts = plain ? 1 : FilmRate < 40 ? Opened * 2 : 8, open = plain ? 1 : FilmRate < 40 ? Opened : 5, quality = Draft ? 82 : 97;
            var hands = new Hands(hand, mount);
            string folder = Path.Combine(_dir, "take_" + name);
            Directory.CreateDirectory(folder);
            var first = path(0f);
            Finest(true, shadows > 0f ? shadows : Mathf.Clamp(Vector3.Distance(first.Eye, first.At) * 9f, 90f, 3500f));
            var plate = Draft ? new Plate(960, 540, 1f) : new Plate(3840, 2160, 1f);
            var rig = new Rig(plate.Seen);
            Time.timeScale = 0f;
            for (int i = 0; i < (Draft ? 8 : 24); i++) { Pull(); var v = path(0f); rig.Point(v.Eye, Quaternion.LookRotation(v.At - v.Eye, Vector3.up), v.Fov); for (int k = 0; k < 12; k++) ExposureController.UpdateExposure(); yield return new WaitForEndOfFrame(); }
            Time.timeScale = slow;
            int rate = FilmRate;
            Time.captureDeltaTime = 1f / (rate * parts);
            int drawn = 0, steps = 0;                                           // (the game's own "unscaled" time is that on the wall)
            void Place()
            {
                Pull();
                float t = steps / (float)(rate * parts);
                var v = hands.Hold(path(t), t);
                float far = v.Focus > 0f ? v.Focus : Vector3.Distance(v.Eye, v.At);
                var (eye, to) = Through(drawn % open, v.Eye, v.At, v.Fov, v.Roll, v.Opening, far, plate.H);
                rig.Point(eye, to, v.Fov);
            }
            Application.onBeforeRender += Place;
            List<string> marks = new List<string>(), track = new List<string>();
            BaySound.Heard = (what, _) => marks.Add(FormattableString.Invariant($"{steps / (float)(rate * parts):0.000} {what}"));
            TestPilot.Blown = (at, yield_) => { float s = steps / (float)(rate * parts), far = Vector3.Distance(at, rig.Cam.transform.position); hands.Bang(s, far, yield_, slow); if (far < 9000f) marks.Add(FormattableString.Invariant($"{s:0.000} bang {far:0} m {yield_:0.##} kg")); };
            int pictures = 0, all = Mathf.RoundToInt(seconds * rate);
            var light = new List<string>();
            float nearest = 99f, when = 0f; string nearTo = "nothing"; var within = new List<string>();
            for (; pictures < all && (until == null || !until()); pictures++)
            {
                plate.Begin();
                if (pictures % 6 == 0) light.Add($"{pictures}: {Lighting(rig.Cam)}");
                for (int p = 0; p < parts; p++)
                {
                    rig.Cam.enabled = p < open;
                    yield return new WaitForEndOfFrame();
                    if (p < open) { plate.Add(); drawn++; }
                    if (p == open / 2 && subject != null) { var it = subject(); track.Add(it is (Vector3 at, float number) ? Tracked(rig.Cam, at, number) : "-"); }
                    steps++;
                }
                if (pictures % 10 == 0)
                {
                    var (near, what, inside) = Lens(rig.Cam.transform.position);
                    if (near < nearest) (nearest, nearTo, when) = (near, what, pictures / (float)rate);
                    if (inside) within.Add($"{pictures / (float)rate:0.0}");
                }
                plate.Frame(Path.Combine(folder, $"{pictures:00000}.jpg"), quality);
            }
            plate.Finish(quality);
            BaySound.Heard = null;
            TestPilot.Blown = null;
            File.WriteAllLines(Path.Combine(folder, "marks.txt"), marks);
            File.WriteAllText(Path.Combine(folder, "rate.txt"), rate.ToString());
            File.WriteAllLines(Path.Combine(folder, "light.txt"), light);
            if (track.Count > 0) File.WriteAllLines(Path.Combine(folder, "track.txt"), track);
            Application.onBeforeRender -= Place;
            Time.captureDeltaTime = 0f;
            rig.Cam.enabled = true;
            rig.GiveBack();
            string size = $"{plate.W} x {plate.H}";
            plate.Close();
            Finest(false, 0f);
            Time.timeScale = scale;
            Line($"  take {name}: {pictures} pictures of {size}, {parts} drawings each; {Time.realtimeSinceStartup - began:0} s for {pictures / (float)rate:0.0} s");
            Line($"    the lens: {(nearest < 90f ? $"never nearer than {nearest:0.00} m ({nearTo}, at {when:0.0} s)" : "nothing near it")}{(within.Count > 0 ? "; INSIDE of something at " + string.Join(", ", within) + " s" : "")}");
            if (within.Count > 0 || nearest < 0.3f) Fail($"take {name}: the lens is {(within.Count > 0 ? "inside of something" : $"only {nearest:0.00} m from {nearTo}")}");
        }

        /// <summary>
        /// The clock while the screen is filmed, one picture after the other, however long each takes: what goes by the real time (the orders wheel,
        /// the game's displays) goes by this one meanwhile.
        /// </summary>
        private static float _clock = -1f;

        private static class ClockPatch
        {
            private static bool Now(ref float __result) { if (_clock < 0f) return true; __result = _clock; return false; }
            private static bool Step(ref float __result) { if (_clock < 0f) return true; __result = 1f / 24f; return false; }
            private static Harmony? _on;
            /// <summary>(These two are the engine's own: once patched they stay so, and taking the patch off again leaves it in.)</summary>
            internal static void Set(bool on)
            {
                if (!on) { _clock = -1f; return; }
                float now = Time.unscaledTime;
                _clock = now;
                if (_on != null) return;
                _on = new Harmony(Plugin.Guid + ".clock");
                _on.Patch(AccessTools.PropertyGetter(typeof(Time), nameof(Time.unscaledTime)), prefix: new HarmonyMethod(typeof(ClockPatch), nameof(Now)));
                _on.Patch(AccessTools.PropertyGetter(typeof(Time), nameof(Time.unscaledDeltaTime)), prefix: new HarmonyMethod(typeof(ClockPatch), nameof(Step)));
            }
        }

        /// <summary>So many seconds of that clock.</summary>
        private static IEnumerator For(float seconds) { for (float end = Time.unscaledTime + seconds; Time.unscaledTime < end - 0.001f;) yield return null; }

        /// <summary>What the player sees, displays and all: 24 pictures for a second, from the screen, as large as that is; "meanwhile" works the controls.</summary>
        private IEnumerator OnScreen(string name, float seconds, IEnumerator meanwhile)
        {
            if (!Picked(name) || Listening) { yield return meanwhile; yield break; }
            string folder = Path.Combine(_dir, "take_" + name);
            Directory.CreateDirectory(folder);
            int w = UnityEngine.Screen.width, h = UnityEngine.Screen.height, n = 0, all = Mathf.RoundToInt(seconds * 24f), busy = 0; float start = Time.realtimeSinceStartup;
            RenderTexture seen = new RenderTexture(w, h, 0, GraphicsFormat.R8G8B8A8_SRGB), upright = new RenderTexture(w, h, 0, GraphicsFormat.R8G8B8A8_SRGB);
            seen.Create(); upright.Create();
            ClockPatch.Set(true);
            Time.captureDeltaTime = 1f / 24f;
            Line($"  the clock for the screen: {Time.unscaledTime - _clock:0.000} s off");
            StartCoroutine(meanwhile);
            for (; n < all; n++, _clock += 1f / 24f)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshotIntoRenderTexture(seen);
                Graphics.Blit(seen, upright, new Vector2(1f, -1f), new Vector2(0f, 1f));
                var files = new[] { Path.Combine(folder, $"{n:00000}.jpg") };
                while (Volatile.Read(ref busy) > 40) yield return new WaitForEndOfFrame();
                Interlocked.Increment(ref busy);
                AsyncGPUReadback.Request(upright, 0, TextureFormat.RGBA32, r =>
                {
                    if (r.hasError) { Interlocked.Decrement(ref busy); return; }
                    var bytes = r.GetData<byte>().ToArray();
                    Task.Run(() => { try { var jpg = ImageConversion.EncodeArrayToJPG(bytes, GraphicsFormat.R8G8B8A8_SRGB, (uint)w, (uint)h, 0, 96); foreach (string f in files) File.WriteAllBytes(f, jpg); } catch (Exception e) { Plugin.Log.LogError("The film: " + e.Message); } finally { Interlocked.Decrement(ref busy); } });
                });
            }
            Time.captureDeltaTime = 0f;
            ClockPatch.Set(false);
            for (float end = Time.unscaledTime + 20f; Volatile.Read(ref busy) > 0 && Time.unscaledTime < end;) yield return null;
            File.WriteAllText(Path.Combine(folder, "rate.txt"), "24");
            seen.Release(); upright.Release(); Destroy(seen); Destroy(upright);
            Line($"  take {name}: {all} pictures of {w} x {h} from the screen; {Time.realtimeSinceStartup - start:0} s for {all / 24f:0.0} s");
        }

        /// <summary>For when a picture looks wrong: what the game draws the air with, and which cameras are at it.</summary>
        private static string Lighting(Camera cam)
        {
            var cams = SceneSingleton<CameraStateManager>.i;
            string holes = "";
            try
            {
                var effects = AccessTools.Property(typeof(LevelInfo), "CloudExplosions").GetValue(NetworkSceneSingleton<LevelInfo>.i);
                foreach (object g in (IEnumerable)AccessTools.Property(effects.GetType(), "Groups").GetValue(effects))
                {
                    object d = AccessTools.Field(g.GetType(), "disruption").GetValue(g); float F(string n) => (float)AccessTools.Field(d.GetType(), n).GetValue(d); var p = (Vector3)AccessTools.Field(d.GetType(), "position").GetValue(d); var v = cam.WorldToViewportPoint(p);
                    holes += FormattableString.Invariant($" [{(v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f ? "seen " : "")}{v.z:0} m away, {p.GlobalY():0} m up: front {F("frontRadius"):0.####} first {F("initialRadius"):0.####} most {F("maxRadius"):0.####} speed {F("propagationSpeed"):0.####} age {F("age"):0.##}]");
                }
            }
            catch (Exception e) { holes = " " + e.Message; }
            holes += "; lights in the clouds:";
            foreach (VolumetricCloudLocalLight l in (IEnumerable)AccessTools.Field(typeof(VolumetricCloudLocalLight), "ActiveLights").GetValue(null))
                if (l != null && l.TryGetComponent<Light>(out var light) && light.isActiveAndEnabled) { var v = cam.WorldToViewportPoint(l.transform.position); holes += FormattableString.Invariant($" [{(v.z > 0f && v.x > 0f && v.x < 1f && v.y > 0f && v.y < 1f ? "seen " : "")}{l.transform.root.name} {v.z:0} m away, {l.transform.position.GlobalY():0} m up: {light.intensity:0.##} x {l.cloudInfluence:0.##}, reaches {light.range:0.##}]"); }
            return "holes in the clouds:" + holes + "; " + FormattableString.Invariant($"fog {RenderSettings.fog} {RenderSettings.fogDensity:0.000000} {RenderSettings.fogColor} sky {(RenderSettings.skybox != null ? RenderSettings.skybox.name : "none")} sun {(RenderSettings.sun != null && RenderSettings.sun.isActiveAndEnabled)} ambient {RenderSettings.ambientIntensity:0.00} {RenderSettings.ambientSkyColor} under water {cams.IsUnderwater()} state {cams.currentState?.GetType().Name} follows {(cams.followingUnit != null ? cams.followingUnit.name : "nobody")} camera {cam.transform.position} global {cam.transform.position.ToGlobalPosition()} manager {cams.transform.position} drawn by {string.Join("+", Camera.allCameras.Select(c => c.name + ":" + c.nearClipPlane.ToString("0.0") + "-" + c.farClipPlane.ToString("0")))}");
        }

        /// <summary>Where that is in the picture (parts of it, from the left and from below), whether in front of the camera at all, how far away; and the number.</summary>
        private static string Tracked(Camera cam, Vector3 at, float number) { var p = cam.WorldToViewportPoint(at); return FormattableString.Invariant($"{p.x:0.00000} {p.y:0.00000} {p.z:0.0} {number:0.0}"); }

        /// <summary>What is on the screen, to be compared with another time. (The clock has to stand still.)</summary>
        private IEnumerator Shown(string name, Action<Color32[]> then)
        {
            for (int i = 0; i < 15; i++) yield return null;
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            then(tex.GetPixels32());
            File.WriteAllBytes(Path.Combine(_dir, name.Replace(' ', '_') + ".jpg"), tex.EncodeToJPG(85));
            Destroy(tex);
        }

        /// <summary>How far one picture is from another: on average, of 255, and which part of it (of 1) is clearly different.</summary>
        private static (float mean, float part) Apart(Color32[] a, Color32[] b)
        {
            if (a.Length != b.Length) return (255f, 1f);
            long sum = 0; int much = 0;
            for (int i = 0; i < a.Length; i++) { int d = Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b); sum += d; if (d > 45) much++; }
            return (sum / 3f / a.Length, much / (float)a.Length);
        }

        /// <summary>"cinematic": what a player can switch on is switched on and off again in flight. What it costs; and afterwards everything has to be as it was.</summary>
        private IEnumerator CinematicTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Star(def, hq, home, sets, 600f, (x, _) => a = x);
            if (a == null) yield break;
            LightProfile.Rest(true);
            var look = GetComponent<CinemaProfile>();
            bool quick = CinemaProfile.Quick;
            CinemaProfile.Quick = false;
            IEnumerator Costs(string what, float seconds)
            {
                yield return new WaitForSecondsRealtime(3f);
                var l = new List<float>();
                for (float end = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < end;) { yield return null; l.Add(Time.unscaledDeltaTime * 1000f); }
                l.Sort();
                yield return Screen("cinematic " + what);
                Line($"  {what}: a picture takes {l[l.Count / 2]:0.0} ms, {1000f / l[l.Count / 2]:0} a second; {UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576f:0} MB on the graphics card");
            }
            // never larger than the graphics card can hold
            var cards = new (float gb, int w, int h, float least, float most)[] { (12f, 2560, 1440, 1.5f, 1.5f), (8f, 2560, 1440, 1.5f, 1.5f), (8f, 3840, 2160, 1.3f, 1.45f), (6f, 1920, 1080, 1.5f, 1.5f), (6f, 2560, 1440, 1.3f, 1.45f), (10f, 3840, 2160, 1.5f, 1.5f), (6f, 3840, 2160, 1f, 1f), (4f, 1920, 1080, 1f, 1f) };
            Line("  how much larger: " + string.Join("; ", cards.Select(c => $"{c.gb} GB, {c.w} x {c.h}: {CinemaProfile.Fits(c.gb, c.w, c.h):0.00}")) + $"; here, {SystemInfo.graphicsMemorySize / 1024f:0.0} GB, {UnityEngine.Screen.width} x {UnityEngine.Screen.height}: {CinemaProfile.Fits(SystemInfo.graphicsMemorySize / 1024f, UnityEngine.Screen.width, UnityEngine.Screen.height):0.00}");
            if (cards.Any(c => CinemaProfile.Fits(c.gb, c.w, c.h) is var f && (f < c.least || f > c.most))) Fail("the cinematic graphics are too large for some graphics cards, or too small");
            // "clouds": how fine they have to be: what each step costs, and what one can see of it
            if (Plugin.SelfTestParts.Value.Contains("clouds"))
            {
                foreach (var (where, cover, below) in new[] { ("above them", 0.33f, 900f), ("among them", 0.55f, -100f) })
                {
                    Time.timeScale = 1f;
                    Sky(17.2f, cover, a.GlobalPosition().y - below);
                    yield return new WaitForSeconds(2f);
                    Time.timeScale = 0f;
                    Color32[] best = null!;
                    Plugin.Cinematic.Value = true;
                    foreach (var (step, most) in new[] { (10f, 2048), (20f, 1024), (30f, 1024), (45f, 900) })
                    {
                        (CinemaProfile.Steps, CinemaProfile.Most) = (step, most);
                        yield return new WaitForSecondsRealtime(1.2f);
                        var l = new List<float>();
                        for (float end = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < end;) { yield return null; l.Add(Time.unscaledDeltaTime * 1000f); }
                        l.Sort();
                        Color32[] now = null!;
                        yield return Shown($"clouds {where} {step:0}", p => now = p);
                        best ??= now;
                        var (mean, part) = Apart(best, now);
                        Line($"  [clouds] {where}, steps of {step:0} m, {most} at most: a picture takes {l[l.Count / 2]:0.0} ms; {mean:0.00} of 255 from the finest, {part * 100f:0.0} % clearly different");
                    }
                    Plugin.Cinematic.Value = false;
                    yield return new WaitForSecondsRealtime(1f);
                }
                Time.timeScale = 1f;
                yield break;
            }
            // how much memory it takes, by how large the picture is ("sizes": read off the graphics card from outside)
            if (Plugin.SelfTestParts.Value.Contains("sizes"))
            {
                float card = CinemaProfile.Card, larger = CinemaProfile.Larger;
                CinemaProfile.Card = 1000f;
                foreach (float size in new[] { 0f, 1f, 1.5f, 2f })
                {
                    if (size > 0f) CinemaProfile.Larger = size;
                    Plugin.Cinematic.Value = size > 0f;
                    yield return new WaitForSecondsRealtime(9f);
                    Line($"  [size] {DateTime.Now:HH:mm:ss} {(size > 0f ? $"cinematic, {size} times as large: {UnityEngine.Screen.width * size:0} x {UnityEngine.Screen.height * size:0}" : $"as the player has it: {UnityEngine.Screen.width} x {UnityEngine.Screen.height}")}");
                }
                (CinemaProfile.Card, CinemaProfile.Larger, Plugin.Cinematic.Value) = (card, larger, false);
                yield return new WaitForSecondsRealtime(2f);
            }
            // on in the main menu, before there is any sky, and off in a mission: that goes back to what the player has chosen, too
            var level = NetworkSceneSingleton<LevelInfo>.i;
            bool chosen = PlayerSettings.graphics.VolumetricClouds;
            level.SetCloudRenderingMode(!chosen);
            Plugin.Cinematic.Value = true;
            yield return new WaitForSecondsRealtime(1f);
            if (!level.useVolumetricClouds) Fail("no volumetric clouds in the cinematic graphics");
            Plugin.Cinematic.Value = false;
            yield return new WaitForSecondsRealtime(1f);
            Line($"  volumetric clouds: chosen {chosen}, afterwards {level.useVolumetricClouds}");
            if (level.useVolumetricClouds != chosen) Fail("the clouds aren't as the player has chosen");
            // and who has something set even better keeps it
            float shapes = QualitySettings.lodBias;
            QualitySettings.lodBias = 20f;
            Plugin.Cinematic.Value = true;
            yield return new WaitForSecondsRealtime(1f);
            float then = QualitySettings.lodBias;
            Plugin.Cinematic.Value = false;
            yield return new WaitForSecondsRealtime(1f);
            Line($"  shapes set to 20, better than the best: {then} with the cinematic graphics, {QualitySettings.lodBias} afterwards");
            if (then != 20f || QualitySettings.lodBias != 20f) Fail("the cinematic graphics make something worse than it was");
            QualitySettings.lodBias = shapes;
            yield return Costs("before", 2f);
            for (int round = 1; round <= 2; round++)
            {
                Plugin.Cinematic.Value = true;
                yield return new WaitForSecondsRealtime(1f);
                if (!CinemaProfile.On) Fail("the cinematic graphics don't come on");
                var other = look.Changed(); var worse = look.Worse();
                if (worse.Count > 0) Fail($"worse than the player has it: {string.Join(", ", worse)}");
                if (round == 1) yield return Costs("on", 4f);
                Plugin.Cinematic.Value = false;
                yield return new WaitForSecondsRealtime(1f);
                if (CinemaProfile.On) Fail("the cinematic graphics don't go off");
                if (round == 1) foreach (string c in other) Line("    " + c);
                var left = look.Changed();
                Line($"  round {round}: {look.Touched} settings, {other.Count} of them made better; {left.Count} not as before{(left.Count > 0 ? ": " + string.Join(", ", left) : "")}");
                if (other.Count < 20) Fail("the cinematic graphics change hardly anything");
                if (left.Count > 0) Fail("the graphics aren't as they were before");
            }
            // and it has to look as before, too: one and the same moment, compared
            Time.timeScale = 0f;
            yield return new WaitForSecondsRealtime(1.5f);
            Color32[] first = null!, second = null!;
            yield return Shown("cinematic same moment 1", p => first = p);
            Plugin.Cinematic.Value = true;
            yield return new WaitForSecondsRealtime(1f);
            Plugin.Cinematic.Value = false;
            yield return new WaitForSecondsRealtime(1f);
            yield return Shown("cinematic same moment 2", p => second = p);
            Time.timeScale = 1f;
            var (apart, clearly) = Apart(first, second);
            Line($"  one and the same moment before and after: {apart:0.00} of 255 apart on average, {clearly * 100f:0.0} % clearly different");
            if (clearly > 0.01f || apart > 2f) Fail("after the cinematic graphics the game draws something else than before");
            yield return Costs("after", 2f);
            yield return Aimed(a, hq);
            CinemaProfile.Quick = quick;
            LightProfile.Rest(false);
            Release();
        }

        /// <summary>
        /// With something selected the target camera draws, too, a smaller picture than the screen's. With the cinematic graphics on, off and on again there once was nothing left of it but the
        /// clouds, on black: Unity went on with plans made for other sizes (CinemaProfile.Anew). "planless": without what is done about it, to see that this finds it.
        /// </summary>
        private IEnumerator Aimed(Aircraft a, FactionHQ hq)
        {
            CinemaProfile.Stale = Plugin.SelfTestParts.Value.Contains("planless");
            var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var ahead = Ground(a.transform.position + Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized * 7000f);
            var truck = Encyclopedia.i.TryGetPrefab("MBT", out var prefab) ? NetworkSceneSingleton<Spawner>.i.SpawnVehicle(prefab, (ahead + Vector3.up).ToGlobalPosition(), Quaternion.identity, Vector3.zero, foe, "self-test target", 1f, true, null!) : null;
            yield return new WaitForSecondsRealtime(1f);
            if (truck == null) { Fail("no target for the target camera"); yield break; }
            hq.RpcUpdateTrackingInfo(truck.persistentID);
            // (it is only on for who sits in the cockpit)
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SwitchState(cams.cockpitState);
            yield return new WaitForSecondsRealtime(0.5f);
            a.weaponManager.ClearTargetList(); a.weaponManager.AddTargetList(truck);
            yield return new WaitForSecondsRealtime(1.5f);
            var its = a.targetCam != null ? (Camera)AccessTools.Field(typeof(TargetCam), "cam").GetValue(a.targetCam) : null;
            Line($"  selected: {a.weaponManager.GetTargetList().Count}; the target camera: {(its == null ? "none" : $"{(its.isActiveAndEnabled ? "on" : "off")}, draws into {(its.targetTexture != null ? $"{its.targetTexture.name} {its.targetTexture.width} x {its.targetTexture.height}" : "the screen")}, {its.pixelWidth} x {its.pixelHeight}")}; seen from {SceneSingleton<CameraStateManager>.i.currentState?.GetType().Name}");
            if (its == null || !its.isActiveAndEnabled || its.targetTexture == null) { Fail("the target camera isn't on"); yield break; }
            // how much of what it draws is quite black, and how large it is
            float Dark()
            {
                var from = its.targetTexture; var small = RenderTexture.GetTemporary(160, 160, 0, RenderTextureFormat.ARGB32); Graphics.Blit(from, small);
                var was = RenderTexture.active; RenderTexture.active = small; var tex = new Texture2D(160, 160, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, 160, 160), 0, 0); RenderTexture.active = was; RenderTexture.ReleaseTemporary(small);
                var p = tex.GetPixels32(); Destroy(tex);
                return p.Count(c => c.r + c.g + c.b < 9) / (float)p.Length;
            }
            float before = 0f, most = 0f; int unfit = _unfit;
            foreach (var (how, on) in new[] { ("before", false), ("on", true), ("off", false), ("on again", true), ("off again", false), ("on once more", true), ("off at the end", false) })
            {
                Plugin.Cinematic.Value = on;
                hq.RpcUpdateTrackingInfo(truck.persistentID);
                yield return new WaitForSecondsRealtime(1.4f);
                yield return new WaitForEndOfFrame();
                float dark = Dark();
                if (how == "before") before = dark; else most = Mathf.Max(most, dark);
                Line($"  the target camera ({its.targetTexture.width} x {its.targetTexture.height}), {how}: {dark * 100f:0.0} % black; {_unfit - unfit} pictures drawn after a plan that doesn't fit; planned anew {CinemaProfile.Planned} times");
            }
            yield return Screen("cinematic target camera");
            a.weaponManager.ClearTargetList();
            cams.SwitchState(cams.orbitState);
            CinemaProfile.Stale = false;
            if (most > before + 0.1f) Fail($"with the cinematic graphics {most * 100f:0} % of the target camera's picture are black");
        }

        // ---------- and their sound ----------

        /// <summary>
        /// "ear" among the parts: the same takes once more, but as they go, with nothing drawn finely; and what is heard where the camera is. (While a film is drawn the
        /// game is much slower than its sound.) The arm's noises are noted in both, to lay one over the other.
        /// </summary>
        private static bool Listening => Taking && Plugin.SelfTestParts.Value.Split(',').Any(p => p.Trim() == "ear");

        private IEnumerator Listen(string name, float seconds, Func<float, View> path, float slow, Func<bool>? until)
        {
            string folder = Path.Combine(_dir, "take_" + name);
            Directory.CreateDirectory(folder);
            var its = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).FirstOrDefault(l => l.isActiveAndEnabled);
            if (its == null) { Fail("the game has no ear"); yield break; }
            its.enabled = false;
            var listener = new GameObject("Self-test ear").AddComponent<AudioListener>();
            listener.transform.SetParent(its.transform, false);
            var ear = listener.gameObject.AddComponent<Ear>();
            var rig = new Rig(null);
            Loud(aircraft: true, music: false);
            float scale = Time.timeScale, from = Time.unscaledTime;
            Time.timeScale = slow;
            void Place() { Pull(); var v = path(Time.unscaledTime - from); rig.Point(v.Eye, Quaternion.LookRotation(v.At - v.Eye, Vector3.up), v.Fov); }
            Application.onBeforeRender += Place;
            var marks = new List<string>();
            BaySound.Heard = (what, _) => marks.Add(FormattableString.Invariant($"{Time.unscaledTime - from:0.000} {what}"));
            TestPilot.Blown = (at, yield_) => { float far = Vector3.Distance(at, rig.Cam.transform.position); if (far < 9000f) marks.Add(FormattableString.Invariant($"{Time.unscaledTime - from:0.000} bang {far:0} m {yield_:0.##} kg")); };
            ear.Again();
            from = Time.unscaledTime;
            while (Time.unscaledTime - from < seconds && (until == null || !until())) yield return null;
            float lasted = Time.unscaledTime - from, top = ear.Save(Path.Combine(folder, "sound.wav"));
            (BaySound.Heard, TestPilot.Blown) = (null, null);
            File.WriteAllLines(Path.Combine(folder, "marks.txt"), marks);
            Application.onBeforeRender -= Place;
            Time.timeScale = scale;
            rig.GiveBack();
            Destroy(listener.gameObject);
            its.enabled = true;
            Line($"  heard {name}: {lasted:0.0} s, loudest {top:0.00}");
        }

        /// <summary>What is to be heard: what flies, or the game's music; never the warnings in the cockpit. In the running game only: the player's volumes stay as they are.</summary>
        private static void Loud(bool aircraft, bool music)
        {
            var mixer = (UnityEngine.Audio.AudioMixer)AccessTools.Field(typeof(AudioMixerVolume), "_mixer").GetValue(SoundManager.i.Volumes);
            foreach (string c in new[] { AudioMixerVolume.Interface, AudioMixerVolume.Menu, AudioMixerVolume.RadarWarning, AudioMixerVolume.MissileAlert, AudioMixerVolume.JammedNoise }) mixer.SetFloat(c, -80f);
            foreach (string c in new[] { AudioMixerVolume.Effects, AudioMixerVolume.Internal }) mixer.SetFloat(c, aircraft ? 0f : -80f);
            mixer.SetFloat(AudioMixerVolume.Music, music ? 0f : -80f);
            mixer.SetFloat(AudioMixerVolume.Master, music ? -3f : -11f);        // (room for an explosion near by)
        }

        /// <summary>"scene clips": which sounds of its own the game has loaded; "clip NAME": that one by itself, as it is, to lay it where in a film something bursts.</summary>
        private IEnumerator Clips()
        {
            var all = Resources.FindObjectsOfTypeAll<AudioClip>().Where(c => c != null && c.length > 0.2f).GroupBy(c => c.name).Select(g => g.First()).OrderBy(c => c.name).ToList();
            Line("  the game's sounds: " + string.Join("; ", all.Select(c => $"{c.name} {c.length:0.0}")));
            var its = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).FirstOrDefault(l => l.isActiveAndEnabled);
            if (its == null) yield break;
            float scale = Time.timeScale;
            Time.timeScale = 0f;
            foreach (string name in Plugin.SelfTestParts.Value.Split(',').Select(p => p.Trim()).Where(p => p.StartsWith("clip ")).Select(p => p.Substring(5)))
            {
                var clip = all.FirstOrDefault(c => string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase));
                if (clip == null) { Line($"  no sound {name}"); continue; }
                its.enabled = false;
                foreach (var s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None)) if (s.isPlaying) s.Pause();
                var listener = new GameObject("Self-test ear").AddComponent<AudioListener>();
                var ear = listener.gameObject.AddComponent<Ear>();
                Loud(aircraft: true, music: true);
                var player = new GameObject("Self-test clip").AddComponent<AudioSource>();
                (player.clip, player.outputAudioMixerGroup, player.spatialBlend, player.ignoreListenerPause, player.volume) = (clip, SoundManager.i.MusicMixer, 0f, true, 0.7f);
                yield return new WaitForSecondsRealtime(0.4f);
                ear.Again();
                player.Play();
                yield return new WaitForSecondsRealtime(Mathf.Min(clip.length, 12f) + 0.2f);
                string folder = Path.Combine(_dir, "take_clip_" + clip.name.Replace(' ', '_'));
                Directory.CreateDirectory(folder);
                Line($"  heard {clip.name}, {clip.length:0.0} s: loudest {ear.Save(Path.Combine(folder, "sound.wav")):0.00}");
                Destroy(player.gameObject);
                Destroy(listener.gameObject);
                its.enabled = true;
            }
            Time.timeScale = scale;
        }

        /// <summary>"trailer music": what music the game has; "music 2": the second of it, by itself.</summary>
        private IEnumerator Music()
        {
            var all = Resources.FindObjectsOfTypeAll<AudioClip>().Where(c => c != null && c.length > 40f).OrderBy(c => c.name).ToList();
            for (int i = 0; i < all.Count; i++) Line($"  music {i + 1}: {all[i].name}, {all[i].length:0} s");
            // which of it belongs to this map: what it plays at the start and with the first tactical and strategic weapons, and over certain places
            var level = NetworkSceneSingleton<LevelInfo>.i;
            string Named(AudioClip? c) => c == null ? "-" : $"\"{c.name}\" ({c.length:0} s)";
            if (level != null && level.LoadedMapSettings != null)
                foreach (var side in FactionRegistry.HQLookup.Values.Where(h => h != null && h.faction != null).Select(h => h.faction).Distinct())
                    Line($"  {level.LoadedMapSettings.name}, {side.factionName}: start {Named(level.LoadedMapSettings.GetStartMusic(side))}, tactical {Named(level.LoadedMapSettings.GetTacticalMusic(side))}, strategic {Named(level.LoadedMapSettings.GetStrategicMusic(side))}");
            foreach (var m in Resources.FindObjectsOfTypeAll<MapSettings>()) Line($"  map {m.name}{(m == level?.LoadedMapSettings ? " (this one)" : "")}");
            foreach (var m in Resources.FindObjectsOfTypeAll<MusicArea>()) Line($"  music area {m.name} at {m.transform.GlobalPosition().ToString()}: {Named((AccessTools.Field(typeof(MusicArea), "musicSource").GetValue(m) as AudioSource)?.clip)}");
            foreach (var d in Resources.FindObjectsOfTypeAll<DynamicMusic>()) Line($"  dynamic music {d.name}: {string.Join(", ", ((System.Array)AccessTools.Field(typeof(DynamicMusic), "layers").GetValue(d)).Cast<object>().Select(l => Named(AccessTools.Field(l.GetType(), "clip").GetValue(l) as AudioClip)))}");
            foreach (var d in FindObjectsByType<DynamicMusic>(FindObjectsSortMode.None)) { d.enabled = false; foreach (var s in d.GetComponentsInChildren<AudioSource>(true)) s.Stop(); }
            var its = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).FirstOrDefault(l => l.isActiveAndEnabled);
            for (int i = 0; i < all.Count && its != null; i++)
            {
                if (!Plugin.SelfTestParts.Value.Split(',').Any(p => p.Trim() == $"music {i + 1}")) continue;
                its.enabled = false;
                var listener = new GameObject("Self-test ear").AddComponent<AudioListener>();
                var ear = listener.gameObject.AddComponent<Ear>();
                Loud(aircraft: false, music: true);
                var player = new GameObject("Self-test music").AddComponent<AudioSource>();
                (player.clip, player.outputAudioMixerGroup, player.spatialBlend, player.ignoreListenerPause) = (all[i], SoundManager.i.MusicMixer, 0f, true);
                player.Play();
                yield return new WaitForSecondsRealtime(0.2f);
                ear.Again();
                player.time = 0f;
                yield return new WaitForSecondsRealtime(Mathf.Min(all[i].length, 130f));
                string folder = Path.Combine(_dir, $"take_music_{i + 1}");
                Directory.CreateDirectory(folder);
                Line($"  heard {all[i].name}: loudest {ear.Save(Path.Combine(folder, "sound.wav")):0.00}");
                Destroy(player.gameObject);
                Destroy(listener.gameObject);
                its.enabled = true;
            }
        }
    }
}

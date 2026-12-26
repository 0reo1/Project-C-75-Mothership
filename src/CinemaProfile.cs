// The opposite of the light profile: the game drawn as well as it can be, for pictures and films, and better than its own menu allows: all of it up to half as
// large again, and made smaller; shadows of 8192 pixels, that are sharp near by; every shape and every texture at its finest, however far away; trees half as far again;
// the volumetric clouds at the full resolution. Nothing may come out worse than the player has it.
// Switched with "CinematicGraphics", or with a key of your choice while the game runs ("CinematicKey"). The self-test has it for its pictures (SelfTestFilm.cs).
// All of it is set in the running game only. Nothing goes into the game's settings, and switched off everything is as it was.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Effects;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal sealed class CinemaProfile : MonoBehaviour
    {
        /// <summary>The self-test asks for it.</summary>
        internal static bool Wanted;
        /// <summary>How far shadows reach (m): the less far, the sharper they are. 0: as for a Mercator seen from outside, or as far as the player has it.</summary>
        internal static float Shadows;
        /// <summary>How much larger the picture is drawn than it is shown, if the graphics card has room for that.</summary>
        internal static float Larger = 1.5f;
        /// <summary>The graphics card's memory (GB).</summary>
        internal static float Card = SystemInfo.graphicsMemorySize / 1024f;
        /// <summary>
        /// And if it hasn't, less. Measured: 2.4 GB and 0.21 more for each million pixels, that is 3.2 for 2560 x 1440, 4.1 for half as large again and 5.5 for twice as
        /// large. Two more are for larger missions and for other programs.
        /// </summary>
        internal static float Fits(float gigabytes, int width, int height) => Mathf.Clamp(Mathf.Sqrt(Mathf.Max(0f, (gigabytes - 4.5f) / 0.213f) * 1e6f / Mathf.Max(1f, (float)width * height)), 1f, Mathf.Max(1f, Larger));
        /// <summary>The clouds' resolution, as a part of the picture's.</summary>
        internal static float Clouds = 1f;
        /// <summary>
        /// In how small steps they are looked through (m), and in how many at most. (Finer ones cost a lot and nobody sees them: with 10 and 2048 a picture took 88 ms
        /// instead of 50, and was 1.2 of 255 different.) Those who have set finer ones keep them.
        /// </summary>
        internal static float Steps = 20f;
        internal static int Most = 1024;
        /// <summary>For a draft: the same look, but not so fine, and with room for others on the graphics card.</summary>
        internal static bool Quick;
        internal static bool On { get; private set; }

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private readonly Dictionary<string, Action> _back = new Dictionary<string, Action>();
        private readonly Dictionary<string, (object? before, Func<object?> now)> _were = new Dictionary<string, (object?, Func<object?>)>();
        private readonly Dictionary<string, object?> _ours = new Dictionary<string, object?>();
        private (int, int, int, bool, float, int, int)? _menu;
        private float _next;
        private bool _failed;

        private void Update()
        {
            if (_back.Count > 0 || _sizes != default) Anew();
            var key = Plugin.CinematicKey.Value;
            if (key != KeyCode.None && !Wheel.Typing && Input.GetKeyDown(key)) Plugin.Cinematic.Value = !Plugin.Cinematic.Value;
            bool on = (Wanted || Plugin.Cinematic.Value) && !_failed && !GameManager.IsHeadless;
            if (!on && !On) return;
            if (on == On && Time.unscaledTime < _next) return;                  // (the game sets some of it anew now and then)
            _next = Time.unscaledTime + 0.5f;
            Apply(on);
        }

        internal void Apply(bool on)
        {
            try
            {
                if (on) Finest(); else AsItWas();
                if (on != On) Plugin.Log.LogInfo(on ? $"Cinematic graphics on: {string.Join(", ", _back.Keys)}" : "Cinematic graphics off");
                On = on;
            }
            catch (Exception e)
            {
                _failed = true;
                Plugin.Log.LogWarning($"The cinematic graphics don't work: {e}");
                AsItWas();
                On = false;
            }
        }

        /// <summary>For the self-test: what of all that was changed isn't as it was before.</summary>
        internal List<string> Changed() => _were.Where(w => !Equals(w.Value.now(), w.Value.before)).Select(w => $"{w.Key} ({w.Value.before} -> {w.Value.now()})").ToList();
        internal int Touched => _were.Count;
        /// <summary>And what has come out worse than the player had it: nothing may.</summary>
        internal List<string> Worse() => _were.Select(w => (w.Key, before: Number(w.Value.before), now: Number(w.Value.now())))
            .Where(w => Finer.Any(w.Key.EndsWith) ? w.now > w.before : w.now < w.before).Select(w => $"{w.Key} ({w.before} -> {w.now})").ToList();
        /// <summary>Of these less is better.</summary>
        private static readonly string[] Finer = { "textures", "nearest shapes", " steps", " stride", " depth" };

        private void AsItWas()
        {
            foreach (var b in _back.Values.ToList()) try { b(); } catch { /* what isn't there any more needs nothing put back */ }
            if (_back.Count == 0) return;
            _back.Clear();
            _ours.Clear();
            // (what the player has changed in the game's menu meanwhile counts, even if that was to the very value it had here)
            try { if (_menu is { } then && Menu() is { } menu && !then.Equals(menu)) AccessTools.Method(typeof(GraphicsHelper), "ApplyAll")?.Invoke(PlayerSettings.graphics, null); }
            catch (Exception e) { Plugin.Log.LogInfo($"The game's graphics settings weren't set anew: {e.GetBaseException().Message}"); }
            _menu = null;
            try { Fresh(); } catch (Exception e) { Plugin.Log.LogInfo($"The clouds' size didn't begin anew: {e.GetBaseException().Message}"); }     // (the game is closing)
        }

        /// <summary>What the player has chosen in the game's menu; the game reads it some seconds after its start.</summary>
        private static (int, int, int, bool, float, int, int)? Menu() => PlayerSettings.graphics is { } g ? (g.MipmapLevel, g.ShadowQuality, g.ShadowDistance, g.SoftShadows, g.LodBias, g.AntiAliasing, g.MaxLights) : ((int, int, int, bool, float, int, int)?)null;

        /// <summary>
        /// The game's clouds are drawn into pictures that Unity keeps as large as the largest ever asked for; as soon as they are drawn coarser than the rest and
        /// not all of such a picture is used, only a corner of the screen gets its clouds right. So their size begins anew.
        /// </summary>
        private static void Fresh() => AccessTools.Method(Handles, "ResetReferenceSize", new[] { typeof(int), typeof(int) })?.Invoke(null, new object[] { Screen.width, Screen.height });

        private static readonly Type Handles = AccessTools.TypeByName("UnityEngine.Rendering.RTHandles");
        private static readonly Func<int>? Wide = Size("maxWidth"), High = Size("maxHeight");
        private static Func<int>? Size(string which) => Handles != null && AccessTools.PropertyGetter(Handles, which) is { } m ? (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), m) : null;
        private (int, int) _sizes;
        /// <summary>
        /// Unity draws each camera's picture after a plan, and keeps the plans, with the sizes in them; that those have changed since, it doesn't notice. What was drawn after such a plan
        /// then had its clouds and nothing else, on black (the picture of the target camera, for one, which is smaller than the screen's). So whenever the sizes have changed, it has to
        /// make its plans anew.
        /// </summary>
        private void Anew()
        {
            if (Wide == null || High == null || Stale) return;
            var now = (Wide(), High());
            if (now == _sizes) return;
            _sizes = now;
            try
            {
                var graph = AccessTools.Field(AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalRenderPipeline"), "s_RenderGraph")?.GetValue(null);
                var plans = graph == null ? null : AccessTools.Field(graph.GetType(), "m_CompilationCache")?.GetValue(graph);
                if (plans != null) AccessTools.Method(plans.GetType(), "Clear").Invoke(plans, null);
                Planned++;
            }
            catch (Exception e) { Plugin.Log.LogInfo($"The plans for the pictures stay as they are: {e.GetBaseException().Message}"); }
        }
        /// <summary>For the self-test: how often that was needed. And whether it does without, to see what then happens.</summary>
        internal static int Planned;
        internal static bool Stale;

        /// <summary>
        /// To the best value, and how it was is kept. Whoever has set something even better (another mod may go further than the game's menu) keeps that. The
        /// self-test's camera has its own ideas of what it needs.
        /// </summary>
        private void Put<T>(string name, Func<T> now, Action<T> set, T best)
        {
            var is_ = now();
            // (not what it was here last: the game has only now read the player's settings, or he has just changed one. Then that is what it goes back to)
            if (!_back.ContainsKey(name) || !Equals(is_, _ours[name])) (_back[name], _were[name]) = (() => set(is_), (is_, () => now()));
            object? aim = best, before = _were[name].before;
            if (!Wanted && !Quick && Number(before) is float b && Number(best) is float w && (Finer.Any(name.EndsWith) ? b < w : b > w)) aim = before;
            if (!Equals(is_, aim)) set((T)aim!);
            _ours[name] = now();
        }
        private static float? Number(object? of) => of is float f ? f : of is int i ? i : (float?)null;

        private static FieldInfo? Field(object of, string name)
        {
            for (var t = of.GetType(); t != null; t = t.BaseType) if (t.GetField(name, Any) is { } f) return f;
            return null;
        }

        /// <summary>The same for a field or a property that need not be there; numbers stand for the values of an enumeration.</summary>
        private void Put(string name, object? of, string field, object best)
        {
            if (of == null) return;
            object Fit(Type to) => to.IsEnum ? Enum.ToObject(to, best) : Convert.ChangeType(best, to, System.Globalization.CultureInfo.InvariantCulture);
            if (Field(of, field) is { } f) Put(name, () => f.GetValue(of), v => f.SetValue(of, v), f.FieldType.IsPrimitive || f.FieldType.IsEnum ? Fit(f.FieldType) : best);
            else if (AccessTools.Property(of.GetType(), field) is { CanRead: true, CanWrite: true } p) Put(name, () => p.GetValue(of), v => p.SetValue(of, v), p.PropertyType.IsPrimitive || p.PropertyType.IsEnum ? Fit(p.PropertyType) : best);
        }

        private void Finest()
        {
            if (_back.Count == 0) _menu = Menu();
            Put("textures", () => QualitySettings.globalTextureMipmapLimit, v => QualitySettings.globalTextureMipmapLimit = v, Quick ? 1 : 0);
            Put("shapes", () => QualitySettings.lodBias, v => QualitySettings.lodBias = v, 14f);
            Put("nearest shapes", () => QualitySettings.maximumLODLevel, v => QualitySettings.maximumLODLevel = v, 0);
            Put("particles", () => QualitySettings.particleRaycastBudget, v => QualitySettings.particleRaycastBudget = v, 4096);
            Put("soft particles", () => QualitySettings.softParticles, v => QualitySettings.softParticles = v, true);
            Put("skins", () => QualitySettings.skinWeights, v => QualitySettings.skinWeights = v, SkinWeights.Unlimited);
            if (!_back.ContainsKey("slanted")) { var was = QualitySettings.anisotropicFiltering; _back["slanted"] = () => { QualitySettings.anisotropicFiltering = was; GraphicsHelper.SetAnisotropic(PlayerSettings.graphics.AnisotropicFiltering); }; }
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            Texture.SetGlobalAnisotropicFilteringLimits(16, 16);

            // the pipeline: smoothing, shadows, light
            object? pipeline = GraphicsSettings.currentRenderPipeline;
            Put("smooth edges", pipeline, "msaaSampleCount", Quick ? 4 : 8);
            Put("larger", pipeline, "renderScale", Fits(Card, Screen.width, Screen.height));
            Put("colours", pipeline, "m_HDRColorBufferPrecision", 1);            // (64 bits instead of 32: no steps in a sky)
            Put("grading", pipeline, "m_ColorGradingLutSize", 65);
            Put("shadows", pipeline, "m_MainLightShadowmapResolution", Quick ? 2048 : 8192);
            Put("shadows' parts", pipeline, "shadowCascadeCount", 4);
            Put("shadows' edges", pipeline, "m_SoftShadowsSupported", true);
            Put("shadows' reach", pipeline, "shadowDistance", Shadows > 0f ? Shadows : 2500f);
            float wide = Mathf.Max(2500f, pipeline != null && AccessTools.Property(pipeline.GetType(), "shadowDistance")?.GetValue(pipeline) is float d ? d : 0f);
            // (the first part ends at 125 m, the second at 375, the third at 1000; somewhat later if they reach very far)
            if (pipeline != null) Put("shadows' split", pipeline, "m_Cascade4Split", new Vector3(Mathf.Max(125f / wide, 0.02f), Mathf.Max(375f / wide, 0.08f), Mathf.Max(1000f / wide, 0.25f)));
            Put("lights", pipeline, "maxAdditionalLightsCount", 8);
            Put("sun", () => UnityGraphicsBullshit.MainLightCastShadows, v => UnityGraphicsBullshit.MainLightCastShadows = v, true);

            // the clouds: each of the game's kinds of them made finer, whichever the player has chosen
            foreach (var q in Resources.FindObjectsOfTypeAll<VolumetricCloudQualitySettings>())
            {
                string which = $"clouds ({q.name}) ";
                Put(which + "size", () => q.renderScale, v => q.renderScale = v, Quick ? 0.5f : Clouds);
                // (the menu's highest level has steps of 10 m, and keeps them)
                Put(which + "steps", () => q.rayStep, v => q.rayStep = v, Quick ? 90f : Steps);
                Put(which + "most", () => q.maxRaymarchSteps, v => q.maxRaymarchSteps = v, Quick ? 512 : Most);
                Put(which + "stride", () => q.maxRaymarchStride, v => q.maxRaymarchStride = v, 2);
                Put(which + "sun", () => q.shadowSteps, v => q.shadowSteps = v, 16);
                Put(which + "shadow", () => q.shadowResolution, v => q.shadowResolution = v, Quick ? 512 : 2048);
                Put(which + "lights", () => q.maxShadowedLocalLights, v => q.maxShadowedLocalLights = v, 8);
                Put(which + "depth", () => q.cloudDepthPixelSize, v => q.cloudDepthPixelSize = v, 6);
                Put(which + "slices", () => q.cloudDepthSlices, v => q.cloudDepthSlices = v, Quick ? 48 : 96);
            }
            // (each mission has them on or off by itself; back to what the player has chosen, whatever it was when this was switched on)
            if (NetworkSceneSingleton<LevelInfo>.i is LevelInfo level && level != null && !level.useVolumetricClouds) level.SetCloudRenderingMode(true);
            _back["volumetric clouds"] = () => { if (NetworkSceneSingleton<LevelInfo>.i is LevelInfo now && now != null) now.SetCloudRenderingMode(PlayerSettings.graphics.VolumetricClouds); };

            // the dark of corners and seams
            if (AccessTools.TypeByName("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion") is { } corners)
                foreach (var c in Resources.FindObjectsOfTypeAll(corners))
                    if (Field(c, "m_Settings")?.GetValue(c) is { } s)
                    {
                        string which = "corners " + c.GetInstanceID() + " ";
                        Put(which + "size", s, "Downsample", false); Put(which + "samples", s, "Samples", 0); Put(which + "blur", s, "BlurQuality", 0); Put(which + "normals", s, "NormalSamples", 2);
                    }

            // trees and grass. (The game's own setting goes to twice the distance, and would be saved.)
            if (PlayerSettings.DetailSettings is { } detail) { Put("trees", detail, "_treeRangeMultiplier", 3f); Put("grass", detail, "_grassEnabled", true); }

            // the glow of what is bright, finely spread
            var manager = SceneSingleton<CameraStateManager>.i;
            if (manager != null && AccessTools.Method(typeof(CameraStateManager), "GetPostProcessVolume")?.Invoke(manager, null) is { } volume && AccessTools.Property(volume.GetType(), "profile")?.GetValue(volume) is { } profile
                && Field(profile, "components")?.GetValue(profile) is IEnumerable all)
                foreach (var c in all)
                    if (c != null && c.GetType().Name == "Bloom")
                        foreach (var (field, best) in new (string, object)[] { ("highQualityFiltering", true), ("maxIterations", 8) })
                            if (Field(c, field)?.GetValue(c) is { } p) { Put("glow " + field, p, "m_Value", best); Put("glow's " + field, p, "m_OverrideState", true); }
        }

        private void OnDestroy() { if (On) { On = false; AsItWas(); } }
    }
}

// While the self-test runs, the game is drawn as cheaply as it can be ("SelfTestLight"), so that several copies of it can run side by side
// on one computer: coarse textures, a small picture blown up, no shadows, no volumetric clouds, no smoothing of edges, simple shapes, no
// more than 60 pictures a second.
// All of it is set in the running game only. Nothing goes into the game's settings, which all copies on a computer share: the player's own
// graphics stay as they are. When the test is over it is all put back.
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace MercatorStealthPods
{
    internal sealed class LightProfile : MonoBehaviour
    {
        private readonly Dictionary<string, object> _was = new Dictionary<string, object>();
        private bool _on, _asked;
        private float _next;
        private LevelInfo? _level;
        /// <summary>The self-test asks for it; it stays for as long as that runs.</summary>
        internal static bool Wanted;
        /// <summary>For a picture to be looked at: as the player has it.</summary>
        internal static bool Pause;

        private static LightProfile? _me;
        private void Awake() => _me = this;
        /// <summary>Off for a picture, or on again: at once.</summary>
        internal static void Rest(bool rests)
        {
            Pause = rests;
            if (_me == null) return;
            _me._next = 0f;
            _me.Update();
        }

        private void Update()
        {
            if (!_asked) { _asked = true; Wanted = Plugin.SelfTestRun.Value && (Plugin.SelfTestLight.Value || SelfTest.Filming); }
            bool on = Wanted && !Pause;
            if (!on && !_on) return;
            if (on == _on && Time.unscaledTime < _next) return;                 // (the game sets some of it anew now and then)
            _next = Time.unscaledTime + 1f;
            _on = on;
            try { Set(on); }
            catch (Exception e) { Wanted = false; Plugin.Log.LogWarning($"The light profile doesn't work: {e.Message}"); }
        }

        private void Set(bool light)
        {
            void Put(string name, Func<object> now, Action<object> set, object cheap)
            {
                if (light) { if (!_was.ContainsKey(name)) _was[name] = now(); set(cheap); }
                else if (_was.TryGetValue(name, out var before)) { set(before); _was.Remove(name); }
            }
            Put("textures", () => QualitySettings.globalTextureMipmapLimit, v => QualitySettings.globalTextureMipmapLimit = (int)v, 3);
            Put("shapes", () => QualitySettings.lodBias, v => QualitySettings.lodBias = (float)v, 0.35f);
            Put("slanted", () => QualitySettings.anisotropicFiltering, v => QualitySettings.anisotropicFiltering = (AnisotropicFiltering)v, AnisotropicFiltering.Disable);
            Put("particles", () => QualitySettings.particleRaycastBudget, v => QualitySettings.particleRaycastBudget = (int)v, 16);
            Put("smooth", () => QualitySettings.softParticles, v => QualitySettings.softParticles = (bool)v, false);
            Put("every picture", () => QualitySettings.vSyncCount, v => QualitySettings.vSyncCount = (int)v, 0);
            Put("pictures", () => Application.targetFrameRate, v => Application.targetFrameRate = (int)v, 60);
            var pipeline = GraphicsSettings.currentRenderPipeline;
            if (pipeline != null)
                foreach (var (field, cheap) in new (string, object)[] { ("renderScale", 0.25f), ("shadowDistance", 10f), ("msaaSampleCount", 1), ("maxAdditionalLightsCount", 0) })
                    if (AccessTools.Property(pipeline.GetType(), field) is { CanWrite: true, CanRead: true } p) Put(field, () => p.GetValue(pipeline), v => p.SetValue(pipeline, v), cheap);
            Put("sun", () => UnityGraphicsBullshit.MainLightCastShadows, v => UnityGraphicsBullshit.MainLightCastShadows = (bool)v, false);
            var level = NetworkSceneSingleton<LevelInfo>.i;
            if (level == null || (light && level == _level)) return;             // (once in each mission)
            _level = light ? level : null;
            level.SetCloudRenderingMode(!light && PlayerPrefs.GetInt("VolumetricClouds", 1) != 0);
        }

        private void OnDestroy() { if (_on) { _on = false; try { Set(false); } catch { /* the game is closing */ } } }
    }
}

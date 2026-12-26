// "hudlist": the list of the drones on the screen, in the game's new HUD and on its old one, as the pilot sees it: pictures of the screen, and whether there is ever more than one.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private IEnumerator ListTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!; bool show = Plugin.SelfTestParts.Value.Contains("show");
            var all = show ? Pods(sets, Hammerheads.Hive, Hammerheads.Interceptor, Hammerheads.Scout, Hammerheads.Decoy) : Loadout(sets, full: true);
            if (show) for (int i = 0; i < sets.Length; i++) if (sets[i].name == "Rear Drop Bays") all.mounts[i] = new NuclearOption.SavedMission.Loadout.Mount(Hammerheads.All.First(m => m.jsonKey == Hammerheads.Guardian));
            yield return Airborne(def, hq, home, all, 1800f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            LightProfile.Wanted = false;                                        // (as a player sees it)
            f.Give(Order.Escort);
            yield return new WaitForSeconds(4f);
            IEnumerator Picture(string name)
            {
                yield return new WaitForSecondsRealtime(0.5f);
                yield return new WaitForEndOfFrame();
                var seen = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(_dir, name + ".png"), seen.EncodeToPNG());
                Destroy(seen);
                Line($"  {name}: {StatusPanel.Drawn}; {FindObjectsByType<StatusPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length} of them");
            }
            void One(string when) { int n = FindObjectsByType<StatusPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length; if (n != 1) Fail($"{when}: {n} lists"); if (!StatusPanel.Shown.Contains("HAMMERHEADS")) Fail($"{when}: no list to be seen"); }
            var mode = SceneSingleton<HUDModeManager>.i;
            Line($"  the game's HUD: {(mode == null ? "not there" : mode.CurrentMode.ToString())}");
            yield return Picture("list_new"); One("in the new HUD");
            if (mode != null && mode.IsPhysical3D && !StatusPanel.Drawn.StartsWith("in the new HUD")) Fail("the list isn't part of the new HUD");
            if (show)
            {
                // (for the README: each of them at something else)
                var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq); var trucks = Trucks(a, foe, 2, out _, 0f);
                foreach (var u in trucks) hq.RpcUpdateTrackingInfo(u.persistentID);
                yield return new WaitForFixedUpdate();
                foreach (var d in f.Out.ToList())
                {
                    if (d.Kind == Hammerheads.Hive && trucks.Count > 0) f.Do(d, Order.Attack, new List<Unit> { trucks[0] }, a.GlobalPosition());
                    else if (d.Kind == Hammerheads.Interceptor) f.Do(d, Order.Hold, new List<Unit>(), a.GlobalPosition());
                    else if (d.Kind != Hammerheads.Guardian) f.Do(d, Order.Hunt, new List<Unit>(), a.GlobalPosition());
                }
                yield return new WaitForSeconds(7f);
                yield return Picture("list_show");
                Line("The list on the screen:\n" + StatusPanel.Shown);
                foreach (var u in trucks) if (u != null) Destroy(u.gameObject);
                cams.SwitchState(cams.orbitState); LightProfile.Wanted = true; Release();
                yield break;
            }
            // one without weapons, one chosen, kills
            Empty(drones.Take(1).ToList(), null);
            f.Pick = 1 << 2;
            yield return new WaitForSeconds(1f);
            yield return Picture("list_warn"); One("with a warning");
            f.Pick = 0;
            float fov = cams.mainCamera.fieldOfView;
            if (mode != null)
            {
                mode.SetMode(mode.IsPhysical3D ? HUDMode.LegacyCanvas : HUDMode.Physical3D);
                yield return new WaitForSeconds(1.2f);
                yield return Picture("list_old"); One("on the other HUD");
                mode.SetMode(mode.IsPhysical3D ? HUDMode.LegacyCanvas : HUDMode.Physical3D);
                yield return new WaitForSeconds(1.2f);
                yield return Picture("list_again"); One("back in the first one");
            }
            // the size of the texts, as the player sets it
            float size = PlayerSettings.uiTextScaling;
            PlayerSettings.uiTextScaling = 150f;
            yield return new WaitForSeconds(0.6f);
            yield return Picture("list_large");
            PlayerSettings.uiTextScaling = size;
            // home and in again: rearming
            Deck.TestReload = 30f;
            f.Give(Order.Home);
            Time.timeScale = 3f;
            for (float t0 = Time.time; Time.time - t0 < 150f && !StatusPanel.Shown.Contains("REARMING");) yield return new WaitForSeconds(0.5f);
            Time.timeScale = 1f;
            yield return Picture("list_rearming"); One("while one is rearmed");
            Deck.TestReload = 0f;
            Line("The list on the screen:\n" + StatusPanel.Shown);
            cams.SwitchState(cams.orbitState);
            LightProfile.Wanted = true;
            Release();
        }
    }
}

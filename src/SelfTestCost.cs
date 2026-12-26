// The self-test's part "cost": how much time the mod takes, with four motherships and all their drones in the air. Every one of its own
// routines that the game calls again and again is timed.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private sealed class Spent { public long Ticks, Bytes, Worst; public int Calls; }
        private static readonly Dictionary<MethodBase, Spent> Costs = new Dictionary<MethodBase, Spent>();
        private static int _depth;

        private static void CostBegins(out (long, long) __state) { _depth++; __state = (Stopwatch.GetTimestamp(), GC.GetTotalMemory(false)); }
        private static void CostEnds(MethodBase __originalMethod, (long at, long bytes) __state)
        {
            _depth--;
            if (!Costs.TryGetValue(__originalMethod, out var s)) Costs[__originalMethod] = s = new Spent();
            long t = Stopwatch.GetTimestamp() - __state.at;
            s.Ticks += t; s.Calls++; s.Worst = Math.Max(s.Worst, t); s.Bytes += Math.Max(0, GC.GetTotalMemory(false) - __state.bytes);
        }

        private IEnumerator CostTest(AircraftDefinition def, FactionHQ hq, Airbase? home, HardpointSet[] sets)
        {
            Aircraft a = null!; Flight f = null!; List<Aircraft> drones = null!;
            yield return Airborne(def, hq, home, Loadout(sets, full: true), 1500f, (x, y, z) => (a, f, drones) = (x, y, z));
            if (f == null) yield break;
            foreach (var d in f.Out) f.Do(d, Order.Escort, new List<Unit>(), a.GlobalPosition());
            var enemy = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            var forward = Vector3.ProjectOnPlane(a.transform.forward, Vector3.up).normalized; var right = Vector3.Cross(Vector3.up, forward);
            var others = new List<Aircraft>();
            foreach (var (side, x, z) in new[] { (hq, 6000f, 0f), (hq, -6000f, 0f), (enemy, 0f, 45000f) })
            {
                var preset = def.aircraftParameters.StandardLoadouts.First(l => l.Name.Contains("ground attack"));
                others.Add(NetworkSceneSingleton<Spawner>.i.SpawnAircraft(null!, def.unitPrefab, preset.loadout, 0.6f, default, (a.transform.position + right * x + forward * z + Vector3.up * 800f).ToGlobalPosition(), Quaternion.LookRotation(side == hq ? forward : -forward, Vector3.up), (side == hq ? forward : -forward) * 180f, null!, side, "Self-test mothership", 1f, 0.5f));
                yield return new WaitForSeconds(1f);
            }
            yield return new WaitForSeconds(35f);
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a); cams.SwitchState(cams.cockpitState);
            Line($"  {1 + others.Count(o => o != null && !o.disabled)} motherships, {UnitRegistry.allAircraft.Count(u => u != null && u.definition.jsonKey == Plugin.DroneKey)} drones, {UnitRegistry.allUnits.Count} units in all");
            var harmony = new Harmony(Plugin.Guid + ".cost");
            HarmonyMethod begins = new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(CostBegins))), ends = new HarmonyMethod(AccessTools.Method(typeof(SelfTest), nameof(CostEnds)));
            var names = new HashSet<string> { "Update", "LateUpdate", "FixedUpdate", "FixedUpdateState", "Prefix", "Postfix", "Finalizer" };
            int timed = 0;
            foreach (var t in typeof(Plugin).Assembly.GetTypes().Where(t => t != typeof(SelfTest) && !t.FullName!.Contains("SelfTest") && !t.FullName.Contains("TestPilot") && !t.ContainsGenericParameters))
                foreach (var m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(m => names.Contains(m.Name) && !m.IsAbstract && m.GetMethodBody() != null))
                    try { harmony.Patch(m, prefix: begins, finalizer: ends); timed++; } catch (Exception e) { Line($"    not timed: {t.Name}.{m.Name}: {e.GetType().Name}"); }
            foreach (bool map in new[] { false, true })
            {
                if (map) { SceneSingleton<DynamicMap>.i.Maximize(); yield return new WaitForSecondsRealtime(1f); }
                Costs.Clear();
                int frames = Time.frameCount; float t0 = Time.realtimeSinceStartup;
                yield return new WaitForSecondsRealtime(20f);
                frames = Time.frameCount - frames; float seconds = Time.realtimeSinceStartup - t0;
                double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
                double all = Ms(Costs.Values.Sum(c => c.Ticks));
                Line($"  {(map ? "with the map open" : "in the cockpit")}: {timed} routines; {all / seconds:0.00} ms of every second, {all / frames:0.000} ms of each of {frames / seconds:0} pictures a second");
                foreach (var c in Costs.OrderByDescending(c => c.Value.Ticks).Take(12)) Line($"    {c.Key.DeclaringType!.Name}.{c.Key.Name}: {Ms(c.Value.Ticks) / seconds:0.00} ms/s, {c.Value.Calls / seconds:0} calls/s, the longest {Ms(c.Value.Worst):0.00} ms, {c.Value.Bytes / 1024.0 / seconds:0} KB/s");
                if (all / frames > 0.8) Fail($"the mod takes {all / frames:0.00} ms of every picture");
                if (map) SceneSingleton<DynamicMap>.i.Minimize();
            }
            harmony.UnpatchSelf();
            foreach (var o in others) if (o != null) { SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a); foreach (var p in o.partLookup) if (p != null) Destroy(p.gameObject); Destroy(o.gameObject); }
            Release();
        }
    }
}

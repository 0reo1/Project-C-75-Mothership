// The self-test in one of the game's own missions, as it is ("mission cold front" among the parts): nobody is taken out of it, and nothing is put there that isn't said here.
//   watch: nobody flies; what the computer's motherships do in it by themselves, on both sides: whether the game sends any, what they send out, take back and destroy;
//   scenes for the film (SelfTestScenes.cs).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static string? RealMission => Plugin.SelfTestParts.Value.Split(',').Select(p => p.Trim()).Where(p => p.StartsWith("mission ")).Select(p => p.Substring(8)).FirstOrDefault();

        private IEnumerator War(AircraftDefinition def, List<string> wanted)
        {
            string side = wanted.Contains("for boscali") ? "Boscali" : "Primeva";
            var hq = FactionRegistry.HQLookup.Values.First(h => h != null && h.faction != null && h.faction.factionName == side);
            if (_player!.HQ != hq)
            {
                _player.SetFaction(hq, skipPreventJoin: true);
                for (float end = Time.unscaledTime + 5f; _player.HQ != hq && Time.unscaledTime < end;) yield return null;
            }
            CloseJoinMenu(hq);
            Line($"In the mission \"{MissionManager.CurrentMission?.Name}\", for {side}: {string.Join("; ", FactionRegistry.HQLookup.Values.Where(h => h != null).Select(h => $"{h.faction.factionName} has {string.Join(", ", UnitRegistry.allUnits.Where(u => u != null && u.NetworkHQ == h).GroupBy(u => u is Ship ? "ships" : u is Aircraft ? "aircraft" : u is GroundVehicle ? "vehicles" : "others").Select(g => $"{g.Count()} {g.Key}"))}"))}");
            if (wanted.Contains("takeoffs")) yield return Takeoffs(def);
            if (wanted.Contains("watch")) yield return Watch(def);
            if (wanted.Any(w => w.StartsWith("scene ") || w.StartsWith("story "))) yield return Scenes(def, hq);
        }

        /// <summary>From each base that has C-75s, with everything the game's staff may give one with drones: does it get off the ground there, full as it is?</summary>
        private IEnumerator Takeoffs(AircraftDefinition def)
        {
            var bases = FactionRegistry.airbaseLookup.Values.Where(b => b != null && b.CurrentHQ != null && !b.AttachedAirbase && b.GetAvailableAircraft().Contains(def)).ToList();
            var loadouts = def.aircraftParameters.StandardLoadouts.Where(CarrierPilot.Drones).ToList();
            Line($"{bases.Count} bases have C-75s: {string.Join(", ", bases.Select(b => $"{b.SavedAirbase.DisplayName} ({b.CurrentHQ.faction.factionName}, runways of {string.Join(" and ", b.runways.Select(r => $"{r.Length:0} m"))})"))}; {loadouts.Count} loadouts with drones: {string.Join(", ", loadouts.Select(l => $"{l.Name} ({l.FuelRatio:P0} fuel)"))}");
            int failed = 0;
            foreach (var b in bases)
                foreach (var l in loadouts)
                {
                    var seen = new HashSet<Aircraft>(UnitRegistry.allAircraft);
                    bool sent = false;
                    for (float end = Time.unscaledTime + 45f; !sent && Time.unscaledTime < end;) { sent = b.TrySpawnAircraft(null!, def, new LiveryKey(0), l.loadout, null!, l.FuelRatio).Allowed; if (!sent) yield return new WaitForSecondsRealtime(1f); }
                    if (!sent) { Line($"  {b.SavedAirbase.DisplayName}, {l.Name}: it doesn't let one out"); continue; }
                    Aircraft? a = null;
                    for (float end = Time.unscaledTime + 40f; a == null && Time.unscaledTime < end;) { a = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && x.definition == def && x.NetworkHQ == b.CurrentHQ && !seen.Contains(x)); yield return null; }
                    if (a == null) { Line($"  {b.SavedAirbase.DisplayName}, {l.Name}: none came out"); continue; }
                    SceneSingleton<CameraStateManager>.i.SetFollowingUnit(a);
                    TestPilot.Spared = a;                                          // (whoever shoots at it: this is about the runway)
                    float t0 = Time.time, run = 0f, wall = Time.unscaledTime + 150f, fast = 0f, off = 0f; Vector3 began = Vector3.zero;
                    Time.timeScale = 4f;
                    while (a != null && !a.disabled && a.radarAlt < 70f && Time.unscaledTime < wall)
                    {
                        if (a.pilots[0].currentState is AIPilotTakeoffState && run == 0f && a.speed > 8f) { run = Time.time; began = a.transform.position; }
                        if (run > 0f && off == 0f && a.radarAlt > 4f) off = Vector3.Distance(began, a.transform.position);
                        fast = Mathf.Max(fast, a.speed);
                        yield return new WaitForFixedUpdate();
                    }
                    Time.timeScale = 1f;
                    bool up = a != null && !a.disabled && a.radarAlt >= 70f;
                    if (!up) failed++;
                    Line($"  {b.SavedAirbase.DisplayName}, {l.Name}: {(up ? "up" : a == null ? "GONE" : a.disabled ? "LOST" : "NOT up in time")} after {Time.time - t0:0} s, {(run > 0f ? $"{Time.time - run:0} s from the start of the run, off the ground after {off:0} m" : "never on its run")}, {(a != null ? $"{a.GetMass() / 1000f:0} t, " : "")}fastest {fast:0} m/s; {(a != null ? TestPilot.Hurt(a) : "")}");
                    // (the camera away from it first, and all of it: its wings aren't part of it any more in flight)
                    if (UnitRegistry.allUnits.FirstOrDefault(u => u is GroundVehicle && !u.disabled && u.NetworkHQ == b.CurrentHQ) is Unit other) SceneSingleton<CameraStateManager>.i.SetFollowingUnit(other);
                    yield return new WaitForSecondsRealtime(0.3f);
                    if (a != null) { foreach (var part in a.partLookup.ToList()) if (part != null) Destroy(part.gameObject); Destroy(a.gameObject); }
                    TestPilot.Spared = null;
                    yield return new WaitForSeconds(2f);
                }
            if (failed > 0) Fail($"{failed} take-offs of the computer's motherships went wrong");
        }

        /// <summary>Whose drones destroy whom.</summary>
        private static readonly List<(Aircraft mother, string what, bool drone)> Victims = new List<(Aircraft, string, bool)>();
        [HarmonyPatch(typeof(Flight), nameof(Flight.Killed))]
        internal static class VictimPatch
        {
            private static void Postfix(Unit victim, PersistentID by)
            {
                if (victim == null || !UnitRegistry.TryGetUnit(by, out var u) || u == null) return;
                var killer = u as Aircraft ?? (u is Missile m ? m.owner as Aircraft : null);
                if (killer == null || !Flight.Find(killer, out var f, out _) || f.Mother == null) return;
                bool drone = victim is Aircraft a && Flight.Find(a, out _, out _);
                Victims.Add((f.Mother, drone ? "a Hammerhead of theirs" : victim.definition != null ? victim.definition.unitName : victim.name, drone));
            }
        }

        private IEnumerator Watch(AircraftDefinition def)
        {
            new Harmony(Plugin.Guid + ".war").PatchAll(typeof(VictimPatch));
            float t0 = Time.time, next = 0f, began = Time.realtimeSinceStartup, last = Plugin.SelfTestParts.Value.Contains("long") ? 5400f : 2700f;
            var seen = new Dictionary<Aircraft, (string who, HashSet<Aircraft> had, string doing, bool gone, float since)>();
            Time.timeScale = 5f;
            int told = 0;
            while (Time.time - t0 < last && Time.realtimeSinceStartup - began < 1500f)
            {
                string At() => $"  {(Time.time - t0) / 60f:0.0} min:";
                foreach (var a in UnitRegistry.allAircraft.Where(a => a != null && a.definition == def && !seen.ContainsKey(a)).ToList())
                {
                    if (a.weaponStations == null || a.weaponStations.Count == 0) continue;
                    var deck = a.GetComponent<Deck>();
                    string carries = deck != null && deck.Bays.Any(b => b.Loaded) ? $"a mothership with {deck.Bays.Count(b => b.Loaded)} drones ({deck.Groups})" : "as in the game, with " + string.Join("+", a.weaponStations.Where(s => s.WeaponInfo != null).Select(s => s.WeaponInfo.weaponName).Distinct());
                    seen[a] = ($"{a.NetworkHQ?.faction?.factionName} C-75 no. {seen.Count + 1}", new HashSet<Aircraft>(), "", false, Time.time);
                    Line($"{At()} the staff sends {seen[a].who}, {carries}");
                }
                foreach (var a in seen.Keys.ToList())
                {
                    var s = seen[a];
                    if (s.gone) continue;
                    if (a == null || a.disabled) { Line($"{At()} {s.who} is {(a == null ? "gone" : a.unitState.ToString())} after {(Time.time - s.since) / 60f:0.0} min; {s.had.Count} drones had gone out"); seen[a!] = (s.who, s.had, s.doing, true, s.since); continue; }
                    var f = Flight.Of(a);
                    if (f != null) foreach (var d in f.Out) if (d.Craft != null) s.had.Add(d.Craft);
                    string doing = a.pilots[0].currentState is CarrierPilot p ? p.Doing : a.pilots[0].currentState?.GetType().Name ?? "";
                    if (doing != s.doing) { Line($"{At()} {s.who}: {doing}, {a.radarAlt:0} m up, {f?.Out.Count ?? 0} drones out, {s.had.Count} sorties so far, {a.GetComponent<Deck>()?.Recovered ?? 0} taken back"); seen[a] = (s.who, s.had, doing, false, s.since); }
                }
                for (; told < Victims.Count; told++) { var v = Victims[told]; Line($"{At()} a drone of {(v.mother != null && seen.TryGetValue(v.mother, out var of) ? of.who : "somebody")} destroys {v.what}"); }
                if (Time.time - t0 > next)
                {
                    next += 300f;
                    Line($"{At()} in the air: {string.Join("; ", FactionRegistry.HQLookup.Values.Where(h => h != null).Select(h => $"{h.faction.factionName} {string.Join(", ", UnitRegistry.allAircraft.Where(a => a != null && !a.disabled && a.NetworkHQ == h).GroupBy(a => a.definition.unitName).Select(g => $"{g.Count()} {g.Key}"))}"))}");
                }
                yield return new WaitForSeconds(0.5f);
            }
            Time.timeScale = 1f;
            int own = seen.Values.Count(s => s.had.Count > 0);
            Line($"Watched for {(Time.time - t0) / 60f:0} minutes of the mission: {seen.Count} C-75 sent by the game's staff, {own} of them as motherships that sent drones out, {seen.Values.Sum(s => s.had.Count)} sorties, {Victims.Count} destroyed by them, {Victims.Count(v => v.drone)} of those Hammerheads of the other side");
        }
    }
}

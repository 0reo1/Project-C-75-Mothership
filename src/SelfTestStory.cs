// The third film about 1.2, told as one story, in one of the game's own missions ("Cold Front" on the Inverno map) and in one light: the Mercator comes out of the clouds, its
// pilot chooses on the wheel what is to go out, the doors open, they drop, form up, dive on an armoured column; then there is another mothership, and it isn't a friend; and home.
// "mission cold front,film,takes[,draft],story sky|open|wheel|doors|drop|parade|dive|attack|swarm|sea|enemy|fight|home|end". tools/film.py cuts it (tools/trailer.json).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class SelfTest
    {
        private static bool Story(string name) => Plugin.SelfTestParts.Value.Split(',').Any(p => p.Trim() == "story " + name);

        /// <summary>A number after a word among the parts.</summary>
        private static float Said(string word, float else_) => Plugin.SelfTestParts.Value.Split(',').Select(p => p.Trim()).Where(p => p.StartsWith(word)).Select(p => float.TryParse(p.Substring(word.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : else_).DefaultIfEmpty(else_).First();

        /// <summary>"peace": nobody shoots at what is being filmed: what the other side fires is gone again at once.</summary>
        private static IEnumerator Ceasefire(FactionHQ foe)
        {
            while (true)
            {
                foreach (var m in UnitRegistry.allUnits.OfType<Missile>().Where(m => m != null && !m.disabled && m.NetworkHQ == foe).ToList()) Away(m);
                yield return new WaitForSeconds(0.1f);
            }
        }

        /// <summary>The one that may be shot down.</summary>
        private static Aircraft? _mortal;

        /// <summary>Where the sun is, over the ground; and which way that is on the compass.</summary>
        private static Vector3 Sunward => Flatly(RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.right);
        private static float Compass(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        private static Vector3 Turned(Vector3 way, float degrees) => Quaternion.Euler(0f, degrees, 0f) * way;

        private IEnumerator Stories(AircraftDefinition def, FactionHQ hq)
        {
            var sets = def.unitPrefab.GetComponentInChildren<WeaponManager>(true).hardpointSets; var foe = FactionRegistry.HQLookup.Values.First(h => h != null && h != hq);
            if (Story("sky")) yield return Skies(def, hq, sets);
            if (Story("look bay")) yield return LookIntoThePod(def, hq, sets);
            if (Story("home")) yield return HomeAgain(def, hq, sets);
            if (Story("strike")) yield return Strikes(def, hq, foe, sets);
            if (Story("rise")) yield return Rising(def, hq, sets);
            if (Story("ridge")) yield return Ridge(def, hq, sets);
            foreach (string what in new[] { "orders", "classes", "list" }) if (Story(what)) yield return Choosing(def, hq, foe, sets, what);
            if (Story("doors")) yield return Doors(def, hq, sets);
            if (Story("drop")) yield return Dropping(def, hq, sets);
            if (Story("peel")) yield return Parade(def, hq, sets);
            if (Story("dive")) yield return Diving(def, hq, foe, sets);
            if (Story("face")) yield return FaceToFace(def, hq, foe, sets);
            if (Story("enemy")) yield return Enemy(def, foe, sets);
            if (Story("falls")) yield return Falls_(def, hq, foe, sets);
            if (Story("end")) yield return Sunset(def, hq, sets);
            if (Story("together")) yield return Together(def, hq, sets);
        }

        // ---------- it comes ----------

        /// <summary>Out of the clouds, towards the camera, the low sun behind it; and close by, along its pods.</summary>
        private IEnumerator Rising(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(40f, 15f, Said("up ", 2150f)), Compass(Turned(-Sunward, 9f)), Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            TestPilot.Take(a).Level = Said("up ", 2150f) + 420f;                // (it climbs)
            yield return Level(3f);
            var t = a.transform; Vector3 Sun() => RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up;
            // from ahead, far away, with a long lens
            yield return Take("rise_far", 9f, s => { float k = s / 9f; var way = Turned(Flatly(t.forward), -11f); return new View(t.position + way * Mathf.Lerp(640f, 520f, k) + Vector3.up * Mathf.Lerp(34f, 12f, k), t.position + Vector3.up * Mathf.Lerp(16f, 3f, k), Mathf.Lerp(11.5f, 10f, k), 0f, 0.1f); }, shadows: 900f, hand: 0.8f);
            // and where the sun stands right behind it: it passes across it
            yield return Take("rise_sun", 7f, s =>
            {
                float k = s / 7f; var sun = Sun(); var beside = Vector3.Cross(Vector3.up, Flatly(sun));
                return new View(t.position - sun * 560f + beside * Mathf.Lerp(-46f, 34f, k) + Vector3.up * Mathf.Lerp(16f, -4f, k), t.position + Vector3.up * 9f, 11f, 0f, 0.1f);
            }, shadows: 900f, hand: 0.7f);
            // beside it: past the camera from the nose to the tail, the pods filling the picture
            float o = Sunny(t);
            yield return Take("rise_close", 5f, s =>
            {
                float k = s / 5f;
                return new View(t.TransformPoint(new Vector3(o * Mathf.Lerp(43f, 36f, k), Mathf.Lerp(-7f, -9f, k), Mathf.Lerp(48f, -26f, k))), t.TransformPoint(new Vector3(o * Mathf.Lerp(5f, 13f, k), Mathf.Lerp(0f, -3f, k), Mathf.Lerp(14f, -4f, k))), Mathf.Lerp(50f, 44f, k), 0f, 0.02f);
            }, shadows: 260f, hand: 0.7f);
            Release();
        }

        /// <summary>Somebody stands on a mountain, and it comes over the ridge right above them.</summary>
        private IEnumerator Ridge(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            // the highest one there is round about that still lies in the light
            Vector3 top = default; float best = -1f;
            for (float x = 34f; x <= 52f; x += 0.35f) for (float z = 6f; z <= 24f; z += 0.35f) { var g = Ground(Km(x, z, 0f).ToLocalPosition()); if (g.y > best) (best, top) = (g.y, g); }
            for (float r = 200f; r > 10f; r *= 0.6f) for (int k = 0; k < 16; k++) { var g = Ground(top + Quaternion.Euler(0f, k * 22.5f, 0f) * Vector3.forward * r); if (g.y > top.y) top = g; }
            var peak = top.ToGlobalPosition(); Line($"  the mountain: {peak.x / 1000f:0.0} {peak.z / 1000f:0.0}, {peak.y:0} m");
            var way = Turned(Sunward, 200f);                                    // (it comes nearly out of the sun)
            Aircraft a = null!;
            yield return Mothership(def, hq, new GlobalPosition(peak.x - way.x * 3600f, peak.y + 150f, peak.z - way.z * 3600f), Compass(way), Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            var c = TestPilot.Take(a); c.Level = peak.y + 105f; c.Low = 95f;
            var t = a.transform;
            for (float t0 = Time.time; Time.time - t0 < 40f && Vector3.Dot(peak.ToLocalPosition() - t.position, way) > 860f;) { c.Bank = Mathf.Clamp(Vector3.SignedAngle(Flatly(t.forward), Flatly(peak.ToLocalPosition() - t.position), Vector3.up) * 2f, -12f, 12f); yield return new WaitForFixedUpdate(); }
            c.Bank = 0f;
            var beside = Vector3.Cross(Vector3.up, way); var stands = Ground(peak.ToLocalPosition() + way * 20f + beside * 14f) + Vector3.up * 2.4f; var eye = stands.ToGlobalPosition();
            Line($"  it is {Vector3.Dot(t.position - peak.ToLocalPosition(), beside):0} m to the side of it and {t.position.y - peak.ToLocalPosition().y:0} m above");
            yield return Take("ridge", 8f, s => { var from = eye.ToLocalPosition(); float far = Vector3.Distance(from, t.position); return new View(from, t.position + Vector3.up * Mathf.Lerp(-6f, 2f, Mathf.InverseLerp(700f, 150f, far)), Mathf.Clamp(5400f / far, 9f, 58f)); }, shadows: 700f, hand: 1.4f);
            Release();
        }

        // ---------- the order ----------

        /// <summary>
        /// What the pilot sees. "orders": all seven, one on every beat, and it stays on the last, "launch all": all six stand ready. "classes": all thirteen that a drone can be rearmed as, once round, to the
        /// Interceptor. "list": all six aboard and being rearmed, and the seconds run.
        /// </summary>
        private IEnumerator Choosing(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets, string what)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(43f, 9f, 2700f), Compass(Turned(Sunward, Said("off ", 38f))), Hives_(sets), x => a = x);
            if (a == null) yield break;
            yield return Level(2f);
            var drones = new List<Aircraft>(); var f = Flight.Of(a)!; var deck = a.GetComponent<Deck>();
            if (what != "orders") { yield return Out(a, drones); f.Give(Order.Escort); }
            if (what != "orders")
            {
                Deck.TestReload = 5000f;
                yield return new WaitForSeconds(5f);
                Empty(drones, null); f.Give(Order.Home);
                Time.timeScale = 4f;
                for (float wall = Time.realtimeSinceStartup + 240f; Time.realtimeSinceStartup < wall && deck.Bays.Count(b => b.Loading) + deck.Hold.Count < InAll;) yield return new WaitForSeconds(0.5f);
                Time.timeScale = 1f;
                Line($"  {deck.Bays.Count(b => b.Loading)} aboard, {deck.Hold.Count} of them in the hold, {f.Out.Count} still out");
                yield return Level(3f);
            }
            // (theirs, ahead of it, where the window is: it is what the pilot is choosing against)
            Aircraft other = null!;
            if (what == "classes" && !Plugin.SelfTestParts.Value.Contains("alone"))
            {
                float side = Said("there ", -24f), far = 1500f; var there = a.transform.position + Turned(Flatly(a.transform.forward), side) * far + Vector3.up * Said("higher ", 70f);
                yield return Mothership(def, foe, there.ToGlobalPosition(), Compass(Turned(Flatly(a.transform.forward), 25f)), Six(sets, Hammerheads.Interceptor, Hammerheads.A2A), x => other = x, mine: false);
                if (other != null) TestPilot.Take(other).Speed = 165f;
            }
            var cams = SceneSingleton<CameraStateManager>.i;
            cams.SetFollowingUnit(a);
            cams.SwitchState(cams.cockpitState);
            LightProfile.Wanted = false;
            (CinemaProfile.Larger, CinemaProfile.Clouds, CinemaProfile.Wanted) = (1f, 0.5f, true);
            yield return new WaitForSeconds(9f);
            float size = Said("size ", 640f); Vector2 place = new Vector2(Said("right ", 0f), Said("high ", 10f));
            var off = new List<GameObject>(); var dark = new HashSet<Renderer>();
            // (speed, height, fuel and all that hang in the cockpit as things of their own)
            void Darken()
            {
                foreach (var b in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Where(b => b.GetType().Namespace == "NuclearOption.PhysicalHUD"))
                    foreach (var r in b.GetComponentsInChildren<Renderer>(true)) if (!r.forceRenderingOff && !(what == "list" && r.GetComponentInParent<StatusPanel>() != null)) { r.forceRenderingOff = true; dark.Add(r); }
            }
            IEnumerator Middle_()
            {
                while (a != null && !a.disabled)
                {
                    foreach (var g in off) if (g != null) { if (g.activeSelf) g.SetActive(false); if (g.name == "AllocationDisplay") { if (!g.TryGetComponent<CanvasGroup>(out var none)) none = g.AddComponent<CanvasGroup>(); none.alpha = 0f; } }
                    if (off.Count > 0) Darken();
                    // (what the game draws over each of the enemies there are: through the dashboard, in the middle of the wheel)
                    var hud = SceneSingleton<CombatHUD>.i;
                    if (hud != null && hud.iconLayer != null) { if (!hud.iconLayer.TryGetComponent<CanvasGroup>(out var group)) group = hud.iconLayer.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0f; }
                    if (hud != null && HarmonyLib.AccessTools.Field(typeof(CombatHUD), "markerLookup").GetValue(hud) is Dictionary<Unit, HUDUnitMarker> marks) foreach (var m in marks.Values) if (m?.image != null && m.image.gameObject.activeSelf) m.image.gameObject.SetActive(false);
                    // (the list: as the pilot sees it who looks up a little, on the dark roof)
                    if (what == "list") foreach (var (field, degrees) in new[] { ("panView", Said("pan ", 6f)), ("tiltView", Said("tilt ", -27f)) }) HarmonyLib.AccessTools.Field(typeof(CameraCockpitState), field).SetValue(cams.cockpitState, degrees);
                    foreach (var c in FindObjectsByType<UnityEngine.UI.CanvasScaler>(FindObjectsSortMode.None)) if (c.name == "Hammerhead orders" && c.referenceResolution.y > 1000f)
                        {
                            c.referenceResolution = new Vector2(size * 16f / 9f, size);
                            var ring = (RectTransform)c.transform.Find("Wheel"); var said = (RectTransform)c.transform.Find("Said"); var under = said.anchoredPosition - ring.anchoredPosition;
                            ring.anchorMin = ring.anchorMax = said.anchorMin = said.anchorMax = new Vector2(0.5f, 0.5f);
                            ring.anchoredPosition = place; said.anchoredPosition = place + new Vector2(0f, under.y);
                        }
                    yield return null;
                }
            }
            StartCoroutine(Middle_());
            // (the game's own displays are off meanwhile: the list and the wheel are what it is about)
            void Hide(Transform of)
            {
                foreach (Transform c in of)
                {
                    if (!c.gameObject.activeSelf || c.name.StartsWith("Hammerhead") || c.GetComponent<StatusPanel>() != null) continue;
                    if (c.GetComponentsInChildren<Transform>(true).Any(x => x.name.StartsWith("Hammerhead"))) Hide(c); else { off.Add(c.gameObject); c.gameObject.SetActive(false); }
                }
            }
            var flat = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.enabled && !c.name.StartsWith("Hammerhead") && c.renderMode != RenderMode.WorldSpace).ToList();
            foreach (var c in flat) Hide(c.transform);
            if (SceneSingleton<FlightHud>.i != null) Hide(SceneSingleton<FlightHud>.i.transform.root == SceneSingleton<FlightHud>.i.transform ? SceneSingleton<FlightHud>.i.transform : SceneSingleton<FlightHud>.i.GetComponentInParent<Canvas>()?.transform ?? SceneSingleton<FlightHud>.i.transform);
            Line($"  hidden: {string.Join(", ", off.Select(g => g.name).Take(40))}");
            string Path_(Transform x) { var l = new List<string>(); for (; x != null; x = x.parent) l.Add(x.name); l.Reverse(); return string.Join("/", l); }
            IEnumerator Left() { for (int look = 0; look < 3; look++) { yield return For(1f); foreach (var g in FindObjectsByType<UnityEngine.UI.Graphic>(FindObjectsSortMode.None).Where(g => g.isActiveAndEnabled && g.canvas != null && g.canvas.isActiveAndEnabled).Select(g => Path_(g.transform)).Where(p => !p.Contains("Hammerhead")).Select(p => string.Join("/", p.Split('/').Take(4))).Distinct().Take(30)) Line("    still there: " + g); foreach (var g in FindObjectsByType<UnityEngine.UI.Graphic>(FindObjectsSortMode.None).Where(g => g.isActiveAndEnabled && g.color.r > 0.6f && g.color.g < 0.4f && g.color.a > 0.1f && g.canvasRenderer.GetInheritedAlpha() > 0.05f).Take(8)) Line($"    red: {Path_(g.transform)}, {g.color}, on {g.canvas?.name}"); } }
            StartCoroutine(Left());
            Vector2 Way(float degrees) => new Vector2(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad)) * 0.85f;
            const float beat = 0.5f; float began = 0f;
            void Now(string said) => Line($"    {Time.unscaledTime - began:0.00} s: {said}");
            IEnumerator Till(float s) { while (Time.unscaledTime - began < s - 0.001f) yield return null; }
            IEnumerator Orders()
            {
                began = Time.unscaledTime;
                yield return Till(1f);                                          // two beats of the evening; then it opens
                Wheel.TestHold = true; Now("it opens");
                // in the order of their numbers, one on every beat
                float[] ways = { 0f, 60f, 120f, 180f, 230f, 310f, 270f };
                for (int i = 0; i < ways.Length; i++)
                {
                    yield return Till(1f + (i + 1 + (i > 5 ? 1 : 0)) * beat); Wheel.TestPoint = Way(ways[i]); yield return null; yield return null; Now($"{i + 1}: {Wheel.Text.Replace('\n', '/')}");
                    // (the sixth says who gets the orders: that stands a beat longer)
                }
                yield return Till(1f + (ways.Length + 2) * beat + 1.8f);
                Wheel.TestHold = false; Now("told"); yield return For(0.2f);
                Wheel.TestPoint = null;
                Line("  told: " + Wheel.Said.Replace('\n', ';'));
            }
            IEnumerator Rearms()
            {
                began = Time.unscaledTime;
                Wheel.TestHold = true; yield return Till(0.25f);
                Wheel.TestPoint = Way(180f);
                for (float end = Time.unscaledTime + 3f; Wheel.Offers.Count == 0 && Time.unscaledTime < end;) yield return null;
                int n = Wheel.Offers.Count, last = Mathf.Max(1, Wheel.Offers.IndexOf(Hammerheads.Interceptor));
                Now($"{n} places on the page: {string.Join(", ", Wheel.Offers.Select(Hammerheads.ShortName))}");
                // once round, all of them, so that it comes to the last where it stays
                var round = Enumerable.Range(0, n - 1).Select(i => 1 + (last + i) % (n - 1)).ToList(); var seen = new List<string>();
                float each = Said("each ", 0.3334f), page = Mathf.Ceil((Time.unscaledTime - began) / (beat / 2f) + 0.4f) * (beat / 2f);
                for (int i = 0; i < round.Count; i++) { yield return Till(page + i * each); Wheel.TestPoint = Way(180f + round[i] * 360f / n); if (i == 0) Now("the first"); yield return null; yield return null; seen.Add(Wheel.Text.Replace('\n', ' ').Replace("REARM AS ", "")); }
                Now($"there it stays; {seen.Count}: {string.Join(" | ", seen)}");
                yield return Till(page + (round.Count - 1) * each + 1.4f);
                Wheel.TestHold = false; Now("told"); yield return For(0.2f);
                Wheel.TestPoint = null;
                Line("  told: " + Wheel.Said.Replace('\n', ';'));
            }
            IEnumerator Seconds()
            {
                // (each a few seconds after the one before; they are Hives, and stay it for now)
                began = Time.unscaledTime;
                Time.timeScale = Said("quick ", 11f);
                yield return Till(4.2f);
                Time.timeScale = 1f;
                Now(StatusPanel.Shown.Replace("\n", " / "));
            }
            if (what == "orders") yield return OnScreen("orders", 7.2f, Orders());
            if (what == "classes") yield return OnScreen("classes", 8.6f, Rearms());
            if (what == "list")
            {
                StatusPanel.Close = (Said("large ", 2.2f), new Vector2(Said("right ", 0f), Said("high ", 0.16f)));
                int k = 0; foreach (var b in deck.Bays.Where(b => b.Loading).OrderBy(b => b.Number)) { b.ReadyAt = Time.timeSinceLevelLoad + 2f + Said("quick ", 11f) * (1.0f + 0.28f * k); k++; }
                foreach (var b in deck.InWork.ToList()) deck.Wish(b.number, Hammerheads.Interceptor);
                yield return For(1f);
                yield return OnScreen("list", 4.4f, Seconds());
                StatusPanel.Close = null;
            }
            Deck.TestReload = 0f;
            Line($"  and {dark.Count} things in the cockpit");
            foreach (var g in off) if (g != null) g.SetActive(true);
            off.Clear();
            foreach (var r in dark) if (r != null) r.forceRenderingOff = false;
            (CinemaProfile.Wanted, LightProfile.Wanted) = (false, true);
            cams.SwitchState(cams.orbitState);
            Release();
        }

        // ---------- the doors ----------

        /// <summary>Six Hives, and else what ours has in all the other shots: without the radar on its back it was taken for another aircraft.</summary>
        private Loadout Hives_(HardpointSet[] sets)
        {
            Loadout six = Six(sets, Hammerheads.Hive, Hammerheads.Hive), full = Loadout(sets, full: true);
            for (int i = 0; i < sets.Length; i++) if (!StealthPods.Is(sets[i]) && !sets[i].name.Contains("Drop Bays")) six.mounts[i] = full.mounts[i];
            return six;
        }

        /// <summary>The pods open: from inside one, looking down past the drone in it; and from below.</summary>
        private IEnumerator Doors(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!; Deck deck = null!; Transform t = null!; float o = 1f; List<Deck.Bay> pods = null!;
            IEnumerator Fresh(float heading)
            {
                Release();
                yield return Mothership(def, hq, Km(43f, 12f, 2700f), heading, Hives_(sets), x => a = x);
                if (a == null) yield break;
                yield return Level(4f);
                (deck, t) = (a.GetComponent<Deck>(), a.transform); o = Sunny(t);
                pods = deck.Bays.Where(b => b.Pod != null && t.InverseTransformPoint(b.Hardpoint.transform.position).x * o > 0f).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).ToList();
            }
            float north = Compass(Turned(Sunward, 90f));
            yield return Fresh(north);
            if (a == null) yield break;
            IEnumerator Soon(Deck.Bay b, float after) { yield return new WaitForSeconds(after); yield return LaunchOne(a, b); }
            var hang = pods[0].Hardpoint.transform;
            // in the nose of the pod, ahead of the drone's own: it hangs there in the dark; the doors part under it, the light comes in; it drops, and the camera looks after it
            Named(deck, pods[0]);
            var had5 = new HashSet<Aircraft>(UnitRegistry.allAircraft); Aircraft? gone = null; Vector3 its = InPod(hang, 0f, -1.9f, 0.1f); float since = 0f; var eye5 = new Soft(0.12f);
            StartCoroutine(Soon(pods[0], 0.35f));
            _within = "StealthPod";
            yield return Take("door_in", 7f, s =>
            {
                gone = gone != null ? gone : UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !had5.Contains(x) && x.definition.jsonKey == Plugin.DroneKey && Vector3.Distance(x.transform.position, hang.position) < 30f);
                if (gone != null) { if (since <= 0f) since = s; its = gone.transform.position; }
                float k = gone == null ? 0f : Ease((s - since) / 1.5f);
                return new View(InPod(hang, 0f, -0.95f, 5.5f), Vector3.Lerp(InPod(hang, 0f, -2.9f, 0.5f), its + t.forward * 0.8f, k), Mathf.Lerp(64f, 58f, k));
            }, 0.6f, shadows: 90f, mount: 0.5f);
            _within = "";
            // below the other one, from ahead
            var other = pods[1].Hardpoint.transform;
            StartCoroutine(Soon(pods[1], 0.35f));
            yield return Take("door_out", 6f, s => { float k = s / 6f; return new View(other.position + t.right * (o * Mathf.Lerp(3.2f, 2.6f, k)) - t.up * Mathf.Lerp(8.5f, 9.5f, k) + t.forward * Mathf.Lerp(7.5f, 6.5f, k), other.position - t.up * Mathf.Lerp(1f, 1.6f, k) + t.forward * 0.4f, 50f); }, 0.6f, shadows: 120f, hand: 0.35f);
            // and those in its belly, from behind and below
            var bay = deck.Bays.First(b => b.Pod == null && b.Usable && b.Loaded); var belly = bay.Hardpoint.transform;
            StartCoroutine(Soon(bay, 0.35f));
            yield return Take("door_belly", 6f, s => new View(belly.position + t.forward * 13f - t.up * 9f + t.right * (o * 6f), belly.position - t.up * 1.4f, 46f), 0.6f, shadows: 120f, hand: 0.35f);
            // the drone itself, waiting in there: its face, from ahead of the pod
            yield return Fresh(north);
            if (a == null) yield break;
            hang = pods[0].Hardpoint.transform;
            foreach (var b in deck.Bays.Where(b => b.Usable && b.Loaded).ToList()) StartCoroutine(Soon(b, 0.9f));
            // all of them at once, from far to the side, against the light
            yield return Take("door_all", 6f, s => { float k = s / 6f; return new View(Beside(t, -o * Mathf.Lerp(150f, 135f, k), Mathf.Lerp(-26f, -34f, k), Mathf.Lerp(60f, 40f, k)), Beside(t, 0f, Mathf.Lerp(-2f, -13f, Ease((s - 1.6f) / 3f)), 0f), Mathf.Lerp(20f, 24f, k), 0f, 0.05f); }, 0.6f, shadows: 500f, hand: 0.8f);
            Release();
        }

        /// <summary>And out they go, all six: from below; from its belly; and going down with them.</summary>
        private IEnumerator Dropping(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!; Transform t = null!; float o = 1f; Deck deck = null!;
            IEnumerator Fresh(float heading)
            {
                Release();
                yield return Mothership(def, hq, Km(43f, 12f, 2800f), heading, Hives_(sets), x => a = x);
                if (a == null) yield break;
                yield return Level(4f);
                (deck, t) = (a.GetComponent<Deck>(), a.transform); o = Sunny(t);
            }
            IEnumerator All(float after, float apart)
            {
                yield return new WaitForSeconds(after);
                foreach (var b in deck.Bays.Where(b => b.Usable && b.Loaded).OrderByDescending(b => Mathf.Abs(t.InverseTransformPoint(b.Hardpoint.transform.position).x)).ToList()) { yield return LaunchOne(a, b); yield return new WaitForSeconds(apart); }
            }
            float north = Compass(Turned(Sunward, 75f));
            yield return Fresh(north); if (a == null) yield break;
            StartCoroutine(All(1.1f, 0.16f));
            // from below and ahead: they fall towards the camera
            yield return Take("drop_below", 8f, s => { float k = s / 8f; return new View(Beside(t, o * Mathf.Lerp(52f, 30f, k), Mathf.Lerp(-52f, -84f, k), Mathf.Lerp(120f, 104f, k)), Beside(t, o * 2f, Mathf.Lerp(-7f, -36f, Ease((s - 1.8f) / 4.5f)), 0f), Mathf.Lerp(33f, 42f, k)); }, shadows: 420f, hand: 0.9f);
            yield return Fresh(Compass(Turned(Sunward, 118f))); if (a == null) yield break;
            StartCoroutine(All(1.1f, 0.16f));
            yield return Take("drop_front", 8f, s => { float k = s / 8f; return new View(Beside(t, o * Mathf.Lerp(-70f, -48f, k), Mathf.Lerp(-26f, -44f, k), Mathf.Lerp(230f, 190f, k)), Beside(t, 0f, Mathf.Lerp(-6f, -30f, Ease((s - 1.8f) / 4.5f)), 0f), Mathf.Lerp(20f, 25f, k)); }, shadows: 500f, hand: 0.9f);
            yield return Fresh(north); if (a == null) yield break;
            StartCoroutine(All(0.9f, 0.22f));
            // looking down from under its wing: they get small over the mountains
            yield return Take("drop_down", 6f, s => new View(t.TransformPoint(new Vector3(o * Said("out ", 15f), -3.4f, 11f)), t.TransformPoint(new Vector3(o * Said("down ", 11f), -30f, -6f)), 64f), shadows: 260f, mount: 0.8f);
            yield return Fresh(north); if (a == null) yield break;
            var had = new HashSet<Aircraft>(UnitRegistry.allAircraft);
            StartCoroutine(All(0.6f, 0.3f));
            yield return new WaitForSeconds(3.4f);
            var one = UnitRegistry.allAircraft.FirstOrDefault(x => x != null && !had.Contains(x) && x.definition.jsonKey == Plugin.DroneKey);
            if (one != null)
            {
                // beside one of them, on its way down: its wings are open now, the Mercator grows small above it
                var c = one.transform; var at = new Soft(0.3f); var way = new Soft(0.6f);
                yield return Take("drop_with", 6f, s => { float k = s / 6f; var w = way.Way(Flatly(c.forward)); var p = at.At(c.position, one.rb.linearVelocity); return new View(p + Vector3.Cross(Vector3.up, w) * (o * Mathf.Lerp(13f, 10f, k)) + w * Mathf.Lerp(15f, 9f, k) - Vector3.up * Mathf.Lerp(3.5f, 1.5f, k), p + Vector3.up * Mathf.Lerp(2.6f, 0.4f, k), 42f, 0f, 0.02f); }, shadows: 400f, hand: 0.7f);
            }
            Release();
        }

        // ---------- the dive ----------

        /// <summary>The formation breaks: one after the other they roll over and go down, the Wasps with them.</summary>
        private IEnumerator Peel(List<Aircraft> hives, List<Missile> wasps, Func<float, float, float, Vector3> place, Func<Quaternion> frame, float o)
        {
            var home = new List<(Transform what, Vector3 at, float when, int me, float stir)>();
            _posed.Clear();
            for (int i = 0; i < hives.Count; i++) { float x = i - 2.5f; home.Add((hives[i].transform, new Vector3(x * 12.5f, -30f, 78f - Mathf.Abs(x) * 5f), 0.75f + (x * o + 2.5f) * 0.42f, i, 1.1f)); }
            for (int i = 0; i < wasps.Count; i++) if (wasps[i] != null) { int row = i / 24; float x = i % 24 - 11.5f + (row == 1 ? 0.5f : 0f); home.Add((wasps[i].transform, new Vector3(x * 2.7f, -34.5f - 0.5f * row, 92f + 4.2f * row - Mathf.Abs(x) * 1.05f), 0.4f + (x * o + 11.5f) / 23f * 1.5f + Mathf.PerlinNoise(i * 0.37f, 3f) * 0.25f, i + 10, 0.55f)); }
            float begin = -1f;
            foreach (var h in home)
            {
                var it = h;
                _posed.Add((it.what, () =>
                {
                    float t = begin < 0f ? 0f : Time.time - begin, s = Mathf.Max(0f, t - it.when); var stir = Air(it.me, t + 40f, it.stir); var turn = frame();
                    // over on its back it rolls, to the side of the sun, and pulls
                    float roll = 132f * Ease(s / 1.0f), pull = 40f * Ease((s - 0.15f) / 0.9f), g = 0f; Vector3 off = default, fast = new Vector3(0f, 0f, 165f);
                    for (g = 0f; g < s; g += 1f / 48f) { float r = 132f * Ease(g / 1.0f) * Mathf.Deg2Rad, l = 40f * Ease((g - 0.15f) / 0.9f); fast += new Vector3(Mathf.Sin(r) * o * l, Mathf.Cos(r) * l - 9.81f * Ease(g / 0.7f), 5f) / 48f; off += (fast - new Vector3(0f, 0f, 165f)) / 48f; }
                    var up = turn * (Quaternion.Euler(0f, 0f, -o * roll) * Vector3.up);
                    var at = place(it.at.x + stir.x + off.x, it.at.y + stir.y + off.y, it.at.z + stir.z + off.z);
                    var nose = turn * fast.normalized; nose = (nose + up * (0.004f * pull)).normalized;
                    return (at, Quaternion.LookRotation(nose, up) * Quaternion.Euler(-2f - stir.y * 2f, stir.x, -stir.x * 6f));
                }));
            }
            // from ahead and to the side; and from behind them, over the clouds
            begin = Time.time;
            yield return Take("peel_side", 5f, s => { if (s <= 0f) begin = Time.time; float k = s / 5f; return new View(place(o * Mathf.Lerp(-62f, -54f, k), Mathf.Lerp(-31f, -36f, k), Mathf.Lerp(150f, 138f, k)), place(o * Mathf.Lerp(2f, 14f, Ease(k)), Mathf.Lerp(-37f, -56f, Ease((s - 1f) / 3.4f)), Mathf.Lerp(82f, 88f, k)), Mathf.Lerp(36f, 50f, Ease(s / 3.6f)), 0f, 0.03f); }, shadows: 420f, hand: 0.8f);
            begin = -1f;
            yield return new WaitForSeconds(0.5f);
            yield return Take("peel_behind", 5f, s => { if (s <= 0f) begin = Time.time; float k = s / 5f; return new View(place(o * Mathf.Lerp(-9f, -5f, k), Mathf.Lerp(-21f, -23f, k), Mathf.Lerp(34f, 40f, k)), place(o * Mathf.Lerp(3f, 24f, Ease((s - 0.5f) / 2.6f)), Mathf.Lerp(-36f, -66f, Ease((s - 0.8f) / 2.8f)), 120f), 52f, 0f, 0.02f); }, shadows: 420f, hand: 0.7f);
        }

        /// <summary>Down through the clouds among them, and there is the valley, and the column in it.</summary>
        private IEnumerator Diving(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!;
            // (far back, out of reach of what defends the column: they are let go there, long before they get to it)
            yield return Mothership(def, hq, Km(44f, Said("back ", 4f), 3300f), 200f, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            var units = Reinforce(foe, 46.6f, 36.9f, 1.3f, 2);
            Time.timeScale = 2.5f;
            yield return new WaitForSeconds(40f);                               // (until they all roll)
            Time.timeScale = 1f;
            var kind = Hammerheads.All.First(m => m.jsonKey == Hammerheads.Hive);
            var hive = Extra(kind, a.transform.TransformPoint(new Vector3(0f, -45f, 60f)), a.transform.rotation, hq);
            StartCoroutine(Unhurt(hive));                                       // (the column shoots at it)
            Markings.Wear(hive, Hero, Hammerheads.Hive);
            yield return new WaitForSeconds(1f);
            var wasps = new List<Missile>();
            for (int i = 0; i < 44; i++) { wasps.Add(NetworkSceneSingleton<Spawner>.i.SpawnMissile((MissileDefinition)Encyclopedia.Lookup[i % 2 == 0 ? Missiles.Pierce : Missiles.Burst], a.transform.TransformPoint(new Vector3((i % 11 - 5f) * 8f, -90f - 6f * (i / 11), 40f)), a.transform.rotation, a.transform.forward * 160f, null!, hive)); if (i % 6 == 5) yield return null; }
            yield return new WaitForSeconds(2.2f);
            foreach (var m in wasps)
            {
                if (m == null) continue;
                if (m.TryGetComponent<Wasp>(out var w)) w.enabled = false;
                if (m.TryGetComponent<MissileSeeker>(out var seeker)) seeker.enabled = false;
                m.enabled = false; m.rb.isKinematic = true;
            }
            var middle = Middle(units); var goal = middle.ToGlobalPosition(); var from = Turned(Sunward, Said("from ", 60f)); float deck = NetworkSceneSingleton<LevelInfo>.i.cloudHeight;
            // 250 m/s: a little over the lower edge of the clouds it begins
            float steep = Said("steep ", 25f) * Mathf.Deg2Rad, high = deck + Said("over ", 620f); var away = from * ((high - goal.y) / Mathf.Tan(steep));
            var start = new GlobalPosition(goal.x + away.x, high, goal.z + away.z); var line = (goal.ToLocalPosition() - start.ToLocalPosition()).normalized; var level = Quaternion.LookRotation(line, Vector3.up);
            Line($"  the dive: from {high:0} m, the ground there {goal.y:0} m, {Vector3.Distance(start.ToLocalPosition(), middle) / 1000f:0.0} km to go");
            float begin = Time.time;
            Vector3 On(float t, Vector3 off) { float s = 250f * t; var p = start.ToLocalPosition() + line * s; return p + level * off; }
            var offs = new List<Vector3>();
            for (int i = 0; i < wasps.Count; i++)
            {
                if (wasps[i] == null) continue;
                int me = i; var rnd = new System.Random(i * 77 + 5); float R(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);
                Vector3 off = default;
                // (none where the camera sees it before the Hive or behind it, not even when both of them sway: it looked as if it flew through it. And none near another one)
                for (int again = 0; again < 200; again++)
                {
                    float round = R(0f, 6.283f), ahead_ = Mathf.Lerp(4.5f, 46f, Mathf.Pow(i / 43f, 1.5f)) + again * 0.03f, out_ = Mathf.Lerp(0.9f, 1.5f + ahead_ * 0.27f, Mathf.Sqrt((float)rnd.NextDouble())); off = new Vector3(Mathf.Cos(round) * out_ * 1.9f, Mathf.Sin(round) * out_, ahead_);
                    float sway = 1.6f / ahead_ + 0.09f, x = (off.x / ahead_ + 4.6f / 19f) / (0.27f + sway), y = ((off.y - 0.5f) / ahead_ - 1.7f / 19f) / (0.15f + sway);
                    if (x * x + y * y > 1f && offs.All(b => (b - off).sqrMagnitude > 7f)) break;
                }
                offs.Add(off);
                _posed.Add((wasps[i].transform, () => { float t = Time.time - begin; var stir = Air(me + 10, t * 1.7f, 1.5f); return (On(t, off + stir), level * Quaternion.Euler(-stir.y * 6f, stir.x * 5f, -stir.x * 26f)); }));
            }
            if (hive != null)
            {
                if (!hive.simplePhysics) hive.SetSimplePhysics();
                RecoveryPilot.GuidedNow.Add(hive);
                _posed.Add((hive.transform, () => { float t = Time.time - begin; var stir = Air(2, t * 1.1f, 1.6f); return (On(t, new Vector3(-4.6f + stir.x, 2.2f + stir.y, 19f)), level * Quaternion.Euler(-stir.y * 3f, stir.x * 2f, -14f - stir.x * 8f)); }));
                SceneSingleton<CameraStateManager>.i.SetFollowingUnit(hive);
                yield return new WaitForSeconds(0.6f);
            }
            Line($"  {wasps.Count(m => m != null && !m.disabled)} of {wasps.Count} Wasps are there, {_posed.Count} held; {wasps.Count(m => m != null && m.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.gameObject.activeInHierarchy))} can be seen");
            float said = 0f;
            yield return Take("dive", 6f, s => { if (s <= 0f) begin = Time.time; if (s > said) { said += 1.5f; Vector3 R(Vector3 p) => Quaternion.Inverse(level) * (p - On(s, Vector3.zero)); Line($"    {s:0.0} s: the Hive {(hive == null ? default : R(hive.transform.position)):0}, a Wasp {(wasps[20] == null ? default : R(wasps[20].transform.position)):0}, {Time.time - begin:0.00} s by the clock; {_posed.Count} held"); } var stir = Air(3, s * 1.2f + 9f, 2.4f); return new View(On(s, new Vector3(stir.x * 0.5f, 0.5f + stir.y * 0.5f, 0f)), On(s, new Vector3(stir.x * 2f, 0.5f + stir.y, 40f)), Mathf.Lerp(50f, 44f, s / 6f), stir.x * -7f, 0.006f, 12f); }, shadows: 900f, hand: 0.9f);
            _posed.Clear();
            foreach (var m in wasps) if (m != null) Away(m);
            Release();
        }

        // ---------- the other one ----------

        /// <summary>
        /// Head to head: the camera hangs in the air between the two. It looks at ours, that comes straight at it with the low sun in its face; then it is thrown round, half a
        /// turn to the right, and there is theirs, that comes from the other side, dark against that sun, as large and in the same place. Two takes, joined where it is
        /// fastest and both look to the south: "face_ours" ends there, "face_theirs" begins there and has it in the picture after a third of a second.
        /// </summary>
        private IEnumerator FaceToFace(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            const float half = 1f / 3f, calm = 2.6f;                            // seconds: half of the turn; and before it
            float up = Said("up ", 2700f), near = 15f, wide = 44f;
            float Thrown(float u) => Mathf.Pow(Mathf.Clamp01(u), 2.4f);
            Aircraft a = null!, b = null!;
            yield return Mothership(def, hq, Km(43f, 14f, up), Compass(Sunward), Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(4f);
            var t = a.transform; var ahead = new Soft(0.8f);
            yield return Take("face_ours", calm + half + 0.05f, s =>
            {
                float k = Mathf.Clamp01(s / calm), turn = Thrown((s - calm) / half); var way = ahead.Way(Flatly(a.rb.linearVelocity));
                var eye = t.position + way * Mathf.Lerp(330f, 262f, k) - Vector3.up * Mathf.Lerp(9f, 7f, k); var to = t.position + Vector3.up * 1.5f - eye;
                return new View(eye, eye + Quaternion.Euler(0f, 90f * turn, 0f) * to, Mathf.Lerp(near, wide, turn), -7f * turn, 0f, 270f);
            }, shadows: 900f, mount: 0.35f);
            Release();
            yield return Mothership(def, foe, Km(41f, 15f, up), Compass(-Sunward), Six(sets, Hammerheads.Interceptor, Hammerheads.A2A), x => b = x, mine: false);
            if (b == null) yield break;
            TestPilot.Take(b).Speed = 170f;
            SceneSingleton<CameraStateManager>.i.SetFollowingUnit(b);
            yield return new WaitForSeconds(4f);
            var tt = b.transform; var from = new Soft(0.8f); bool behind = Plugin.SelfTestParts.Value.Contains("eclipse");
            yield return Take("face_theirs", half + 4.5f, s =>
            {
                float left = s < half ? Thrown(1f - s / half) : 0f, past = s >= half ? Mathf.Exp(-(s - half) * 9f) * Mathf.Sin((s - half) * 26f) * 1.1f : 0f, k = Mathf.Clamp01((s - half) / 4.5f); var way = from.Way(Flatly(b.rb.linearVelocity));
                // (with the sun right behind it: from where its shadow falls)
                var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.up; var line = behind ? Vector3.Slerp(way, -sun, 0.92f).normalized : way;
                var eye = tt.position + line * Mathf.Lerp(262f, 176f, k) - Vector3.up * (behind ? 0f : Mathf.Lerp(7f, 10f, k)); var to = tt.position + Vector3.up * 1.5f - eye;
                return new View(eye, eye + Quaternion.Euler(0f, -90f * left + past, 0f) * to, Mathf.Lerp(near, wide, left), -7f * left, 0f, 270f);
            }, shadows: 900f, mount: 0.45f);
            Release();
        }

        /// <summary>Theirs: dark, out of the clouds, straight at the camera; and it has drones, too.</summary>
        private IEnumerator Enemy(AircraftDefinition def, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft b = null!;
            yield return Mothership(def, foe, Km(40f, 17f, Said("up ", 2150f)), Compass(Turned(-Sunward, Said("turned ", 6f))), Six(sets, Hammerheads.Interceptor, Hammerheads.A2A), x => b = x, mine: false);
            if (b == null) yield break;
            // (it flies as the camera wants it)
            TestPilot.Take(b).Speed = 170f; TestPilot.Take(b).Level = Said("up ", 2150f) + 330f;
            yield return new WaitForSeconds(3f);
            var t = b.transform; var deck = b.GetComponent<Deck>();
            yield return Take("enemy_rise", 8f, s => { float k = s / 8f; var way = Turned(Flatly(t.forward), 6f); return new View(t.position + way * Mathf.Lerp(430f, 250f, k) + Vector3.up * Mathf.Lerp(-16f, -24f, k), t.position + Vector3.up * Mathf.Lerp(8f, 2f, k), Mathf.Lerp(13f, 15f, k), 0f, 0.1f); }, shadows: 900f, hand: 1f);
            IEnumerator All() { yield return new WaitForSeconds(0.8f); foreach (var bay in deck.Bays.Where(x => x.Usable && x.Loaded).ToList()) { yield return LaunchOne(b, bay); yield return new WaitForSeconds(0.24f); } }
            StartCoroutine(All());
            float o = -Sunny(t) * Said("side ", 1f);
            yield return Take("enemy_drop", 7f, s => { float k = s / 7f; return new View(Beside(t, o * Mathf.Lerp(120f, 96f, k), Mathf.Lerp(-30f, -46f, k), Mathf.Lerp(210f, 180f, k)), Beside(t, 0f, Mathf.Lerp(-2f, -24f, Ease((s - 1.5f) / 4f)), 0f), Mathf.Lerp(21f, 26f, k), 0f, 0.05f); }, 0.75f, shadows: 700f, hand: 1f);
            Release();
        }

        /// <summary>And it is hit, and goes down into the clouds.</summary>
        private IEnumerator Falls_(AircraftDefinition def, FactionHQ hq, FactionHQ foe, HardpointSet[] sets)
        {
            Aircraft a = null!, b = null!;
            yield return Mothership(def, hq, Km(40f, 26f, 3600f), 180f, Pods(sets, Hammerheads.Interceptor), x => a = x);
            if (a == null) yield break;
            for (int round = 1; round <= 2; round++)
            {
                yield return Mothership(def, foe, Km(41f, 17f, 2500f), Compass(Turned(Sunward, 62f)), Six(sets, Hammerheads.Interceptor, Hammerheads.A2A), x => b = x, mine: false);
                if (b == null) yield break;
                TestPilot.Take(b).Speed = 165f;
                if (!b.simplePhysics) { } else b.SetComplexPhysics();
                yield return new WaitForSeconds(3f);
                if (round == 1 && Encyclopedia.Lookup["AAM4"] is MissileDefinition sabre)
                {
                    // behind three missiles, all the way to it
                    var tt = b.transform; float side = Sunny(tt); var three = new List<Missile>();
                    hq.RpcUpdateTrackingInfo(b.persistentID);
                    yield return new WaitForFixedUpdate();
                    foreach (var off in new[] { new Vector3(0f, 0f, 0f), new Vector3(9f, -5f, -26f), new Vector3(-11f, 6f, -44f) })
                    {
                        var from = tt.TransformPoint(new Vector3(side * 430f, -70f, -1500f) + off); var way = (tt.position + b.rb.linearVelocity * 2.4f - from).normalized;
                        three.Add(NetworkSceneSingleton<Spawner>.i.SpawnMissile(sabre, from, Quaternion.LookRotation(way), way * 640f, b, a));
                    }
                    yield return new WaitForSeconds(0.12f);
                    var lead = three[0]; Vector3 was_ = lead.transform.position; var goes = new Soft(0.12f); float left_ = 9999f;
                    yield return Take("missile_in", 4f, s =>
                    {
                        if (lead != null && !lead.disabled) was_ = lead.transform.position;
                        var way = goes.Way((tt.position - was_).normalized); left_ = Vector3.Distance(was_, tt.position);
                        return new View(was_ - way * 13f + Vector3.up * 2.6f + Vector3.Cross(Vector3.up, way) * 3.4f, tt.position + Vector3.up * 1.5f, 38f, 0f, 0.01f, 200f);
                    }, 0.8f, until: () => left_ < 48f || lead == null || lead.disabled, shadows: 500f, hand: 0.5f, mount: 0.5f);
                    Line($"    behind the missile: it came to {left_:0} m");
                    foreach (var m in three) if (m != null) Away(m);
                    yield return new WaitForSeconds(0.5f);
                }
                _mortal = b; yield return new WaitForSeconds(0.5f);
                foreach (var p in b.partLookup) if (p != null) p.hitPoints = 100f;
                var t = b.transform; float o = Sunny(t); var aam = (MissileDefinition)Encyclopedia.Lookup["AAM4"];
                IEnumerator Shots()
                {
                    var shot = new List<Missile>();
                    for (int i = 0; i < 6 && b != null; i++)
                    {
                        hq.RpcUpdateTrackingInfo(b.persistentID);
                        yield return new WaitForFixedUpdate();
                        // (straight at the wing on the side of the camera, from so near that it can't get away; where they burst the game reckons what it does)
                        var hit = t.TransformPoint(new Vector3(-o * new[] { 9f, 13f, 6f, 17f, 4f, 11f }[i], 1.5f, new[] { 2f, 0f, -3f, -2f, 6f, 1f }[i])); var from = t.TransformPoint(new Vector3(-o * 60f, 60f, -190f)); var way = (hit - from).normalized;
                        var m = NetworkSceneSingleton<Spawner>.i.SpawnMissile(aam, from, Quaternion.LookRotation(way), way * 560f + b.rb.linearVelocity, b, a); shot.Add(m);
                        int which = i; var where = new Vector3(-o * new[] { 9f, 13f, 6f, 17f, 4f, 11f }[i], 1.5f, new[] { 2f, 0f, -3f, -2f, 6f, 1f }[i]);
                        IEnumerator There() { for (float s = 0f; s < 0.37f; s += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); if (b == null) yield break; if (m != null) { m.transform.position = t.TransformPoint(where); m.rb.position = m.transform.position; m.Detonate(Vector3.up, true, false); } foreach (var p in b.partLookup.Where(p => p != null && !p.IsDetached()).OrderBy(p => Vector3.Distance(p.transform.position, t.TransformPoint(where))).Take(which < 2 ? 1 : 2).ToList()) p.TakeDamage(0f, which < 2 ? 60f : 400f, 1f, which < 2 ? 40f : 200f, 0f, a.persistentID); }
                        StartCoroutine(There());
                        yield return new WaitForSeconds(i == 1 ? 0.9f : 0.28f);
                    }
                    yield return new WaitForSeconds(4f);
                    Line($"    of {shot.Count} missiles {shot.Count(m => m == null || m.disabled)} are gone; the nearest came to {(b == null ? 0f : shot.Where(m => m != null).Select(m => Vector3.Distance(m.transform.position, b.transform.position)).DefaultIfEmpty(0f).Min()):0} m; it has lost {(b == null ? 0 : b.partLookup.Count(p => p == null || p.IsDetached()))} parts, the worst has {(b == null ? 0f : b.partLookup.Where(p => p != null).Min(p => p.hitPoints)):0}");
                }
                StartCoroutine(Shots());
                var heading = new Soft(1.2f); var on = new Soft(0.7f); Vector3 was = t.position, fast = b.rb.linearVelocity;
                yield return Take("falls_" + round, 11f, s =>
                {
                    float k = s / 11f; if (t != null && b != null) { was = t.position; if (b.rb != null) fast = b.rb.linearVelocity; }
                    var way = heading.Way(Flatly(fast)); var p = on.At(was, fast);
                    return new View(p + Vector3.Cross(Vector3.up, way) * (-o * Mathf.Lerp(210f, 175f, k)) + way * Mathf.Lerp(130f, 60f, k) + Vector3.up * Mathf.Lerp(26f, 60f, k), p, Mathf.Lerp(17f, 21f, k), 0f, 0.06f);
                }, shadows: 700f, hand: 1.1f);
                Line($"  the other one: {(b == null || b.disabled ? "down" : "still flies")}, {(b == null ? 0 : b.partLookup.Count(p => p == null || p.IsDetached()))} parts off");
                _mortal = null;
            }
            Release();
        }

        // ---------- home ----------

        /// <summary>One mothership and its drones, into the last of the light: five of them fly beside it, and number 5 comes from behind and takes the place that is still free.</summary>
        private IEnumerator Together(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(48f, 14f, Said("up ", 3300f)), Compass(Turned(Sunward, Said("off ", 7f))), Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(1f);
            var t = a.transform; var kind = Hammerheads.All.First(m => m.jsonKey == Hammerheads.Interceptor); var drones = new List<Aircraft>();
            for (int i = 0; i < 6; i++) { drones.Add(Extra(kind, t.TransformPoint(new Vector3((i - 2.5f) * 30f, -60f, -60f)), t.rotation, hq)); yield return null; }
            for (int i = 0; i < drones.Count; i++) Markings.Wear(drones[i], i + 1, i + 1 == Hero ? Hammerheads.Interceptor : Hammerheads.Hive);
            yield return new WaitForSeconds(5f);
            foreach (var d in drones) { if (d == null) continue; if (!d.simplePhysics) d.SetSimplePhysics(); RecoveryPilot.GuidedNow.Add(d); }
            float now = Time.time, begin = -1f; var frame = new Soft(0.6f); int drawn = -1; Vector3 at = default; var turn = Quaternion.LookRotation(Flatly(t.forward), Vector3.up);
            Vector3 P(Vector3 p) { if (drawn != Time.frameCount) { drawn = Time.frameCount; at = frame.At(a.transform.position, a.rb.linearVelocity); } return at + turn * p; }
            // three on each side, a little behind one another; the last on the right is his
            var spots = new[] { new Vector3(-40f, -3f, 6f), new Vector3(-54f, -1f, -10f), new Vector3(-68f, 1f, -26f), new Vector3(40f, -3f, 6f), new Vector3(54f, -1f, -10f), new Vector3(68f, 1f, -26f) };
            float hand = 1f; var order = new[] { 0, 1, 2, 3, 5, 4 };                              // (whose place is which: number 5 has the last one)
            if (Said("off ", 7f) > 30f && Sunny(t) < 0f) { hand = -1f; order = new[] { 3, 4, 5, 0, 2, 1 }; }      // (on the side of the sun)
            for (int i = 0; i < drones.Count; i++)
            {
                if (drones[i] == null) continue;
                int me = i; var place = spots[order[i]];
                _posed.Add((drones[i].transform, () =>
                {
                    var stir = Air(me, Time.time - now, 1.6f); var p = place + stir; float bank = -stir.x * 3.5f, nose = -2f - stir.y, side = stir.x * 0.6f;
                    if (me + 1 == Hero)
                    {
                        // from behind and below: quick at first, then it slides in, banks and settles
                        float s = begin < 0f ? 0f : Time.time - begin, k = Ease(Mathf.Clamp01(s / Said("slides ", 4.2f)));
                        var off = new Vector3(Mathf.Lerp(Said("right ", -34f) * hand, 0f, k), Mathf.Lerp(Said("low ", -0.8f), 0f, k), Mathf.Lerp(Said("behind ", -96f), 0f, k));
                        float roll = 26f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(k)) * Mathf.Sign(off.x + 0.001f);
                        p = place + off + stir * 0.6f; bank += roll; side += -roll * 0.25f; nose -= 2.5f * Mathf.Sin(Mathf.PI * k);
                    }
                    return (P(p), turn * Quaternion.Euler(nose, side, bank));
                }));
            }
            yield return null;
            yield return Look("together", new[] { (18f, 4f, -150f, 40f), (30f, 8f, -140f, 40f), (44f, 3f, -150f, 36f), (10f, 14f, -190f, 34f), (0f, -6f, -170f, 36f), (60f, 6f, -165f, 34f) }.Select(v => ($"{v.Item1:0}_{v.Item2:0}_{v.Item3:0}", (Func<View>)(() => new View(P(new Vector3(v.Item1, v.Item2, v.Item3)), P(new Vector3(8f, 3f, 20f)), v.Item4)))).ToArray());
            if (Said("off ", 7f) > 30f)
            {
                // from the side of the sun, ahead: it passes by, and goes away with all of them
                float e = Sunny(t); begin = Time.time;
                yield return Look("side", new[] { (70f, -4f, 60f, 40f), (62f, -6f, 40f, 44f), (80f, 2f, 20f, 40f), (56f, -5f, -60f, 44f), (72f, 6f, -90f, 38f), (48f, 4f, -110f, 42f) }.Select(v => ($"{v.Item1:0}_{v.Item2:0}_{v.Item3:0}", (Func<View>)(() => new View(P(new Vector3(e * v.Item1, v.Item2, v.Item3)), P(new Vector3(e * 14f, 0f, 0f)), v.Item4)))).ToArray());
                yield return Take("end_side", 8f, s =>
                {
                    if (s <= 0f) begin = Time.time; float k = s / 8f;
                    return new View(P(new Vector3(e * Mathf.Lerp(66f, 74f, k), Mathf.Lerp(-2f, 5f, k), Mathf.Lerp(-34f, -92f, k))), P(new Vector3(e * Mathf.Lerp(16f, 10f, k), Mathf.Lerp(0f, 2f, k), Mathf.Lerp(-4f, 6f, k))), Mathf.Lerp(46f, 40f, k), 0f, 0.05f);
                }, shadows: 700f, hand: 0.6f);
                _posed.Clear(); Release(); yield break;
            }
            yield return Take("end_together", 8f, s =>
            {
                if (s <= 0f) begin = Time.time; float k = s / 8f;
                return new View(P(new Vector3(Mathf.Lerp(30f, 22f, k), Mathf.Lerp(4f, 13f, k), Mathf.Lerp(-150f, -196f, k))), P(new Vector3(Mathf.Lerp(12f, 6f, k), Mathf.Lerp(0f, 6f, k), 20f)), Mathf.Lerp(40f, 37f, k), 0f, 0.05f);
            }, shadows: 900f, hand: 0.6f);
            _posed.Clear();
            Release();
        }

        /// <summary>Two motherships and their drones, into the last of the light.</summary>
        private IEnumerator Sunset(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!, b = null!; float way = Compass(Turned(Sunward, 7f));
            yield return Mothership(def, hq, Km(48f, 14f, Said("up ", 3300f)), way, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(1f);
            yield return Mothership(def, hq, Beside(a.transform, -150f, 16f, 70f).ToGlobalPosition(), way, Loadout(sets, full: true), x => b = x, mine: false);
            if (b == null) yield break;
            TestPilot.Take(b).Speed = 170f;
            var t = a.transform; var kind = Hammerheads.All.First(m => m.jsonKey == Hammerheads.Hive); var drones = new List<Aircraft>();
            for (int i = 0; i < 10; i++) { drones.Add(Extra(kind, t.TransformPoint(new Vector3((i - 4.5f) * 30f, -60f, -60f)), t.rotation, hq)); yield return null; }
            yield return new WaitForSeconds(5f);
            foreach (var d in drones) { if (d == null) continue; if (!d.simplePhysics) d.SetSimplePhysics(); RecoveryPilot.GuidedNow.Add(d); }
            float now = Time.time; var frame = new Soft(0.6f); int drawn = -1; Vector3 at = default; var turn = Quaternion.LookRotation(Flatly(t.forward), Vector3.up);
            Vector3 P(Vector3 p) { if (drawn != Time.frameCount) { drawn = Time.frameCount; at = frame.At(a.transform.position, a.rb.linearVelocity); } return at + turn * p; }
            var spots = new[] { new Vector3(62f, 6f, 30f), new Vector3(88f, 10f, 6f), new Vector3(114f, 14f, -18f), new Vector3(-62f, 4f, 34f), new Vector3(-86f, 8f, 60f), new Vector3(-214f, 22f, 98f), new Vector3(-240f, 26f, 74f), new Vector3(-266f, 30f, 50f), new Vector3(28f, 26f, 96f), new Vector3(-28f, 28f, 104f) };
            for (int i = 0; i < drones.Count; i++) { if (drones[i] == null) continue; int me = i; _posed.Add((drones[i].transform, () => { var stir = Air(me, Time.time - now, 2.4f); return (P(spots[me] + stir), turn * Quaternion.Euler(-2f - stir.y, stir.x * 0.6f, -stir.x * 3.5f)); })); }
            yield return null;
            // behind them and a little above; they fly away from it
            yield return Take("end_behind", 10f, s => { float k = s / 10f; return new View(P(new Vector3(Mathf.Lerp(-46f, -56f, k), Mathf.Lerp(24f, 34f, k), Mathf.Lerp(-190f, -330f, k))), P(new Vector3(-76f, Mathf.Lerp(14f, 24f, k), 60f)), Mathf.Lerp(34f, 30f, k), 0f, 0.05f); }, shadows: 900f, hand: 0.6f);
            yield return Take("end_side", 8f, s => { float k = s / 8f; return new View(P(new Vector3(Mathf.Lerp(230f, 205f, k), Mathf.Lerp(-6f, 4f, k), Mathf.Lerp(150f, 90f, k))), P(new Vector3(-40f, 6f, Mathf.Lerp(30f, 24f, k))), 26f, 0f, 0.05f); }, shadows: 900f, hand: 0.8f);
            _posed.Clear();
            Release();
        }

        /// <summary>The same place in many lights, to choose from: against the sun, and with it.</summary>
        private IEnumerator Skies(AircraftDefinition def, FactionHQ hq, HardpointSet[] sets)
        {
            Aircraft a = null!;
            yield return Mothership(def, hq, Km(43f, 14f, 2600f), 12f, Loadout(sets, full: true), x => a = x);
            if (a == null) yield break;
            yield return Level(3f);
            var level = NetworkSceneSingleton<LevelInfo>.i; var t = a.transform;
            Line($"  as the mission has it: {level.timeOfDay:0.0} h, clouds {level.conditions:0.00} at {level.cloudHeight:0} m; the Mercator {a.GlobalPosition().y:0} m up, {a.radarAlt:0} m over the ground");
            var hours = Plugin.SelfTestParts.Value.Contains("dawn") ? new[] { 6.2f, 6.5f, 6.9f, 7.4f } : new[] { 16.6f, 17.1f, 17.4f, 17.7f };
            foreach (float clouds in new[] { 0.3f, 0.45f, 0.6f })
                foreach (float hour in hours)
                {
                    Sky(hour, clouds, a.GlobalPosition().y - 1000f);
                    yield return new WaitForSeconds(0.7f);
                    var sun = RenderSettings.sun != null ? -RenderSettings.sun.transform.forward : Vector3.right; var flat = Flatly(sun);
                    string at = string.Format(CultureInfo.InvariantCulture, "{0:0.00}_{1:00.0}", clouds, hour);
                    if (clouds < 0.31f) Line($"  {hour:0.0} h: the sun stands {Mathf.Asin(sun.y) * Mathf.Rad2Deg:0.0} degrees high, {Mathf.Atan2(sun.x, sun.z) * Mathf.Rad2Deg:0} degrees round");
                    // against the light, a little to its side; and with the light in the back
                    var against = Quaternion.Euler(0f, 24f, 0f) * -flat;
                    yield return Shot("sky_" + at + "_against", t.position + against * 260f + Vector3.up * 24f, t.position + flat * 40f, 30f);
                    yield return Shot("sky_" + at + "_with", t.position + Quaternion.Euler(0f, 40f, 0f) * flat * 170f + Vector3.up * 14f, t.position, 30f);
                }
            Release();
        }
    }
}

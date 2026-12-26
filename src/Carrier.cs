// Mercators flown by the computer, on either side, as motherships. In the game they fly at their objective, drop all they have and go
// home. With Hammerheads aboard they now do what a player would: stay some 26 km short of the enemy, on a wide circle, steady enough
// for their drones to come aboard; send them out, take them back, rearm them, send them out again; turn away when somebody shoots at
// them or an enemy aircraft comes near, and send their fighters against that; and land when they are out of reloads, low on fuel or damaged. Their drones hunt by themselves, non-stop (Relaunch.cs); their
// Guardians stay with them. For the game to send such ones there are three loadouts more in its own list for the computer.
// On the host, which flies all of the computer's aircraft.
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class CarrierPilot : PilotBaseState
    {
        private const float Standoff = 26000f, Reach = 50000f, AirReach = 40000f, Round = 11000f, Above = 2200f, Cruise = 165f, Fast = 215f;
        private GlobalPosition _station, _home;
        private bool _placed, _behind;
        private float _bank;
        private float _look, _flee, _measures, _eject, _trim = 0.55f, _lift, _height = 2600f, _top, _topAt, _tanks = 1f;
        internal string Doing = "";

        /// <summary>One of the computer's with drones aboard.</summary>
        internal static bool Takes(Aircraft? a) => Deck.Server && Plugin.ComputerCarriers.Value && a != null && !a.disabled && a.Player == null && a.TryGetComponent<Deck>(out var deck) && deck.Bays.Any(b => b.Usable && b.Loaded);

        // ---------- what the computer's Mercators carry ----------

        private const float Tanks = 0.6f;
        internal static bool Drones(StandardLoadout? l) => l?.loadout?.mounts != null && l.loadout.mounts.Any(m => m.WeaponMount != null && (Hammerheads.All.Any(h => h.jsonKey == m.WeaponMount.jsonKey) || StealthPods.Mounts.Contains(m.WeaponMount)));

        internal static void Loadouts(AircraftDefinition mercator, HardpointSet[] sets)
        {
            var p = mercator.aircraftParameters;
            if (p == null) return;
            WeaponMount? In(string kind, bool pod) => pod ? StealthPods.Mounts.FirstOrDefault(m => m.jsonKey == kind + StealthPods.KeySuffix) : Hammerheads.All.FirstOrDefault(m => m.jsonKey == kind);
            StandardLoadout Make(string name, string bays, string tips, string inner)
            {
                var mounts = sets.Select(s => s.name == "Rear Drop Bays" ? In(bays, false) : StealthPods.Is(s) ? In(s.name.Contains("Wingtip") ? tips : inner, true) : null).Select(m => new Loadout.Mount(m!)).ToList();
                var l = new Loadout(mounts);
                l.DebugCopyRuntimeToInspector();
                return new StandardLoadout { Name = name, loadout = l, FuelRatio = Tanks };
            }
            // its own one with drones has fuel to drop them and go home; a mothership stays out there
            var theirs = (p.StandardLoadouts ?? new StandardLoadout[0]).Where(Drones).Select(l => (l, fuel: l.FuelRatio)).ToArray();
            var ours = new[]
            {
                Make("Mothership, ground attack", Hammerheads.A2G, Hammerheads.Strike, Hammerheads.All.Any(m => m.jsonKey == Hammerheads.Hive) ? Hammerheads.Hive : Hammerheads.Swarm),
                Make("Mothership, air superiority", Hammerheads.A2A, Hammerheads.Interceptor, Hammerheads.Guardian),
                Make("Mothership, against air defences", Hammerheads.Hunter, Hammerheads.Decoy, Hammerheads.Jammer),
            };
            p.StandardLoadouts = (p.StandardLoadouts ?? new StandardLoadout[0]).Concat(ours).ToArray();
            // (the setting can be changed while the game runs)
            void Switch()
            {
                bool on = Plugin.ComputerCarriers.Value;
                foreach (var l in ours) l.disabled = !on;
                foreach (var (l, fuel) in theirs) l.FuelRatio = on ? Mathf.Max(fuel, Tanks) : fuel;
            }
            Switch();
            Plugin.ComputerCarriers.SettingChanged += (_, __) => Switch();
        }

        // ---------- flying it ----------

        public override void EnterState(Pilot pilot)
        {
            this.pilot = pilot;
            Initialize(pilot);
            stateDisplayName = "Mothership";
            aircraft.SetFlightAssistToDefault();
            if (aircraft.gearState == LandingGear.GearState.LockedExtended && aircraft.radarAlt > 30f) aircraft.SetGear(deployed: false);
            var home = aircraft.NetworkHQ != null ? aircraft.NetworkHQ.GetNearestAirbase(aircraft.transform.position) : null;
            _home = home != null ? home.center.GlobalPosition() : aircraft.GlobalPosition();
            // (after a landing it broke off this is a new pilot: what it set out with stays what it was)
            var deck = aircraft.GetComponent<Deck>();
            if (deck.SetOutWith <= 0f) deck.SetOutWith = aircraft.GetFuelLevel();
            _tanks = deck.SetOutWith;
            Plugin.Log.LogInfo($"A mothership of the computer's ({aircraft.NetworkHQ?.faction?.factionName}), with {aircraft.GetComponent<Deck>().Bays.Count(b => b.Loaded)} Hammerheads");
        }

        public override void LeaveState()
        {
            if (aircraft == null || !aircraft.TryGetComponent<Deck>(out var deck)) return;
            foreach (var b in deck.Bays) b.Duty = null;
            foreach (var h in deck.Hold) h.Duty = null;
            if (Flight.Of(aircraft) is Flight f) foreach (var d in f.Out) d.Again = false;
        }

        public override void UpdateState(Pilot pilot) { }

        public override void FixedUpdateState(Pilot pilot)
        {
            if (aircraft == null || aircraft.disabled) return;
            float now = Time.timeSinceLevelLoad;
            if (now >= _look || now < _look - 3f) { _look = now + 2f; if (!Decide(now)) { pilot.SwitchState(pilot.AILandingState ??= new AIPilotLandingState()); return; } }
            if (now >= _measures || now < _measures - 1f) { _measures = now + 0.25f; Measures(now); }
            if (now >= _eject || now < _eject - 6f) { _eject = now + 5f; if (Lost()) { aircraft.StartEjectionSequence(); return; } }
            var at = aircraft.GlobalPosition();
            GlobalPosition to; float speed = Cruise, bank = 17f;
            if (now < _flee)
            {
                // away from it all, home
                var way = Flat(_home - at);
                to = at + (way.magnitude > 4000f ? way.normalized : Flat(aircraft.transform.forward).normalized) * 12000f;
                (speed, bank) = (Fast, 40f);
            }
            else
            {
                var from = Flat(at - _station);
                float far = from.magnitude;
                if (far > Round * 2f) { to = at - from.normalized * 12000f; speed = far > 25000f ? Fast : Cruise; }
                else
                {
                    var on = far > 100f ? from / far : Vector3.forward;
                    to = _station + Quaternion.Euler(0f, far > Round * 1.3f ? 60f : 38f, 0f) * on * Round;
                }
            }
            if (_behind && now >= _flee) speed -= 15f;
            Fly(Flat(to - at), speed, bank);
        }

        /// <summary>
        /// That way, at _height, no steeper than that. The game's own autopilot points the nose, and a Mercator with a level nose climbs
        /// and climbs; a drone needs one that keeps its height. So the stick asks for the pitch that brings the flight path to it.
        /// </summary>
        private void Fly(Vector3 way, float wanted, float most)
        {
            var t = aircraft.transform; var v = aircraft.rb.linearVelocity;
            if (Time.time > _topAt || Time.time < _topAt - 2f) { _topAt = Time.time + 0.5f; _top = Top(t.position, v); }
            float height = t.position.y - Datum.LocalSeaY, left = Mathf.DeltaAngle(0f, t.eulerAngles.z), pace = Mathf.Max(aircraft.speed, 60f);
            float level = Mathf.Max(_height, _top + 500f);
            bool danger = height < _top + 200f || (v.y < 0f && aircraft.radarAlt + v.y * 9f < 200f);
            // (after the take-off it needs speed more than height: slow, it climbs only as much as it must)
            float can = Mathf.Lerp(aircraft.radarAlt < 60f ? 8f : 2.5f, 28f, Mathf.InverseLerp(90f, 150f, aircraft.speed));
            float rise = Mathf.Clamp((level - height) * 0.08f, -10f, height < _top + 500f ? can : Mathf.Min(can, 12f));
            if (danger && aircraft.speed > 70f) rise = Mathf.Max(rise, Mathf.Min(28f, (aircraft.speed - 60f) * 0.35f));
            float off = Mathf.Clamp((rise - v.y) / pace, -0.12f, 0.12f), dt = Time.fixedDeltaTime;
            _lift = Mathf.Clamp(_lift + off * 0.8f * dt, -0.5f, 0.5f);
            controlInputs.pitch = -Mathf.Clamp(off * 4f + _lift, -0.7f, danger ? 1f : 0.7f);    // the game's + is nose down
            var on = Flat(v);
            float turn = on.sqrMagnitude > 1f && way.sqrMagnitude > 1f ? Vector3.SignedAngle(on, way, Vector3.up) : 0f;
            _bank = Mathf.MoveTowards(_bank, danger ? 0f : Mathf.Clamp(turn * 0.8f, -most, most), 6f * dt);
            controlInputs.roll = Mathf.Clamp(Mathf.DeltaAngle(-_bank, left) * 0.03f, -0.6f, 0.6f);
            controlInputs.yaw = 0f;
            controlInputs.brake = 0f;
            _trim = Mathf.Clamp01(_trim + (wanted - aircraft.speed) * 0.01f * dt);
            controlInputs.throttle = Mathf.Clamp01(_trim + (wanted - aircraft.speed) * 0.05f);
            aircraft.FilterInputs();
        }

        /// <summary>The highest ground on the way over the next half minute (metres above the sea).</summary>
        private static float Top(Vector3 from, Vector3 v)
        {
            float top = 0f;
            for (int k = 0; k <= 12; k++)
                if (Physics.Raycast(from + Flat(v) * (2.5f * k) + Vector3.up * 4000f, Vector3.down, out var hit, 14000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) top = Mathf.Max(top, hit.point.y - Datum.LocalSeaY);
            return top;
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Where to be, and what to send out. False: it is time to land.</summary>
        private bool Decide(float now)
        {
            var hq = aircraft.NetworkHQ;
            if (hq == null || !aircraft.TryGetComponent<Deck>(out var deck) || !(Flight.Of(aircraft) is Flight flight)) return false;
            bool any = deck.Bays.Any(b => b.Usable && (b.Loaded || (b.Loading && !float.IsInfinity(b.ReadyAt)))) || deck.Hold.Any(h => !float.IsInfinity(h.ReadyAt));
            // (a mission may send one with little: that is no reason to turn round at once)
            string why = !Plugin.ComputerCarriers.Value ? "ComputerCarriers is off" : aircraft.GetFuelLevel() < Mathf.Min(0.22f, _tanks * 0.5f) ? "it is low on fuel" : aircraft.partDamageTracker.GetDetachedRatio() > 0.04f ? $"it is damaged ({aircraft.partDamageTracker.GetDetachedRatio():P0} of its parts gone)" : !any && flight.Out.Count == 0 ? "it has no drones left" : "";
            if (why != "") { Doing = why; Plugin.Log.LogInfo($"A mothership of the computer's ({hq.faction?.factionName}) goes home: {why}; it took {deck.Recovered} Hammerheads back, which destroyed {flight.Score}"); return false; }

            // the nearest enemies it knows of; without any, its objective, or their nearest base
            var at = aircraft.GlobalPosition();
            GlobalPosition? enemy = null; float near = 150000f, air = 150000f; bool chased = false;
            foreach (var item in hq.trackingDatabase)
            {
                if (!item.Value.TryGetUnit(out var u) || u == null || u.disabled || u.NetworkHQ == null || u.NetworkHQ == hq || u is Missile) continue;
                var there = item.Value.GetPosition();
                float far = FastMath.Distance(there, at);
                if (u is Aircraft)
                {
                    if (u.speed < 60f) continue;
                    air = Mathf.Min(air, far);
                    chased |= far < 15000f && !(u.definition != null && u.definition.jsonKey == Plugin.DroneKey);
                    continue;
                }
                if (far < near) (near, enemy) = (far, there);
            }
            if (enemy == null && MissionPosition.TryGetClosestObjectivePosition(aircraft, out var objective)) enemy = objective.Position;
            if (enemy == null)
                enemy = FactionRegistry.airbaseLookup.Values.Where(b => b != null && b.CurrentHQ != null && b.CurrentHQ != hq).OrderBy(b => FastMath.Distance(b.center.GlobalPosition(), at)).Select(b => (GlobalPosition?)b.center.GlobalPosition()).FirstOrDefault();
            if (enemy is GlobalPosition e)
            {
                var back = Flat(_home - e);
                var want = e + (back.magnitude > 1000f ? back.normalized : Vector3.back) * Mathf.Min(Standoff, Mathf.Max(back.magnitude + 3000f, 14000f));
                // (it doesn't follow every one that moves)
                if (!_placed || Flat(want - _station).magnitude > 6000f) (_station, _placed) = (want, true);
                near = Flat(e - at).magnitude;
            }
            else if (!_placed) (_station, _placed) = (_home, true);
            float ground = 0f;
            for (int k = 0; k <= 6; k++)
            {
                var over = at + Flat(_station - at) * (k / 6f);
                if (Physics.Raycast(new GlobalPosition(over.x, 9000f, over.z).ToLocalPosition(), Vector3.down, out var hit, 12000f, (int)PhysicsLayers.StaticsMask | (int)PhysicsLayers.WaterMask)) ground = Mathf.Max(ground, hit.point.ToGlobalPosition().y);
            }
            _height = ground + Above;
            _behind = Behind();
            if (chased || (missileWarningSystem != null && missileWarningSystem.knownMissiles.Count > 0)) _flee = now + 25f;

            // (on the run those for the ground stay aboard; the fighters are what it has against an aircraft)
            bool send = near < Reach && now >= _flee - 20f;
            foreach (var b in deck.Bays)
                b.Duty = !b.Loaded && !b.Loading ? null : !send && !(air < AirReach && Fighter(b.Kind)) ? null : b.Duty ?? new Deck.Duty { Standing = b.Kind == Hammerheads.Guardian ? Order.Escort : Order.Hunt };
            foreach (var h in deck.Hold) h.Duty ??= new Deck.Duty { Standing = h.Kind == Hammerheads.Guardian ? Order.Escort : Order.Hunt };
            Doing = now < _flee ? "turning away" : Flat(_station - at).magnitude > Round * 2f ? "on its way" : "on station";
            return true;
        }

        /// <summary>
        /// Another of the computer's motherships a little ahead: those of a side fly the same way to the same circle, at the same speed, and would
        /// stay on top of each other for good. So the one behind goes slower until there is room; of two abreast one of them.
        /// </summary>
        private bool Behind()
        {
            foreach (var f in Flight.Flights)
            {
                var o = f != null ? f.Mother : null;
                if (o == null || o == aircraft || o.disabled || o.Player != null || o.NetworkHQ != aircraft.NetworkHQ || o.radarAlt < 100f) continue;
                var to = Flat(o.transform.position - aircraft.transform.position);
                float along = Vector3.Dot(to, Flat(aircraft.transform.forward).normalized);
                if (to.magnitude < 8000f && (along > 300f || (along > -300f && o.persistentID.Id < aircraft.persistentID.Id))) return true;
            }
            return false;
        }

        private static bool Fighter(string kind) => kind == Hammerheads.A2A || kind == Hammerheads.Interceptor || kind == Hammerheads.Gunfighter;

        /// <summary>Flares, or whatever it has against the nearest missile.</summary>
        private void Measures(float now)
        {
            var missile = missileWarningSystem?.knownMissiles.Where(m => m != null && !m.disabled).OrderBy(m => Vector3.Distance(m.transform.position, aircraft.transform.position)).FirstOrDefault();
            bool use = false;
            if (missile != null && Vector3.Distance(missile.transform.position, aircraft.transform.position) < 7000f)
            {
                string kind = aircraft.countermeasureManager.ChooseCountermeasure(missile);
                use = kind != "" && (kind != "IR" || now % 1.5f < 0.8f);
            }
            if (use || aircraft.countermeasureTrigger) aircraft.Countermeasures(use, aircraft.countermeasureManager.activeIndex);
        }

        private bool Lost() => WaterManager.IsUnderWater(aircraft.cockpit.xform.position) || (aircraft.radarAlt > 40f && aircraft.partDamageTracker.GetDetachedRatio() > 0.12f);
    }
}

// Another class for a drone while it is rearmed: it comes home a Gunfighter and goes out again a Strike. Its pilot says so when
// calling it home, or while it is being made ready; the reload it takes is the same. A dearer class costs the difference, a cheaper one
// gives it back.
//
// To the game a Mercator's drones are weapons, in groups of the same kind, and a group is known by its number: in the weapon list, in the
// messages between players, in the marks for what is firing. So a drone that changes its class changes its group, and the groups of
// the other weapons must keep their numbers. The host works out a table (which bay is in which group, and of which class), and every
// machine makes its groups from that table, whatever they were before. The table is sent with every change and now and then, so
// that somebody who joins later has the same as the others; with it goes what else belongs to the bays.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class Deck
    {
        /// <summary>A drone in the hold behind the drop bays.</summary>
        internal sealed class Stored { public float ReadyAt; public string Kind = "", Next = ""; public int Number; public Duty? Duty; public bool Queued; public List<Unit>? SentAt; }

        private const int TableMark = 0x4D55;
        private static readonly AccessTools.FieldRef<MountedUnit, Loadout> Load = AccessTools.FieldRefAccess<MountedUnit, Loadout>("loadout");
        private static readonly AccessTools.FieldRef<WeaponManager, System.Action> Changed = AccessTools.FieldRefAccess<WeaponManager, System.Action>("OnStationChanged");
        private static readonly AccessTools.FieldRef<RadialMenuMain, Aircraft> MenuOf = AccessTools.FieldRefAccess<RadialMenuMain, Aircraft>("aircraft");
        private static readonly System.Reflection.MethodInfo MenuWeapons = AccessTools.Method(typeof(RadialMenuMain), "SetupWeapons");
        private bool _sorted;
        private float _tellTable;
        private readonly Dictionary<Bay, float> _differs = new Dictionary<Bay, float>();

        private static WeaponMount? ClassAt(int index) => index > 0 && index <= Hammerheads.All.Count ? Hammerheads.All[index - 1] : null;

        /// <summary>The classes this Mercator's side may use here (a mission can forbid weapons).</summary>
        internal static IEnumerable<string> Offered(Aircraft mother) => Hammerheads.All.Where(m => WeaponChecker.MountAllowedHQ(m, mother.NetworkHQ)).Select(m => m.jsonKey);

        // ---------- what the pilot wants ----------

        /// <summary>A drone aboard that is being rearmed, by its number: as what it is to go out again. "" as what it is.</summary>
        internal void Wish(int number, string kind)
        {
            foreach (var b in Bays) if (b.Loading && !float.IsInfinity(b.ReadyAt) && b.Number == number) b.Next = kind == b.Came ? "" : kind;
            foreach (var h in Hold) if (h.ReadyAt > Time.timeSinceLevelLoad && !float.IsInfinity(h.ReadyAt) && h.Number == number) h.Next = kind == h.Kind ? "" : kind;
            _tellTable = 0f;
        }

        /// <summary>Those aboard that are about to go out again by themselves: ready in their bay, on the way out of it, or ready in the hold.</summary>
        internal IEnumerable<(int number, string kind, string next, float left, bool again)> OnTheWay =>
            Bays.Where(b => b.Usable && !b.Loading && (b.Duty != null || b.Queued) && b.Number > 0 && (b.Loaded || Leaving(b)) && !IsOut(b.Number)).Select(b => (b.Number, b.Kind, "", 0f, true))
                .Concat(Hold.Where(h => h.ReadyAt <= Time.timeSinceLevelLoad && (h.Duty != null || h.Queued) && h.Number > 0).Select(h => (h.Number, h.Kind, h.Next, 0f, true)));

        /// <summary>It is out there: another player's machine can take a moment longer to clear its place aboard, and nobody may be on the list twice.</summary>
        private bool IsOut(int number) => Flight.Of(Mother) is Flight f && f.Out.Any(o => o.Number == number);

        /// <summary>Launched, and not out yet: that takes a second or two, and an order can come just then.</summary>
        private static bool Leaving(Bay b) => !b.Loaded && !b.Loading && Time.timeSinceLevelLoad - b.Since < 8f;

        /// <summary>Everybody aboard that an order can mean: also those with nothing left to rearm them with, who would go on with their old one after a stop at a base.</summary>
        internal IEnumerable<(int number, string kind, string next, float left, bool again)> InReach => InWork.Concat(OnTheWay)
            .Concat(Bays.Where(b => b.Usable && b.Loading && float.IsInfinity(b.ReadyAt) && b.Duty != null && b.Number > 0).Select(b => (b.Number, b.Came, "", float.PositiveInfinity, true)))
            .Concat(Hold.Where(h => float.IsInfinity(h.ReadyAt) && h.Duty != null && h.Number > 0).Select(h => (h.Number, h.Kind, "", float.PositiveInfinity, true)));

        /// <summary>It goes out for one order more, and that is it: told so while it was aboard, without "non-stop".</summary>
        internal bool Once(int number) => Bays.Any(b => b.Number == number && (b.Duty is { Once: true } || (b.Duty == null && b.Queued))) || Hold.Any(h => h.Number == number && (h.Duty is { Once: true } || (h.Duty == null && h.Queued)));

        /// <summary>What a class carries (for one that is aboard: there is no aircraft to ask).</summary>
        internal static List<WeaponInfo> Arms(string key)
        {
            var unit = Hammerheads.All.FirstOrDefault(m => m.jsonKey == key)?.prefab.GetComponentInChildren<MountedUnit>(true);
            var with = unit != null ? Load(unit) : null;
            return with == null ? new List<WeaponInfo>() : with.mounts.Where(m => m.WeaponMount != null && m.WeaponMount.info != null).Select(m => m.WeaponMount.info).ToList();
        }

        /// <summary>Those aboard that are being rearmed: number, class, the one it will be, seconds left, and whether they go out again by themselves.</summary>
        internal IEnumerable<(int number, string kind, string next, float left, bool again)> InWork =>
            Bays.Where(b => b.Usable && b.Loading && !float.IsInfinity(b.ReadyAt) && b.Number > 0).Select(b => (b.Number, b.Came, b.Next, b.ReadyAt - Time.timeSinceLevelLoad, b.Duty != null))
                .Concat(Hold.Where(h => h.ReadyAt > Time.timeSinceLevelLoad && !float.IsInfinity(h.ReadyAt) && h.Number > 0).Select(h => (h.Number, h.Kind, h.Next, h.ReadyAt - Time.timeSinceLevelLoad, h.Duty != null)));

        /// <summary>Those still aboard get their numbers in the order in which they are launched, group after group; each keeps its own from then on.</summary>
        private void Plan()
        {
            if (!_sorted || !(Flight.Of(Mother) is Flight flight)) return;
            bool all = true;
            foreach (var b in Bays)
            {
                if (b.Planned > 0 && (b.Number > 0 || b.Loading || (b.Loaded && IsOut(b.Planned)))) b.Planned = 0;
                if (b.Loaded && b.Number == 0 && b.Planned == 0) all = false;
            }
            if (all) return;
            foreach (var w in Mother.weaponStations.SelectMany(s => s.Weapons).ToList())
                if (Bays.FirstOrDefault(b => b.Unit == w) is Bay b && b.Loaded && b.Number == 0 && b.Planned == 0) b.Planned = flight.FreeNumber();
        }

        internal IEnumerable<int> Numbers => Bays.Where(b => b.Number > 0 || b.Planned > 0).Select(b => b.Number > 0 ? b.Number : b.Planned).Concat(Hold.Where(h => h.Number > 0).Select(h => h.Number));

        private const int Poor = 0x100;

        /// <summary>
        /// On the host, when a drone is ready: the class it goes out as, as its place in the list. What it came as, or what its pilot wants it to
        /// be: that costs the difference. Without the money it stays what it is, and the class that was wanted goes with it, for the message.
        /// </summary>
        private int Outfit(string came, string next)
        {
            int was = Hammerheads.IndexOf(came), index = Hammerheads.IndexOf(next);
            var to = ClassAt(index);
            if (to == null || next == came || !WeaponChecker.MountAllowedHQ(to, Mother.NetworkHQ)) return was;
            float more = to.info.costPerRound - (ClassAt(was)?.info.costPerRound ?? 0f);
            var player = Mother.Player;
            if (player != null && more > 0f && player.Allocation < more) return was | Poor | index << 16;
            if (player != null) player.AddAllocation(-more);
            return index;
        }

        /// <summary>On every machine: what stands ready in that bay is of that class from now on.</summary>
        private void Refit(Bay bay, int index)
        {
            var to = ClassAt(index & 0xFF);
            if (to == null || bay.Unit.info == to.info) return;
            var table = Table();
            if (!table.TryGetValue(bay, out var was)) return;
            int from = was.group, last = Mother.weaponStations.Count - 1;
            bool alone = table.Values.Count(t => t.group == from) == 1, ends = table.Values.Any(t => t.group == last);
            int with = table.Where(t => t.Key != bay && t.Value.group != from && t.Value.kind == to).Select(t => t.Value.group).DefaultIfEmpty(-1).First();
            int group = from;
            if (with >= 0 && (!alone || ends)) group = with;
            else if (with < 0 && !alone) group = last + 1;
            table[bay] = (group, to);
            // the last of its group: the group at the end takes the number that is free now; only drones ever get another
            if (alone && group != from && from != last) foreach (var b in table.Keys.ToList()) if (table[b].group == last) table[b] = (from, table[b].kind);
            Arrange(table);
        }

        // ---------- the groups ----------

        /// <summary>As it is: each bay's group, and its class.</summary>
        private Dictionary<Bay, (int group, WeaponMount kind)> Table()
        {
            var table = new Dictionary<Bay, (int, WeaponMount)>();
            foreach (var b in Bays)
            {
                if (b.Unit == null || !(Hammerheads.All.FirstOrDefault(m => m.info == b.Unit.info) is WeaponMount kind)) continue;
                int at = Mother.weaponStations.FindIndex(s => s.Weapons.Contains(b.Unit));
                if (at >= 0) table[b] = (at, kind);
            }
            return table;
        }

        private void Arrange(Dictionary<Bay, (int group, WeaponMount kind)> table)
        {
            var all = Mother.weaponStations;
            var units = new HashSet<Weapon>(table.Keys.Select(b => (Weapon)b.Unit));
            var mine = all.Where(s => s.Weapons.Any(w => units.Contains(w))).ToList();
            var others = new Queue<WeaponStation>(all.Where(s => !mine.Contains(s)));
            var groups = table.GroupBy(t => t.Value.group).ToDictionary(g => g.Key, g => g.ToList());
            int count = others.Count + groups.Count;
            if (groups.Count == 0 || groups.Keys.Any(k => k < 0 || k >= count)) return;        // not (yet) the same aircraft as the host's
            var manager = Mother.weaponManager;
            var current = manager.currentWeaponStation;
            var stays = groups.OrderBy(g => g.Key).ToDictionary(g => g.Key, g => (WeaponStation?)null);
            foreach (int k in stays.Keys.ToList()) { var same = mine.FirstOrDefault(s => s.WeaponInfo == groups[k][0].Value.kind.info); if (same != null) { stays[k] = same; mine.Remove(same); } }
            all.Clear();
            for (int i = 0; i < count; i++)
            {
                if (!groups.TryGetValue(i, out var bays)) { var o = others.Dequeue(); all.Add(o); o.Number = (byte)i; continue; }
                var kind = bays[0].Value.kind;
                var station = stays[i];
                if (station == null && mine.Count > 0) { station = mine[0]; mine.RemoveAt(0); }
                station ??= new WeaponStation(Mother, kind.Cargo, kind.GearSafety, kind.GroundSafety, kind.sortWeapons);
                (station.OwnerUnit, station.WeaponInfo, station.Number, station.TypeLookup) = (Mother, kind.info, (byte)i, new Dictionary<UnitDefinition, OpportunityThreat>());
                station.Weapons.Clear();
                foreach (var b in bays.OrderBy(b => b.Key.Unit.priority).ThenBy(b => b.Key.Id))
                {
                    if (b.Key.Unit.info != kind.info) { b.Key.Unit.info = kind.info; Load(b.Key.Unit) = (Loadout)Load(kind.prefab.GetComponentInChildren<MountedUnit>(true)).Clone(); }
                    b.Key.Unit.SetWeaponStation(station);
                    station.Weapons.Add(b.Key.Unit);
                }
                all.Add(station);
                Count(station);
            }
            // what its pilot has in hand, and sees of it
            if (current == null || !all.Contains(current)) { current = all[table.Values.Min(t => t.group)]; manager.currentWeaponStation = current; if (Mother.LocalSim && Mother.Player != null) Mother.SetActiveStation(current.Number); }
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft != Mother) return;
            hud.ShowWeaponStation(current);
            Changed(manager)?.Invoke();
            var menu = SceneSingleton<RadialMenuMain>.i;
            if (menu != null && MenuOf(menu) == Mother) MenuWeapons?.Invoke(menu, null);
        }

        // ---------- the same on every machine ----------

        /// <summary>From the host to all, with every change and every few seconds.</summary>
        private void TellTable()
        {
            // (the one that turns in the menu where aircraft are chosen is nobody's but the host's own)
            if (!Mother.networked || GameManager.gameState != GameState.Multiplayer || Time.time < _tellTable) return;
            _tellTable = Time.time + (Bays.Any(b => b.Loading) ? 1f : 5f);
            var table = Table();
            int Left(float at) => float.IsInfinity(at) ? 1023 : Mathf.Clamp(Mathf.CeilToInt(at - Time.timeSinceLevelLoad), 0, 1000);
            var l = new List<int> { TableMark, table.Count };
            foreach (var t in table)
            {
                var b = t.Key;
                l.Add(b.Id | t.Value.group << 8 | Hammerheads.IndexOf(t.Value.kind.jsonKey) << 16 | (b.Loaded ? 1 : 0) << 24 | (b.Loading ? 1 : 0) << 25 | (b.Pod != null && b.Pod.Gone ? 1 : 0) << 26 | Hammerheads.IndexOf(b.Came) << 27);
                l.Add((b.Number > 0 ? b.Number & 0x7F : b.Planned > 0 ? b.Planned & 0x7F | 0x80 : 0) | Hammerheads.IndexOf(b.Next) << 8 | b.Supplies << 16 | (b.Duty is { Once: true } ? 1 : 0) << 19 | Left(b.ReadyAt) << 20 | (b.Duty != null ? 1 : 0) << 30 | (b.Queued ? 1 : 0) << 31);
            }
            foreach (var h in Hold) l.Add(Hammerheads.IndexOf(h.Kind) | Hammerheads.IndexOf(h.Next) << 6 | (h.Number & 0x7F) << 12 | (h.Duty is { Once: true } ? 1 : 0) << 19 | Left(h.ReadyAt) << 20 | (h.Duty != null ? 1 : 0) << 30 | (h.Queued ? 1 : 0) << 31);
            Mother.RpcRearm(new RearmEventArgs { Rearmer = Mother, Stations = l.ToArray() });
        }

        private void HearTable(int[] s)
        {
            if (s.Length < 2 || s.Length < 2 + 2 * s[1] || Bays.Count == 0) return;
            float now = Time.timeSinceLevelLoad;
            float At(int left) => left == 1023 ? float.PositiveInfinity : now + left;
            Duty? For(Duty? old, int word) { if ((word >> 30 & 1) == 0) return null; old ??= new Duty(); old.Once = (word >> 19 & 1) != 0; return old; }
            var table = new Dictionary<Bay, (int group, WeaponMount kind)>();
            for (int i = 2; i < 2 + 2 * s[1]; i += 2)
            {
                var b = Bays.FirstOrDefault(x => x.Id == (s[i] & 0xFF));
                if (b == null || b.Unit == null || !(ClassAt(s[i] >> 16 & 0xFF) is WeaponMount kind)) continue;
                table[b] = (s[i] >> 8 & 0xFF, kind);
                b.Came = Hammerheads.KeyAt(s[i] >> 27 & 0x1F);
                int number = s[i + 1] & 0x7F; bool planned = (s[i + 1] & 0x80) != 0;
                (b.Number, b.Planned, b.Next, b.Supplies) = (planned ? 0 : number, planned ? number : 0, Hammerheads.KeyAt(s[i + 1] >> 8 & 0xFF), s[i + 1] >> 16 & 7);
                b.Duty = For(b.Duty, s[i + 1]);
                b.Queued = s[i + 1] < 0;
                if (b.Loading) b.ReadyAt = At(s[i + 1] >> 20 & 0x3FF);
                // somebody who joined later has drones and pods that are long gone: if it stays so for a while, they go here too
                bool loaded = (s[i] >> 24 & 1) != 0, loading = (s[i] >> 25 & 1) != 0, gone = (s[i] >> 26 & 1) != 0;
                bool differs = !b.Arm.Out && !b.Loading && !loading && (loaded != b.Loaded || (b.Pod != null && gone != b.Pod.Gone));
                if (!differs) { _differs.Remove(b); continue; }
                if (!_differs.TryGetValue(b, out float since)) { _differs[b] = now; continue; }
                if (now - since < 7f) continue;
                _differs.Remove(b);
                if (!loaded && b.Loaded) b.Unit.ForceRemoval(); else if (loaded && !b.Loaded && Station(b) is WeaponStation station) b.Unit.Rearm(1, station);
                if (gone && b.Pod != null && !b.Pod.Gone) b.Pod.LetGo(quiet: true);
                Count(Station(b));
            }
            var mine = Table();
            if (table.Count == mine.Count && (!_sorted || table.Any(t => !mine.TryGetValue(t.Key, out var m) || m != t.Value))) { _sorted = true; Arrange(table); }
            Hold.Clear();
            for (int i = 2 + 2 * s[1]; i < s.Length; i++) Hold.Add(new Stored { Kind = Hammerheads.KeyAt(s[i] & 0x3F), Next = Hammerheads.KeyAt(s[i] >> 6 & 0x3F), Number = s[i] >> 12 & 0x7F, ReadyAt = At(s[i] >> 20 & 0x3FF), Duty = For(null, s[i]), Queued = s[i] < 0 });
        }

        /// <summary>Each group in the same order on every machine, from the start.</summary>
        private void SortOnce()
        {
            if (_sorted || Bays.Count == 0 || Mother.weaponStations.Count == 0) return;
            _sorted = true;
            Arrange(Table());
        }

        /// <summary>For the tests: the groups as they are here.</summary>
        internal string Groups => string.Join(" | ", Mother.weaponStations.Select(s => $"{s.Number} {s.WeaponInfo.shortName}{(s.Weapons.Any(w => w is MountedUnit) ? ": " + string.Join(",", s.Weapons.Select(w => Bays.FirstOrDefault(b => b.Unit == w) is Bay b ? $"{b.Id}{(b.Loaded ? "+" : b.Pod != null && b.Pod.Gone ? "x" : "-")}" : "?")) : "")}"));
    }
}

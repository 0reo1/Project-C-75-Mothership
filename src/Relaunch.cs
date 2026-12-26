// The carrier keeps its drones flying by itself.
//   Non-stop: an order the pilot rests on for a moment counts beyond the next rearming. The drone comes home when it is out of weapons or
//   low on fuel, and when it is ready it is launched again with the same order, until its pilot gives another one or calls it home.
//   Guardians: those that stand ready are launched when a missile is on its way to the Mercator, as many as make two out there.
//   Launch all: every drone that stands ready goes, one after the other. Until it is out it is one of those that go out by themselves: on the
//   list, and an order reaches it.
// The host decides. A launch of its own goes to the others as one message with the bay in it: the game's own launch message only names
// the weapon group, and leaves out the player whose Mercator it is.
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class Deck
    {
        /// <summary>What a drone aboard goes out again for. (On other machines than the host's only that there is something.)</summary>
        internal sealed class Duty
        {
            public Order Standing;
            public bool StandBy, Area;
            public bool Once, Back;                                             // for this order only, not non-stop; called home when it had just been launched
            public bool Sent;                                                   // it goes only because of "launch all"; the order came while it waited
            public GlobalPosition Point;
            public List<Unit> Targets = new List<Unit>();
            internal static Duty Of(Drone d) => new Duty { Standing = d.Standing, StandBy = d.StandBy, Area = d.Area, Point = d.Point, Targets = d.Unfinished.Concat(d.Targets).Where(t => t != null && !t.disabled).Distinct().ToList() };
        }

        /// <summary>A launch the game must not send to the others itself.</summary>
        internal static bool Quiet;
        private const int Guards = 2;
        private float _go, _alarm;
        private readonly List<float> _guardsSent = new List<float>();

        /// <summary>An order for a drone that is aboard: what it goes out for, if it goes out by itself. "Come home" is: stay here.</summary>
        internal void Redirect(int number, Order order, List<Unit> targets, GlobalPosition at, bool again, bool area)
        {
            // (one that is only to be launched goes as if its pilot had fired it)
            Duty? New(Duty? old, string kind, bool queued, bool leaving = false)
            {
                if (order == Order.Home && leaving && old == null && queued) old = new Duty { Standing = kind == Hammerheads.Guardian ? Order.Escort : Order.Hunt };
                if (order == Order.Home) return leaving && old != null ? new Duty { Standing = old.Standing, StandBy = old.StandBy, Area = old.Area, Point = old.Point, Back = true } : null;
                if (!again && old == null && !queued) return null;
                bool sent = !again && (old != null ? old.Sent : queued);
                if (order != Order.Attack) return new Duty { Sent = sent, Standing = order, Point = at, Area = area && order == Order.Hunt, Once = !again };
                return new Duty { Sent = sent, Standing = old?.Standing ?? Order.Escort, StandBy = old == null || old.StandBy, Area = old != null && old.Area, Point = old?.Point ?? at, Targets = targets.ToList(), Once = !again };
            }
            // (one that is on its way out this moment can't be kept: it turns round)
            foreach (var b in Bays) if (b.Number == number && b.Number > 0 && (b.Loading || b.Loaded || ((b.Duty != null || b.Queued) && Leaving(b))))
                {
                    (b.Duty, b.Queued, b.SentAt) = (New(b.Duty, b.Kind, b.Queued, Leaving(b)), false, null);
                    Flight.FiredAt.Remove(b.Unit);                              // (what it was fired at a moment ago doesn't count any more)
                }
            foreach (var h in Hold) if (h.Number == number && h.Number > 0) (h.Duty, h.Queued, h.SentAt) = (New(h.Duty, h.Kind, h.Queued), false, null);
            _tellTable = 0f;
        }

        /// <summary>The targets it already has for when it goes out (an order for several comes in several messages).</summary>
        internal List<Unit> DutyTargets(int number) => (Bays.FirstOrDefault(b => b.Number == number && b.Duty != null)?.Duty ?? Hold.FirstOrDefault(h => h.Number == number && h.Duty != null)?.Duty)?.Targets ?? new List<Unit>();

        // ---------- launch all ----------

        private static bool Stands(Bay b) => b.Usable && b.Loaded && !b.Loading;
        /// <summary>How many stand ready, also in the hold; and how many of them have been told to go already.</summary>
        internal int Ready => Bays.Count(Stands) + Hold.Count(h => h.ReadyAt <= Time.timeSinceLevelLoad);
        internal int Queue => Bays.Count(b => b.Queued && Stands(b)) + Hold.Count(h => h.Queued);
        private bool AnyQueued => Queue > 0;
        /// <summary>Somebody would go out by himself now, if he could.</summary>
        private bool AnyWaiting => Bays.Any(b => Stands(b) && (b.Queued || b.Duty != null)) || Hold.Any(h => h.ReadyAt <= Time.timeSinceLevelLoad && (h.Queued || h.Duty != null));
        internal bool IsQueued(int number) => Bays.Any(b => b.Queued && b.Number == number) || Hold.Any(h => h.Queued && h.Number == number);

        /// <summary>The host: all that stand ready go, at those targets if there are any.</summary>
        internal void SendAll(List<Unit> targets)
        {
            if (!(Flight.Of(Mother) is Flight flight)) return;
            foreach (var b in Bays.Where(Stands))
            {
                if (b.Number == 0) (b.Number, b.Planned) = (b.Planned > 0 ? b.Planned : flight.FreeNumber(), 0);
                (b.Queued, b.SentAt) = (true, targets.ToList());
            }
            foreach (var h in Hold.Where(h => h.ReadyAt <= Time.timeSinceLevelLoad))
            {
                if (h.Number == 0) h.Number = flight.FreeNumber();
                (h.Queued, h.SentAt) = (true, targets.ToList());
            }
            _tellTable = 0f;
        }

        /// <summary>One target more for those that wait to be launched (another player's come one by one).</summary>
        internal void AlsoAt(Unit target)
        {
            foreach (var l in Bays.Where(b => b.Queued).Select(b => b.SentAt).Concat(Hold.Where(h => h.Queued).Select(h => h.SentAt))) if (l != null && l.Count < 12 && !l.Contains(target)) l.Add(target);
        }

        private float _byHand = -9f;
        /// <summary>Its pilot has just fired one: the next one that goes by itself waits until that is clear.</summary>
        internal void ByHand() => _byHand = Time.timeSinceLevelLoad;

        private bool MayGo(Bay b) => b.Usable && b.Loaded && !b.Loading && !b.Arm.Out && b.Unit.gameObject.activeSelf && !InTheWay(b) && !Lanes.Any(l => l.For == b) && Time.timeSinceLevelLoad - b.Since > 2.5f;

        /// <summary>The host: whoever is ready and has something to do goes, one every three seconds.</summary>
        private void GoAgain()
        {
            float now = Time.timeSinceLevelLoad;
            if (now < _go && now > _go - 10f) return;
            _go = now + 0.5f;
            // (landed: what was to go stays)
            if (Mother.radarAlt < 3f && (AnyQueued || Bays.Any(b => b.Duty is { Sent: true }) || Hold.Any(h => h.Duty is { Sent: true })))
            {
                foreach (var b in Bays) (b.Queued, b.SentAt, b.Duty) = (false, null, b.Duty is { Sent: true } ? null : b.Duty);
                foreach (var h in Hold) (h.Queued, h.SentAt, h.Duty) = (false, null, h.Duty is { Sent: true } ? null : h.Duty);
                _tellTable = 0f;
            }
            if (!Flying || Mother.radarAlt < 100f || Flight.Of(Mother) is not Flight flight) return;
            if (Plugin.GuardiansLaunch.Value && Bays.Any(b => b.Loaded && b.Kind == Hammerheads.Guardian))
            {
                _guardsSent.RemoveAll(t => now - t > 2.5f || now < t);      // (out by then: 1.7 s from a pod; longer, and it would count twice)
                if (flight.Out.Count(d => d.Kind == Hammerheads.Guardian && d.Craft != null && !d.Homeward) + _guardsSent.Count < Guards && Shield.Inbound(Mother) && Bays.FirstOrDefault(b => b.Kind == Hammerheads.Guardian && MayGo(b)) is Bay guard)
                {
                    _guardsSent.Add(now);
                    _go = now + 1.2f;                                            // that is urgent
                    Tell(Do.Launch, guard, arg: 1);
                    return;
                }
            }
            var next = Bays.Where(b => (b.Duty != null || b.Queued) && MayGo(b)).OrderBy(b => b.Queued || b.Duty is { Sent: true } ? 1 : 0).ThenBy(b => b.Queued || b.Duty is { Sent: true } ? b.Number : b.Since).FirstOrDefault();
            if (next == null || NotNow(Mother) != "" || (now - _byHand < 3f && now >= _byHand)) return;
            _go = now + 3f;
            Tell(Do.Launch, next);
        }

        /// <summary>On every machine: the drone in that bay goes.</summary>
        private void Go(Bay bay, WeaponStation? station, bool alarm)
        {
            if (station == null || !bay.Loaded) return;
            Flight.FiredAt.Remove(bay.Unit);
            Quiet = true;
            try { bay.Unit.Fire(Mother, null!, Mother.rb.linearVelocity, station, Mother.GlobalPosition()); }
            finally { Quiet = false; }
            Mother.RequestRearm();
            Count(station);
            Report(alarm ? "Missile inbound: Guardian launched" : $"Hammerhead {(bay.Number > 0 ? bay.Number + " " : "")}{(bay.Queued ? "launched" : "goes out again")} ({station.WeaponInfo.weaponName})");
        }
    }

    [HarmonyPatch]
    internal static class QuietLaunchPatch
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[] { nameof(Aircraft.RpcLaunchMissile), nameof(Aircraft.CmdLaunchMissile) }.Select(n => (System.Reflection.MethodBase)AccessTools.Method(typeof(Aircraft), n));
        private static bool Prefix() => !Deck.Quiet;
    }
}

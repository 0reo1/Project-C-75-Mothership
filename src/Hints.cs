// What a Mercator's pilot has to do so that the drones can come aboard, or be launched: said with the figure that is too much, or too
// little. In the list on the screen as long as it is so, and as a message, which is there in the outside views too. All of it is worked
// out on the pilot's own machine, from what their aircraft does there: nothing has to be sent, and it is in their own units.
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed partial class Deck
    {
        private const float Held = 1.2f;                                        // it counts for so long after (a drone waits a second, too)
        private const float First = 20f, Most = 120f;                           // seconds between two messages: twice as long each time, up to that
        private (string what, string now) _snag = ("", "");
        private float _snagSince, _snagAt, _look, _pulled, _sayAt, _wait = First, _nobody;
        /// <summary>For the tests: the messages, one after the other.</summary>
        internal static readonly List<string> HintsSaid = new List<string>();

        /// <summary>What keeps it from taking drones aboard, or launching them by itself, and by how much; nothing if it can. By what everybody can see of it.</summary>
        internal static (string what, string now) Snag(Aircraft mother, float pulled = 0f)
        {
            bool metric = PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric;
            if (mother.radarAlt < 3f) return ("take off", "");
            if (mother.radarAlt < 100f) return ("fly higher than " + (metric ? "100 m" : "330 ft"), "now " + UnitConverter.AltitudeReading(mother.radarAlt));
            if (mother.speed < 85f) return ("fly faster than " + (metric ? "310 km/h" : "165 kt"), "now " + UnitConverter.SpeedReading(mother.speed));
            float bank = Mathf.Abs(Mathf.DeltaAngle(0f, mother.transform.eulerAngles.z)), climb = mother.rb.linearVelocity.y;
            if (bank > 32f) return ("level your wings", $"bank {bank:0}°");
            if (Mathf.Abs(climb) > 28f) return (climb > 0f ? "climb more gently" : "descend more gently", UnitConverter.ClimbRateReading(climb));
            return pulled > 1.5f ? ("ease off the stick", "") : ("", "");
        }

        /// <summary>For the list on the screen; "" if nothing is in the way of anybody.</summary>
        internal string Hint => _snag.what == "" ? "" : (Near().Any() ? "TO TAKE THEM ABOARD " : "TO LAUNCH THEM ") + _snag.what.ToUpperInvariant() + (_snag.now != "" ? $" ({_snag.now.ToUpperInvariant()})" : "");

        /// <summary>Those that would come aboard now.</summary>
        private IEnumerable<Drone> Near() => Flight.Of(Mother) is Flight f
            ? f.Out.Where(d => d.Craft != null && (d.Now == Doing.Waiting || d.Now == Doing.Approach || (d.Now == Doing.Returning && Vector3.Distance(d.Craft.transform.position, Mother.transform.position) < 2500f)))
            : Enumerable.Empty<Drone>();

        private void Hints()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud == null || hud.aircraft != Mother || Mother.disabled) return;
            _pulled = Mathf.Lerp(_pulled, Mother.gForce, 1f - Mathf.Exp(-Time.fixedDeltaTime / 0.3f));      // (a gust isn't a pull)
            float now = Time.timeSinceLevelLoad;
            if (now < _look && now > _look - 1f) return;
            _look = now + 0.1f;
            var near = Near().ToList();
            bool queue = near.Count == 0 && (AnyQueued || (Mother.radarAlt >= 3f && AnyWaiting));
            if (near.Count > 0 || queue) _nobody = now; else { _snag = ("", ""); if (now - _nobody > 10f) (_wait, _sayAt) = (First, 0f); return; }
            var snag = Snag(Mother, queue ? 0f : _pulled);
            if (snag.what != "") { if (_snag.what == "") _snagSince = now; (_snag, _snagAt) = (snag, now); }
            else if (now - _snagAt > Held) _snag = ("", "");
            // one that was right behind the arm backs off at once; the others only wait
            if (_snag.what == "" || Mother.radarAlt < 3f || now < _sayAt || now - _snagSince < (near.Any(d => d.Now == Doing.Approach) ? 0.3f : 3f)) return;
            (_sayAt, _wait) = (now + _wait, Mathf.Min(_wait * 2f, Most));
            string why = _snag.what + (_snag.now != "" ? $" ({_snag.now})" : "");
            string text = queue ? "The launch waits: " + why : $"Hammerhead{(near.Count == 1 ? "" : "s")} {string.Join(", ", near.Select(d => d.Number).OrderBy(n => n))} can't come aboard: {why}";
            if (HintsSaid.Count < 50) HintsSaid.Add(text);
            Report(text);
        }
    }
}

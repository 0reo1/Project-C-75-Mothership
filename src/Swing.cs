// What hangs on the arrestor arm isn't bolted to it. The drone is held at one point, the bar in the clamp's jaws, and rocks
// about it like a pendulum: nose down and up, back and forth. It starts when the arm takes the weight, dies away slowly, is
// kept alive by gusts and by the tug of the hoist, and settles as the drone is drawn in. Sideways there is next to nothing:
// a short wobble as the clamp shuts. The clamp's jaws don't let the bar roll, and a folded drone fills the bay from door to
// door. The arm itself gives a little, up and down and ahead and back.
using UnityEngine;

namespace MercatorStealthPods
{
    internal sealed class Swing
    {
        /// <summary>The bar off its place (m: right, up, ahead), and the drone's attitude off level (degrees: nose down, right, left wing down).</summary>
        internal Vector3 Shift, Tilt;
        private Vector3 _moves, _turns;
        private readonly float _seed = Random.value * 300f;
        private float _time;

        // how fast each swings (radians/s), how quickly that dies away, what the gusts do to it, and where it ends
        private static readonly Vector3 ShiftRate = new Vector3(6f, 7.5f, 4.5f), ShiftDamp = new Vector3(0.4f, 0.17f, 0.2f), ShiftGust = new Vector3(0f, 0.9f, 0.6f), MostShift = new Vector3(0.1f, 0.16f, 0.1f);
        private static readonly Vector3 TiltRate = new Vector3(2.5f, 5f, 5.5f), TiltDamp = new Vector3(0.075f, 0.35f, 0.3f), TiltGust = new Vector3(11f, 0f, 0f), MostTilt = new Vector3(8.5f, 2f, 2f);

        internal void Start(Vector3 shift, Vector3 tilt) { (Shift, Tilt) = (shift, tilt); _moves = _turns = Vector3.zero; }
        internal void Kick(Vector3 moves, Vector3 turns) { _moves += moves; _turns += turns; }

        /// <param name="pull">what the Mercator's own movement does to it: its acceleration, the steady part left out (m/s2, the arm's frame)</param>
        internal void Step(float dt, float gusts, float sag, Vector3 pull)
        {
            var rest = new Vector3(0f, -sag, -pull.z * 0.012f);
            var level = new Vector3(-pull.z * 1.2f, 0f, 0f);
            for (dt = Mathf.Min(dt, 0.1f); dt > 0f; dt -= 1f / 120f)
            {
                float d = Mathf.Min(dt, 1f / 120f);
                _time += d;
                for (int i = 0; i < 3; i++)
                {
                    Spring(ref Shift, ref _moves, i, rest[i], ShiftRate[i], ShiftDamp[i], gusts * ShiftGust[i] * Gust(i), MostShift[i], d);
                    Spring(ref Tilt, ref _turns, i, level[i], TiltRate[i], TiltDamp[i], gusts * TiltGust[i] * Gust(3 + i), MostTilt[i], d);
                }
            }
        }

        private static void Spring(ref Vector3 at, ref Vector3 speed, int i, float rest, float rate, float damp, float push, float most, float dt)
        {
            speed[i] += (rate * rate * (rest - at[i]) - 2f * damp * rate * speed[i] + push) * dt;
            at[i] += speed[i] * dt;
            if (Mathf.Abs(at[i]) > most) { at[i] = Mathf.Sign(at[i]) * most; speed[i] = 0f; }
        }

        /// <summary>-1 to 1: long swells with short bumps on them.</summary>
        private float Gust(int row)
        {
            float slow = Mathf.PerlinNoise(_time * 0.55f + _seed, row * 7.31f) - 0.5f, fast = Mathf.PerlinNoise(_time * 1.7f + _seed, row * 7.31f + 40f) - 0.5f;
            return Mathf.Clamp(1.5f * slow + 1.3f * fast, -1f, 1f);
        }
    }
}

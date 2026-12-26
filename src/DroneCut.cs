// The paint of a Hammerhead in its Mercator's livery. The livery comes as the paint of the Mercator's four engine nacelles, rolled out flat
// (Paintwork.cs): the middle of such a cloth is what looks down, to its left and right is what looks up. Of the best of those one piece is
// scaled up and laid over the whole drone at once, wings spread, from above: no joints and no seams, and never as far as what looks down.
// The drone's underside gets what is under the nacelles. A livery that is made of a few paints is drawn from those, so that the borders
// between them are clean at any size. Uses nothing of Unity: it can be tried out without the game.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MercatorStealthPods
{
    internal static class DroneCut
    {
        private const int Size = Paintwork.Size, Round = Paintwork.Round, Along = Paintwork.Along;

        /// <summary>For each pixel of the drone's own picture: 1 it looks up, 2 down, 0 nothing is there; and where it is (m; x right, z ahead).</summary>
        internal sealed class Skin { public readonly byte[] Side = new byte[Size * Size]; public readonly float[] X = new float[Size * Size], Z = new float[Size * Size]; public float Wide, Back, Front; }

        private const float Cell = 0.02f;                                        // of the height map (m)

        /// <summary>The drone laid flat. Its triangles as it flies (9 numbers each: x right, y up, z ahead; and 6: their place in the picture).</summary>
        internal static Skin Lay(float[] p, float[] uv)
        {
            var skin = new Skin { Back = float.MaxValue, Front = float.MinValue };
            for (int o = 0; o + 2 < p.Length; o += 3) { skin.Wide = Math.Max(skin.Wide, Math.Abs(p[o])); skin.Back = Math.Min(skin.Back, p[o + 2]); skin.Front = Math.Max(skin.Front, p[o + 2]); }

            // its highest and its lowest point over each square of the ground: what is seen from above, and from below
            int wide = (int)(2f * skin.Wide / Cell) + 3, tall = (int)((skin.Front - skin.Back) / Cell) + 3;
            var high = Enumerable.Repeat(float.MinValue, wide * tall).ToArray(); var low = Enumerable.Repeat(float.MaxValue, wide * tall).ToArray();
            int Over(float x, float z) => Math.Min(Math.Max((int)((z - skin.Back) / Cell) + 1, 0), tall - 1) * wide + Math.Min(Math.Max((int)((x + skin.Wide) / Cell) + 1, 0), wide - 1);
            // and its edge, where the upper side ends: how high it is, along the body
            int bins = (int)((skin.Front - skin.Back) / 0.05f) + 1;
            float[] edge = new float[bins], edgeAt = new float[bins];
            const float body = 1.25f;                                            // the wings begin there (m)
            for (int o = 0; o + 8 < p.Length; o += 9)
            {
                float longest = 0f;
                for (int k = 0; k < 3; k++) { int a = o + k * 3, b = o + (k + 1) % 3 * 3; longest = Math.Max(longest, Math.Max(Math.Abs(p[a] - p[b]), Math.Max(Math.Abs(p[a + 1] - p[b + 1]), Math.Abs(p[a + 2] - p[b + 2])))); }
                int steps = Math.Min((int)(longest / (Cell * 0.7f)) + 1, 700);
                for (int i = 0; i <= steps; i++)
                    for (int j = 0; j <= steps - i; j++)
                    {
                        float b = (float)i / steps, c = (float)j / steps, a = 1f - b - c;
                        float x = a * p[o] + b * p[o + 3] + c * p[o + 6], y = a * p[o + 1] + b * p[o + 4] + c * p[o + 7], z = a * p[o + 2] + b * p[o + 5] + c * p[o + 8];
                        int at = Over(x, z);
                        if (y > high[at]) high[at] = y;
                        if (y < low[at]) low[at] = y;
                        int bin = Math.Min((int)((z - skin.Back) / 0.05f), bins - 1);
                        if (Math.Abs(x) <= body && Math.Abs(x) > edgeAt[bin]) (edgeAt[bin], edge[bin]) = (Math.Abs(x), y);
                    }
            }
            var chine = new float[bins];
            for (int i = 0; i < bins; i++)
            {
                float sum = 0f; int n = 0;
                for (int k = Math.Max(0, i - 3); k <= Math.Min(bins - 1, i + 3); k++) if (edgeAt[k] > 0f) { sum += edge[k]; n++; }
                chine[i] = n > 0 ? sum / n : 0f;
            }

            // Some patches of the picture are used twice: for the outside and the inside of a hatch or a door, and many faces are there twice, once
            // turned inwards. The one that lies outside counts: up at the drone's highest point there, down at its lowest; if both do, up.
            var best = Enumerable.Repeat(float.MaxValue, Size * Size).ToArray();
            for (int o = 0, q = 0; o + 8 < p.Length; o += 9, q += 6)
            {
                float ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], az = p[o + 5] - p[o + 2], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1], bz = p[o + 8] - p[o + 2];
                float nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx, l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (l < 1e-12f) continue;
                nx /= l; ny /= l;
                float su = (float)Math.Floor(Math.Min(uv[q], Math.Min(uv[q + 2], uv[q + 4])) + 1e-4f), sv = (float)Math.Floor(Math.Min(uv[q + 1], Math.Min(uv[q + 3], uv[q + 5])) + 1e-4f);
                float x0 = (uv[q] - su) * Size, y0 = (uv[q + 1] - sv) * Size, x1 = (uv[q + 2] - su) * Size, y1 = (uv[q + 3] - sv) * Size, x2 = (uv[q + 4] - su) * Size, y2 = (uv[q + 5] - sv) * Size;
                float d = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (Math.Abs(d) < 1e-6f) continue;
                int xa = Math.Max((int)Math.Min(x0, Math.Min(x1, x2)), 0), xb = Math.Min((int)Math.Max(x0, Math.Max(x1, x2)) + 1, Size - 1), ya = Math.Max((int)Math.Min(y0, Math.Min(y1, y2)), 0), yb = Math.Min((int)Math.Max(y0, Math.Max(y1, y2)) + 1, Size - 1);
                for (int j = ya; j <= yb; j++)
                    for (int i = xa; i <= xb; i++)
                    {
                        float gx = i + 0.5f, gy = j + 0.5f, b = ((gx - x0) * (y2 - y0) - (x2 - x0) * (gy - y0)) / d, c = ((x1 - x0) * (gy - y0) - (gx - x0) * (y1 - y0)) / d, a = 1f - b - c;
                        if (a < -1e-4f || b < -1e-4f || c < -1e-4f) continue;
                        float x = a * p[o] + b * p[o + 3] + c * p[o + 6], y = a * p[o + 1] + b * p[o + 4] + c * p[o + 7], z = a * p[o + 2] + b * p[o + 5] + c * p[o + 8];
                        // steep flanks: up is what is over the edge of the body there
                        // (and what stands on the body is up, whichever way it leans: the fins, the intake)
                        float rim = chine[Math.Min(Math.Max((int)((z - skin.Back) / 0.05f), 0), bins - 1)];
                        bool on = Math.Abs(x) < body && y > rim + 0.05f, up = on || (Math.Abs(ny) > 0.2f ? ny > 0f : y > rim);
                        int over = Over(x, z);
                        float hidden = Math.Abs(ny) <= 0.2f || (on && ny < 0f) ? 0.05f : up ? high[over] - y : y - low[over] + 0.002f;
                        if (Math.Abs(x) > 0.12f && nx * Math.Sign(x) < -0.12f) hidden += 10f;        // turned to the middle: the inside
                        int n = j * Size + i;
                        if (hidden >= best[n]) continue;
                        (best[n], skin.Side[n], skin.X[n], skin.Z[n]) = (hidden, (byte)(up ? 1 : 2), x, z);
                    }
            }
            // At the edges of the patches the middle of a pixel can belong to a neighbour: so look at the drone from straight above and straight below,
            // and what is seen there has the last word.
            foreach (int way in new[] { -1, 1 })
            {
                const float dot = 0.01f;
                int w = (int)(2f * skin.Wide / dot) + 3, h = (int)((skin.Front - skin.Back) / dot) + 3;
                var depth = Enumerable.Repeat(float.MinValue, w * h).ToArray(); var where = Enumerable.Repeat(-1, w * h).ToArray();
                for (int o = 0, q = 0; o + 8 < p.Length; o += 9, q += 6)
                {
                    float x0 = (p[o] + skin.Wide) / dot + 1, y0 = (p[o + 2] - skin.Back) / dot + 1, x1 = (p[o + 3] + skin.Wide) / dot + 1, y1 = (p[o + 5] - skin.Back) / dot + 1, x2 = (p[o + 6] + skin.Wide) / dot + 1, y2 = (p[o + 8] - skin.Back) / dot + 1;
                    float d = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                    if (Math.Abs(d) < 1e-6f) continue;
                    float ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], az = p[o + 5] - p[o + 2], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1], bz = p[o + 8] - p[o + 2];
                    float nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx;
                    bool flat = ny * ny > 0.12f * (nx * nx + ny * ny + nz * nz);      // steep flanks keep what they have
                    float su = (float)Math.Floor(Math.Min(uv[q], Math.Min(uv[q + 2], uv[q + 4])) + 1e-4f), sv = (float)Math.Floor(Math.Min(uv[q + 1], Math.Min(uv[q + 3], uv[q + 5])) + 1e-4f);
                    int xa = Math.Max((int)Math.Min(x0, Math.Min(x1, x2)), 0), xb = Math.Min((int)Math.Max(x0, Math.Max(x1, x2)) + 1, w - 1), ya = Math.Max((int)Math.Min(y0, Math.Min(y1, y2)), 0), yb = Math.Min((int)Math.Max(y0, Math.Max(y1, y2)) + 1, h - 1);
                    for (int j = ya; j <= yb; j++)
                        for (int i = xa; i <= xb; i++)
                        {
                            float gx = i + 0.5f, gy = j + 0.5f, b = ((gx - x0) * (y2 - y0) - (x2 - x0) * (gy - y0)) / d, c = ((x1 - x0) * (gy - y0) - (gx - x0) * (y1 - y0)) / d, a = 1f - b - c;
                            if (a < -1e-4f || b < -1e-4f || c < -1e-4f) continue;
                            float y = way * (a * p[o + 1] + b * p[o + 4] + c * p[o + 7]);
                            int n = j * w + i;
                            if (y <= depth[n]) continue;
                            int px = (int)((a * uv[q] + b * uv[q + 2] + c * uv[q + 4] - su) * Size), py = (int)((a * uv[q + 1] + b * uv[q + 3] + c * uv[q + 5] - sv) * Size);
                            (depth[n], where[n]) = (y, flat ? Math.Min(Math.Max(py, 0), Size - 1) * Size + Math.Min(Math.Max(px, 0), Size - 1) : -1);
                        }
                }
                // from below first, then from above: what is seen from both is painted as the upper side
                byte seen = (byte)(way > 0 ? 1 : 2);
                for (int n = 0; n < where.Length; n++) if (where[n] >= 0 && skin.Side[where[n]] != seen) (skin.Side[where[n]], skin.X[where[n]], skin.Z[where[n]]) = (seen, (n % w - 0.5f) * dot - skin.Wide, (n / w - 0.5f) * dot + skin.Back);
            }
            // a little over the edges of the patches, for the smaller pictures
            for (int round = 0; round < 6; round++)
            {
                var before = (byte[])skin.Side.Clone();
                Parallel.For(0, Size, j =>
                {
                    for (int i = 0; i < Size; i++)
                    {
                        int n = j * Size + i;
                        if (before[n] != 0) continue;
                        foreach (var (di, dj) in Around)
                        {
                            int k = i + di, m = j + dj;
                            if (k < 0 || m < 0 || k >= Size || m >= Size || before[m * Size + k] == 0) continue;
                            int from = m * Size + k;
                            (skin.Side[n], skin.X[n], skin.Z[n]) = (before[from], skin.X[from], skin.Z[from]);
                            break;
                        }
                    }
                });
            }
            return skin;
        }
        private static readonly (int, int)[] Around = { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) };

        // ---------- the paint ----------

        /// <summary>A piece of a cloth: from which column to which.</summary>
        private struct Strip { public int Cloth, From, To; public bool Turned; public double Good; }

        /// <summary>
        /// The drone's picture: red, green, blue, 255 for each pixel. <paramref name="light"/> is how light its own surface makes the paint in each
        /// pixel (204: as it is); <paramref name="bare"/> is its own colour, and for the fourth how much of it is bare metal: no paint there.
        /// </summary>
        internal static byte[] Paint(Skin skin, byte[] light, byte[]? bare, Paintwork.Cloth[] cloths, List<Paintwork.Coat> coats)
        {
            int kinds = coats.Count, cells = Round * Along;
            // which paint is where
            var which = cloths.Select(c => { var w = new byte[cells]; if (kinds > 0) Parallel.For(0, cells, i => w[i] = (byte)Paintwork.Closest(c.C, i * 3, coats, out _)); return w; }).ToArray();
            // the one under the nacelles, if it is another than above
            int belly = -1;
            if (kinds > 1)
            {
                double[] under = Shares(which, 0.42f, 0.58f, kinds), above = Shares(which, 0.05f, 0.22f, kinds), other = Shares(which, 0.78f, 0.95f, kinds);
                int most = Array.IndexOf(under, under.Max());
                if (under[most] > 0.6 && above[most] + other[most] < 0.7) belly = most;
            }

            // what looks up: the pieces to the left and to the right of that, and the one that shows most of a pattern on the drone
            var upper = new Strip { Good = -1 };
            var some = Enumerable.Range(0, Size * Size).Where(n => skin.Side[n] == 1 && n % 37 == 0).ToArray();
            float middle = (skin.Back + skin.Front) / 2f;
            for (int c = 0; c < cloths.Length; c++)
                for (int side = 0; side < 2; side++)
                {
                    int first = (int)(Round * (side == 0 ? 0.045f : 0.955f)), step = side == 0 ? 1 : -1, last = first;
                    for (int i = first; Math.Abs(i - first) < Round * 0.26f; i += step)
                    {
                        if (belly >= 0) { int many = 0; for (int j = Rim; j < Along - Rim; j++) if (which[c][j * Round + i] == belly) many++; if (many > 2) break; }
                        last = i;
                    }
                    last -= step * (belly >= 0 ? 5 : 0);
                    var s = new Strip { Cloth = c, From = Math.Min(first, last), To = Math.Max(first, last) };
                    int width = s.To - s.From;
                    if (width < Round * 0.08f) continue;
                    foreach (bool turned in new[] { false, true })
                    {
                        s.Turned = turned;
                        double good = 0.02; var n = new double[Math.Max(kinds, 1)];
                        if (kinds > 1) { foreach (int at in some) { Where(s, skin.X[at], skin.Z[at] - middle, out float col, out float row); n[which[c][(int)row * Round + (int)col]]++; } foreach (double share in n.Select(x => x / some.Length)) if (share > 0.001) good -= share * Math.Log(share); }
                        s.Good = good * Math.Min(1.0, width / (Round * 0.2));
                        if (s.Good > upper.Good) upper = s;
                    }
                }
            if (upper.Good < 0) upper = new Strip { From = (int)(Round * 0.05f), To = (int)(Round * 0.27f) };
            var lower = new Strip { Cloth = upper.Cloth, From = (int)(Round * 0.39f), To = (int)(Round * 0.61f) };

            // Which paint goes where on the upper side, as a plan of the drone; spots too small for it are painted over. Then each paint as a soft
            // sheet: between two of them the stronger one wins, with a narrow border.
            int wide = (int)(2f * skin.Wide / Step) + 3, tall = (int)((skin.Front - skin.Back) / Step) + 3;
            var sheets = new float[Math.Max(kinds, 1)][];
            if (kinds > 0)
            {
                var there = new bool[wide * tall];
                for (int n = 0; n < skin.Side.Length; n++) if (skin.Side[n] == 1) there[(int)((skin.Z[n] - skin.Back) / Step + 1.5f) * wide + (int)((skin.X[n] + skin.Wide) / Step + 1.5f)] = true;
                var soft = new float[kinds][];
                Parallel.For(0, kinds, k => { if (k != belly) soft[k] = Blur(which[upper.Cloth].Select(w => w == k ? 1f : 0f).ToArray(), 4, Round, Along, true); });
                var plan = new int[wide * tall];
                for (int j = 0; j < tall; j++)
                    for (int i = 0; i < wide; i++)
                    {
                        Where(upper, (i - 1) * Step - skin.Wide, (j - 1) * Step + skin.Back - middle, out float col, out float row);
                        float most = -1f;
                        for (int k = 0; k < kinds; k++) if (soft[k] != null && Sample(soft[k], col, row, Round, Along) is var v && v > most) (most, plan[j * wide + i]) = (v, k);
                    }
                Tidy(plan, there, wide, tall, kinds);
                Parallel.For(0, kinds, k => sheets[k] = Blur(plan.Select(w => w == k ? 1f : 0f).ToArray(), 3, wide, tall, false));
            }
            var plain = kinds > 0 ? null : cloths[upper.Cloth].C;

            var to = new byte[Size * Size * 4];
            Parallel.For(0, Size, j =>
            {
                var c = new float[3]; var w = new float[Math.Max(kinds, 1)];
                for (int i = 0; i < Size; i++)
                {
                    int n = j * Size + i, side = skin.Side[n];
                    var s = side == 2 ? lower : upper;
                    Where(s, skin.X[n], side == 0 ? 0f : skin.Z[n] - middle, out float col, out float row);
                    if (kinds > 0 && side == 2 && belly >= 0) (c[0], c[1], c[2]) = (coats[belly].Red, coats[belly].Green, coats[belly].Blue);
                    else if (kinds > 0)
                    {
                        float all = 0f;
                        for (int k = 0; k < kinds; k++) { float v = side == 2 ? (which[lower.Cloth][(int)row * Round + (int)col] == k ? 1f : 0f) : Sample(sheets[k], (skin.X[n] + skin.Wide) / Step + 1, (skin.Z[n] - skin.Back) / Step + 1, wide, tall); v *= v; v *= v; w[k] = v * v * v; all += w[k]; }
                        c[0] = c[1] = c[2] = 0f;
                        for (int k = 0; k < kinds; k++) { float v = all > 1e-20f ? w[k] / all : k == 0 ? 1f : 0f; c[0] += coats[k].Red * v; c[1] += coats[k].Green * v; c[2] += coats[k].Blue * v; }
                    }
                    else for (int k = 0; k < 3; k++) c[k] = Sample(plain!, col, row, Round, Along, 3, k);
                    float bright = light[n] / 204f, metal = bare != null ? bare[n * 4 + 3] / 255f : 0f;
                    for (int k = 0; k < 3; k++) to[n * 4 + k] = (byte)Math.Max(0f, Math.Min(255f, (metal > 0f ? c[k] * bright * 255f * (1f - metal) + bare![n * 4 + k] * metal : c[k] * bright * 255f) + 0.5f));
                    to[n * 4 + 3] = 255;
                }
            });
            return to;
        }

        /// <summary>
        /// Where on a piece of cloth that place of the drone is: the middle of one on the middle of the other, a little larger than on the Mercator,
        /// and folded back where the piece ends.
        /// </summary>
        private static void Where(Strip s, float x, float z, out float col, out float row)
        {
            float metre = Round / 13.3f / Larger, along = Along / 5.35f / Larger;       // of the drone, in pixels of the cloth
            float Fold(float at, float from, float to) { float w = to - from, t = (at - from) / w; t = Math.Abs(t) % 2f; return from + (t > 1f ? 2f - t : t) * w; }
            col = Fold((s.From + s.To) / 2f + x * metre, s.From, s.To);
            row = Fold(Along / 2f + (s.Turned ? -z : z) * along, Rim, Along - 1 - Rim);
        }

        /// <summary>The pattern on the drone, by how much larger than on the Mercator.</summary>
        internal static float Larger = 1.1f;
        private const int Rim = 14;                                              // rows at the front and the back of a cloth that are left out

        /// <summary>How much of each paint there is between two columns (0..1 round the cloth).</summary>
        private static double[] Shares(byte[][] which, float from, float to, int kinds)
        {
            var n = new double[kinds]; double all = 0;
            foreach (var w in which) for (int j = Rim; j < Along - Rim; j++) for (int i = (int)(from * Round); i < (int)(to * Round); i++) { n[w[j * Round + i]]++; all++; }
            return n.Select(x => x / Math.Max(all, 1)).ToArray();
        }

        private const float Step = 0.015f;                                       // of the plan (m)

        /// <summary>Paints over every spot of less than a sixth of a square metre with what is most around it.</summary>
        private static void Tidy(int[] plan, bool[] there, int wide, int tall, int kinds)
        {
            int least = (int)(0.17f / (Step * Step));
            for (int round = 0; round < 3; round++)
            {
                var done = new bool[plan.Length]; var line = new List<int>(); bool changed = false;
                for (int start = 0; start < plan.Length; start++)
                {
                    if (done[start]) continue;
                    line.Clear(); line.Add(start); done[start] = true;
                    int kind = plan[start], seen = 0; var around = new int[kinds];
                    for (int at = 0; at < line.Count; at++)
                    {
                        int n = line[at], x = n % wide, y = n / wide;
                        if (there[n]) seen++;
                        for (int d = 0; d < 4; d++)
                        {
                            int i = x + (d == 0 ? 1 : d == 1 ? -1 : 0), j = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                            if (i < 0 || j < 0 || i >= wide || j >= tall) continue;
                            int m = j * wide + i;
                            if (plan[m] != kind) { around[plan[m]] += there[m] ? 100 : 1; continue; }
                            if (!done[m]) { done[m] = true; line.Add(m); }
                        }
                    }
                    if (seen == 0 || seen >= least || around.Max() == 0) continue;
                    int other = Array.IndexOf(around, around.Max());
                    foreach (int n in line) plan[n] = other;
                    changed = true;
                }
                if (!changed) break;
            }
        }

        private static float[] Blur(float[] a, int r, int Round, int Along, bool closed)
        {
            for (int round = 0; round < 2; round++)
            {
                var b = new float[a.Length]; var src = a;
                for (int j = 0; j < Along; j++) for (int i = 0; i < Round; i++) { float s = 0f; for (int k = -r; k <= r; k++) s += src[j * Round + (closed ? (i + k + Round) % Round : Math.Min(Math.Max(i + k, 0), Round - 1))]; b[j * Round + i] = s / (2 * r + 1); }
                var c = new float[a.Length];
                for (int j = 0; j < Along; j++) for (int i = 0; i < Round; i++) { float s = 0f; for (int k = -r; k <= r; k++) s += b[Math.Min(Math.Max(j + k, 0), Along - 1) * Round + i]; c[j * Round + i] = s / (2 * r + 1); }
                a = c;
            }
            return a;
        }

        private static float Sample(float[] a, float col, float row, int Round, int Along, int each = 1, int which = 0)
        {
            int i = (int)Math.Floor(col), j = (int)Math.Floor(row);
            float fi = col - i, fj = row - j;
            int i2 = Math.Min(Math.Max(i + 1, 0), Round - 1), j2 = Math.Min(Math.Max(j + 1, 0), Along - 1);
            i = Math.Min(Math.Max(i, 0), Round - 1); j = Math.Min(Math.Max(j, 0), Along - 1);
            float At(int x, int y) => a[(y * Round + x) * each + which];
            return (At(i, j) * (1 - fi) + At(i2, j) * fi) * (1 - fj) + (At(i, j2) * (1 - fi) + At(i2, j2) * fi) * fj;
        }
    }
}

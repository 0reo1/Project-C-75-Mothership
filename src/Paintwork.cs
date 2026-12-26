// How a pod gets the Mercator's paint, whichever livery it wears. A livery's author paints the Mercator, not these pods. But
// they did paint something of the pods' size and shape that hangs under the same wing: the engine nacelles, camouflaged
// above, plain below, as the rest is. So the nacelle's paint is unwrapped like a cloth and laid round the pod, at its own
// scale: three lengths of it end to end, from the two engines on the pod's side of the aircraft, joined along wavy lines as
// camouflage has them.
//
// First the cloth is cleaned. What isn't paint belongs to the engine: soot, stencils, vents, chipped edges, the strakes. The
// paints are the few colours that cover most of the cloth; a colour that is neither one of them nor between two of them (a
// soft edge) is replaced by the paint around it. A livery that isn't made of a few paints, a picture or a sky full of stars,
// is taken as it is.
//
// Only sums here, no Unity: it runs beside the game, on other threads (PodPaint.cs starts it and puts the result on the pod).
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MercatorStealthPods
{
    internal static class Paintwork
    {
        /// <summary>The cloth's pixels round the nacelle (0 and the last at its top, the middle below), and along it from the back.</summary>
        internal const int Round = 768, Along = 288;
        private const int Cells = Round * Along;

        /// <summary>A nacelle laid flat: where in the Mercator's texture each pixel of its cloth is.</summary>
        internal sealed class Unwrapped { public readonly float[] U = new float[Cells], V = new float[Cells]; public readonly bool[] Ok = new bool[Cells]; }

        /// <summary>The paint on one nacelle: red, green, blue for each pixel, 0..1.</summary>
        internal sealed class Cloth { public float[] C = new float[Cells * 3]; public bool[] Ok = new bool[Cells]; }

        // ---------- the nacelle ----------

        /// <summary>
        /// From the triangles of its skin (9 numbers each: x right, y up, z ahead; and 6: their texture coordinates). The lip of the
        /// intake is left out, and the edge of the exhaust.
        /// </summary>
        internal static Unwrapped Unwrap(float[] p, float[] uv)
        {
            const float lip = 0.50f, end = 0.16f;                                // metres off the front and off the back
            int n = p.Length / 9;
            float front = float.MinValue, back = float.MaxValue;
            for (int i = 2; i < p.Length; i += 3) front = Math.Max(front, p[i]);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            for (int i = 0; i < p.Length; i += 3)
                if (p[i + 2] > front - 0.5f) { x0 = Math.Min(x0, p[i]); x1 = Math.Max(x1, p[i]); y0 = Math.Min(y0, p[i + 1]); y1 = Math.Max(y1, p[i + 1]); }
            float cx = (x0 + x1) / 2f, cy = (y0 + y1) / 2f;
            var outer = new List<int>();
            for (int t = 0; t < n; t++)
            {
                int o = t * 9;
                float ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], az = p[o + 5] - p[o + 2], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1], bz = p[o + 8] - p[o + 2];
                float nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx, len = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                float mx = (p[o] + p[o + 3] + p[o + 6]) / 3f - cx, my = (p[o + 1] + p[o + 4] + p[o + 7]) / 3f - cy, r = (float)Math.Sqrt(mx * mx + my * my);
                if (len < 1e-9f || r < 1.2f || r > 2.6f || (nx * mx + ny * my) / (len * r) < 0.25f) continue;       // the inside, and what stands on it
                outer.Add(t);
                back = Math.Min(back, Math.Min(p[o + 2], Math.Min(p[o + 5], p[o + 8])));
            }
            if (outer.Count == 0) throw new InvalidOperationException("nothing of the nacelle's skin was found");
            front -= lip; back += end;
            var to = new Unwrapped();
            var far = new float[Cells];                                          // the outermost of what lies over a pixel is seen
            foreach (int t in outer)
            {
                int o = t * 9, q = t * 6;
                float[] x = new float[3], y = new float[3], r = new float[3];
                for (int k = 0; k < 3; k++)
                {
                    float px = p[o + k * 3] - cx, py = p[o + k * 3 + 1] - cy, turn = (float)(Math.Atan2(px, -py) / (2 * Math.PI)) + 0.5f;
                    if (k > 0) turn -= (float)Math.Round(turn - x[0] / Round);
                    x[k] = turn * Round; y[k] = (p[o + k * 3 + 2] - back) / (front - back) * Along; r[k] = (float)Math.Sqrt(px * px + py * py);
                }
                float d = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]);
                if (Math.Abs(d) < 1e-9f) continue;
                int ya = Math.Max((int)Math.Floor(Min(y)), 0), yb = Math.Min((int)Math.Ceiling(Max(y)), Along - 1), xa = (int)Math.Floor(Min(x)), xb = (int)Math.Ceiling(Max(x));
                for (int j = ya; j <= yb; j++)
                    for (int i = xa; i <= xb; i++)
                    {
                        float gx = i + 0.5f, gy = j + 0.5f;
                        float b = ((gx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (gy - y[0])) / d, c = ((x[1] - x[0]) * (gy - y[0]) - (gx - x[0]) * (y[1] - y[0])) / d, a = 1f - b - c;
                        if (a < -1e-5f || b < -1e-5f || c < -1e-5f) continue;
                        int cell = j * Round + Wrap(i);
                        float radius = a * r[0] + b * r[1] + c * r[2];
                        if (radius <= far[cell]) continue;
                        far[cell] = radius;
                        to.U[cell] = a * uv[q] + b * uv[q + 2] + c * uv[q + 4];
                        to.V[cell] = a * uv[q + 1] + b * uv[q + 3] + c * uv[q + 5];
                        to.Ok[cell] = true;
                    }
            }
            // strakes and pylon stand out of the round: they aren't its skin, nor is what they meet it with
            const int beside = 26, rim = 5;                                       // pixels: 45 cm, 9 cm
            var row = new List<float>();
            for (int j = 0; j < Along; j++)
            {
                row.Clear();
                for (int i = 0; i < Round; i++) if (to.Ok[j * Round + i]) row.Add(far[j * Round + i]);
                if (row.Count == 0) continue;
                row.Sort();
                float usual = row[row.Count / 2];
                var stands = new bool[Round];
                for (int i = 0; i < Round; i++)
                {
                    float at = far[j * Round + i], least = at;
                    if (!to.Ok[j * Round + i]) { stands[i] = true; continue; }
                    for (int k = -beside; k <= beside; k++) { int q = j * Round + Wrap(i + k); if (to.Ok[q]) least = Math.Min(least, far[q]); }
                    stands[i] = at - least > 0.05f || Math.Abs(at - usual) > 0.14f;
                }
                for (int i = 0; i < Round; i++) for (int k = -rim; k <= rim && to.Ok[j * Round + i]; k++) if (stands[Wrap(i + k)]) to.Ok[j * Round + i] = false;
            }
            return to;
        }

        /// <summary>Its paint, from the livery's picture (4 bytes a pixel, from the lower left).</summary>
        internal static Cloth Cut(Unwrapped map, byte[] rgba, int width, int height)
        {
            var cloth = new Cloth();
            for (int i = 0; i < Cells; i++)
            {
                if (!(cloth.Ok[i] = map.Ok[i])) continue;
                float x = (map.U[i] - (float)Math.Floor(map.U[i])) * width - 0.5f, y = (map.V[i] - (float)Math.Floor(map.V[i])) * height - 0.5f;
                int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
                float fx = x - xi, fy = y - yi;
                int xa = (xi + width) % width, xb = (xi + 1) % width, ya = (yi + height) % height * width, yb = (yi + 1) % height * width;
                for (int k = 0; k < 3; k++)
                    cloth.C[i * 3 + k] = ((rgba[(ya + xa) * 4 + k] * (1 - fx) + rgba[(ya + xb) * 4 + k] * fx) * (1 - fy) + (rgba[(yb + xa) * 4 + k] * (1 - fx) + rgba[(yb + xb) * 4 + k] * fx) * fy) / 255f;
            }
            return cloth;
        }

        // ---------- its paints ----------

        internal sealed class Coat
        {
            public float Y, R, B;                                                // how light, how red, how blue: the measure colours are compared by
            public float Red, Green, Blue, Share, Tight, Edge = 1f;              // the paint itself; how much of the cloth it covers; how uniform it is; how sharp its borders are
        }

        private const float Near = 0.055f;                                       // colours this much alike are one paint

        private static void Measure(float[] c, int o, out float y, out float r, out float b)
        {
            y = 0.3f * c[o] + 0.59f * c[o + 1] + 0.11f * c[o + 2];
            r = (c[o] - y) * 1.6f; b = (c[o + 2] - y) * 1.6f;
        }

        /// <summary>The paints of a livery, from all its nacelles; none if it isn't made of a few.</summary>
        internal static List<Coat> Coats(IReadOnlyList<Cloth> cloths)
        {
            const int steps = 24, hues = 74;                                     // whiteness 0..1, and the two hues -1.54..1.54
            int count = 0;
            foreach (var c in cloths) foreach (bool ok in c.Ok) if (ok) count++;
            var found = new List<Coat>();
            if (count == 0) return found;
            float[] y = new float[count], r = new float[count], b = new float[count];
            float[] rgb = new float[count * 3];
            var bin = new int[count];
            int n = 0;
            foreach (var c in cloths)
                for (int i = 0; i < Cells; i++)
                {
                    if (!c.Ok[i]) continue;
                    Measure(c.C, i * 3, out y[n], out r[n], out b[n]);
                    for (int k = 0; k < 3; k++) rgb[n * 3 + k] = c.C[i * 3 + k];
                    bin[n] = (Clamp((int)(y[n] * steps), steps) * hues + Clamp((int)((r[n] + hues / 2f / steps) * steps), hues)) * hues + Clamp((int)((b[n] + hues / 2f / steps) * steps), hues);
                    n++;
                }
            var taken = new bool[count];
            for (int coat = 0; coat < 8; coat++)
            {
                var many = new int[steps * hues * hues];
                int top = -1;
                for (int i = 0; i < count; i++) if (!taken[i] && (++many[bin[i]] > (top < 0 ? 0 : many[top]) || top < 0)) top = bin[i];
                if (top < 0) break;
                var p = new Coat { Y = (top / (hues * hues) + 0.5f) / steps, R = (top / hues % hues + 0.5f) / steps - hues / 2f / steps, B = (top % hues + 0.5f) / steps - hues / 2f / steps };
                int inside = 0, close = 0;
                for (int round = 0; round < 4; round++)                          // its middle; the last time only counts
                {
                    double sy = 0, sr = 0, sb = 0, a0 = 0, a1 = 0, a2 = 0;
                    inside = close = 0;
                    for (int i = 0; i < count; i++)
                    {
                        if (taken[i]) continue;
                        float d = Square(y[i] - p.Y) + Square(r[i] - p.R) + Square(b[i] - p.B);
                        if (d >= 0.05f * 0.05f) continue;
                        inside++;
                        if (d < 0.022f * 0.022f) close++;
                        sy += y[i]; sr += r[i]; sb += b[i]; a0 += rgb[i * 3]; a1 += rgb[i * 3 + 1]; a2 += rgb[i * 3 + 2];
                    }
                    if (inside == 0) break;
                    if (round < 3) { p.Y = (float)(sy / inside); p.R = (float)(sr / inside); p.B = (float)(sb / inside); }
                    (p.Red, p.Green, p.Blue) = ((float)(a0 / inside), (float)(a1 / inside), (float)(a2 / inside));
                }
                p.Share = inside / (float)count;
                if (p.Share < 0.045f) break;
                p.Tight = close / (float)inside;
                found.Add(p);
                for (int i = 0; i < count; i++) if (!taken[i]) taken[i] = Square(y[i] - p.Y) + Square(r[i] - p.R) + Square(b[i] - p.B) < 0.065f * 0.065f;
            }
            if (found.Count > 1) Borders(cloths, found);
            // Dirt is none of them: it is the paint around it, darker by every degree, and has no edge.
            var kept = found.FindAll(p => !(p.Edge < 0.75f && p.Tight < 0.62f && found.Exists(q => q != p && q.Share > p.Share && q.Y > p.Y + 0.03f && Square(q.R - p.R) + Square(q.B - p.B) < 0.05f * 0.05f)));
            float all = 0f;
            foreach (var p in kept) all += p.Share;
            return all < 0.55f ? new List<Coat>() : kept;
        }

        /// <summary>How sharp each paint's borders are: how much of the way to the paint beyond the colour goes within 6 cm.</summary>
        private static void Borders(IReadOnlyList<Cloth> cloths, List<Coat> coats)
        {
            var steps = new List<float>[coats.Count];
            for (int i = 0; i < steps.Length; i++) steps[i] = new List<float>();
            foreach (var cloth in cloths)
            {
                var which = new int[Cells];
                Parallel.For(0, Along, j => { for (int i = j * Round; i < (j + 1) * Round; i++) which[i] = cloth.Ok[i] ? Closest(cloth.C, i * 3, coats, out _) : -1; });
                for (int j = 0; j < Along; j++)
                    for (int i = 0; i < Round; i++)
                    {
                        int at = j * Round + i, side = j * Round + Wrap(i - 1), below = j >= 3 && j < Along - 2 ? at - Round : -1;
                        if (which[at] < 0) continue;
                        if (which[side] >= 0 && which[side] != which[at]) Step(j * Round + Wrap(i + 2), j * Round + Wrap(i - 3), which[at], which[side]);
                        if (below >= 0 && which[below] >= 0 && which[below] != which[at]) Step(at + 2 * Round, at - 3 * Round, which[at], which[below]);
                    }
                void Step(int a, int b, int one, int other)
                {
                    if (!cloth.Ok[a] || !cloth.Ok[b]) return;
                    Measure(cloth.C, a * 3, out float ya, out float ra, out float ba);
                    Measure(cloth.C, b * 3, out float yb, out float rb, out float bb);
                    Coat p = coats[one], q = coats[other];
                    float s = (float)(Math.Sqrt(Square(ya - yb) + Square(ra - rb) + Square(ba - bb)) / Math.Max(Math.Sqrt(Square(p.Y - q.Y) + Square(p.R - q.R) + Square(p.B - q.B)), 1e-3));
                    steps[one].Add(s); steps[other].Add(s);
                }
            }
            for (int i = 0; i < steps.Length; i++) if (steps[i].Count > 20) { steps[i].Sort(); coats[i].Edge = steps[i][steps[i].Count / 2]; }
        }

        internal static int Closest(float[] c, int o, List<Coat> coats, out float distance)
        {
            Measure(c, o, out float y, out float r, out float b);
            int best = 0; distance = float.MaxValue;
            for (int k = 0; k < coats.Count; k++)
            {
                float d = Square(y - coats[k].Y) + Square(r - coats[k].R) + Square(b - coats[k].B);
                if (d < distance) { distance = d; best = k; }
            }
            distance = (float)Math.Sqrt(distance);
            return best;
        }

        // ---------- cleaning ----------

        /// <summary>Leaves only paint on it. Without paints (see above) only its gaps are closed.</summary>
        internal static Cloth Clean(Cloth from, List<Coat> coats)
        {
            var to = new Cloth { C = (float[])from.C.Clone(), Ok = (bool[])from.Ok.Clone() };
            var which = new int[Cells];
            if (coats.Count > 0)
            {
                Parallel.For(0, Along, j =>
                {
                    for (int i = j * Round; i < (j + 1) * Round; i++)
                    {
                        which[i] = -1;
                        if (!from.Ok[i]) continue;
                        int k = Closest(from.C, i * 3, coats, out float off);
                        float red = coats[k].Red, green = coats[k].Green, blue = coats[k].Blue;
                        if (off > 0.02f)                                         // or between two paints: a soft edge
                        {
                            Measure(from.C, i * 3, out float y, out float r, out float b);
                            for (int m = 0; m < coats.Count; m++)
                                for (int n = m + 1; n < coats.Count; n++)
                                {
                                    Coat p = coats[m], q = coats[n];
                                    float vy = q.Y - p.Y, vr = q.R - p.R, vb = q.B - p.B, t = ((y - p.Y) * vy + (r - p.R) * vr + (b - p.B) * vb) / Math.Max(vy * vy + vr * vr + vb * vb, 1e-9f);
                                    if (t <= 0f || t >= 1f) continue;
                                    float d = (float)Math.Sqrt(Square(p.Y + vy * t - y) + Square(p.R + vr * t - r) + Square(p.B + vb * t - b));
                                    if (d >= off) continue;
                                    off = d;
                                    red = p.Red + (q.Red - p.Red) * t; green = p.Green + (q.Green - p.Green) * t; blue = p.Blue + (q.Blue - p.Blue) * t;
                                }
                        }
                        if (off > Near) { to.Ok[i] = false; continue; }
                        which[i] = k;
                        // what is left of stains, at half their strength
                        to.C[i * 3] = red + (from.C[i * 3] - red) * 0.5f; to.C[i * 3 + 1] = green + (from.C[i * 3 + 1] - green) * 0.5f; to.C[i * 3 + 2] = blue + (from.C[i * 3 + 2] - blue) * 0.5f;
                    }
                });
                Specks(which, to.Ok);
            }
            Fill(to, which, coats);
            return to;
        }

        /// <summary>
        /// Small patches and thin lines of one paint in another: vents, strakes, letters, seams. Taken out, unless there are so many
        /// that they are the pattern.
        /// </summary>
        private static void Specks(int[] which, bool[] ok)
        {
            const int least = 520;                                               // pixels: 0.12 m2
            const float thin = 3.4f;                                             // pixels: 6 cm
            var seen = new bool[Cells];
            var small = new List<int>();
            var cells = new List<int>();
            int patches = 0;
            for (int start = 0; start < Cells; start++)
            {
                if (seen[start] || which[start] < 0) continue;
                cells.Clear(); cells.Add(start); seen[start] = true;
                int rim = 0;
                for (int k = 0; k < cells.Count; k++)
                {
                    int at = cells[k], j = at / Round, i = at % Round;
                    void Look(int next, bool inside)
                    {
                        if (!inside) return;
                        if (which[next] != which[at]) { rim++; return; }
                        if (!seen[next]) { seen[next] = true; cells.Add(next); }
                    }
                    Look(j * Round + Wrap(i + 1), true); Look(j * Round + Wrap(i - 1), true); Look(at + Round, j + 1 < Along); Look(at - Round, j > 0);
                }
                if (cells.Count < least || 2f * cells.Count / Math.Max(rim, 1) < thin) { small.AddRange(cells); patches++; }
            }
            if (small.Count > 0.06f * Cells) return;
            foreach (int i in small) ok[i] = false;
        }

        /// <summary>Every gap takes the paint nearest to it, round the cloth.</summary>
        private static void Fill(Cloth cloth, int[] which, List<Coat> coats)
        {
            var next = new Queue<int>();
            var c = cloth.C;
            for (int i = 0; i < Cells; i++) if (cloth.Ok[i]) next.Enqueue(i);
            if (next.Count == 0) return;
            var from = new int[Cells];
            for (int i = 0; i < Cells; i++) from[i] = cloth.Ok[i] ? i : -1;
            while (next.Count > 0)
            {
                int at = next.Dequeue(), j = at / Round, i = at % Round;
                void Take(int to, bool inside)
                {
                    if (!inside || from[to] >= 0) return;
                    from[to] = from[at];
                    next.Enqueue(to);
                }
                Take(j * Round + Wrap(i + 1), true); Take(j * Round + Wrap(i - 1), true); Take(at + Round, j + 1 < Along); Take(at - Round, j > 0);
            }
            for (int i = 0; i < Cells; i++)
            {
                if (cloth.Ok[i]) continue;
                int s = from[i];
                if (coats.Count > 0 && which[s] >= 0) { var p = coats[which[s]]; (c[i * 3], c[i * 3 + 1], c[i * 3 + 2]) = (p.Red, p.Green, p.Blue); }
                else for (int k = 0; k < 3; k++) c[i * 3 + k] = c[s * 3 + k];
            }
        }

        // ---------- the pod ----------

        /// <summary>The pod's texture in pixels a side, and the same laid out by tools/pod_skin.py, which has these numbers too.</summary>
        internal const int Size = 1024, Drawn = 2048;

        // right and up in the texture as axes of the pod (0 x, 1 y, 2 z), the middle along them (m), where that is in the texture, pixels a metre
        private static readonly (int u, int v, float cu, float cv, float x, float y, float scale)[] Sides =
        {
            (2, 0, 0f, 0f, 900f, 290f, 140f), (2, 1, 0f, -1.30f, 900f, 798f, 140f), (2, 1, 0f, -1.30f, 900f, 1242f, 140f), (2, 0, 0f, 0f, 900f, 1750f, 140f),    // belly, left, right, top
            (1, 0, -1.30f, 0f, 1935f, 420f, 80f), (1, 0, -1.30f, 0f, 1935f, 1240f, 80f),                                                                    // nose, tail
        };

        /// <summary>Which of the texture's six pictures a triangle belongs in, by the way it faces.</summary>
        internal static int Side(float nx, float ny, float nz)
        {
            float[] w = { -ny, -nx, nx, ny, nz * 1.15f, -nz * 1.15f };
            int best = 0;
            for (int i = 1; i < 6; i++) if (w[i] > w[best]) best = i;
            return best;
        }

        /// <summary>A point of the pod (metres, as it hangs on the wing) in that picture: texture coordinates.</summary>
        internal static void Lay(int side, float x, float y, float z, out float u, out float v)
        {
            var s = Sides[side];
            float a = s.u == 0 ? x : s.u == 1 ? y : z, b = s.v == 0 ? x : s.v == 1 ? y : z;
            u = (s.x + (a - s.cu) * s.scale) / Drawn; v = (s.y + (b - s.cv) * s.scale) / Drawn;
        }

        /// <summary>Which point of the pod each pixel of its texture is (x, y, z; not a number: none), from the triangles of its skin.</summary>
        internal static float[] Points(float[] p)
        {
            var to = new float[Size * Size * 3];
            for (int i = 0; i < to.Length; i++) to[i] = float.NaN;
            for (int pass = 0; pass < 2; pass++)                                 // first with a rim round every side, so that no seam shows
            {
                float grow = pass == 0 ? 2.5f : 0f;
                for (int o = 0; o + 8 < p.Length; o += 9)
                {
                    float ax = p[o + 3] - p[o], ay = p[o + 4] - p[o + 1], az = p[o + 5] - p[o + 2], bx = p[o + 6] - p[o], by = p[o + 7] - p[o + 1], bz = p[o + 8] - p[o + 2];
                    int side = SideOf(ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx);
                    float[] x = new float[3], y = new float[3];
                    for (int k = 0; k < 3; k++) { Lay(side, p[o + k * 3], p[o + k * 3 + 1], p[o + k * 3 + 2], out x[k], out y[k]); x[k] *= Size; y[k] *= Size; }
                    float d = (x[1] - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (y[1] - y[0]);
                    if (Math.Abs(d) < 1e-6f) continue;
                    float ea = grow * Length(x[2] - x[1], y[2] - y[1]) / Math.Abs(d) + 1e-5f, eb = grow * Length(x[0] - x[2], y[0] - y[2]) / Math.Abs(d) + 1e-5f, ec = grow * Length(x[1] - x[0], y[1] - y[0]) / Math.Abs(d) + 1e-5f;
                    int xa = Math.Max((int)(Min(x) - grow), 0), xb = Math.Min((int)(Max(x) + grow) + 1, Size - 1), ya = Math.Max((int)(Min(y) - grow), 0), yb = Math.Min((int)(Max(y) + grow) + 1, Size - 1);
                    for (int j = ya; j <= yb; j++)
                        for (int i = xa; i <= xb; i++)
                        {
                            float gx = i + 0.5f, gy = j + 0.5f;
                            float b = ((gx - x[0]) * (y[2] - y[0]) - (x[2] - x[0]) * (gy - y[0])) / d, c = ((x[1] - x[0]) * (gy - y[0]) - (gx - x[0]) * (y[1] - y[0])) / d, a = 1f - b - c;
                            if (a < -ea || b < -eb || c < -ec) continue;
                            int at = (j * Size + i) * 3;
                            if (pass == 0 && !float.IsNaN(to[at])) continue;
                            for (int k = 0; k < 3; k++) to[at + k] = a * p[o + k] + b * p[o + 3 + k] + c * p[o + 6 + k];
                        }
                }
            }
            return to;
        }

        // ---------- the pod's own skin, and the paint on it ----------

        /// <summary>How light a skin's own picture makes the paint in each pixel, beside what is usual in it (204: as it is).</summary>
        internal static byte[] Shades(byte[] rgba)
        {
            int n = rgba.Length / 4;
            var y = new float[n]; var count = new int[256];
            for (int i = 0; i < n; i++) { y[i] = 0.3f * rgba[i * 4] + 0.59f * rgba[i * 4 + 1] + 0.11f * rgba[i * 4 + 2]; count[(int)y[i]]++; }
            int middle = 0; for (int sum = 0; middle < 255 && (sum += count[middle]) < n / 2; ) middle++;
            var to = new byte[n];
            for (int i = 0; i < n; i++) to[i] = (byte)Math.Max(70f, Math.Min(250f, 204f * (float)Math.Pow(y[i] / Math.Max(middle, 8), 0.7)));
            return to;
        }

        private static int SideOf(float nx, float ny, float nz)
        {
            float l = Math.Max((float)Math.Sqrt(nx * nx + ny * ny + nz * nz), 1e-12f);
            return Side(nx / l, ny / l, nz / l);
        }

        private const float HalfWide = 1.615f, HalfHigh = 1.26f, Middle = -1.30f, Nose = 6.55f, Long = 12.85f;       // the pod (m)

        /// <summary>
        /// The pod's picture: red, green, blue, 255 for each pixel. Two cloths, laid by turns from its nose: the first, the second,
        /// the first turned about. <paramref name="light"/> is how light its own surface makes the paint in each pixel (204: as it is).
        /// </summary>
        internal static byte[] Paint(float[] points, byte[] light, Cloth first, Cloth second, float seed, bool soft)
        {
            const float piece = Long / 3f;
            var to = new byte[Size * Size * 4];
            float blend = soft ? 0.45f : 0.012f;
            double r0 = 0, g0 = 0, b0 = 0; int n0 = 0;
            for (int i = 0; i < Cells; i += 7) { r0 += first.C[i * 3]; g0 += first.C[i * 3 + 1]; b0 += first.C[i * 3 + 2]; n0++; }
            byte br = Byte(r0 / n0), bg = Byte(g0 / n0), bb = Byte(b0 / n0);     // round the sides, for the smaller pictures
            Parallel.For(0, Size, j =>
            {
                var c = new float[3];
                for (int i = 0; i < Size; i++)
                {
                    int at = j * Size + i;
                    float x = points[at * 3], y = points[at * 3 + 1], z = points[at * 3 + 2];
                    if (float.IsNaN(x)) { (to[at * 4], to[at * 4 + 1], to[at * 4 + 2], to[at * 4 + 3]) = (br, bg, bb, 255); continue; }
                    // how far round it is. The very tips close over the axis, where all of it would meet in a point like slices of
                    // a cake: there each half takes the paint of its own rim at that height
                    float a = x / HalfWide, b = (y - Middle) / HalfHigh, r = Math.Max(Math.Abs(a), Math.Abs(b)), k = Smooth((0.30f - r) / 0.15f);
                    if (k > 0f)
                    {
                        float half = x - 0.32f * (float)Math.Sin(y * 2.3f + seed) - 0.12f * (float)Math.Sin(y * 6.1f + seed * 2f) < 0f ? -0.86f : 0.86f;
                        a = a * (1f - k) + half * k;
                    }
                    float turn = (float)(Math.Atan2(a, -b) / (2 * Math.PI)) + 0.5f, s = Nose - z;
                    float Joint(int m) => piece * m + 0.55f * (float)Math.Sin(turn * 4 * Math.PI + m * 2.1f + seed) + 0.28f * (float)Math.Sin(turn * 10 * Math.PI + m * 4.7f + seed * 1.7f);
                    float second1 = Smooth((s - Joint(1)) / blend + 0.5f), third = Smooth((s - Joint(2)) / blend + 0.5f);
                    c[0] = c[1] = c[2] = 0f;
                    Add(first, 0, (1f - second1) * (1f - third)); Add(second, 1, second1 * (1f - third)); Add(first, 2, third);
                    float bright = light[at] / 204f;
                    to[at * 4] = Byte(c[0] * bright); to[at * 4 + 1] = Byte(c[1] * bright); to[at * 4 + 2] = Byte(c[2] * bright); to[at * 4 + 3] = 255;

                    void Add(Cloth cloth, int m, float weight)
                    {
                        if (weight <= 0f) return;
                        // along it from its front, a bit over the joint included; folded back where the cloth ends
                        float t = 0.10f + 0.80f * (s - piece * m) / piece, u = turn;
                        t = 1f - Math.Abs(1f - Math.Abs(t));
                        if (m == 2) t = 1f - t;
                        if (m == 1) u = 1f - u;
                        float row = Math.Max(Math.Min((1f - t) * Along - 0.5f, Along - 1f), 0f), col = u * Round - 0.5f;
                        int r1 = (int)row, r2 = Math.Min(r1 + 1, Along - 1), q1 = (int)Math.Floor(col);
                        float fr = row - r1, fq = col - q1;
                        int e = (r1 * Round + Wrap(q1)) * 3, f = (r1 * Round + Wrap(q1 + 1)) * 3, g = (r2 * Round + Wrap(q1)) * 3, h = (r2 * Round + Wrap(q1 + 1)) * 3;
                        for (int n = 0; n < 3; n++) c[n] += weight * ((cloth.C[e + n] * (1 - fq) + cloth.C[f + n] * fq) * (1 - fr) + (cloth.C[g + n] * (1 - fq) + cloth.C[h + n] * fq) * fr);
                    }
                }
            });
            return to;
        }

        // ---------- small sums ----------

        private static int Wrap(int i) => (i % Round + Round) % Round;
        private static int Clamp(int i, int n) => i < 0 ? 0 : i >= n ? n - 1 : i;
        private static float Square(float x) => x * x;
        private static float Smooth(float t) { t = t < 0f ? 0f : t > 1f ? 1f : t; return t * t * (3f - 2f * t); }
        private static float Length(float x, float y) => (float)Math.Sqrt(x * x + y * y);
        private static float Min(float[] a) => Math.Min(a[0], Math.Min(a[1], a[2]));
        private static float Max(float[] a) => Math.Max(a[0], Math.Max(a[1], a[2]));
        private static byte Byte(double v) => (byte)Math.Max(0, Math.Min(255, v * 255 + 0.5));
    }
}

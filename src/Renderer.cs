// Fast CPU renderer for the live preview. The formulas match Fx.Shader, which exports use.
using System;
using System.Threading.Tasks;

public class Frame
{
    public int W, H; public double T;
    public byte[] B8; public ushort[] B16; // RGB, one of the two is set
}

// Settings with their LUTs already calculated.
public class Prepared
{
    public Settings S; public Cube After, Before;
    public static Prepared Make(Cube lut, Settings s, int n)
    {
        var p = new Prepared { S = s, After = Cube.Bake(lut, s, n) };
        if (s.Split > 0) p.Before = Cube.Bake(lut, s.Before(), 33);
        return p;
    }
}

public unsafe class Renderer
{
    float[] rgb, glow, tmp, vig; int vw, vh; static readonly float[] noise = MakeNoise();
    static float[] MakeNoise() { var r = new Random(7); var n = new float[1 << 20]; for (int i = 0; i < n.Length; i++) n[i] = (float)r.NextDouble() - .5f; return n; }
    static float[] Fit(ref float[] a, int n) { if (a == null || a.Length < n) a = new float[n]; return a; }

    static void Lut(float* d, int n, float r, float g, float b, float* o)
    {
        float m = n - 1; r *= m; g *= m; b *= m; int x = (int)r, y = (int)g, z = (int)b;
        if (x > n - 2) x = n - 2; if (y > n - 2) y = n - 2; if (z > n - 2) z = n - 2;
        float fx = r - x, fy = g - y, fz = b - z, a, q, c; int sx = 3, sy = 3 * n, sz = sy * n, i1, i2;
        if (fx >= fy) {
            if (fy >= fz) { i1 = sx; i2 = sx + sy; a = fx; q = fy; c = fz; }
            else if (fx >= fz) { i1 = sx; i2 = sx + sz; a = fx; q = fz; c = fy; }
            else { i1 = sz; i2 = sz + sx; a = fz; q = fx; c = fy; }
        } else {
            if (fz >= fy) { i1 = sz; i2 = sz + sy; a = fz; q = fy; c = fx; }
            else if (fz >= fx) { i1 = sy; i2 = sy + sz; a = fy; q = fz; c = fx; }
            else { i1 = sy; i2 = sy + sx; a = fy; q = fx; c = fz; }
        }
        float* p = d + x * sx + y * sy + z * sz, p1 = p + i1, p2 = p + i2, p3 = p + sx + sy + sz; float w0 = 1 - a, w1 = a - q, w2 = q - c;
        o[0] = w0 * p[0] + w1 * p1[0] + w2 * p2[0] + c * p3[0];
        o[1] = w0 * p[1] + w1 * p1[1] + w2 * p2[1] + c * p3[1];
        o[2] = w0 * p[2] + w1 * p1[2] + w2 * p2[2] + c * p3[2];
    }

    static byte B(float v) { return v <= 0 ? (byte)0 : v >= 1 ? (byte)255 : (byte)(v * 255f + .5f); }

    // Writes BGR32 pixels into o. A new seed gives a new grain pattern.
    public void Render(Frame f, Prepared p, byte[] o, int seed)
    {
        int w = f.W, h = f.H; var s = p.S; var look = s.Look; Fit(ref rgb, w * h * 3); var src = rgb; int cut = s.Split > 0 ? (int)(w * s.Split) : 0; bool hasGlow = s.Glow > 0;
        Parallel.For(0, h, y =>
        {
            fixed (float* cd = p.After.D) fixed (float* outp = src)
            {
                int n = p.After.N, i = y * w * 3, x = hasGlow ? 0 : cut; float* q = outp + i + x * 3; i += x * 3;
                if (f.B8 != null) fixed (byte* b = f.B8) for (byte* v = b + i; x < w; x++, v += 3, q += 3) Lut(cd, n, v[0] * (1 / 255f), v[1] * (1 / 255f), v[2] * (1 / 255f), q);
                else fixed (ushort* b = f.B16) for (ushort* v = b + i; x < w; x++, v += 3, q += 3) Lut(cd, n, v[0] * (1 / 65535f), v[1] * (1 / 65535f), v[2] * (1 / 65535f), q);
            }
        });
        int k = Math.Max(1, (int)Math.Round(Math.Min(w, h) / 180.0)), gw = w / k, gh = h / k; if (hasGlow) MakeGlow(w, k, gw, gh, look);
        if (s.Vignette > 0 && (vw != w || vh != h))
        {
            vig = new float[w * h]; vw = w; vh = h;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { double u = (x + .5) / w - .5, v = (y + .5) / h - .5, t = Fx.Clamp((Math.Sqrt(u * u + v * v) - .2) / .55); vig[y * w + x] = (float)(t * t * (3 - 2 * t)); }
        }
        float gg = (float)(s.Glow * Fx.GlowGain), vg = (float)(s.Vignette * Fx.VigGain), ng = (float)(s.Grain * Fx.GrainGain), cell = 1080f / Math.Min(w, h);
        double limit = (double)w / h / 2.39 * .5; int line = cut > 0 ? Math.Max(2, w / 500) : 0; int salt = seed * 83492791;
        Parallel.For(0, h, y =>
        {
            float* row = stackalloc float[gw * 3 + 3]; float* c = stackalloc float[3];
            fixed (byte* op = o) fixed (float* sp = src) fixed (float* np = noise) fixed (float* gp = glow) fixed (float* vp = vig) fixed (float* bd = p.Before == null ? null : p.Before.D)
            {
                byte* d = op + y * w * 4; float* q = sp + y * w * 3; bool bar = s.Bars && Math.Abs((y + .5) / h - .5) > limit; int x = 0;
                for (; x < cut; x++, d += 4)
                {
                    int i = (y * w + x) * 3; float r, g, b;
                    if (f.B8 != null) { r = f.B8[i] * (1 / 255f); g = f.B8[i + 1] * (1 / 255f); b = f.B8[i + 2] * (1 / 255f); } else { r = f.B16[i] * (1 / 65535f); g = f.B16[i + 1] * (1 / 65535f); b = f.B16[i + 2] * (1 / 65535f); }
                    if (s.SplitLut) { Lut(bd, p.Before.N, r, g, b, c); r = c[0]; g = c[1]; b = c[2]; }
                    d[0] = B(b); d[1] = B(g); d[2] = B(r); d[3] = 255;
                }
                for (; x < cut + line && x < w; x++, d += 4) *(int*)d = -1;
                if (bar) { for (; x < w; x++, d += 4) *(int*)d = unchecked((int)0xFF000000); return; }
                if (hasGlow)
                {
                    float gy = Math.Max(0, Math.Min(gh - 1.001f, (y + .5f) / k - .5f)); int y0 = (int)gy; float fy = gy - y0; float* a = gp + y0 * gw * 3, e = gh > 1 ? a + gw * 3 : a;
                    for (int i = 0; i < gw * 3; i++) row[i] = (a[i] + (e[i] - a[i]) * fy) * gg;
                    row[gw * 3] = row[gw * 3 - 3]; row[gw * 3 + 1] = row[gw * 3 - 2]; row[gw * 3 + 2] = row[gw * 3 - 1];
                }
                int ny = (int)((y + .5f) * cell) * 19349663 ^ salt; float ik = 1f / k; q += x * 3; float* vr = vp + y * w;
                for (; x < w; x++, d += 4, q += 3)
                {
                    float r = q[0], g = q[1], b = q[2];
                    if (hasGlow)
                    {
                        float gx = (x + .5f) * ik - .5f; if (gx < 0) gx = 0; int x0 = (int)gx; if (x0 > gw - 1) x0 = gw - 1; float t = gx - x0; float* a = row + x0 * 3;
                        r = 1 - (1 - r) * (1 - (a[0] + (a[3] - a[0]) * t)); g = 1 - (1 - g) * (1 - (a[1] + (a[4] - a[1]) * t)); b = 1 - (1 - b) * (1 - (a[2] + (a[5] - a[2]) * t));
                    }
                    if (vg > 0) { float m = 1 - vg * vr[x]; r *= m; g *= m; b *= m; }
                    if (ng > 0)
                    {
                        int hash = (int)((x + .5f) * cell) * 73856093 ^ ny; hash ^= (int)((uint)hash >> 13); hash *= 1540483477; hash ^= (int)((uint)hash >> 15);
                        float n = np[hash & 0xFFFFF] * ng * (1 - .5f * (.2126f * r + .7152f * g + .0722f * b)); r += n; g += n; b += n;
                    }
                    d[0] = B(b); d[1] = B(g); d[2] = B(r); d[3] = 255;
                }
            }
        });
    }

    void MakeGlow(int w, int k, int gw, int gh, Look look)
    {
        Fit(ref glow, gw * gh * 3); Fit(ref tmp, gw * gh * 3); var a = glow; var t = tmp; var src = rgb; float haze = (float)look.Haze, inv = 1f / (k * k); var tint = new[] { (float)look.GlowTint[0], (float)look.GlowTint[1], (float)look.GlowTint[2] };
        Parallel.For(0, gh, y =>
        {
            fixed (float* sp = src) fixed (float* ap = a)
                for (int x = 0; x < gw; x++) for (int c = 0; c < 3; c++)
                {
                    float sum = 0; for (int j = 0; j < k; j++) { float* q = sp + ((y * k + j) * w + x * k) * 3 + c; for (int i = 0; i < k; i++, q += 3) sum += *q; }
                    sum *= inv; float u = (sum - .2f) / .8f; u = u < 0 ? 0 : u > 1 ? 1 : u; u = u * u * (3 - 2 * u); ap[(y * gw + x) * 3 + c] = sum * (u + (1 - u) * haze) * tint[c];
                }
        });
        double sg = Math.Max(.3, Math.Min(gw, gh) * Fx.Sigma); int rad = (int)Math.Ceiling(sg * 2.5); var kn = new float[rad * 2 + 1]; double tot = 0;
        for (int i = -rad; i <= rad; i++) tot += Math.Exp(-.5 * i * i / (sg * sg)); for (int i = -rad; i <= rad; i++) kn[i + rad] = (float)(Math.Exp(-.5 * i * i / (sg * sg)) / tot);
        Parallel.For(0, gh, y =>
        {
            fixed (float* ap = a) fixed (float* tp = t) for (int x = 0; x < gw; x++)
            {
                float r = 0, g = 0, b = 0; for (int i = -rad; i <= rad; i++) { int xx = x + i; if (xx < 0) xx = 0; else if (xx >= gw) xx = gw - 1; float* q = ap + (y * gw + xx) * 3; float m = kn[i + rad]; r += m * q[0]; g += m * q[1]; b += m * q[2]; }
                float* e = tp + (y * gw + x) * 3; e[0] = r; e[1] = g; e[2] = b;
            }
        });
        Parallel.For(0, gh, y =>
        {
            fixed (float* ap = a) fixed (float* tp = t)
            {
                float* e = ap + y * gw * 3; for (int x = 0; x < gw * 3; x++) e[x] = 0;
                for (int i = -rad; i <= rad; i++) { int yy = Math.Max(0, Math.Min(gh - 1, y + i)); float* q = tp + yy * gw * 3; float m = kn[i + rad]; for (int x = 0; x < gw * 3; x++) e[x] += m * q[x]; }
            }
        });
    }
}

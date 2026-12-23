// Colour maths, effects and FFmpeg handling. No UI code in this file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;

public class Look
{
    public string Name;
    public double[] Shadow = { 0, 0, 0 }, Highlight = { 0, 0, 0 };   // colour pushed into dark and bright areas
    public double[] Black = { 0, 0, 0 }, White = { 1, 1, 1 };        // film fade: the colour black and white become
    public double[] Green = { 0, 1 }, Blue = { 0, 1 };               // foliage and sky: hue shift (1 = 60 degrees), saturation
    public double[] GlowTint = { 1, 1, 1 };
    public double Contrast, Saturation = 1, Gamma = 1, Haze;         // haze: how much of the whole image glows, not just highlights
    public double Glow, Grain, Vignette;                             // slider defaults, 0..1

    // To add or tweak a look, edit this list and run build.ps1.
    public static readonly Look[] All =
    {
        new Look { Name = "Natural" },
        new Look { Name = "Cinematic", Shadow = new[]{-.07,.01,.08}, Highlight = new[]{.10,.02,-.09}, Black = new[]{.005,.018,.03}, White = new[]{.99,.97,.94}, Green = new[]{.12,.55}, Blue = new[]{-.24,.90}, Contrast = .75, Gamma = .92, Glow = .25, GlowTint = new[]{1,.85,.7}, Grain = .20, Vignette = .50 },
        new Look { Name = "Dreamy", Shadow = new[]{.06,.01,.10}, Highlight = new[]{.07,0,.035}, Black = new[]{.09,.065,.12}, White = new[]{1,.97,.98}, Green = new[]{-.10,.65}, Blue = new[]{.15,.80}, Contrast = -.25, Saturation = .90, Gamma = .88, Haze = .60, Glow = .85, GlowTint = new[]{1,.90,.95}, Grain = .08 },
        new Look { Name = "Vintage", Shadow = new[]{.06,.01,-.03}, Highlight = new[]{.06,.02,-.06}, Black = new[]{.14,.10,.09}, White = new[]{.98,.91,.74}, Green = new[]{-.40,.70}, Blue = new[]{-.45,.60}, Contrast = .30, Saturation = .68, Glow = .30, GlowTint = new[]{1,.55,.35}, Grain = .60, Vignette = .60 },
        new Look { Name = "Golden hour", Shadow = new[]{.08,.01,-.05}, Highlight = new[]{.17,.05,-.17}, Black = new[]{.03,.01,0}, White = new[]{1,.97,.86}, Green = new[]{-.45,.90}, Blue = new[]{0,.40}, Contrast = .30, Saturation = 1.12, Haze = .15, Glow = .50, GlowTint = new[]{1,.75,.40}, Vignette = .30 },
        new Look { Name = "Moody", Shadow = new[]{-.03,0,.03}, Highlight = new[]{.02,.01,-.02}, Black = new[]{.01,.015,.02}, White = new[]{.92,.92,.90}, Green = new[]{.20,.45}, Blue = new[]{-.20,.50}, Contrast = .60, Saturation = .55, Gamma = .84, Grain = .25, Vignette = .60 },
        new Look { Name = "Cool blue", Shadow = new[]{-.07,0,.11}, Highlight = new[]{-.09,0,.06}, Black = new[]{0,.015,.05}, White = new[]{.93,.98,1}, Green = new[]{.45,.50}, Contrast = .45, Saturation = .75, Gamma = .92, Grain = .10, Vignette = .40 },
        new Look { Name = "Black & white", Black = new[]{.015,.015,.015}, Contrast = .70, Saturation = 0, Gamma = .95, Glow = .15, Grain = .50, Vignette = .50 }
    };
    public static Look Find(string name)
    {
        foreach (var l in All) if (string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)) return l;
        throw new ArgumentException("Unknown look: " + name);
    }
}

public class Settings
{
    public Look Look = Look.All[0];
    public double Strength = 1;                                 // 0..1.5
    public double Exposure, Warmth, Contrast, Saturation;       // -1..1
    public double Glow, Grain, Vignette;                        // 0..1
    public bool UseLut = true, Bars;
    public double Split;                                        // 0 = no comparison, otherwise where the divider sits (0..1)
    public bool SplitLut;                                       // compare with the plain LUT instead of flat log
    public Settings Before() { return new Settings { UseLut = SplitLut && UseLut }; }
    public static Settings For(Look l) { return new Settings { Look = l, Glow = l.Glow, Grain = l.Grain, Vignette = l.Vignette }; }
}

public class Cube
{
    public int N; public float[] D; // red varies fastest

    // Reads a 3D .cube file. Any problem becomes an InvalidDataException with a message fit for the user.
    public static Cube Load(string path)
    {
        if (new FileInfo(path).Length > 64 << 20) throw new InvalidDataException("This file is too large to be a LUT.");
        var c = new Cube(); int i = 0; string line; var ci = CultureInfo.InvariantCulture;
        using (var r = new StreamReader(path)) while ((line = r.ReadLine()) != null)
        {
            line = line.Trim(); if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries); float v;
            if (p[0] == "LUT_1D_SIZE") throw new InvalidDataException("This is a 1D LUT. Choose a 3D LUT, such as DJI's D-Log M to Rec.709 file.");
            if (p[0] == "LUT_3D_SIZE")
            {
                if (c.D != null || p.Length < 2 || !int.TryParse(p[1], out c.N) || c.N < 2 || c.N > 129) throw new InvalidDataException("This LUT has a size the app cannot use.");
                c.D = new float[c.N * c.N * c.N * 3]; continue;
            }
            if (p[0] == "DOMAIN_MIN" || p[0] == "DOMAIN_MAX")
            {
                float want = p[0] == "DOMAIN_MIN" ? 0 : 1;
                for (int k = 1; k < p.Length; k++) if (!float.TryParse(p[k], NumberStyles.Float, ci, out v) || v != want) throw new InvalidDataException("This LUT uses an input range the app does not support.");
                continue;
            }
            if (!float.TryParse(p[0], NumberStyles.Float, ci, out v)) { if (char.IsLetter(p[0][0])) continue; throw new InvalidDataException("This is not a valid .cube file."); }
            if (c.D == null || p.Length < 3 || i + 3 > c.D.Length) throw new InvalidDataException("This is not a valid .cube file.");
            for (int k = 0; k < 3; k++) { if (!float.TryParse(p[k], NumberStyles.Float, ci, out v) || float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("This is not a valid .cube file."); c.D[i++] = v; }
        }
        if (c.D == null || i != c.D.Length) throw new InvalidDataException("This is not a complete 3D .cube file.");
        return c;
    }

    // Tetrahedral interpolation, the same method video tools use.
    public void Sample(double r, double g, double b, out double R, out double G, out double B)
    {
        double m = N - 1; r = Fx.Clamp(r) * m; g = Fx.Clamp(g) * m; b = Fx.Clamp(b) * m;
        int x = Math.Min((int)r, N - 2), y = Math.Min((int)g, N - 2), z = Math.Min((int)b, N - 2);
        double fx = r - x, fy = g - y, fz = b - z;
        int sx = 3, sy = 3 * N, sz = 3 * N * N, o = x * sx + y * sy + z * sz, i1, i2; double a, q, c;
        if (fx >= fy) {
            if (fy >= fz) { i1 = sx; i2 = sx + sy; a = fx; q = fy; c = fz; }
            else if (fx >= fz) { i1 = sx; i2 = sx + sz; a = fx; q = fz; c = fy; }
            else { i1 = sz; i2 = sz + sx; a = fz; q = fx; c = fy; }
        } else {
            if (fz >= fy) { i1 = sz; i2 = sz + sy; a = fz; q = fy; c = fx; }
            else if (fz >= fx) { i1 = sy; i2 = sy + sz; a = fy; q = fz; c = fx; }
            else { i1 = sy; i2 = sy + sx; a = fy; q = fx; c = fz; }
        }
        double w0 = 1 - a, w1 = a - q, w2 = q - c; int e = o + sx + sy + sz; i1 += o; i2 += o;
        R = w0 * D[o] + w1 * D[i1] + w2 * D[i2] + c * D[e];
        G = w0 * D[o + 1] + w1 * D[i1 + 1] + w2 * D[i2 + 1] + c * D[e + 1];
        B = w0 * D[o + 2] + w1 * D[i1 + 2] + w2 * D[i2 + 2] + c * D[e + 2];
    }

    // Combines exposure, the conversion LUT, the look and fine tuning into one LUT.
    public static Cube Bake(Cube lut, Settings s, int n)
    {
        var c = new Cube { N = n, D = new float[n * n * n * 3] };
        Parallel.For(0, n, z =>
        {
            int i = z * n * n * 3; double R, G, B, m = n - 1;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                Fx.Grade(lut, s, x / m, y / m, z / m, out R, out G, out B);
                c.D[i++] = (float)R; c.D[i++] = (float)G; c.D[i++] = (float)B;
            }
        });
        return c;
    }

    public void Save(string path)
    {
        var sb = new StringBuilder("LUT_3D_SIZE " + N + "\n");
        for (int i = 0; i < D.Length; i += 3)
            sb.Append(D[i].ToString("0.######", CultureInfo.InvariantCulture)).Append(' ')
              .Append(D[i + 1].ToString("0.######", CultureInfo.InvariantCulture)).Append(' ')
              .Append(D[i + 2].ToString("0.######", CultureInfo.InvariantCulture)).Append('\n');
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }
}

public static class Fx
{
    public static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }
    static double Luma(double r, double g, double b) { return .2126 * r + .7152 * g + .0722 * b; }
    static double SCurve(double x, double c) { x = Clamp(x); return x + c * (x * x * (3 - 2 * x) - x); }

    public static void Grade(Cube lut, Settings s, double r, double g, double b, out double R, out double G, out double B)
    {
        // Exposure and warmth act on the log signal, where highlight detail still exists.
        double e = s.Exposure * .16, w = s.Warmth * .05;
        r = Clamp(r + e + w); g = Clamp(g + e); b = Clamp(b + e - w);
        if (s.UseLut) lut.Sample(r, g, b, out r, out g, out b);
        r = Clamp(r); g = Clamp(g); b = Clamp(b);

        var k = s.Look; double L = Luma(r, g, b), lo = (1 - L) * (1 - L), hi = L * L;
        double r2 = r + k.Shadow[0] * lo + k.Highlight[0] * hi, g2 = g + k.Shadow[1] * lo + k.Highlight[1] * hi, b2 = b + k.Shadow[2] * lo + k.Highlight[2] * hi;
        Band(ref r2, ref g2, ref b2, 1.7, 1.3, k.Green); Band(ref r2, ref g2, ref b2, 3.6, 1.1, k.Blue);
        Sat(ref r2, ref g2, ref b2, k.Saturation);
        r = Clamp(Mix(r, Tone(r2, k, 0), s.Strength)); g = Clamp(Mix(g, Tone(g2, k, 1), s.Strength)); b = Clamp(Mix(b, Tone(b2, k, 2), s.Strength));

        Sat(ref r, ref g, ref b, 1 + s.Saturation);
        R = Clamp(SCurve(r, s.Contrast * .8)); G = Clamp(SCurve(g, s.Contrast * .8)); B = Clamp(SCurve(b, s.Contrast * .8));
    }
    static double Mix(double a, double b, double t) { return a + (b - a) * t; }
    static double Tone(double x, Look k, int c) { return k.Black[c] + SCurve(Math.Pow(Clamp(x), 1 / k.Gamma), k.Contrast) * (k.White[c] - k.Black[c]); }

    // Shifts one range of hues (hue in 0..6, width in the same units) with a smooth falloff.
    static void Band(ref double r, ref double g, ref double b, double centre, double width, double[] change)
    {
        if (change[0] == 0 && change[1] == 1) return;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), c = max - min; if (c < 1e-6) return;
        double h = max == r ? (g - b) / c : max == g ? 2 + (b - r) / c : 4 + (r - g) / c; if (h < 0) h += 6;
        double d = Math.Abs(h - centre); d = Math.Min(d, 6 - d); if (d >= width) return;
        double w = .5 + .5 * Math.Cos(Math.PI * d / width); h = (h + change[0] * w + 6) % 6;
        r = min + c * Clamp(Math.Abs(h - 3) - 1); g = min + c * Clamp(2 - Math.Abs(h - 2)); b = min + c * Clamp(2 - Math.Abs(h - 4));
        Sat(ref r, ref g, ref b, 1 + (change[1] - 1) * w);
    }
    static void Sat(ref double r, ref double g, ref double b, double s) { double L = Luma(r, g, b); r = L + (r - L) * s; g = L + (g - L) * s; b = L + (b - L) * s; }

    // ---- effects: Shader() runs on the GPU for exports, Renderer.cs is the matching live preview ----
    public const double GlowGain = .7, VigGain = .8, GrainGain = .24, Sigma = .026;
    static string F(double v) { return v.ToString("0.0#####", CultureInfo.InvariantCulture); }

    public static string Shader(Settings s)
    {
        var o = new StringBuilder();
        if (s.Glow > 0)
        {
            o.Append("//!HOOK MAIN\n//!BIND HOOKED\n//!SAVE GLOWA\n//!WIDTH HOOKED.w 8 /\n//!HEIGHT HOOKED.h 8 /\n//!COMPONENTS 4\n//!DESC glow source\n" +
                "vec4 hook(){ vec3 s=vec3(0.0); for(int y=0;y<4;y++) for(int x=0;x<4;x++) s+=HOOKED_texOff(vec2(float(x)*2.0-3.0,float(y)*2.0-3.0)).rgb; s/=16.0; return vec4(s*mix(smoothstep(0.2,1.0,s),vec3(1.0)," + F(s.Look.Haze) + ")*vec3(" + F(s.Look.GlowTint[0]) + "," + F(s.Look.GlowTint[1]) + "," + F(s.Look.GlowTint[2]) + "),1.0); }\n\n");
            foreach (var d in new[] { "A,B,vec2(d,0.0)", "B,C,vec2(0.0,d)" })
            {
                var p = d.Split(new[] { ',' }, 3); string t = "GLOW" + p[0];
                o.Append("//!HOOK MAIN\n//!BIND " + t + "\n//!SAVE GLOW" + p[1] + "\n//!WIDTH " + t + ".w\n//!HEIGHT " + t + ".h\n//!COMPONENTS 4\n//!DESC glow blur\n" +
                    "vec4 hook(){ float sg=min(" + t + "_size.x," + t + "_size.y)*" + F(Sigma) + "; vec3 s=vec3(0.0); float w=0.0; for(int i=-20;i<=20;i++){ float d=float(i)*sg/8.0; float k=exp(-0.5*d*d/(sg*sg)); s+=k*" + t + "_texOff(" + p[2] + ").rgb; w+=k; } return vec4(s/w,1.0); }\n\n");
            }
        }
        o.Append("//!HOOK MAIN\n//!BIND HOOKED\n" + (s.Glow > 0 ? "//!BIND GLOWC\n" : "") + "//!DESC finish\n" +
            "float rnd(vec2 p,float t){ vec3 q=fract(vec3(p.xyx)*0.1031+t*0.137); q+=dot(q,q.yzx+33.33); return fract((q.x+q.y)*q.z); }\n" +
            "vec4 hook(){ vec2 uv=HOOKED_pos; vec3 c=clamp(HOOKED_tex(uv).rgb,0.0,1.0);\n");
        if (s.Glow > 0) o.Append("c=1.0-(1.0-c)*(1.0-" + F(s.Glow * GlowGain) + "*GLOWC_tex(GLOWC_pos).rgb);\n");
        if (s.Vignette > 0) o.Append("c*=1.0-" + F(s.Vignette * VigGain) + "*smoothstep(0.2,0.75,length(uv-0.5));\n");
        if (s.Grain > 0) o.Append("{ vec2 cell=floor(uv*HOOKED_size*1080.0/min(HOOKED_size.x,HOOKED_size.y)); float L=dot(c,vec3(0.2126,0.7152,0.0722)); c+=(rnd(cell,float(frame%997))-0.5)*" + F(s.Grain * GrainGain) + "*(1.0-0.5*L); }\n");
        if (s.Bars) o.Append("if(abs(uv.y-0.5)>HOOKED_size.x/HOOKED_size.y/2.39*0.5) c=vec3(0.0);\n");
        if (s.Split > 0) o.Append("if(uv.x>=" + F(s.Split) + "&&uv.x<" + F(s.Split) + "+0.002) c=vec3(1.0);\n");
        o.Append("return vec4(clamp(c,0.0,1.0),1.0); }\n");
        return o.ToString();
    }
}

public class Clip
{
    public string Path; public int W, H; public double Duration; public bool TenBit; public bool? Gpu; public int FpsNum = 30, FpsDen = 1;
    public double Fps { get { return (double)FpsNum / FpsDen; } }
    int Skip { get { int d = 1; while (Fps / d > 31) d *= 2; return d; } }              // previews play 50/60/120 fps clips at half rate or less
    public double PlayFps { get { return Fps / Skip; } }
    public string PlayRate { get { return FpsNum + "/" + FpsDen * Skip; } }
    // Largest even size that fits the box, never above 1080p.
    public void Fit(double bw, double bh, out int w, out int h) { double k = Math.Min(1, Math.Min(1080.0 / Math.Min(W, H), Math.Max(320.0 / W, Math.Min(bw / W, bh / H)))); w = Even(W * k); h = Even(H * k); }
    public static int Even(double v) { return Math.Max(2, (int)Math.Round(v / 2) * 2); }
}

// What an export is saved as.
public class Format
{
    public string Name, Pixels, Container = "mp4", Gpu, Cpu, Sound = "-c:a copy";
    public static readonly Format H264 = new Format { Name = "H.264", Pixels = "yuv420p", Gpu = "-c:v h264_nvenc -profile:v high -preset p4 -rc vbr -cq 20 -b:v 0", Cpu = "-c:v libx264 -crf 18 -preset medium" };
    public static readonly Format Hevc = new Format { Name = "H.265", Pixels = "p010le", Gpu = "-c:v hevc_nvenc -profile:v main10 -tag:v hvc1 -preset p5 -rc vbr -cq 16 -b:v 0", Cpu = "-c:v libx265 -tag:v hvc1 -crf 18 -preset medium" };
    // For editing again: 10-bit, twice the colour detail, every frame stored whole, uncompressed sound.
    const string Pro = "-c:v prores_aw -profile:v 3 -vendor apl0";
    public static readonly Format ProRes = new Format { Name = "ProRes 422 HQ", Pixels = "yuv422p10le", Container = "mov", Gpu = Pro, Cpu = Pro, Sound = "-c:a pcm_s24le" };
    public static Format Find(string n) { return n == "hevc" ? Hevc : n == "prores" ? ProRes : H264; }

    // Only ProRes is predictable enough to estimate: about 4.5 bits per pixel, up to 5.5 with film grain. Use the high figure so exports fit.
    public long Estimate(Clip c, bool hd) { if (this != ProRes) return 0; double k = hd ? Math.Min(1, 1080.0 / Math.Min(c.W, c.H)) : 1; return (long)(c.W * k * c.H * k * c.Fps * c.Duration * 5.5 / 8); }
    public static string Size(long bytes) { return bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.#") + " GB" : Math.Max(1, bytes >> 20) + " MB"; }
}

public static class FF
{
    static string dir; static bool? nvenc;
    public static string TempRoot = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DLogMStudio_" + Process.GetCurrentProcess().Id);

    public static string Tool(string name)
    {
        if (dir == null)
        {
            if (Bundle.Exists) { Bundle.Unpack(); dir = Bundle.Dir; return System.IO.Path.Combine(dir, name + ".exe"); }
            string home = AppDomain.CurrentDomain.BaseDirectory; // the zip has its own copy, so that comes first
            var places = new List<string> { System.IO.Path.Combine(home, "ffmpeg"), home };
            foreach (var p in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')) if (p.Trim() != "") places.Add(p.Trim().Trim('"'));
            try
            {
                var pk = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages");
                if (Directory.Exists(pk)) foreach (var d in Directory.GetDirectories(pk, "Gyan.FFmpeg*")) foreach (var f in Directory.GetFiles(d, "ffmpeg.exe", SearchOption.AllDirectories)) places.Add(System.IO.Path.GetDirectoryName(f));
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
            foreach (var p in places) { try { if (File.Exists(System.IO.Path.Combine(p, "ffmpeg.exe"))) { dir = p; break; } } catch (ArgumentException) { } }
            if (dir == null) throw new FileNotFoundException("FFmpeg was not found. If you downloaded the zip, extract the whole folder and open the app from there. Otherwise, install it with: winget install Gyan.FFmpeg");
        }
        return System.IO.Path.Combine(dir, name + ".exe");
    }

    public static Process Start(string tool, string args, string cwd, StringBuilder err)
    {
        var p = new Process();
        p.StartInfo = new ProcessStartInfo(Tool(tool), args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = cwd ?? System.IO.Path.GetTempPath() };
        p.ErrorDataReceived += (o, e) => { if (e.Data != null) lock (err) { if (err.Length < 4000) err.AppendLine(e.Data); } };
        p.Start(); p.BeginErrorReadLine(); return p;
    }
    public static void Kill(Process p, bool wait) { try { if (p != null && !p.HasExited) { p.Kill(); if (wait) p.WaitForExit(2000); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
    public static string Num(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

    public static Clip Probe(string path)
    {
        var err = new StringBuilder(); var c = new Clip { Path = path }; double rot = 0;
        using (var p = Start("ffprobe", "-v error -select_streams v:0 -show_entries stream=width,height,r_frame_rate,pix_fmt:stream_side_data=rotation:format=duration -of default=nw=1 \"" + path + "\"", null, err))
        {
            string l; while ((l = p.StandardOutput.ReadLine()) != null)
            {
                int q = l.IndexOf('='); if (q < 0) continue; string k = l.Substring(0, q), v = l.Substring(q + 1); double d;
                double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d);
                if (k == "width") c.W = (int)d; else if (k == "height") c.H = (int)d; else if (k == "duration") c.Duration = d; else if (k == "rotation") rot = d;
                else if (k == "pix_fmt") c.TenBit = v.Contains("10");
                else if (k == "r_frame_rate") { var f = v.Split('/'); c.FpsNum = Math.Max(1, int.Parse(f[0])); c.FpsDen = f.Length > 1 ? Math.Max(1, int.Parse(f[1])) : 1; }
            }
            p.WaitForExit();
        }
        if (c.W == 0 || c.H == 0 || c.Duration <= 0) throw new InvalidDataException("Not a readable video. " + err);
        if (Math.Abs(rot) % 180 == 90) { int t = c.W; c.W = c.H; c.H = t; }
        return c;
    }

    static string Input(Clip c, string proxy, string before)
    {
        bool gpu = proxy == null && c.Gpu == true;
        return "-hide_banner -loglevel error -nostdin " + (gpu ? "-hwaccel cuda -hwaccel_output_format cuda " : "") + before + "-i \"" + (proxy ?? c.Path) + "\" -map 0:v:0 ";
    }
    static string Scale(Clip c, string proxy, int w, int h, string format)
    {
        string raw = c.TenBit ? "p010le" : "nv12";
        return (proxy == null && c.Gpu == true ? "scale_cuda=" + w + ":" + h + ":format=" + raw + ",hwdownload,format=" + raw + ",scale=" : "scale=" + w + ":" + h + ":flags=bilinear:") + "in_color_matrix=bt709,format=" + format;
    }
    // Raw frames from the 1080p preview copy, or straight from the clip while that copy is not ready.
    public static string VideoArgs(Clip c, string proxy, double time, int w, int h, string format, bool one)
    {
        return Input(c, proxy, "-ss " + Num(time) + " ") + (one ? "-frames:v 1 " : "") + "-vf \"" + (proxy == null && !one ? "fps=" + c.PlayRate + "," : "") + Scale(c, proxy, w, h, format) + "\" -f rawvideo -";
    }

    // One frame. From the clip itself it is 16-bit, for accurate colour while paused.
    public static Frame Still(Clip c, string proxy, double time, int w, int h, Action<Process> started)
    {
        if (c.Gpu == null) c.Gpu = Nvenc();
        time = Math.Max(0, Math.Min(time, c.Duration - .1)); var err = new StringBuilder(); int size = proxy == null ? 6 : 3; var buf = new byte[w * h * size]; int n = 0, r, code;
        using (var p = Start("ffmpeg", VideoArgs(c, proxy, time, w, h, proxy == null ? "rgb48le" : "rgb24", true), null, err))
        {
            started(p); while (n < buf.Length && (r = p.StandardOutput.BaseStream.Read(buf, n, buf.Length - n)) > 0) n += r;
            p.WaitForExit(); code = p.ExitCode; started(null);
        }
        if (n < buf.Length)
        {
            if (code == -1) return null; // stopped because a newer frame was wanted
            if (proxy == null && c.Gpu == true) { c.Gpu = false; return Still(c, null, time, w, h, started); }
            throw new InvalidDataException("Could not read a frame. " + err);
        }
        var f = new Frame { W = w, H = h, T = time }; if (size == 3) f.B8 = buf; else { f.B16 = new ushort[w * h * 3]; Buffer.BlockCopy(buf, 0, f.B16, 0, n); }
        return f;
    }

    // The cover picture stored inside the file, or null if there is none.
    public static Frame Cover(Clip c, int w, int h)
    {
        var b = new byte[w * h * 3]; int n = 0, r;
        using (var p = Start("ffmpeg", "-hide_banner -loglevel error -nostdin -i \"" + c.Path + "\" -map 0:v:1 -frames:v 1 -vf \"scale=" + w + ":" + h + ":force_original_aspect_ratio=increase,crop=" + w + ":" + h + ",format=rgb24\" -f rawvideo -", null, new StringBuilder()))
        { while (n < b.Length && (r = p.StandardOutput.BaseStream.Read(b, n, b.Length - n)) > 0) n += r; p.WaitForExit(); }
        return n < b.Length ? null : new Frame { W = w, H = h, B8 = b };
    }

    // Small frames spread over the clip, kept in memory so dragging the timeline is instant.
    public static void Strip(Clip c, string proxy, Action<Frame> add, Action<Process> started)
    {
        bool every = proxy != null && c.Duration <= 60; double step = Math.Max(proxy == null ? 1 : every ? 1 / c.PlayFps : .5, c.Duration / 240); step = Math.Ceiling(step * 1000) / 1000; int w = Clip.Even(c.W >= c.H ? 480 : 480.0 * c.W / c.H), h = Clip.Even((double)w * c.H / c.W);
        using (var p = Start("ffmpeg", Input(c, proxy, every ? "" : "-skip_frame nokey ") + "-vf \"fps=1/" + Num(step) + "," + Scale(c, proxy, w, h, "rgb24") + "\" -f rawvideo -", null, new StringBuilder()))
        {
            started(p); Calm(p);
            for (int k = 0; ; k++)
            {
                var b = new byte[w * h * 3]; int n = 0, r; while (n < b.Length && (r = p.StandardOutput.BaseStream.Read(b, n, b.Length - n)) > 0) n += r;
                if (n < b.Length) break; add(new Frame { W = w, H = h, B8 = b, T = k * step });
            }
            p.WaitForExit(); started(null);
        }
    }

    // Temporary 1080p copy with frequent keyframes, only used for previewing. Returns null if it could not be made.
    public static string MakeProxy(Clip c, string path, Action<Process> started)
    {
        Directory.CreateDirectory(TempRoot); if (new DriveInfo(System.IO.Path.GetPathRoot(TempRoot)).AvailableFreeSpace < 5L << 30) return null;
        int w, h, code; c.Fit(1920, 1920, out w, out h); string size = w + ":" + h;
        string args = c.Gpu == true ? "fps=" + c.PlayRate + ",scale_cuda=" + size + ":format=nv12\" -c:v h264_nvenc -preset p1 -rc vbr -cq 20 -b:v 0" : "fps=" + c.PlayRate + ",scale=" + size + ",format=yuv420p\" -c:v libx264 -preset ultrafast -crf 18";
        using (var p = Start("ffmpeg", Input(c, null, "-y ") + "-vf \"" + args + " -g 15 -bf 0 -an -f mp4 \"" + path + "\"", null, new StringBuilder())) { started(p); Calm(p); p.StandardOutput.ReadToEnd(); p.WaitForExit(); code = p.ExitCode; started(null); }
        return code == 0 ? path : null;
    }
    static void Calm(Process p) { try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

    public static bool Nvenc()
    {
        if (Environment.GetEnvironmentVariable("DLOGM_NO_GPU_VIDEO") == "1") return false; // for testing PCs without NVIDIA
        if (nvenc == null)
        {
            var err = new StringBuilder();
            using (var p = Start("ffmpeg", "-hide_banner -loglevel error -nostdin -f lavfi -i color=s=640x360:d=0.1 -c:v h264_nvenc -f null -", null, err)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); nvenc = p.ExitCode == 0; }
        }
        return nvenc.Value;
    }

    // Like Filter, but shows the untouched picture left of the divider when comparing.
    public static string View(Cube lut, Settings s, string workDir, int w, int h, bool resize, string format)
    {
        string size = resize ? "w=" + w + ":h=" + h + ":" : "";
        if (s.Split <= 0) return Filter(lut, s, workDir, size, format);
        int x = Math.Max(2, Math.Min(w - 2, Clip.Even(w * s.Split))); s.Split = (double)x / w;
        string after = Filter(lut, s, workDir, size, format), before = "scale=" + w + ":" + h + ",format=" + format;
        if (s.SplitLut && s.UseLut)
        {
            Cube.Bake(lut, s.Before(), 65).Save(System.IO.Path.Combine(workDir, "before.cube"));
            before = "libplacebo=" + size + "lut=before.cube:lut_type=normalized:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format=" + format;
        }
        return "split[a][b];[a]" + before + ",crop=" + x + ":" + h + ":0:0[l];[b]" + after + ",crop=" + (w - x) + ":" + h + ":" + x + ":0[r];[l][r]hstack";
    }

    // Writes the LUT and shader into workDir and returns the filter that uses them.
    public static string Filter(Cube lut, Settings s, string workDir, string size, string format)
    {
        Directory.CreateDirectory(workDir);
        Cube.Bake(lut, s, 65).Save(System.IO.Path.Combine(workDir, "grade.cube"));
        string f = "libplacebo=" + size + "lut=grade.cube:lut_type=normalized:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:format=" + format;
        if (s.Glow > 0 || s.Grain > 0 || s.Vignette > 0 || s.Bars || s.Split > 0) { File.WriteAllText(System.IO.Path.Combine(workDir, "fx.glsl"), Fx.Shader(s), new UTF8Encoding(false)); f += ":custom_shader_path=fx.glsl"; }
        return f;
    }

    public static string ExportArgs(Clip c, string filter, Format f, string output, double seconds)
    {
        bool nv = Nvenc();
        return "-hide_banner -loglevel error -nostdin -y -progress pipe:1 -nostats " + (nv ? "-hwaccel cuda " : "-hwaccel auto ") + (seconds > 0 ? "-t " + Num(seconds) + " " : "") +
            "-i \"" + c.Path + "\" -map 0:v:0 -map 0:a:0? -map_metadata 0 -write_tmcd 0 -vf \"" + filter + "\" " + (nv ? f.Gpu : f.Cpu) + " " + f.Sound + " -movflags +faststart -f " + f.Container + " \"" + output + "\"";
    }

    public static string OutputPath(string clip, string folder, Look look, bool compare, string ext)
    {
        string b = System.IO.Path.Combine(folder, System.IO.Path.GetFileNameWithoutExtension(clip) + "_" + look.Name.Replace(" & ", "-").Replace(' ', '-').ToLowerInvariant() + (compare ? "_compare" : "")), o = b + "." + ext;
        for (int i = 2; File.Exists(o); i++) o = b + "_" + i + "." + ext;
        return o;
    }

    // Network folders have no drive letter, so their free space is unknown and not checked.
    static long Free(string folder) { try { return new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(folder))).AvailableFreeSpace; } catch (ArgumentException) { return long.MaxValue; } }

    // Exports to a temporary name first, so a cancelled export never leaves a broken video behind.
    public static string Export(Cube lut, Clip c, Settings s, Format format, bool hd, string folder, double seconds, Action<double> progress, Action<Process> started)
    {
        Directory.CreateDirectory(folder); long need = seconds > 0 ? 0 : format.Estimate(c, hd), free = Free(folder);
        if (need > free) throw new IOException("Not enough space. This export needs about " + Format.Size(need) + " and the drive has " + Format.Size(free) + " free.");
        string work = System.IO.Path.Combine(TempRoot, "export"), final = OutputPath(c.Path, folder, s.Look, s.Split > 0, format.Container), part = final + ".part"; int w = c.W, h = c.H;
        double k = 1080.0 / Math.Min(c.W, c.H); if (hd && k < 1) { w = Clip.Even(c.W * k); h = Clip.Even(c.H * k); }
        string args = ExportArgs(c, View(lut, s, work, w, h, w != c.W, format.Pixels), format, part, seconds);
        var err = new StringBuilder(); double total = seconds > 0 ? Math.Min(seconds, c.Duration) : c.Duration; int code;
        try
        {
            using (var p = Start("ffmpeg", args, work, err))
            {
                started(p); string l; double us;
                while ((l = p.StandardOutput.ReadLine()) != null)
                    if (l.StartsWith("out_time_us=") && double.TryParse(l.Substring(12), NumberStyles.Float, CultureInfo.InvariantCulture, out us)) progress(Fx.Clamp(us / 1e6 / total));
                p.WaitForExit(); code = p.ExitCode; started(null);
            }
            if (code != 0) throw new InvalidOperationException(err.Length > 0 ? err.ToString().Trim() : "FFmpeg stopped (code " + code + ").");
            File.Move(part, final); return final;
        }
        finally { if (File.Exists(part)) File.Delete(part); }
    }

    public static void Cleanup() { try { if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
}

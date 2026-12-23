// Plays a clip with the look applied: FFmpeg decodes, this class keeps picture and sound together. No UI code.
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Minimal Windows audio output, 48 kHz stereo 16-bit.
class AudioOut : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Hdr { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
    [StructLayout(LayoutKind.Sequential, Pack = 2)] struct Fmt { public short tag, ch; public int rate, bytes; public short align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)] struct MmTime { public int type; public uint value; public uint pad; }
    [DllImport("winmm.dll")] static extern int waveOutOpen(out IntPtr h, int dev, ref Fmt f, IntPtr cb, IntPtr inst, int flags);
    [DllImport("winmm.dll")] static extern int waveOutPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutWrite(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutPause(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutRestart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutClose(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveOutGetPosition(IntPtr h, ref MmTime t, int size);
    [DllImport("winmm.dll")] public static extern int timeBeginPeriod(int ms);
    [DllImport("winmm.dll")] public static extern int timeEndPeriod(int ms);

    public const int Block = 1920 * 4, Count = 8; // 40 ms blocks
    static readonly int size = Marshal.SizeOf(typeof(Hdr)), flagsAt = (int)Marshal.OffsetOf(typeof(Hdr), "flags");
    IntPtr h; readonly IntPtr[] hdr = new IntPtr[Count]; int next; readonly object gate = new object();
    public bool Ok { get { return h != IntPtr.Zero; } }
    public AudioOut()
    {
        var f = new Fmt { tag = 1, ch = 2, rate = 48000, bytes = 192000, align = 4, bits = 16 };
        if (waveOutOpen(out h, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { h = IntPtr.Zero; return; }
        for (int i = 0; i < Count; i++) { hdr[i] = Marshal.AllocHGlobal(size); Marshal.StructureToPtr(new Hdr { data = Marshal.AllocHGlobal(Block), length = Block }, hdr[i], false); waveOutPrepareHeader(h, hdr[i], size); }
    }
    bool Busy(int i) { return (Marshal.ReadInt32(hdr[i], flagsAt) & 16) != 0; }
    public bool Idle { get { for (int i = 0; i < Count; i++) if (Busy(i)) return false; return true; } }
    // Returns false when all blocks are still queued.
    public bool Write(byte[] pcm, int n) { lock (gate) { if (h == IntPtr.Zero || Busy(next)) return false; var x = (Hdr)Marshal.PtrToStructure(hdr[next], typeof(Hdr)); Marshal.Copy(pcm, 0, x.data, n); for (int i = n; i < Block; i++) Marshal.WriteByte(x.data, i, 0); waveOutWrite(h, hdr[next], size); next = (next + 1) % Count; return true; } }
    public void Pause(bool on) { lock (gate) if (h != IntPtr.Zero) { if (on) waveOutPause(h); else waveOutRestart(h); } }
    public double Seconds { get { lock (gate) { if (h == IntPtr.Zero) return 0; var t = new MmTime { type = 4 }; waveOutGetPosition(h, ref t, Marshal.SizeOf(typeof(MmTime))); return t.type == 2 ? t.value / 48000.0 : t.value / 192000.0; } } }
    public void Dispose() { lock (gate) { if (h == IntPtr.Zero) return; waveOutReset(h); foreach (var p in hdr) { waveOutUnprepareHeader(h, p, size); Marshal.FreeHGlobal(((Hdr)Marshal.PtrToStructure(p, typeof(Hdr))).data); Marshal.FreeHGlobal(p); } waveOutClose(h); h = IntPtr.Zero; } }
}

public class Player
{
    readonly Clip clip; readonly double start, fps; readonly int w, h; readonly string proxy;
    readonly BlockingCollection<byte[]> ready = new BlockingCollection<byte[]>(6); readonly ConcurrentBag<byte[]> pool = new ConcurrentBag<byte[]>();
    readonly ManualResetEvent first = new ManualResetEvent(false); readonly Stopwatch wall = new Stopwatch(); readonly object gate = new object(); readonly Renderer renderer = new Renderer();
    Process video, audio; AudioOut sound; volatile bool stop, paused, soundDone; double soundEnd; byte[] current; int busy;
    public volatile Prepared Look; public volatile bool Muted;
    public Action<byte[], int, int, double> Present; public Action Ended;   // called on a background thread
    public double Position; public int Shown, Dropped; public double RenderMs, WorstDrift, FirstMs; readonly Stopwatch life = Stopwatch.StartNew();
    public bool Paused { get { return paused; } }

    public Player(Clip c, string proxyPath, double from, int width, int height, Prepared look, bool muted)
    { clip = c; proxy = proxyPath; start = Position = from; w = width; h = height; fps = c.PlayFps; Look = look; Muted = muted; }

    public void Start() { AudioOut.timeBeginPeriod(1); Run(Read); Run(Sound); Run(Show); }
    static void Run(ThreadStart t) { new Thread(t) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start(); }
    static int Fill(System.IO.Stream s, byte[] b) { int n = 0, r; while (n < b.Length && (r = s.Read(b, n, b.Length - n)) > 0) n += r; return n; }

    void Read()
    {
        try
        {
            lock (gate) { if (stop) return; video = FF.Start("ffmpeg", FF.VideoArgs(clip, proxy, start, w, h, "rgb24", false), null, new StringBuilder()); }
            var s = video.StandardOutput.BaseStream;
            while (!stop) { byte[] b; if (!pool.TryTake(out b)) b = new byte[w * h * 3]; if (Fill(s, b) < b.Length) break; while (!stop && !ready.TryAdd(b, 50)) { } first.Set(); }
        }
        catch (Exception e) { if (!(e is InvalidOperationException || e is System.IO.IOException || e is System.ComponentModel.Win32Exception)) throw; }
        finally { first.Set(); ready.CompleteAdding(); }
    }

    // The sound card is the clock. Without sound, or once it ends, a stopwatch takes over.
    void Sound()
    {
        var o = new AudioOut();
        try
        {
            if (o.Ok)
            {
                lock (gate) { if (stop) return; audio = FF.Start("ffmpeg", "-hide_banner -loglevel error -nostdin -ss " + FF.Num(start) + " -i \"" + clip.Path + "\" -map 0:a:0 -vn -ac 2 -ar 48000 -f s16le -", null, new StringBuilder()); }
                var s = audio.StandardOutput.BaseStream; var b = new byte[AudioOut.Block]; int n = Fill(s, b); first.WaitOne();
                if (paused) o.Pause(true); lock (gate) sound = o;
                while (!stop && n > 0) { if (Muted) Array.Clear(b, 0, n); while (!stop && !o.Write(b, n)) Thread.Sleep(5); n = Fill(s, b); }
                while (!stop && !o.Idle) Thread.Sleep(5);
                soundEnd = o.Seconds;
            }
            else first.WaitOne();
            lock (gate) { soundDone = true; if (!paused) wall.Start(); }
            while (!stop) Thread.Sleep(30);
        }
        catch (Exception e) { if (!(e is InvalidOperationException || e is System.IO.IOException || e is System.ComponentModel.Win32Exception)) throw; lock (gate) { soundDone = true; if (!paused) wall.Start(); } }
        finally { lock (gate) sound = null; o.Dispose(); }
    }
    double Clock() { if (soundDone) return start + soundEnd + wall.Elapsed.TotalSeconds; var s = sound; return s == null ? start : start + s.Seconds; }

    void Show()
    {
        var o = new byte[w * h * 4]; var sw = new Stopwatch(); int n = 0; byte[] b;
        while (!stop)
        {
            if (!ready.TryTake(out b, 50)) { if (ready.IsCompleted) break; continue; }
            double pts = start + n++ / fps;
            while (!stop && (paused || Clock() < pts) && n > 1) Thread.Sleep(1);
            if (stop) break;
            double late = Clock() - pts;
            if (n > 1 && ((late > 1.5 / fps && ready.Count > 0) || Thread.VolatileRead(ref busy) == 1)) { Dropped++; pool.Add(b); continue; }
            lock (gate) { if (current != null) pool.Add(current); current = b; Position = pts; }
            sw.Restart(); renderer.Render(new Frame { W = w, H = h, B8 = b }, Look, o, n); RenderMs += sw.Elapsed.TotalMilliseconds;
            if (n == 1) FirstMs = life.Elapsed.TotalMilliseconds; else WorstDrift = Math.Max(WorstDrift, Math.Abs(Clock() - pts));
            Shown++; Thread.VolatileWrite(ref busy, 1); if (!stop) Present(o, w, h, pts);
        }
        AudioOut.timeEndPeriod(1); if (!stop) Ended();
    }
    public void Presented() { Thread.VolatileWrite(ref busy, 0); }

    public void Pause(bool on) { lock (gate) { paused = on; if (sound != null) sound.Pause(on); if (soundDone) { if (on) wall.Stop(); else wall.Start(); } } }
    public Frame Copy() { lock (gate) return current == null ? null : new Frame { W = w, H = h, B8 = (byte[])current.Clone(), T = Position }; }
    public void Stop(bool wait) { lock (gate) { stop = true; first.Set(); } FF.Kill(video, wait); FF.Kill(audio, wait); }
}

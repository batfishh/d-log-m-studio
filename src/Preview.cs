// The preview half of the window: playback, timeline scrubbing, live looks and the comparison divider.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public partial class Studio
{
    readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
    readonly Renderer renderer = new Renderer(); WriteableBitmap screen; Frame frame; byte[] pixels; Player player;
    List<Frame> strip = new List<Frame>(); Process stillJob, prepareJob; int prepareId;
    bool loading, loadAgain, drawing, drawAgain, quiet, showOriginal, resume, muted, dragging; double split = .5;

    void InitPreview()
    {
        settle.Tick += (o, e) => { settle.Stop(); if (resume && Mouse.LeftButton == MouseButtonState.Pressed && time.IsMouseCaptureWithin) { settle.Start(); return; } if (resume) StartPlay(); else LoadFrame(); };
        time.ValueChanged += (o, e) => { ShowTime(); if (!quiet && Current != null) Scrub(); };
        play.Click += (o, e) => TogglePlay();
        Get<Button>("Back").Click += (o, e) => Jump(-5); Get<Button>("Forward").Click += (o, e) => Jump(5);
        mute.Click += (o, e) => { muted = !muted; if (player != null) player.Muted = muted; mute.Content = muted ? "\uE74F" : "\uE767"; mute.ToolTip = muted ? "Unmute (M)" : "Mute (M)"; };
        foreach (var b in new[] { Get<RadioButton>("VsOff"), vsLog, vsLut }) b.Checked += (o, e) => { exportSplit.IsEnabled = Comparing; if (!Comparing) exportSplit.IsChecked = false; preview.Cursor = Comparing ? Cursors.SizeWE : null; Draw(); };
        preview.MouseLeftButtonDown += (o, e) => { if (!Comparing) { if (Current != null) TogglePlay(); } else if (preview.CaptureMouse()) { dragging = true; MoveSplit(e.GetPosition(preview).X); } };
        preview.MouseMove += (o, e) => { if (dragging) MoveSplit(e.GetPosition(preview).X); };
        preview.MouseLeftButtonUp += (o, e) => preview.ReleaseMouseCapture(); preview.LostMouseCapture += (o, e) => dragging = false;
        Action<bool> peek = on => { if (showOriginal != on) { showOriginal = on; Draw(); } };
        original.PreviewMouseLeftButtonDown += (o, e) => peek(true); original.PreviewMouseLeftButtonUp += (o, e) => peek(false); original.MouseLeave += (o, e) => peek(false); original.LostKeyboardFocus += (o, e) => peek(false);
        original.PreviewKeyDown += (o, e) => { if (e.Key == Key.Enter) peek(true); }; original.PreviewKeyUp += (o, e) => { if (e.Key == Key.Enter) peek(false); };
        Win.PreviewKeyDown += Keys;
    }

    void Keys(object o, KeyEventArgs e)
    {
        if (Current == null || Keyboard.Modifiers != ModifierKeys.None) return; var at = Keyboard.FocusedElement;
        bool choice = at is CheckBox || at is RadioButton, arrows = (at is Slider && at != time) || at is ListBoxItem || at is RadioButton;
        if (e.Key == Key.Space && !choice) { if (!e.IsRepeat) TogglePlay(); }
        else if (e.Key == Key.Left && !arrows) Jump(-5); else if (e.Key == Key.Right && !arrows) Jump(5);
        else if (e.Key == Key.OemComma) Step(-1); else if (e.Key == Key.OemPeriod) Step(1);
        else if (e.Key == Key.M) mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); else return;
        e.Handled = true;
    }

    // ---- playback ----
    bool Playing { get { return player != null && !player.Paused; } }
    void ShowPlaying() { bool on = Playing || resume; play.Content = on ? "\uE769" : "\uE768"; play.ToolTip = on ? "Pause (Space)" : "Play (Space)"; System.Windows.Automation.AutomationProperties.SetName(play, on ? "Pause" : "Play"); }
    void StopPlayer(bool wait) { if (player != null) { player.Stop(wait); player = null; } }

    void TogglePlay()
    {
        if (Current == null) return;
        if (resume) { resume = false; ShowPlaying(); LoadFrame(); return; }
        if (player == null) { StartPlay(); return; }
        if (player.Paused) { FF.Kill(stillJob, false); loadAgain = false; player.Pause(false); ShowPlaying(); return; }
        player.Pause(true); var f = player.Copy(); if (f != null) frame = f; Current.Time = player.Position; ShowPlaying(); LoadFrame();
    }

    async void StartPlay()
    {
        var it = Current; resume = false; if (it == null) return; StopPlayer(false); FF.Kill(stillJob, false);
        double from = it.Time >= it.Clip.Duration - .3 ? 0 : it.Time; resume = true; ShowPlaying(); var s = WithSplit(Snapshot()); var look = await Task.Run(() => Prepared.Make(lut, s, 33));
        if (it != Current || !resume) return; resume = false;
        int w, h; PaneSize(it.Clip, out w, out h); var p = new Player(it.Clip, it.Proxy, from, w, h, look, muted); player = p;
        p.Present = (px, pw, ph, t) => Win.Dispatcher.BeginInvoke(DispatcherPriority.Render, (Action)(() =>
        {
            if (player == p && (!p.Paused || frame == null)) { Put(px, pw, ph); it.Time = t; SetTime(t); }
            p.Presented();
        }));
        p.Ended = () => Win.Dispatcher.BeginInvoke((Action)(() => { if (player != p) return; it.Time = it.Clip.Duration; SetTime(it.Time); var f = p.Copy(); if (f != null) frame = f; StopPlayer(false); ShowPlaying(); if (p.Shown == 0) LoadFrame(); }));
        p.Start(); ShowPlaying();
    }

    // ---- timeline ----
    void SetTime(double t) { quiet = true; time.Value = t; quiet = false; }
    void Jump(double by) { if (Current != null) time.Value = Math.Max(0, Math.Min(time.Maximum, time.Value + by)); }
    void Step(int by) { resume = false; if (Playing) TogglePlay(); time.Value = Math.Max(0, Math.Min(time.Maximum, time.Value + by / Current.Clip.PlayFps)); }

    // Shows the nearest frame from memory at once; the exact frame follows when the timeline stops moving.
    void Scrub()
    {
        if (Playing) resume = true; StopPlayer(false); Current.Time = time.Value; ShowPlaying(); FF.Kill(stillJob, false);
        Frame best = null; foreach (var f in strip) if (best == null || Math.Abs(f.T - time.Value) < Math.Abs(best.T - time.Value)) best = f;
        if (best != null && Math.Abs(best.T - time.Value) < 3) { frame = best; Draw(); }
        settle.Stop(); settle.Start();
    }

    void PaneSize(Clip c, out int w, out int h)
    {
        var box = Get<Border>("PreviewBox"); var src = PresentationSource.FromVisual(Win); double dpi = src == null ? 1 : src.CompositionTarget.TransformToDevice.M11;
        c.Fit(Math.Max(320, box.ActualWidth * dpi), Math.Max(180, box.ActualHeight * dpi), out w, out h);
    }

    // Quick frame from the preview copy first, then a sharp 1080p one from the original clip.
    async void LoadFrame()
    {
        if (loading) { loadAgain = true; FF.Kill(stillJob, false); return; } loading = true;
        do
        {
            loadAgain = false; var it = Current; if (it == null) break; double t = it.Time; int w, h, fw, fh; PaneSize(it.Clip, out w, out h); it.Clip.Fit(9999, 9999, out fw, out fh);
            try
            {
                for (int pass = it.Proxy == null ? 1 : 0; pass < 2 && !loadAgain; pass++)
                {
                    bool quick = pass == 0; string px = quick ? it.Proxy : null; int rw = quick ? w : fw, rh = quick ? h : fh;
                    var f = await Task.Run(() => FF.Still(it.Clip, px, t, rw, rh, p => { stillJob = p; if (p != null && loadAgain) FF.Kill(p, false); }));
                    if (Current != it) { loadAgain = Current != null; break; }
                    if (f == null || loadAgain || Playing || it.Time != t) break;
                    frame = f; hint.Visibility = Visibility.Collapsed; Draw(); if (!quick) Thumbs();
                }
            }
            catch (Exception e) { if (Current == it) { frame = null; preview.Source = null; screen = null; hint.Text = e.Message; hint.Visibility = Visibility.Visible; } }
        } while (loadAgain);
        loading = false;
        if (Current != null && Current.Clip.Gpu != null) Prepare(Current);
    }

    // Background work for the selected clip: frames for scrubbing and the 1080p preview copy.
    async void Prepare(Item it)
    {
        if (it.Preparing || strip.Count > 0 && it.Proxy != null) return; it.Preparing = true; int id = ++prepareId;
        Action<Process> job = p => { prepareJob = p; if (p != null && id != prepareId) FF.Kill(p, false); };
        try
        {
            if (it.Proxy == null)
            {
                prep.Text = "Preparing smooth preview";
                if (it.Clip.Duration > 60) { var a = await Task.Run(() => ReadStrip(it.Clip, null, job)); if (id != prepareId) return; strip = a; }
                string path = Path.Combine(FF.TempRoot, "preview_" + id + ".mp4"); var made = await Task.Run(() => FF.MakeProxy(it.Clip, path, job));
                if (made != null) it.Proxy = made; else if (File.Exists(path)) try { File.Delete(path); } catch (IOException) { }
                if (id != prepareId) return;
            }
            var b = await Task.Run(() => ReadStrip(it.Clip, it.Proxy, job)); if (id == prepareId && b.Count > 0) strip = b;
        }
        catch (Exception e) { if (id == prepareId) status.Text = "Preview copy failed, playing the original instead. " + e.Message; }
        finally { it.Preparing = false; if (id == prepareId) prep.Text = ""; else if (Current == it && !loading) Prepare(it); }
    }
    static List<Frame> ReadStrip(Clip c, string proxy, Action<Process> job) { var l = new List<Frame>(); FF.Strip(c, proxy, l.Add, job); return l; }

    void SelectClip()
    {
        resume = false; StopPlayer(false); FF.Kill(stillJob, false); prepareId++; FF.Kill(prepareJob, false); strip = new List<Frame>(); prep.Text = ""; frame = null; Buttons(); ShowPlaying();
        var it = Current; if (it == null) { preview.Source = null; screen = null; hint.Text = "Drop D-Log M videos here"; hint.Visibility = Visibility.Visible; SetTime(0); ShowTime(); return; }
        quiet = true; time.Maximum = it.Clip.Duration; time.Value = it.Time; quiet = false; ShowTime(); ShowEstimate(); LoadFrame();
    }

    // ---- drawing ----
    bool Comparing { get { return vsLog.IsChecked == true || vsLut.IsChecked == true; } }
    void MoveSplit(double x) { if (preview.ActualWidth > 0) { split = Math.Max(.02, Math.Min(.98, x / preview.ActualWidth)); Draw(); } }
    Settings WithSplit(Settings s) { if (Comparing) { s.Split = split; s.SplitLut = vsLut.IsChecked == true; } return s; }

    void Put(byte[] px, int w, int h)
    {
        if (screen == null || screen.PixelWidth != w || screen.PixelHeight != h || preview.Source != screen) { screen = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null); preview.Source = screen; }
        screen.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0); hint.Visibility = Visibility.Collapsed;
    }

    // Applies the current look. While playing, the player just picks up the new settings.
    async void Draw()
    {
        if (drawing) { drawAgain = true; return; } drawing = true;
        do
        {
            drawAgain = false; if (frame == null && player == null) break; var s = showOriginal ? new Settings { UseLut = false } : WithSplit(Snapshot());
            var p = await Task.Run(() => Prepared.Make(lut, s, 33)); if (player != null) player.Look = p;
            var f = frame; if (Playing || f == null) continue;
            if (pixels == null || pixels.Length < f.W * f.H * 4) pixels = new byte[f.W * f.H * 4]; var o = pixels;
            await Task.Run(() => renderer.Render(f, p, o, 0)); if (!Playing && frame != null) Put(o, f.W, f.H);
        } while (drawAgain);
        drawing = false;
    }

    async void Thumbs()
    {
        var f = frame; if (f == null) return; bool on = LutOn; int tw = 140, th = Math.Max(1, 140 * f.H / f.W);
        var all = await Task.Run(() =>
        {
            var small = new Frame { W = tw, H = th, B8 = new byte[tw * th * 3] };
            for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) for (int c = 0; c < 3; c++) { int i = (y * f.H / th * f.W + x * f.W / tw) * 3 + c; small.B8[(y * tw + x) * 3 + c] = f.B8 != null ? f.B8[i] : (byte)(f.B16[i] >> 8); }
            var r = new List<byte[]>(); var quickRenderer = new Renderer();
            foreach (var l in Look.All) { var s = new Settings { Look = l, UseLut = on, Glow = l.Glow, Vignette = l.Vignette }; var o = new byte[tw * th * 4]; quickRenderer.Render(small, Prepared.Make(lut, s, 33), o, 0); r.Add(o); } return r;
        });
        if (Current != null && Current.Poster.ImageSource == null && frame == f) Current.Poster.ImageSource = BitmapSource.Create(tw, th, 96, 96, PixelFormats.Bgr32, null, all[0], tw * 4);
        for (int i = 0; i < all.Count; i++) thumbs[i].ImageSource = BitmapSource.Create(tw, th, 96, 96, PixelFormats.Bgr32, null, all[i], tw * 4);
    }
}

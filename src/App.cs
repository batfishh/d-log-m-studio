// The window, plus a small command line used for testing and batch work.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("D-Log M Studio")]
[assembly: AssemblyVersion("1.0.0.0")]

public class Program
{
    [STAThread]
    public static int Main(string[] a)
    {
        if (a.Length > 0 && a[0].StartsWith("--")) return Cli(a);
        try { return new Application().Run(new Studio(a).Win); } finally { FF.Cleanup(); }
    }

    // Uses the LUT chosen in the app, or lut=<path> anywhere on the line.
    // --export <look> <output folder> <clip> [seconds] [hevc|prores] [hd] [vslog|vslut]
    // --frame  <look> <time> <clip> <output.png> [nograin]
    static int Cli(string[] a)
    {
        try
        {
            string name, file = Array.Find(a, x => x.StartsWith("lut=")); var lut = file != null ? Cube.Load(file.Substring(4)) : LutStore.Saved(out name);
            if (lut == null) throw new InvalidOperationException("No LUT chosen. Open the app once and choose one, or add lut=<path>.");
            var s = Settings.For(Look.Find(a[1])); var c = FF.Probe(Path.GetFullPath(a[3]));
            if (Array.IndexOf(a, "nograin") > 0) s.Grain = 0;
            if (Array.IndexOf(a, "bars") > 0) s.Bars = true;
            if (Array.IndexOf(a, "vslog") > 0 || Array.IndexOf(a, "vslut") > 0) { s.Split = .5; s.SplitLut = Array.IndexOf(a, "vslut") > 0; }
            if (a[0] == "--export")
            {
                double sec = 0; if (a.Length > 4) double.TryParse(a[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out sec);
                FF.Export(lut, c, s, Format.Find(Array.IndexOf(a, "hevc") > 0 ? "hevc" : Array.IndexOf(a, "prores") > 0 ? "prores" : ""), Array.IndexOf(a, "hd") > 0, Path.GetFullPath(a[2]), sec, x => { }, x => { });
            }
            else if (a[0] == "--frame")
            {
                int w, h; c.Fit(1280, 1280, out w, out h); var f = FF.Still(c, null, double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture), w, h, x => { }); var px = new byte[w * h * 4]; new Renderer().Render(f, Prepared.Make(lut, s, 33), px, 0);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4)));
                using (var o = File.Create(a[4])) enc.Save(o);
            }
            else return 2;
            return 0;
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "DLogMStudio-error.txt"), e.ToString()); return 1; }
        finally { FF.Cleanup(); }
    }
}

public partial class Studio
{
    class Item { public string Proxy; public bool Preparing; public Clip Clip; public double Time; public TextBlock Note; public ListBoxItem Row; public string Info; public ImageBrush Poster; }
    class Knob { public Slider S; public TextBlock V; }

    public Window Win; Cube lut; // the conversion LUT, null until one is chosen
    readonly ListBox clips, looks; readonly Image preview; readonly Slider time; readonly TextBlock hint, prep, timeText, status, folderText; readonly ProgressBar bar;
    readonly Button exportOne, exportAll, cancel, openFolder, play, mute, original, remove; readonly CheckBox bars, useLut, exportSplit; readonly RadioButton hevc, proRes, hd, vsLog, vsLut;
    readonly Dictionary<string, Knob> knobs = new Dictionary<string, Knob>(); readonly List<ImageBrush> thumbs = new List<ImageBrush>();
    bool exporting, cancelled; string folder, lastFile; Process running;

    T Get<T>(string n) where T : class { return (T)Win.FindName(n); }

    public Studio(string[] files)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("window.xaml")) Win = (Window)XamlReader.Load(s);
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) Win.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Win.SourceInitialized += (o, e) => DarkTitleBar();
        clips = Get<ListBox>("Clips"); looks = Get<ListBox>("Looks"); preview = Get<Image>("Preview"); time = Get<Slider>("Time"); hint = Get<TextBlock>("Hint"); timeText = Get<TextBlock>("TimeText");
        status = Get<TextBlock>("Status"); folderText = Get<TextBlock>("FolderText"); bar = Get<ProgressBar>("Bar"); exportOne = Get<Button>("ExportOne"); exportAll = Get<Button>("ExportAll"); cancel = Get<Button>("Cancel");
        openFolder = Get<Button>("OpenFolder"); play = Get<Button>("Play"); mute = Get<Button>("Mute"); prep = Get<TextBlock>("Prep"); original = Get<Button>("Original"); remove = Get<Button>("Remove"); bars = Get<CheckBox>("Bars"); useLut = Get<CheckBox>("UseLut"); hevc = Get<RadioButton>("Hevc"); proRes = Get<RadioButton>("ProRes"); hd = Get<RadioButton>("Hd");
        exportSplit = Get<CheckBox>("ExportSplit"); vsLog = Get<RadioButton>("VsLog"); vsLut = Get<RadioButton>("VsLut");

        foreach (var l in Look.All)
        {
            var brush = new ImageBrush { Stretch = Stretch.UniformToFill }; thumbs.Add(brush); var p = new StackPanel();
            p.Children.Add(Picture(brush, double.NaN, 76)); p.Children.Add(new TextBlock { Text = l.Name, Margin = new Thickness(3, 6, 0, 1) });
            var row = new ListBoxItem { Content = p, Tag = l }; System.Windows.Automation.AutomationProperties.SetName(row, l.Name); looks.Items.Add(row);
        }
        foreach (var k in new[] { "Look strength", "Exposure", "Warmth", "Contrast", "Saturation", "Glow", "Film grain", "Vignette" }) AddKnob(k, k == "Exposure" || k == "Warmth" || k == "Contrast" || k == "Saturation" ? -100 : 0);
        looks.SelectionChanged += (o, e) => ApplyLook(); looks.SelectedIndex = 1; InitPreview();

        clips.SelectionChanged += (o, e) => SelectClip();
        bars.Click += (o, e) => Draw(); useLut.Click += (o, e) => { Thumbs(); Draw(); };
        Get<Button>("Reset").Click += (o, e) => ApplyLook();
        RoutedEventHandler add = (o, e) => { var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = "Videos|*.mp4;*.mov;*.mkv|All files|*.*" }; if (d.ShowDialog(Win) == true) AddFiles(d.FileNames); };
        Get<Button>("Add").Click += add; Get<Button>("AddBig").Click += add;
        remove.Click += (o, e) => { int i = clips.SelectedIndex; if (i < 0) return; clips.Items.RemoveAt(i); if (clips.Items.Count > 0) clips.SelectedIndex = Math.Min(i, clips.Items.Count - 1); };
        Win.DragOver += (o, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !exporting ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        Win.Drop += (o, e) => { var f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && !exporting) AddFiles(f); };
        Get<Button>("PickLut").Click += (o, e) => PickLut(); Get<Button>("PickLutBig").Click += (o, e) => PickLut(); Get<Button>("GetLut").Click += (o, e) => Process.Start(LutStore.DownloadPage);
        foreach (var b in new[] { Get<RadioButton>("H264"), hevc, proRes, Get<RadioButton>("Full"), hd }) b.Checked += (o, e) => ShowEstimate();
        Get<Button>("Folder").Click += (o, e) => { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Save exported videos to" }) if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) { folder = d.SelectedPath; folderText.Text = folder; } };
        exportOne.Click += (o, e) => { if (Current != null) Export(new List<Item> { Current }); };
        exportAll.Click += (o, e) => { var l = new List<Item>(); foreach (ListBoxItem r in clips.Items) l.Add((Item)r.Tag); Export(l); };
        cancel.Click += (o, e) => StopExport();
        openFolder.Click += (o, e) => { if (lastFile != null) Process.Start("explorer.exe", "/select,\"" + lastFile + "\""); };
        Win.Closing += (o, e) =>
        {
            if (exporting) { if (MessageBox.Show(Win, "An export is still running. Stop it and close?", "D-Log M Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { e.Cancel = true; return; } StopExport(); }
            settle.Stop(); prepareId++; StopPlayer(true); FF.Kill(stillJob, true); FF.Kill(prepareJob, true);
        };
        string lutName; lut = LutStore.Saved(out lutName); ShowLut(lutName);
        Buttons(); Win.Loaded += (o, e) => SetUp(files); Get<Button>("Licenses").Click += (o, e) => ShowLicenses();
    }

    // Finds FFmpeg, unpacking it on the first launch of the single-file version. The window stays disabled until that is done.
    async void SetUp(string[] files)
    {
        var root = (UIElement)Win.Content; var add = Get<Button>("AddBig"); string text = hint.Text;
        root.IsEnabled = Win.AllowDrop = false; add.Visibility = Visibility.Collapsed;
        try
        {
            if (!await Task.Run(() => Bundle.Ready())) hint.Text = "Setting up for first use. This takes a few seconds and only happens once.";
            await Task.Run(() => FF.Tool("ffmpeg"));
        }
        catch (IOException x) { hint.Text = x.Message; return; } // FileNotFoundException is an IOException too
        hint.Text = text; add.Visibility = Visibility.Visible; root.IsEnabled = Win.AllowDrop = true; AddFiles(files);
    }

    void ShowLicenses()
    {
        var box = new TextBox { Text = Bundle.Licenses(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0), Padding = new Thickness(16), FontFamily = new FontFamily("Consolas"), FontSize = 13 };
        var win = new Window { Title = "Licenses", Owner = Win, Icon = Win.Icon, Width = 760, Height = 600, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = box };
        System.Windows.Automation.AutomationProperties.SetName(win, "Licenses"); win.ShowDialog();
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    // 20 = dark title bar, 35 = title bar colour (Windows 11 only; older versions ignore it).
    void DarkTitleBar() { var h = new System.Windows.Interop.WindowInteropHelper(Win).Handle; int on = 1, grey = 0x1F1F1F; DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref grey, 4); }

    // A picture with rounded corners. The dark layer shows until the image arrives.
    static Grid Picture(ImageBrush brush, double w, double h)
    {
        var g = new Grid { Width = w, Height = h }; g.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromRgb(16, 16, 16)) });
        g.Children.Add(new Border { CornerRadius = new CornerRadius(6), Background = brush }); return g;
    }

    // ---- conversion LUT ----
    bool LutOn { get { return lut != null && useLut.IsChecked == true; } }
    void ShowLut(string name)
    {
        Get<TextBlock>("LutName").Text = lut == null ? "None chosen" : name; Get<TextBlock>("LutName").ToolTip = name; useLut.IsEnabled = lut != null;
        Get<Button>("PickLut").Content = lut == null ? "Choose" : "Change"; Get<Border>("LutNeeded").Visibility = lut == null ? Visibility.Visible : Visibility.Collapsed;
    }
    bool PickLut()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose your D-Log M to Rec.709 LUT", Filter = "LUT files|*.cube" };
        return d.ShowDialog(Win) == true && UseLutFile(d.FileName);
    }
    bool UseLutFile(string path)
    {
        try { lut = LutStore.Import(path); }
        catch (Exception e) { if (!(e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)) throw; MessageBox.Show(Win, e.Message, "Could not use this LUT", MessageBoxButton.OK, MessageBoxImage.Warning); return false; }
        useLut.IsChecked = true; ShowLut(Path.GetFileNameWithoutExtension(path)); status.Text = "LUT ready"; Draw(); Thumbs(); foreach (ListBoxItem r in clips.Items) LoadPoster((Item)r.Tag); return true;
    }

    Format Chosen { get { return proRes.IsChecked == true ? Format.ProRes : hevc.IsChecked == true ? Format.Hevc : Format.H264; } }
    void ShowEstimate() { if (exporting) return; long n = Current == null ? 0 : Chosen.Estimate(Current.Clip, hd.IsChecked == true); status.Text = n > 0 ? "This clip needs up to about " + Format.Size(n) : "Ready"; }

    Item Current { get { var r = clips.SelectedItem as ListBoxItem; return r == null ? null : (Item)r.Tag; } }
    static string Clock(double s) { return (int)s / 60 + ":" + ((int)s % 60).ToString("00"); }

    void AddKnob(string name, double min)
    {
        var d = new DockPanel(); var v = new TextBlock { Foreground = new SolidColorBrush(Color.FromRgb(166, 166, 166)) }; DockPanel.SetDock(v, Dock.Right); d.Children.Add(v); d.Children.Add(new TextBlock { Text = name });
        var s = new Slider { Minimum = min, Maximum = name == "Look strength" ? 150 : 100, SmallChange = 1, LargeChange = 10, Margin = new Thickness(0, 0, 0, 6) }; if (min < 0) { s.Style = (Style)Win.FindResource("TwoWay"); s.ToolTip = "Double-click to reset"; } System.Windows.Automation.AutomationProperties.SetName(s, name);
        var p = Get<StackPanel>(name == "Glow" || name == "Film grain" || name == "Vignette" ? "EffectKnobs" : "ColourKnobs"); p.Children.Add(d); p.Children.Add(s); knobs[name] = new Knob { S = s, V = v }; v.Text = "0";
        s.ValueChanged += (o, e) => { v.Text = (min < 0 && Math.Round(s.Value) > 0 ? "+" : "") + Math.Round(s.Value); if (!quiet) Draw(); };
        s.MouseDoubleClick += (o, e) => { if (min < 0) s.Value = 0; };
    }
    double K(string n) { return Math.Round(knobs[n].S.Value) / 100; }

    void ApplyLook()
    {
        var r = looks.SelectedItem as ListBoxItem; if (r == null) return; var l = (Look)r.Tag; quiet = true;
        foreach (var k in knobs) k.Value.S.Value = k.Key == "Look strength" ? 100 : k.Key == "Glow" ? l.Glow * 100 : k.Key == "Film grain" ? l.Grain * 100 : k.Key == "Vignette" ? l.Vignette * 100 : 0;
        quiet = false; Draw();
    }

    Settings Snapshot()
    {
        return new Settings { Look = (Look)((ListBoxItem)looks.SelectedItem).Tag, Strength = K("Look strength"), Exposure = K("Exposure"), Warmth = K("Warmth"), Contrast = K("Contrast"), Saturation = K("Saturation"), Glow = K("Glow"), Grain = K("Film grain"), Vignette = K("Vignette"), Bars = bars.IsChecked == true, UseLut = LutOn };
    }

    async void AddFiles(string[] files)
    {
        foreach (var f in files)
        {
            if (f.EndsWith(".cube", StringComparison.OrdinalIgnoreCase)) { UseLutFile(f); continue; }
            bool dup = false; foreach (ListBoxItem r in clips.Items) if (string.Equals(((Item)r.Tag).Clip.Path, f, StringComparison.OrdinalIgnoreCase)) dup = true;
            if (dup || Directory.Exists(f)) continue;
            try
            {
                string path = Path.GetFullPath(f); var c = await Task.Run(() => FF.Probe(path)); var it = new Item { Clip = c, Time = 0 };
                string title, day; Label(path, out title, out day);
                it.Info = day + Clock(c.Duration) + "  " + (Math.Min(c.W, c.H) == 2160 ? "4K" : Math.Min(c.W, c.H) + "p") + "  " + Math.Round(c.Fps) + " fps" + (c.TenBit ? "" : "  8-bit");
                it.Note = new TextBlock { Text = it.Info, Foreground = new SolidColorBrush(Color.FromRgb(166, 166, 166)), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
                it.Poster = new ImageBrush { Stretch = Stretch.UniformToFill }; var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) }; p.Children.Add(new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis }); p.Children.Add(it.Note);
                var line = new DockPanel(); line.Children.Add(Picture(it.Poster, 72, 42)); line.Children.Add(p); it.Row = new ListBoxItem { Content = line, Tag = it, ToolTip = path }; System.Windows.Automation.AutomationProperties.SetName(it.Row, Path.GetFileName(path)); clips.Items.Add(it.Row);
                if (clips.SelectedIndex < 0) clips.SelectedIndex = 0; Buttons(); LoadPoster(it);
            }
            catch (Exception e) { status.Text = "Could not open " + Path.GetFileName(f) + ": " + e.Message; }
        }
    }

    // DJI_20260921114005_0027_D becomes "DJI 0027" and "21 Sep", so the list shows the part that differs.
    static void Label(string path, out string title, out string day)
    {
        title = Path.GetFileNameWithoutExtension(path); day = ""; DateTime t; var p = title.Split('_');
        if (p.Length < 3 || p[0] != "DJI" || !DateTime.TryParseExact(p[1], "yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out t)) return;
        title = "DJI " + p[2]; day = t.ToString("d MMM") + "  ";
    }

    // DJI clips carry a small cover picture, so the list can show it without decoding any 4K video.
    async void LoadPoster(Item it)
    {
        var px = await Task.Run(() => { var f = FF.Cover(it.Clip, 144, 84); if (f == null) return null; var o = new byte[f.W * f.H * 4]; new Renderer().Render(f, Prepared.Make(lut, new Settings { UseLut = lut != null }, 33), o, 0); return o; });
        if (px != null) it.Poster.ImageSource = BitmapSource.Create(144, 84, 96, 96, PixelFormats.Bgr32, null, px, 144 * 4);
    }

    void Buttons()
    {
        bool any = clips.Items.Count > 0; exportOne.IsEnabled = exportAll.IsEnabled = any && !exporting; play.IsEnabled = original.IsEnabled = time.IsEnabled = Get<Button>("Back").IsEnabled = Get<Button>("Forward").IsEnabled = any; remove.IsEnabled = any && !exporting;
        cancel.Visibility = exporting ? Visibility.Visible : Visibility.Collapsed; Get<Button>("Add").IsEnabled = !exporting; exportAll.Content = clips.Items.Count > 1 ? "Export all " + clips.Items.Count : "Export all";
    }
    void ShowTime() { timeText.Text = Current == null ? "0:00" : Clock(time.Value) + " / " + Clock(Current.Clip.Duration); }

    void StopExport() { cancelled = true; status.Text = "Cancelling"; FF.Kill(running, false); }

    async void Export(List<Item> items)
    {
        if (lut == null && MessageBox.Show(Win, "No conversion LUT is chosen, so the video would stay flat and gray.\n\nChoose a LUT now?", "D-Log M Studio", MessageBoxButton.OKCancel, MessageBoxImage.Information) == MessageBoxResult.OK) PickLut();
        if (lut == null) return;
        var s = exportSplit.IsChecked == true ? WithSplit(Snapshot()) : Snapshot(); var format = Chosen; bool small = hd.IsChecked == true; string target = folder; int done = 0, failed = 0; string problem = null;
        exporting = true; cancelled = false; lastFile = null; openFolder.Visibility = Visibility.Collapsed; bar.Visibility = Visibility.Visible; bar.Value = 0; Buttons();
        for (int i = 0; i < items.Count && !cancelled; i++)
        {
            var it = items[i]; string name = Path.GetFileName(it.Clip.Path), count = items.Count > 1 ? " (" + (i + 1) + " of " + items.Count + ")" : ""; var sw = Stopwatch.StartNew(); it.Note.Text = "Exporting"; status.Text = "Exporting " + name + count;
            int index = i;
            Action<double> progress = p => Win.Dispatcher.BeginInvoke((Action)(() =>
            {
                if (cancelled || !exporting) return; bar.Value = (index + p) / items.Count; string left = p > .03 ? ", " + Clock(sw.Elapsed.TotalSeconds * (1 - p) / p) + " left" : "";
                status.Text = "Exporting " + name + count + ": " + Math.Round(p * 100) + "%" + left;
            }));
            try
            {
                string dir = target ?? Path.Combine(Path.GetDirectoryName(it.Clip.Path), "Graded");
                lastFile = await Task.Run(() => FF.Export(lut, it.Clip, s, format, small, dir, 0, progress, p => { running = p; if (cancelled) FF.Kill(p, false); }));
                it.Note.Text = "Done: " + s.Look.Name; done++;
            }
            catch (Exception e) { it.Note.Text = cancelled ? it.Info : "Failed"; if (!cancelled) { failed++; problem = name + ": " + e.Message; } }
        }
        exporting = false; bar.Visibility = Visibility.Collapsed; openFolder.Visibility = lastFile != null ? Visibility.Visible : Visibility.Collapsed; Buttons();
        status.Text = cancelled ? "Cancelled. " + done + " finished." : failed > 0 ? failed + " failed. " + problem : done == 1 ? "Saved " + Path.GetFileName(lastFile) : "Saved " + done + " videos"; status.ToolTip = problem;
    }
}

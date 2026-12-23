// The single-file version carries FFmpeg inside the .exe as a zip. Windows can only run programs from disk,
// so it is unpacked once to the user's AppData folder. Normal builds have no zip inside, and use an installed FFmpeg.
using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;

public static class Bundle
{
    static Stream Res(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }
    static string Text(string name) { using (var r = new StreamReader(Res(name))) return r.ReadToEnd().Trim(); }
    public static readonly bool Exists = Array.IndexOf(Assembly.GetExecutingAssembly().GetManifestResourceNames(), "ffmpeg.zip") >= 0;

    static string Home { get { return Environment.GetEnvironmentVariable("DLOGM_SETTINGS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "D-Log M Studio"); } }
    // The id changes with the FFmpeg version, so an updated app never runs an old copy.
    public static string Dir { get { return Path.Combine(Home, "ffmpeg-" + Text("ffmpeg.id")); } }

    static ZipArchive Open() { return new ZipArchive(Res("ffmpeg.zip"), ZipArchiveMode.Read); }

    // False on first launch, and also if a file was removed or cut short later (for example by antivirus).
    public static bool Ready()
    {
        if (!Exists) return true;
        using (var z = Open()) foreach (var e in z.Entries) { var f = new FileInfo(Path.Combine(Dir, e.Name)); if (!f.Exists || f.Length != e.Length) return false; }
        return true;
    }

    // Unpacks beside the final folder and renames at the end, so an interrupted first launch never leaves half a copy in use.
    public static void Unpack()
    {
        // Leftovers from an interrupted first launch. The hour's wait avoids deleting another window's work in progress.
        if (Directory.Exists(Home)) foreach (var old in Directory.GetDirectories(Home, "ffmpeg-*.tmp")) if (Directory.GetLastWriteTime(old) < DateTime.Now.AddHours(-1)) Remove(old);
        if (Ready()) return;
        string dir = Dir, temp = dir + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
        try
        {
            if (Directory.Exists(Home)) foreach (var old in Directory.GetDirectories(Home, "ffmpeg-*")) if (!old.EndsWith(".tmp")) Remove(old); // other versions
            Directory.CreateDirectory(temp);
            using (var z = Open()) foreach (var e in z.Entries) using (var i = e.Open()) using (var o = File.Create(Path.Combine(temp, e.Name))) i.CopyTo(o, 1 << 20);
            try { Directory.Move(temp, dir); } catch (IOException) { if (!Ready()) throw; } // a second window got there first
        }
        catch (Exception x)
        {
            if (!(x is IOException || x is UnauthorizedAccessException)) throw;
            throw new IOException("The app could not finish setting up. Check that you have about 500 MB free and that your antivirus is not blocking the app, then open it again.\n\n" + x.Message, x);
        }
        finally { Remove(temp); }
    }
    static void Remove(string d) { try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    public static string Licenses()
    {
        string t = "D-LOG M STUDIO\r\n\r\n" + Text("license.txt") + "\r\n\r\n\r\nFFMPEG\r\n\r\nThis app uses FFmpeg, a separate program under the GNU General Public License version 3.\r\n";
        if (!Exists) return t + "This copy of the app uses the FFmpeg installed on your PC. See https://ffmpeg.org\r\n";
        t += "An unmodified copy from https://www.gyan.dev/ffmpeg/builds/ is included. Its version, source link and license follow.\r\n\r\n";
        using (var z = Open()) foreach (var n in new[] { "README.txt", "LICENSE" }) using (var r = new StreamReader(z.GetEntry(n).Open())) t += r.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n\r\n";
        return t;
    }
}

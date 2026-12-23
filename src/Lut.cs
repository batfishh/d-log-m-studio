// Remembers the conversion LUT the user picked. The app ships without one because DJI's file is not ours to share.
using System;
using System.IO;

public static class LutStore
{
    // DLOGM_SETTINGS lets tests use their own folder instead of the real one.
    static readonly string dir = Environment.GetEnvironmentVariable("DLOGM_SETTINGS") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "D-Log M Studio");
    static string File1 { get { return Path.Combine(dir, "conversion.cube"); } }
    static string Name1 { get { return Path.Combine(dir, "conversion-name.txt"); } }
    public const string DownloadPage = "https://www.dji.com/osmo-action-5-pro/downloads";

    // Checks the file, then keeps a private copy so it still works if the download is moved or deleted.
    public static Cube Import(string path)
    {
        var c = Cube.Load(path); Directory.CreateDirectory(dir);
        if (!string.Equals(Path.GetFullPath(path), File1, StringComparison.OrdinalIgnoreCase)) File.Copy(path, File1, true);
        File.SetAttributes(File1, FileAttributes.Normal); File.WriteAllText(Name1, Path.GetFileNameWithoutExtension(path)); return c;
    }
    // Null when none was chosen yet, or the saved copy is damaged.
    public static Cube Saved(out string name)
    {
        name = null;
        try { if (!File.Exists(File1)) return null; var c = Cube.Load(File1); name = File.Exists(Name1) ? File.ReadAllText(Name1) : "Your LUT"; return c; }
        catch (InvalidDataException) { return null; } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
}

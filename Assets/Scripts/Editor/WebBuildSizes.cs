using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// After a web build: writes the real sizes of its files into its index.html, for the loading screen's counter (TemplateData/loading.js). A file is downloaded
/// packed, but the browser only counts it unpacked, so the page needs both. Without them it falls back to the engine's guess, which was off by up to 2.5 times.
/// </summary>
sealed class WebBuildSizes : IPostprocessBuildWithReport
{
    const string Marker = "const fileSizes = ";

    public int callbackOrder => 100;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.WebGL) return;
        try { Debug.Log("[Stardust] Loading screen: " + Write(report.summary.outputPath)); }
        catch (Exception e) { Debug.LogWarning("[Stardust] The file sizes couldn't be written into the web page, so its download counter will guess: " + e.Message); }
    }

    /// <summary>Writes them into the build in this folder, again if need be. Returns what it wrote.</summary>
    public static string Write(string folder)
    {
        string page = Path.Combine(folder, "index.html"), text = File.ReadAllText(page);
        int from = text.IndexOf(Marker, StringComparison.Ordinal), to = from < 0 ? -1 : text.IndexOf(';', from);
        if (to < 0) throw new InvalidDataException("index.html has no \"" + Marker + "\" line");
        var sizes = new StringBuilder("{");
        foreach (string file in Directory.GetFiles(Path.Combine(folder, "Build")))
        {
            string name = Path.GetFileName(file);
            if (name.IndexOf(".wasm", StringComparison.Ordinal) < 0 && name.IndexOf(".data", StringComparison.Ordinal) < 0) continue;
            long packed = new FileInfo(file).Length, unpacked = Unpacked(file, packed);
            if (unpacked <= 0) continue;
            sizes.Append(sizes.Length > 1 ? ", " : " ").Append($"\"{name}\": {{ packed: {packed}, unpacked: {unpacked} }}");
        }
        sizes.Append(" }");
        File.WriteAllText(page, text.Substring(0, from + Marker.Length) + sizes + text.Substring(to), new UTF8Encoding(false));
        return sizes.ToString();
    }

    /// <summary>A gzip file ends in its unpacked size; other files are as they are. 0 when it can't be told (Brotli).</summary>
    static long Unpacked(string file, long packed)
    {
        if (file.EndsWith(".br", StringComparison.OrdinalIgnoreCase)) return 0;
        if (!file.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)) return packed;
        var end = new byte[4];
        using (FileStream f = File.OpenRead(file)) { f.Seek(-4, SeekOrigin.End); if (f.Read(end, 0, 4) != 4) return 0; }
        return end[0] | (long)end[1] << 8 | (long)end[2] << 16 | (long)end[3] << 24;
    }
}

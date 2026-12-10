using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection; using System.Runtime.InteropServices; using System.Web.Script.Serialization;
using RocketDivision.StarBurnX;
// CD Studion polttoapuri: käyttää koneelle asennetun CDBurnerXP:n polttomoottoria (StarBurnX + BASS).
static class Poltto {
  static string X; static readonly JavaScriptSerializer J = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
  static void Out(object o) { Console.WriteLine(J.Serialize(o)); Console.Out.Flush(); }
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ACTCTX { public int cbSize, dwFlags; public string lpSource; public ushort wProcessorArchitecture, wLangId; public string lpAssemblyDirectory, lpResourceName, lpApplicationName; public IntPtr hModule; }
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateActCtx(ref ACTCTX a);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool ActivateActCtx(IntPtr h, out IntPtr cookie);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string p);

  [STAThread] static int Main(string[] a) {
    X = FindCdbxp();
    if (X == null) { Out(new { ok = false, err = T("Polttomoottoria ei löytynyt. Käynnistä CD Studio uudelleen tai asenna CDBurnerXP.", "The burning engine was not found. Restart CD Studio or install CDBurnerXP.") }); return 2; }
    AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { var f = Path.Combine(X, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(f) ? Assembly.LoadFrom(f) : null; };
    SetDllDirectory(X); Directory.SetCurrentDirectory(X);
    var ac = new ACTCTX { cbSize = Marshal.SizeOf(typeof(ACTCTX)), dwFlags = 4, lpSource = Path.Combine(X, "Native.CsLib.manifest"), lpAssemblyDirectory = X };
    var h = CreateActCtx(ref ac); if (h == (IntPtr)(-1)) { Out(new { ok = false, err = T("Polttomoottoria ei voitu ladata (", "The burning engine could not be loaded (") + Marshal.GetLastWin32Error() + ")." }); return 3; }
    ActivateActCtx(h, out _);
    try { return Run(a); } catch (Exception e) { Out(new { ok = false, err = (e.InnerException ?? e).Message }); return 1; }
  }
  static string T(string fi, string en) => Environment.GetEnvironmentVariable("CDSTUDIO_LANG") == "fi" ? fi : en;
  static string FindCdbxp() {
    var own = Environment.GetEnvironmentVariable("CDSTUDIO_DIR");   // 1) CD Studion vieressä oleva CDBurnerXP-kansio (kannettava)
    if (!string.IsNullOrEmpty(own)) { var d = Path.Combine(own, "CDBurnerXP"); if (File.Exists(Path.Combine(d, "CsLib.dll"))) return d; }
    foreach (var p in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }) {
      var d = Path.Combine(p, "CDBurnerXP"); if (File.Exists(Path.Combine(d, "CsLib.dll"))) return d; }
    return null;
  }
  static int Run(string[] a) { switch (a.Length > 0 ? a[0] : "") { case "info": return Info(); case "burn": return Burn(a[1]); case "eject": return Eject(int.Parse(a[1])); case "wav": return Wav(a[1]); } Out(new { ok = false, err = "tuntematon komento" }); return 1; }
  static IStarBurnX2 Engine() => (IStarBurnX2)CDBurnerXP.Burning.BurningEngine.StarBurnEngine;

  static int Info() {
    var res = new List<object>(); var drives = Engine().Drives;
    for (int i = 0; i < drives.Count; i++) {
      var d = drives[i]; var di = d.DriveInfo; object disc = null;
      if ((di.SupportedMediaWrite & 126) == 0) continue; // ei CD-poltinta
      var speeds = new List<object>(); try { var ws = di.SupportedWriteSpeeds; for (int k = 0; k < ws.Count; k++) speeds.Add(new { x = Math.Round(ws[k].SpeedRatio), kb = ws[k].Speed }); } catch { }
      try { var c = d.DiscInfo; c.Refresh(); int t = c.DiscType;
        disc = new { type = t, cd = (t & 126) != 0, rw = (t & (8 | 64)) != 0, blank = t != 0 && c.Status.ToString().Contains("EMPTY"), status = c.Status.ToString(), total = c.TotalSize, used = c.UsedSize, free = c.AvailableSize };
      } catch { }
      res.Add(new { index = i, name = (di.Vendor + " " + di.Product).Trim(), letter = di.Letter, test = di.SupportTestWrite, speeds, dao = (di.SupportedModesWrite & 12) != 0, disc });
    }
    Out(new { ok = true, engine = X, drives = res }); return 0;
  }
  static int Wav(string f) { CDBurnerXP.Burning.BurningEngine.InitialiseBass(); var w = new CDBurnerXP.IO.CrossfadingAudioConverter { TargetSampleRate = 44100 }.ToWav(f, 0f, 0f); Out(new { ok = true, wav = w, size = new FileInfo(w).Length }); return 0; }
  static int Eject(int dev) { Engine().Drives[dev].Eject(); Out(new { ok = true }); return 0; }

  // CD-Textin kenttä saa olla enintään 32 merkkiä: pudotetaan ensin "(feat. …)", sitten katkaistaan sanan rajalta
  public static string Fit(string s) {
    s = System.Text.RegularExpressions.Regex.Replace((s ?? "").Trim(), @"\s+", " ");
    if (s.Length <= 32) return s;
    var t = System.Text.RegularExpressions.Regex.Replace(s, @"\s*[\(\[](feat\.?|ft\.?|with|featuring)\s[^\)\]]*[\)\]]", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
    if (t.Length <= 32 && t.Length > 0) return t;
    t = t.Length > 0 ? t : s; t = t.Substring(0, 32); int sp = t.LastIndexOf(' ');
    return (sp >= 20 ? t.Substring(0, sp) : t).TrimEnd(' ', ',', '-', '(', '&');
  }
  class Job { public int device, speed, pause = 2; public string mode = "dao", artist = "", title = ""; public bool cdtext = true, test, eject = true, close = true; public List<Trk> tracks; }
  class Trk { public string path, artist, title; }
  static int Burn(string jobFile) {
    var job = J.Deserialize<Job>(File.ReadAllText(jobFile)); var temps = new List<string>();
    try {
      var drive = Engine().Drives[job.device];
      CDBurnerXP.Burning.BurningEngine.InitialiseBass();
      var b = new AudioBurner();
      int modes = drive.DriveInfo.SupportedModesWrite;
      b.Mode = job.mode == "tao" ? STARBURN_WRITE_MODE.STARBURN_WRITE_MODE_TAO
        : (modes & 8) != 0 ? STARBURN_WRITE_MODE.STARBURN_WRITE_MODE_DAO_96 : (modes & 4) != 0 ? STARBURN_WRITE_MODE.STARBURN_WRITE_MODE_DAO_16
        : (modes & 2) != 0 ? STARBURN_WRITE_MODE.STARBURN_WRITE_MODE_SAO : STARBURN_WRITE_MODE.STARBURN_WRITE_MODE_TAO;
      b.NextSessionAllowed = !job.close; b.Drive = (Drive)drive; b.LockTray = true; b.CheckOverburning = true;
      try { b.AudioPauseLength = Math.Max(0, job.pause); } catch { }
      if (job.cdtext) { b.Artist = Fit(job.artist); b.Title = Fit(job.title); }
      int n = 0;
      foreach (var t in job.tracks) {
        n++; Out(new { stage = "decode", track = n, of = job.tracks.Count, name = Path.GetFileName(t.path) });
        string wav = t.path;
        if (!t.path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) {
          var conv = new CDBurnerXP.IO.CrossfadingAudioConverter { TargetSampleRate = 44100 };
          wav = conv.ToWav(t.path, 0f, 0f); temps.Add(wav);
        }
        var tr = b.AddFile(wav);
        if (job.cdtext) { tr.Artist = Fit(string.IsNullOrEmpty(t.artist) ? job.artist : t.artist); tr.Title = Fit(t.title); }
      }
      b.OnProgress += (p, rem) => Out(new { stage = "write", pct = p, rem });
      b.WriteSpeed = job.speed > 0 ? job.speed : -1;
      Out(new { stage = job.test ? "test" : "start", tracks = b.Tracks.Count, mode = b.Mode.ToString().Replace("STARBURN_WRITE_MODE_", "") });
      b.Burn(job.test);
      if (b.LastErrorCode != 0) throw new Exception(b.LastError);
      if (job.eject) try { drive.Eject(); } catch { }
      Out(new { ok = true }); return 0;
    } finally { foreach (var f in temps) try { File.Delete(f); var d = Path.GetDirectoryName(f); if (Path.GetFileName(Path.GetDirectoryName(d)) == "TempRips" && !Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { } }
  }
}

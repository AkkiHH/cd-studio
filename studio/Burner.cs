using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace CDKansiStudio
{
    // Audio-CD:n poltto: tiedostoselain, FLAC-tagit ja polttoapuri (CDBurnerXP:n moottori, 32-bittinen CDPoltto.exe)
    static class Burner
    {
        public static readonly string[] AudioExt = { ".flac", ".wav", ".mp3", ".ogg", ".opus", ".wma", ".m4a", ".ape", ".wv", ".mpc" };
        static bool IsAudio(string f) => AudioExt.Contains(Path.GetExtension(f).ToLowerInvariant());
        static readonly JavaScriptSerializer J = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        // ---------- tiedostoselain ----------
        public static object Roots()
        {
            var res = new List<object>();
            void add(string name, string path, string kind) { if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) res.Add(new Dictionary<string, object> { { "name", name }, { "path", path }, { "kind", kind } }); }
            string user = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            add(L.T("Musiikki", "Music"), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), "music");
            add(L.T("Lataukset", "Downloads"), KnownFolder("374DE290-123F-4565-9164-39C4925E467B") ?? Path.Combine(user, "Downloads"), "down");
            add(L.T("Työpöytä", "Desktop"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "desk");
            add(L.T("Tiedostot", "Documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "docs");
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (d.DriveType == DriveType.CDRom || !d.IsReady) continue;
                    string label = string.IsNullOrEmpty(d.VolumeLabel) ? (d.DriveType == DriveType.Removable ? L.T("Siirrettävä levy", "Removable disk") : L.T("Paikallinen levy", "Local disk")) : d.VolumeLabel;
                    add(label + " (" + d.Name.TrimEnd('\\') + ")", d.RootDirectory.FullName, d.DriveType == DriveType.Removable ? "usb" : d.DriveType == DriveType.Network ? "net" : "drive");
                }
                catch { }
            }
            return res;
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern int SHGetKnownFolderPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
        static string KnownFolder(string guid)
        {
            try { if (SHGetKnownFolderPath(new Guid(guid), 0, IntPtr.Zero, out IntPtr p) != 0) return null; var s = System.Runtime.InteropServices.Marshal.PtrToStringUni(p); System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); return s; }
            catch { return null; }
        }

        public static object List(string path)
        {
            var di = new DirectoryInfo(path);
            var dirs = new List<object>(); var files = new List<object>();
            foreach (var d in di.EnumerateDirectories().OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if ((d.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                int n = 0;
                try { n = d.EnumerateFiles().Count(f => IsAudio(f.Name)); } catch { n = -1; }
                dirs.Add(new Dictionary<string, object> { { "name", d.Name }, { "path", d.FullName }, { "audio", n } });
            }
            foreach (var f in di.EnumerateFiles().Where(f => IsAudio(f.Name)).OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase))
                files.Add(new Dictionary<string, object> { { "name", f.Name }, { "path", f.FullName }, { "size", f.Length } });
            return new Dictionary<string, object> { { "path", di.FullName }, { "parent", di.Parent?.FullName }, { "dirs", dirs }, { "files", files } };
        }

        // Kansiot puretaan raidoiksi: levy- ja raitanumeron mukaan, muuten nimen mukaan
        public static object Scan(IEnumerable<string> paths)
        {
            var res = new List<object>();
            foreach (var p in paths)
            {
                if (Directory.Exists(p))
                {
                    var tr = Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Where(IsAudio).Select(ReadTags).ToList();
                    tr.Sort((a, b) =>
                    {
                        int c = string.Compare(Path.GetDirectoryName((string)a["path"]), Path.GetDirectoryName((string)b["path"]), StringComparison.CurrentCultureIgnoreCase);
                        int da = (int)a["disc"], db = (int)b["disc"]; if (da != db) return da - db;
                        int ta = (int)a["track"], tb = (int)b["track"];
                        if (ta > 0 && tb > 0 && ta != tb) return ta - tb;
                        return c != 0 ? c : string.Compare((string)a["path"], (string)b["path"], StringComparison.CurrentCultureIgnoreCase);
                    });
                    res.AddRange(tr);
                }
                else if (File.Exists(p) && IsAudio(p)) res.Add(ReadTags(p));
            }
            return res;
        }

        static Dictionary<string, object> ReadTags(string path)
        {
            var t = new Dictionary<string, object> { { "path", path }, { "file", Path.GetFileName(path) }, { "fmt", Path.GetExtension(path).TrimStart('.').ToUpperInvariant() },
                { "title", "" }, { "artist", "" }, { "album", "" }, { "albumArtist", "" }, { "track", 0 }, { "disc", 0 }, { "dur", 0.0 }, { "rate", 0 }, { "bits", 0 }, { "ch", 0 } };
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext == ".flac") ReadFlac(path, t); else if (ext == ".wav") ReadWav(path, t);
            }
            catch { }
            if ((string)t["title"] == "")
            {   // "07 - Esittäjä - Kappale" tai "07 Kappale"
                string n = Path.GetFileNameWithoutExtension(path);
                var m = System.Text.RegularExpressions.Regex.Match(n, @"^\s*(\d{1,3})[\s.\-_)]+(.*)$");
                if (m.Success) { if ((int)t["track"] == 0) t["track"] = int.Parse(m.Groups[1].Value); n = m.Groups[2].Value; }
                var k = n.Split(new[] { " - " }, StringSplitOptions.None);
                if (k.Length >= 2 && (string)t["artist"] == "") { t["artist"] = k[0].Trim(); t["title"] = string.Join(" - ", k.Skip(1)).Trim(); }
                else t["title"] = n.Trim();
            }
            foreach (var k in new[] { "artist", "albumArtist" }) t[k] = System.Text.RegularExpressions.Regex.Replace((string)t[k], @"\s*;\s*", ", ");
            return t;
        }

        static void ReadFlac(string path, Dictionary<string, object> t)
        {
            using (var f = new BinaryReader(File.OpenRead(path)))
            {
                var magic = f.ReadBytes(4);
                if (magic[0] == 'I' && magic[1] == 'D' && magic[2] == '3') // ID3 FLACin edessä
                {
                    var h = f.ReadBytes(6); int sz = (h[2] << 21) | (h[3] << 14) | (h[4] << 7) | h[5];
                    f.BaseStream.Seek(10 + sz, SeekOrigin.Begin); magic = f.ReadBytes(4);
                }
                if (Encoding.ASCII.GetString(magic) != "fLaC") return;
                bool last = false;
                while (!last)
                {
                    var hd = f.ReadBytes(4); if (hd.Length < 4) break;
                    last = (hd[0] & 0x80) != 0; int type = hd[0] & 0x7F, len = (hd[1] << 16) | (hd[2] << 8) | hd[3];
                    if (type == 0)
                    {
                        var b = f.ReadBytes(len);
                        int rate = (b[10] << 12) | (b[11] << 4) | (b[12] >> 4);
                        int ch = ((b[12] >> 1) & 7) + 1, bits = (((b[12] & 1) << 4) | (b[13] >> 4)) + 1;
                        long total = ((long)(b[13] & 0x0F) << 32) | ((long)b[14] << 24) | ((long)b[15] << 16) | ((long)b[16] << 8) | b[17];
                        t["rate"] = rate; t["ch"] = ch; t["bits"] = bits; if (rate > 0) t["dur"] = (double)total / rate;
                    }
                    else if (type == 4)
                    {
                        var b = f.ReadBytes(len); int o = 0;
                        int vl = BitConverter.ToInt32(b, o); o += 4 + vl;
                        int n = BitConverter.ToInt32(b, o); o += 4;
                        for (int i = 0; i < n && o < b.Length; i++)
                        {
                            int l = BitConverter.ToInt32(b, o); o += 4;
                            string kv = Encoding.UTF8.GetString(b, o, l); o += l;
                            int eq = kv.IndexOf('='); if (eq < 0) continue;
                            string k = kv.Substring(0, eq).ToUpperInvariant(), v = kv.Substring(eq + 1).Trim();
                            switch (k)
                            {
                                case "TITLE": t["title"] = v; break;
                                case "ARTIST": t["artist"] = (string)t["artist"] == "" ? v : t["artist"] + ", " + v; break;
                                case "ALBUM": t["album"] = v; break;
                                case "ALBUMARTIST": case "ALBUM ARTIST": t["albumArtist"] = v; break;
                                case "TRACKNUMBER": t["track"] = Num(v); break;
                                case "DISCNUMBER": t["disc"] = Num(v); break;
                            }
                        }
                    }
                    else f.BaseStream.Seek(len, SeekOrigin.Current);
                }
            }
        }
        static int Num(string v) { var m = System.Text.RegularExpressions.Regex.Match(v, @"\d+"); return m.Success ? int.Parse(m.Value) : 0; }

        static void ReadWav(string path, Dictionary<string, object> t)
        {
            using (var f = new BinaryReader(File.OpenRead(path)))
            {
                if (Encoding.ASCII.GetString(f.ReadBytes(4)) != "RIFF") return; f.ReadBytes(8);
                int rate = 0, ch = 0, bits = 0;
                while (f.BaseStream.Position < f.BaseStream.Length - 8)
                {
                    string id = Encoding.ASCII.GetString(f.ReadBytes(4)); uint len = f.ReadUInt32();
                    if (id == "fmt ") { var b = f.ReadBytes((int)len); ch = BitConverter.ToInt16(b, 2); rate = BitConverter.ToInt32(b, 4); bits = BitConverter.ToInt16(b, 14); }
                    else if (id == "data") { if (rate > 0) t["dur"] = (double)len / (rate * ch * bits / 8); break; }
                    else f.BaseStream.Seek(len + (len & 1), SeekOrigin.Current);
                }
                t["rate"] = rate; t["ch"] = ch; t["bits"] = bits;
            }
        }

        // ---------- polttoapuri ----------
        static Process running;
        public static string HelperPath => Path.Combine(Program.DataDir, "bin", "CDPoltto.exe");
        public static void EnsureHelper()
        {
            var data = Program.Resource("CDPoltto.exe");
            try { if (File.Exists(HelperPath) && File.ReadAllBytes(HelperPath).SequenceEqual(data)) return; } catch { }
            File.WriteAllBytes(HelperPath, data);
        }

        // CDBurnerXP:n moottori on exen sisällä zipinä; puretaan tietokansioon kun sitä tarvitaan ensimmäisen kerran
        public static string EngineDir => Path.Combine(Program.DataDir, "CDBurnerXP");
        static readonly object engineLock = new object();
        public static void EnsureEngine()
        {
            lock (engineLock)
            {
                var zip = Program.Resource("cdbxp.zip");
                string stamp;
                using (var sha = System.Security.Cryptography.SHA1.Create()) stamp = zip.Length + "-" + BitConverter.ToString(sha.ComputeHash(zip)).Replace("-", "");
                string mark = Path.Combine(EngineDir, "paketti.txt");
                try { if (File.Exists(mark) && File.ReadAllText(mark) == stamp) return; } catch { }
                if (Directory.Exists(EngineDir)) try { Directory.Delete(EngineDir, true); } catch { }
                Directory.CreateDirectory(EngineDir);
                string baseDir = Path.GetFullPath(EngineDir) + Path.DirectorySeparatorChar;
                using (var ms = new MemoryStream(zip))
                using (var za = new System.IO.Compression.ZipArchive(ms))
                    foreach (var e in za.Entries)
                    {
                        string dst = Path.GetFullPath(Path.Combine(EngineDir, e.FullName));
                        if (!dst.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase)) continue;
                        if (string.IsNullOrEmpty(e.Name)) { Directory.CreateDirectory(dst); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        using (var i = e.Open()) using (var o = File.Create(dst)) i.CopyTo(o);
                    }
                File.WriteAllText(mark, stamp);
            }
        }

        static Dictionary<string, object> Last(List<string> lines)
        {
            for (int i = lines.Count - 1; i >= 0; i--)
                try { var d = J.Deserialize<Dictionary<string, object>>(lines[i]); if (d.ContainsKey("ok")) return d; } catch { }
            return new Dictionary<string, object> { { "ok", false }, { "err", L.T("Polttoapuri ei vastannut.", "The burning helper did not respond.") } };
        }

        public static Dictionary<string, object> Run(string args, Action<Dictionary<string, object>> onEvent, int timeoutMs)
        {
            EnsureHelper(); EnsureEngine();
            var psi = new ProcessStartInfo(HelperPath, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8 };
            psi.EnvironmentVariables["CDSTUDIO_DIR"] = Program.DataDir; psi.EnvironmentVariables["CDSTUDIO_LANG"] = L.Lang;   // exestä purettu CDBurnerXP-moottori
            var lines = new List<string>();
            using (var p = Process.Start(psi))
            {
                if (onEvent != null) running = p;
                p.OutputDataReceived += (s, e) =>
                {
                    if (e.Data == null) return; lines.Add(e.Data);
                    if (onEvent != null) try { var d = J.Deserialize<Dictionary<string, object>>(e.Data); if (d.ContainsKey("stage")) onEvent(d); } catch { }
                };
                p.BeginOutputReadLine();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return new Dictionary<string, object> { { "ok", false }, { "err", "Aikakatkaisu." } }; }
                p.WaitForExit(); running = null;
                if (p.ExitCode == -1 || cancelled) { cancelled = false; return new Dictionary<string, object> { { "ok", false }, { "err", L.T("Poltto keskeytettiin.", "Burning was cancelled.") } }; }
            }
            return Last(lines);
        }
        static bool cancelled;
        public static void Cancel() { var p = running; if (p == null) return; cancelled = true; try { p.Kill(); } catch { } }

        public static Dictionary<string, object> Burn(string jobJson, Action<Dictionary<string, object>> onEvent)
        {
            string job = Path.Combine(Path.GetTempPath(), "cdkansi-poltto-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(job, jobJson, new UTF8Encoding(false));
            try { return Run("burn \"" + job + "\"", onEvent, 3 * 3600 * 1000); }
            finally { try { File.Delete(job); } catch { } }
        }
    }
}

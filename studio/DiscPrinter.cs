using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace CDKansiStudio
{
    // Levyn tulostus suoraan tulostinajurin kautta (Epson: paperikoko A4, paperilähde CD-/DVD-taso)
    static class DiscPrinter
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(int f, IntPtr n);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr h);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool OpenPrinter(string name, out IntPtr h, IntPtr def);
        [DllImport("winspool.drv")] static extern bool ClosePrinter(IntPtr h);
        [DllImport("winspool.drv", CharSet = CharSet.Unicode)] static extern int DocumentProperties(IntPtr hwnd, IntPtr hPrinter, string name, IntPtr outDm, IntPtr inDm, int mode);
        const int DM_OUT_BUFFER = 2, DM_IN_PROMPT = 4, DM_IN_BUFFER = 8, IDOK = 1;

        // vanha (Photo+:sta kaapattu) asetustiedosto ja uudet tulostinkohtaiset tiedostot
        public static string ProfilePath => Path.Combine(Program.DataDir, "cd-ajuriasetukset.bin");
        static string ProfileDir => Path.Combine(Program.DataDir, "tulostimet");
        static string ProfileFile(string printer)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in printer) sb.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);
            return Path.Combine(ProfileDir, sb.ToString().Trim() + ".bin");
        }
        static byte[] LoadProfile(string printer)
        {
            try
            {
                string f = ProfileFile(printer);
                if (File.Exists(f)) return File.ReadAllBytes(f);
                if (!File.Exists(ProfilePath)) return null;
                var b = File.ReadAllBytes(ProfilePath);
                string dev = System.Text.Encoding.Unicode.GetString(b, 0, 64).TrimEnd((char)0);
                string want = printer.Length > 31 ? printer.Substring(0, 31) : printer;
                return printer.StartsWith(dev) || dev.StartsWith(want) ? b : null;
            }
            catch { return null; }
        }
        public static bool HasProfile(string printer) => LoadProfile(printer) != null;
        public static void ClearProfile(string printer)
        {
            string f = ProfileFile(printer); if (File.Exists(f)) File.Delete(f);
            if (File.Exists(ProfilePath) && LoadProfile(printer) != null) File.Move(ProfilePath, ProfilePath + ".poistettu");
        }

        // Avaa tulostimen oman ohjainikkunan; käyttäjä valitsee CD/DVD-tason, mediatyypin ym. ja ne tallennetaan tälle tulostimelle
        public static bool Setup(IntPtr owner, string printer)
        {
            var ps = new PrinterSettings { PrinterName = printer };
            if (!ps.IsValid) throw new Exception("Printer not found: " + printer);
            byte[] start = LoadProfile(printer);
            IntPtr hDefault = IntPtr.Zero;
            if (start == null)
            {
                // lähtökohta: A4 ja CD-/DVD-taso valmiiksi valittuna, jos tulostin sen tarjoaa
                var pg = new PageSettings(ps);
                var a4 = ps.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4); if (a4 != null) pg.PaperSize = a4;
                var src = FindTray(ps); if (src != null) pg.PaperSource = src;
                hDefault = ps.GetHdevmode(pg);
                IntPtr p0 = GlobalLock(hDefault);
                int len = 0;
                try { short size = Marshal.ReadInt16(p0, 68), extra = Marshal.ReadInt16(p0, 70); len = size + extra; start = new byte[len]; Marshal.Copy(p0, start, 0, len); }
                finally { GlobalUnlock(hDefault); GlobalFree(hDefault); }
            }
            IntPtr h;
            if (!OpenPrinter(printer, out h, IntPtr.Zero)) throw new Exception("Printer could not be opened: " + printer);
            try
            {
                int need = DocumentProperties(owner, h, printer, IntPtr.Zero, IntPtr.Zero, 0);
                if (need <= 0) throw new Exception("Printer driver did not respond.");
                IntPtr inBuf = Marshal.AllocHGlobal(Math.Max(need, start.Length)), outBuf = Marshal.AllocHGlobal(need);
                try
                {
                    Marshal.Copy(start, 0, inBuf, start.Length);
                    int r = DocumentProperties(owner, h, printer, outBuf, inBuf, DM_IN_BUFFER | DM_IN_PROMPT | DM_OUT_BUFFER);
                    if (r != IDOK) return false;
                    short size = Marshal.ReadInt16(outBuf, 68), extra = Marshal.ReadInt16(outBuf, 70);
                    var res = new byte[Math.Min(need, size + extra)]; Marshal.Copy(outBuf, res, 0, res.Length);
                    Directory.CreateDirectory(ProfileDir); File.WriteAllBytes(ProfileFile(printer), res);
                    return true;
                }
                finally { Marshal.FreeHGlobal(inBuf); Marshal.FreeHGlobal(outBuf); }
            }
            finally { ClosePrinter(h); }
        }

        public static object List()
        {
            var names = PrinterSettings.InstalledPrinters.Cast<string>().ToList();
            string def = new PrinterSettings().PrinterName;
            var res = new List<object>();
            foreach (var n in names)
            {
                bool tray = false;
                try { tray = FindTray(new PrinterSettings { PrinterName = n }) != null; } catch { }
                bool prof = HasProfile(n);
                int jobs = 0; string state = "";
                QueueState(n, out jobs, out state);
                res.Add(new Dictionary<string, object> { { "name", n }, { "tray", tray || prof }, { "def", n == def }, { "profile", prof }, { "jobs", jobs }, { "state", state } });
            }
            return res;
        }

        // tulostusjonon tila: odottavat työt ja virhetila (esim. paperi/levytaso puuttuu)
        static void QueueState(string name, out int jobs, out string state)
        {
            jobs = 0; state = "";
            try
            {
                using (var srv = new System.Printing.LocalPrintServer())
                using (var q = srv.GetPrintQueue(name))
                {
                    q.Refresh();
                    jobs = q.NumberOfJobs;
                    state = q.IsOffline ? "offline" :  q.IsPaperJammed ? "jam" : q.IsOutOfPaper ? "paperout"
                          : q.HasPaperProblem ? "paper" : q.IsDoorOpened ? "door" : q.NeedUserIntervention ? "user" : q.IsInError ? "error"
                          : q.IsPaused ? "paused" : "";
                }
            }
            catch { }
        }

        static PaperSource FindTray(PrinterSettings ps) =>
            ps.PaperSources.Cast<PaperSource>().FirstOrDefault(s => s.RawKind == 4 && s.SourceName.IndexOf("CD", StringComparison.OrdinalIgnoreCase) >= 0)
            ?? ps.PaperSources.Cast<PaperSource>().FirstOrDefault(s => TrayWords.Any(k => s.SourceName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0));

        // levytason nimi eri kielisissä tulostinajureissa (osa sanasta riittää)
        static readonly string[] TrayWords = {
            "CD", "DVD", "Blu-ray", "Disc", "Disk", "Disque", "Disco",   // en, de, fr, es, it, pt, cs, tr…
            "Levy",                 // fi
            "Skiv",                 // sv (skivfack)
            "Schijf",               // nl
            "Płyt", "Plyt",         // pl
            "Lemez",                // hu
            "Ketas", "Plaadi",      // et
            "Diska", "Disku",       // lv, lt
            "Диск", "Δίσκ", "Δισκ", // ru/uk/bg, el
            "ディスク", "光盘", "光碟", "디스크"   // ja, zh, ko
        };

        /// <param name="png">levyn kuva</param><param name="sizeMm">kuvan leveys = korkeus millimetreinä</param>
        /// <param name="cx">levyn keskipiste sivulla vaakasuunnassa (mm sivun vasemmasta reunasta)</param><param name="cy">pystysuunnassa (mm yläreunasta)</param>
        public static void Print(byte[] png, double sizeMm, string printer, int copies, bool tray, double cx, double cy, string toFile)
        {
            using (var ms = new MemoryStream(png))
            using (var img = Image.FromStream(ms))
            using (var pd = new PrintDocument())
            {
                pd.DocumentName = "CD-levy";
                pd.PrintController = new StandardPrintController();   // ei edistymisikkunaa
                var ps = pd.PrinterSettings;
                ps.PrinterName = printer;
                if (!ps.IsValid) throw new Exception(L.T("Tulostinta ei löydy: ", "Printer not found: ") + printer);
                ps.Copies = (short)Math.Max(1, Math.Min(99, copies));
                if (!string.IsNullOrEmpty(toFile)) { ps.PrintToFile = true; ps.PrintFileName = toFile; }
                var pg = pd.DefaultPageSettings;
                var a4 = ps.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4);
                if (a4 != null) pg.PaperSize = a4;
                pg.Landscape = false;
                pg.Margins = new Margins(0, 0, 0, 0);
                if (tray)
                {
                    // tallennetut ohjainasetukset (CD/DVD-taso, mediatyyppi ym.) tälle tulostimelle
                    var dm = LoadProfile(printer);
                    var src = FindTray(ps);
                    if (src == null && dm == null) throw new Exception(L.T("Tulostimessa \"" + printer + "\" ei löytynyt CD-/DVD-tasoa. Avaa Tulostimen asetukset ja valitse siellä levytaso.", "No CD/DVD tray was found on \"" + printer + "\". Open Printer settings and choose the disc tray there."));
                    if (src != null) pg.PaperSource = src;
                    if (dm != null)
                    {
                        IntPtr h = GlobalAlloc(0x42, (IntPtr)dm.Length); IntPtr p = GlobalLock(h);
                        Marshal.Copy(dm, 0, p, dm.Length); GlobalUnlock(h);
                        ps.SetHdevmode(h); pg.SetHdevmode(h); GlobalFree(h);
                        ps.Copies = (short)Math.Max(1, Math.Min(99, copies));
                        if (!string.IsNullOrEmpty(toFile)) { ps.PrintToFile = true; ps.PrintFileName = toFile; }
                        pg.Margins = new Margins(0, 0, 0, 0);
                    }
                }
                pd.OriginAtMargins = false;
                pd.PrintPage += (s, e) =>
                {
                    var g = e.Graphics;
                    g.PageUnit = GraphicsUnit.Millimeter;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // Graphicsin origo on tulostusalueen kulma: siirretään sivun reunaan
                    float hx = e.PageSettings.HardMarginX * 0.254f, hy = e.PageSettings.HardMarginY * 0.254f;
                    g.TranslateTransform(-hx, -hy);
                    float sz = (float)sizeMm;
                    g.DrawImage(img, new RectangleF((float)cx - sz / 2, (float)cy - sz / 2, sz, sz));
                    e.HasMorePages = false;
                };
                pd.Print();
            }
        }
    }
}

using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace CDKansiStudio
{
    static class Program
    {
        // Tiedot (työt, asetukset, tulostinprofiili, polttomoottori) tallennetaan kuten muutkin sovellukset:
        // %LOCALAPPDATA%\CD Studio. Itse ohjelma on yksi exe, jonka voi pitää missä vain.
        public static readonly string ExeDir = Path.GetDirectoryName(Path.GetFullPath(Assembly.GetExecutingAssembly().Location));
        static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        public static readonly string DataDir = Path.Combine(Local, "CD Studio");
        static readonly string OldDir = Path.Combine(Local, "CDKansiStudio");          // aiempien versioiden kansio
        static readonly string SideDir = Path.Combine(ExeDir, "CD Studio -tiedot");    // kannettavan kokeiluversion kansio

        // ensimmäisellä käynnistyksellä aiemmat työt ja asetukset tuodaan uuteen kansioon
        static void MigrateOld()
        {
            if (Directory.Exists(DataDir)) return;
            try
            {
                if (Directory.Exists(OldDir))
                {
                    try { Directory.Move(OldDir, DataDir); return; }       // sama levy: siirto on hetkessä
                    catch { CopyEssentials(OldDir); return; }
                }
                if (Directory.Exists(SideDir)) CopyEssentials(SideDir);
            }
            catch (Exception e) { try { Directory.CreateDirectory(DataDir); File.WriteAllText(Path.Combine(DataDir, "siirtovirhe.txt"), e.ToString()); } catch { } }
        }
        static void CopyEssentials(string from)
        {
            Directory.CreateDirectory(DataDir);
            foreach (var f in new[] { "cd-ajuriasetukset.bin", "ikkuna.txt", "siirto.json" })
                if (File.Exists(Path.Combine(from, f))) File.Copy(Path.Combine(from, f), Path.Combine(DataDir, f), true);
            string ls = Path.Combine("WebView2", "EBWebView", "Default", "Local Storage");
            if (Directory.Exists(Path.Combine(from, ls))) CopyDir(@"\\?\" + Path.Combine(from, ls), @"\\?\" + Path.Combine(DataDir, ls));
        }
        static void CopyDir(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var f in Directory.GetFiles(from))
            {
                if (Path.GetFileName(f) == "LOCK") continue;   // lukitustiedosto syntyy uudelleen
                using (var i = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var o = File.Create(Path.Combine(to, Path.GetFileName(f)))) i.CopyTo(o);
            }
            foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
        }

        [STAThread]
        static void Main()
        {
            // WebView2-kirjastot ladataan exen sisältä, joten ohjelma on yksi ainoa tiedosto.
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
            {
                string name = new AssemblyName(e.Name).Name + ".dll";
                using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                {
                    if (st == null) return null;
                    var buf = new byte[st.Length]; st.Read(buf, 0, buf.Length);
                    return Assembly.Load(buf);
                }
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => MessageBox.Show("Odottamaton virhe:\n" + e.Exception.Message, "CD Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
            MigrateOld();
            Directory.CreateDirectory(DataDir);
            L.Load();
            // kuvake omana tiedostona pikakuvakkeita varten (Windows ei näytä sille vanhaa välimuistikuvaa)
            try
            {
                string ico = Path.Combine(DataDir, "CD Studio.ico"); var data = Resource("app.ico");
                if (!File.Exists(ico) || new FileInfo(ico).Length != data.Length) File.WriteAllBytes(ico, data);
            }
            catch { }
            Application.Run(new MainForm());
        }

        public static byte[] Resource(string name)
        {
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var ms = new MemoryStream()) { st.CopyTo(ms); return ms.ToArray(); }
        }
    }
}


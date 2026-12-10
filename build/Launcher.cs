using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("CD-kansi A4")]
[assembly: AssemblyProduct("CD-kansi A4")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    [STAThread]
    static void Main()
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CDKansiA4");
            Directory.CreateDirectory(dir);
            string html = Path.Combine(dir, "cd-kansi-a4.html");

            // Puretaan sovelluksen HTML ohjelman sisältä
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.html"))
            using (FileStream f = File.Create(html))
                s.CopyTo(f);

            string url = new Uri(html).AbsoluteUri;
            string edge = FindEdge();
            if (edge != null)
            {
                string profile = Path.Combine(dir, "profiili");
                var psi = new ProcessStartInfo(edge,
                    "--app=\"" + url + "\" --user-data-dir=\"" + profile + "\" --window-size=1400,950 --no-first-run --no-default-browser-check");
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            else
            {
                // Ei Edgeä: avataan oletusselaimessa
                Process.Start(html);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Sovelluksen käynnistys epäonnistui:\n" + ex.Message, "CD-kansi A4", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    static string FindEdge()
    {
        string[] candidates = {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Edge\Application\msedge.exe"),
        };
        foreach (string c in candidates) if (File.Exists(c)) return c;
        return null;
    }
}

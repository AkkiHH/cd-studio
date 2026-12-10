using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CDKansiStudio
{
    public class MainForm : Form
    {
        const string Host = "cdkansi.example";
        readonly WebView2 web = new WebView2();
        readonly string winFile = Path.Combine(Program.DataDir, "ikkuna.txt");
        readonly string moveFile = Path.Combine(Program.DataDir, "siirto.json");
        string lastDir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int i, uint dpi);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int left, top, right, bottom; }
        const int WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14;
        const int TopGrip = 5;   // ylälaidan koonmuutosalue (px)

        // Oma otsikkopalkki: Windowsin otsikkorivi poistetaan, mutta reunat, varjo, koonmuutos ja snap säilyvät.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero)
            {
                var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                int top = r.top;
                base.WndProc(ref m);
                r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                r.top = top;
                if (IsZoomed(Handle))   // WindowState ei ole vielä ajan tasalla tässä vaiheessa
                {
                    uint dpi = 96; try { dpi = GetDpiForWindow(Handle); } catch { }
                    int frame; try { frame = GetSystemMetricsForDpi(33, dpi) + GetSystemMetricsForDpi(92, dpi); } catch { frame = GetSystemMetrics(33) + GetSystemMetrics(92); }
                    r.top += frame;
                }
                Marshal.StructureToPtr(r, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1 && !IsZoomed(Handle))
                {
                    var pt = PointToClient(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
                    if (pt.Y < TopGrip) m.Result = (IntPtr)(pt.X < 12 ? HTTOPLEFT : pt.X > ClientSize.Width - 12 ? HTTOPRIGHT : HTTOP);
                }
                return;
            }
            base.WndProc(ref m);
        }

        void WinCmd(string a)
        {
            if (a == "min") WindowState = FormWindowState.Minimized;
            else if (a == "max") WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
            else if (a == "close") Close();
            else if (a == "drag") { ReleaseCapture(); SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero); }
        }
        void PostWinState()
        {
            try { web.CoreWebView2?.PostWebMessageAsJson("{\"win\":{\"max\":" + (WindowState == FormWindowState.Maximized ? "true" : "false") + ",\"active\":" + (ActiveForm == this ? "true" : "false") + "}}"); } catch { }
        }

        public MainForm()
        {
            Text = "CD Studio";
            DoubleBuffered = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            BackColor = Color.FromArgb(17, 15, 22);
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.Manual;
            RestoreWindow();
            web.Dock = DockStyle.Fill;
            Padding = new Padding(0, TopGrip, 0, 0);   // ohut ylälaita koon muuttamiseen
            Resize += (s, e) => { Padding = new Padding(0, WindowState == FormWindowState.Normal ? TopGrip : 0, 0, 0); PostWinState(); };
            Activated += (s, e) => PostWinState(); Deactivate += (s, e) => PostWinState();
            web.DefaultBackgroundColor = BackColor;
            Controls.Add(web);
            Load += async (s, e) => await InitWeb();
            FormClosing += (s, e) => SaveWindow();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4);   // tumma kehys
            int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4);   // Windows 11: pyöristetyt kulmat
            int border = 0x00221A1F; DwmSetWindowAttribute(Handle, 34, ref border, 4);   // hillitty reunaviiva (BGR)
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x27);   // SWP_FRAMECHANGED: oma otsikkopalkki heti käyttöön
        }

        async System.Threading.Tasks.Task InitWeb()
        {
            try
            {
                // sovelluksen tiedostot ohjelman omaan kansioon
                string bin = Path.Combine(Program.DataDir, "bin"), app = Path.Combine(Program.DataDir, "app");
                Directory.CreateDirectory(bin);
                WriteIfChanged(Path.Combine(bin, "WebView2Loader.dll"), Program.Resource("WebView2Loader.dll"));
                // sivu ja fontit tarjoillaan suoraan exen sisältä (ei levyltä: WebView2:n hiekkalaatikko voi estää kansion lukemisen)
                var resNames = new HashSet<string>(typeof(Program).Assembly.GetManifestResourceNames());
                CoreWebView2Environment.SetLoaderDllFolderPath(bin);

                var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "WebView2"));
                await web.EnsureCoreWebView2Async(env);
                var cw = web.CoreWebView2;
                var st = cw.Settings;
                st.AreDevToolsEnabled = false;
                st.IsStatusBarEnabled = false;
                st.AreBrowserAcceleratorKeysEnabled = false;   // ei selaimen F5/Ctrl+F jne.
                st.IsZoomControlEnabled = false;
                st.IsPinchZoomEnabled = false;
                st.IsGeneralAutofillEnabled = false;
                st.IsPasswordAutosaveEnabled = false;

                // vanha välimuisti voi estää päivitetyn sivun latautumisen (ERR_ACCESS_DENIED) -> tyhjennetään joka käynnistyksellä
                try { await cw.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage | CoreWebView2BrowsingDataKinds.ServiceWorkers); } catch { }
                cw.AddWebResourceRequestedFilter("https://" + Host + "/*", CoreWebView2WebResourceContext.All);
                cw.WebResourceRequested += (s, e) =>
                {
                    try
                    {
                        string path = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath).TrimStart('/');
                        string res = path == "" || path == "index.html" ? "app.html" : path;
                        if (!resNames.Contains(res)) { e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "Content-Type: text/plain"); return; }
                        string ext = Path.GetExtension(res).ToLowerInvariant();
                        string mime = ext == ".html" ? "text/html; charset=utf-8" : ext == ".css" ? "text/css; charset=utf-8" : ext == ".woff2" ? "font/woff2"
                                    : ext == ".js" ? "text/javascript; charset=utf-8" : ext == ".png" ? "image/png" : "application/octet-stream";
                        e.Response = env.CreateWebResourceResponse(new MemoryStream(Program.Resource(res)), 200, "OK",
                            "Content-Type: " + mime + "\r\nCache-Control: no-store\r\nAccess-Control-Allow-Origin: *");
                    }
                    catch { e.Response = env.CreateWebResourceResponse(null, 500, "Error", "Content-Type: text/plain"); }
                };
                cw.ContextMenuRequested += OnContextMenu;
                cw.WebMessageReceived += OnMessage;
                cw.DownloadStarting += OnDownload;
                cw.NewWindowRequested += (s, e) => { e.Handled = true; OpenExternal(e.Uri); };
                cw.NavigationStarting += (s, e) =>
                {
                    if (!e.Uri.StartsWith("https://" + Host + "/")) { e.Cancel = true; OpenExternal(e.Uri); }
                };

                await cw.AddScriptToExecuteOnDocumentCreatedAsync(BridgeJs);
                await cw.AddScriptToExecuteOnDocumentCreatedAsync("window.HOST_LANG = '" + L.Lang + "';");
                if (File.Exists(moveFile))   // aiemman version tallennettu työ mukaan
                {
                    string data = File.ReadAllText(moveFile, Encoding.UTF8);
                    await cw.AddScriptToExecuteOnDocumentCreatedAsync(
                        "(function(d){try{if(!localStorage.getItem('cdkansi-a4-v2'))for(var k in d)localStorage.setItem(k,d[k]);}catch(e){}})(" + data + ");");
                    cw.NavigationCompleted += (s, e) => { try { File.Move(moveFile, moveFile + ".siirretty"); } catch { } };
                }
                cw.NavigationCompleted += (s, e) => PostWinState();
                cw.Navigate("https://" + Host + "/index.html");
            }
            catch (WebView2RuntimeNotFoundException)
            {
                if (MessageBox.Show(L.T("Ohjelma tarvitsee Microsoft Edge WebView2 -komponentin, joka puuttuu tästä koneesta.\n\nAvataanko latussivu?", "CD Studio needs the Microsoft Edge WebView2 component, which is missing on this computer.\n\nOpen the download page?"),
                    "CD Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    OpenExternal("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Käynnistys epäonnistui:\n", "Startup failed:\n") + ex.Message, "CD Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        // Lataukset (PNG, projekti) tallennetaan Windowsin omalla Tallenna nimellä -ikkunalla
        void OnDownload(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            var def = e.GetDeferral();
            BeginInvoke(new Action(() =>
            {
                try
                {
                    string name = Path.GetFileName(e.ResultFilePath), ext = Path.GetExtension(name).ToLowerInvariant();
                    string filter = ext == ".png" ? L.T("PNG-kuva", "PNG image") + " (*.png)|*.png"
                                  : ext == ".json" ? L.T("CD Studio -projekti", "CD Studio project") + " (*.json)|*.json"
                                  : ext == ".pdf" ? "PDF (*.pdf)|*.pdf" : L.T("Kaikki tiedostot", "All files") + " (*.*)|*.*";
                    using (var dlg = new SaveFileDialog { FileName = name, Filter = filter, InitialDirectory = lastDir, OverwritePrompt = true, AddExtension = true, Title = L.T("Tallenna", "Save") })
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK) { e.Cancel = true; return; }
                        lastDir = Path.GetDirectoryName(dlg.FileName);
                        if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
                        e.ResultFilePath = dlg.FileName;
                        e.Handled = true;   // ei selaimen latauspalkkia
                        string shown = Path.GetFileName(dlg.FileName);
                        e.DownloadOperation.StateChanged += (s2, a2) =>
                        {
                            var op = (CoreWebView2DownloadOperation)s2;
                            if (op.State == CoreWebView2DownloadState.Completed) Toast(L.T("Tallennettu: ", "Saved: ") + shown);
                            else if (op.State == CoreWebView2DownloadState.Interrupted) Toast(L.T("Tallennus epäonnistui: ", "Saving failed: ") + shown);
                        };
                    }
                }
                catch (Exception ex) { e.Cancel = true; MessageBox.Show(this, L.T("Tallennus epäonnistui:\n", "Saving failed:\n") + ex.Message, "CD Studio"); }
                finally { def.Complete(); }
            }));
        }

        // Viestit sovellukselta: tulostinlista ja levyn tulostus
        void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            Dictionary<string, object> m;
            try { m = js.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson); } catch { return; }
            object id; m.TryGetValue("id", out id);
            string cmd = m.ContainsKey("cmd") ? m["cmd"] as string : null;
            Action<Dictionary<string, object>> reply = r => { r["id"] = id; r["reply"] = true; web.CoreWebView2.PostWebMessageAsJson(js.Serialize(r)); };
            if (cmd == "printers")
            {
                try { reply(new Dictionary<string, object> { { "ok", true }, { "printers", DiscPrinter.List() } }); }
                catch (Exception ex) { reply(new Dictionary<string, object> { { "ok", false }, { "err", ex.Message } }); }
            }
            else if (cmd != null && Bg.ContainsKey(cmd))
            {
                List<string> dropped = null;
                if (cmd == "dropFiles")
                {
                    dropped = new List<string>();
                    try { foreach (var o in e.AdditionalObjects) if (o is CoreWebView2File f) dropped.Add(f.Path); } catch { }
                }
                Action<Dictionary<string, object>> ev = d => BeginInvoke(new Action(() => { try { web.CoreWebView2.PostWebMessageAsJson(js.Serialize(new Dictionary<string, object> { { "burnEv", d } })); } catch { } }));
                System.Threading.Tasks.Task.Run(() =>
                {
                    Dictionary<string, object> r;
                    try { r = Bg[cmd](m, dropped, ev); }
                    catch (Exception ex) { r = new Dictionary<string, object> { { "ok", false }, { "err", ex.Message } }; }
                    BeginInvoke(new Action(() => reply(r)));
                });
            }
            else if (cmd == "printerSetup" || cmd == "printerReset")
            {
                try
                {
                    string pr = (string)m["printer"]; bool ok = true;
                    if (cmd == "printerSetup") ok = DiscPrinter.Setup(Handle, pr); else DiscPrinter.ClearProfile(pr);
                    reply(new Dictionary<string, object> { { "ok", true }, { "saved", ok }, { "printers", DiscPrinter.List() } });
                }
                catch (Exception ex) { reply(new Dictionary<string, object> { { "ok", false }, { "err", ex.Message } }); }
            }
            else if (cmd == "win") { reply(new Dictionary<string, object> { { "ok", true } }); string wa = m["a"] as string; if (wa == "drag") WinCmd(wa); else BeginInvoke(new Action(() => WinCmd(wa))); }
            else if (cmd == "winState") { reply(new Dictionary<string, object> { { "ok", true }, { "max", WindowState == FormWindowState.Maximized } }); }
            else if (cmd == "sysPrint")
            {
                // Windowsin oma tulostusikkuna (selaimen esikatselun "järjestelmän valintaikkuna" -linkki ei toimi upotetussa näkymässä)
                try { Activate(); web.Focus(); web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.System); reply(new Dictionary<string, object> { { "ok", true } }); }
                catch (Exception ex) { reply(new Dictionary<string, object> { { "ok", false }, { "error", ex.Message } }); }
            }
            else if (cmd == "setLang") { L.Save(m["lang"] as string); reply(new Dictionary<string, object> { { "ok", true } }); }
            else if (cmd == "burnCancel") { Burner.Cancel(); reply(new Dictionary<string, object> { { "ok", true } }); }
            else if (cmd == "discPrint")
            {
                byte[] png; double size, cx, cy; string printer, toFile; int copies; bool tray;
                try
                {
                    png = Convert.FromBase64String((string)m["png"]);
                    size = Convert.ToDouble(m["size"]); cx = Convert.ToDouble(m["cx"]); cy = Convert.ToDouble(m["cy"]);
                    printer = (string)m["printer"]; copies = Convert.ToInt32(m["copies"]); tray = Convert.ToBoolean(m["tray"]);
                    toFile = m.ContainsKey("toFile") ? m["toFile"] as string : null;
                }
                catch (Exception ex) { reply(new Dictionary<string, object> { { "ok", false }, { "err", L.T("Virheellinen pyyntö: ", "Invalid request: ") + ex.Message } }); return; }
                System.Threading.Tasks.Task.Run(() =>
                {
                    Dictionary<string, object> r;
                    try { DiscPrinter.Print(png, size, printer, copies, tray, cx, cy, toFile); r = new Dictionary<string, object> { { "ok", true } }; }
                    catch (Exception ex) { r = new Dictionary<string, object> { { "ok", false }, { "err", ex.Message } }; }
                    BeginInvoke(new Action(() => reply(r)));
                });
            }
        }

        static Dictionary<string, object> Ok(string k, object v) => new Dictionary<string, object> { { "ok", true }, { k, v } };
        // Taustalla ajettavat komennot (tiedostoselain, raitojen luku, poltto)
        static readonly Dictionary<string, Func<Dictionary<string, object>, List<string>, Action<Dictionary<string, object>>, Dictionary<string, object>>> Bg =
            new Dictionary<string, Func<Dictionary<string, object>, List<string>, Action<Dictionary<string, object>>, Dictionary<string, object>>>
        {
            { "fsRoots", (m, d, ev) => Ok("roots", Burner.Roots()) },
            { "fsList", (m, d, ev) => Ok("dir", Burner.List((string)m["path"])) },
            { "audioScan", (m, d, ev) => Ok("tracks", Burner.Scan(((System.Collections.ArrayList)m["paths"]).Cast<string>())) },
            { "dropFiles", (m, d, ev) => Ok("tracks", Burner.Scan(d ?? new List<string>())) },
            { "burnInfo", (m, d, ev) => Burner.Run("info", null, 90000) },
            { "burnEject", (m, d, ev) => Burner.Run("eject " + Convert.ToInt32(m["device"]), null, 30000) },
            { "burn", (m, d, ev) => Burner.Burn(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(m["job"]), ev) },
        };

        // Pikavalikko vain tekstikentissä: leikkaa / kopioi / liitä
        static readonly HashSet<string> MenuKeep = new HashSet<string> { "cut", "copy", "paste", "pasteAndMatchStyle", "selectAll", "undo", "redo" };
        void OnContextMenu(object sender, CoreWebView2ContextMenuRequestedEventArgs e)
        {
            if (!e.ContextMenuTarget.IsEditable && !e.ContextMenuTarget.HasSelection) { e.Handled = true; return; }
            foreach (var it in e.MenuItems.ToList())
                if (!MenuKeep.Contains(it.Name)) e.MenuItems.Remove(it);
            if (e.MenuItems.Count == 0) e.Handled = true;
        }

        void Toast(string msg)
        {
            try { web.CoreWebView2?.PostWebMessageAsJson("{\"toast\":" + JsonStr(msg) + "}"); } catch { }
        }

        static string JsonStr(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s) { if (c == '"' || c == '\\') sb.Append('\\').Append(c); else if (c < 32) sb.AppendFormat("\\u{0:x4}", (int)c); else sb.Append(c); }
            return sb.Append('"').ToString();
        }

        static void OpenExternal(string url)
        {
            if (url != null && (url.StartsWith("https://") || url.StartsWith("http://")))
                try { System.Diagnostics.Process.Start(url); } catch { }
        }

        static void WriteIfChanged(string path, byte[] data)
        {
            try { if (File.Exists(path) && new FileInfo(path).Length == data.Length) return; File.WriteAllBytes(path, data); } catch { }
        }

        void RestoreWindow()
        {
            var r = new Rectangle(0, 0, 1440, 960); bool max = false;
            try
            {
                var p = File.ReadAllText(winFile).Split(',').Select(int.Parse).ToArray();
                r = new Rectangle(p[0], p[1], p[2], p[3]); max = p[4] == 1;
            }
            catch
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                r.Width = Math.Min(r.Width, wa.Width - 40); r.Height = Math.Min(r.Height, wa.Height - 40);
                r.X = wa.X + (wa.Width - r.Width) / 2; r.Y = wa.Y + (wa.Height - r.Height) / 2;
            }
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r))) r.Location = Screen.PrimaryScreen.WorkingArea.Location;
            Bounds = r;
            if (max) WindowState = FormWindowState.Maximized;
        }

        void SaveWindow()
        {
            try
            {
                var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                File.WriteAllText(winFile, string.Join(",", r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized ? 1 : 0));
            }
            catch { }
        }

        const string BridgeJs = @"(function(){
  addEventListener('keydown', function(e){
    if ((e.ctrlKey || e.metaKey) && !e.shiftKey && !e.altKey && e.key.toLowerCase() === 'p') { e.preventDefault(); var b = document.getElementById('btnPrint'); b ? b.click() : print(); }
  }, true);
  var t = 0, seq = 0, wait = {};
  window.hostCall = function(cmd, args){ return new Promise(function(res){ var id = ++seq; wait[id] = res; var o = args || {}; o.cmd = cmd; o.id = id; window.chrome.webview.postMessage(o); }); };
  window.hostCallObj = function(cmd, args, objs){ return new Promise(function(res){ var id = ++seq; wait[id] = res; var o = args || {}; o.cmd = cmd; o.id = id; window.chrome.webview.postMessageWithAdditionalObjects(o, objs); }); };
  window.chrome.webview.addEventListener('message', function(ev){ var m = ev.data; if (m && m.reply && wait[m.id]) { var f = wait[m.id]; delete wait[m.id]; f(m); } });
  window.chrome.webview.addEventListener('message', function(ev){
    var m = ev.data; if (!m || !m.toast) return;  // vastaukset käsitellään window.hostCall-funktiossa
    var d = document.getElementById('hostToast');
    if (!d) {
      var css = document.createElement('style'); css.textContent = '@media print{#hostToast{display:none!important}}'; document.head.appendChild(css);
      d = document.createElement('div'); d.id = 'hostToast';
      d.style.cssText = 'position:fixed;left:50%;bottom:28px;transform:translateX(-50%);z-index:99999;background:rgba(22,19,30,.95);color:#fff;font:600 13px Segoe UI,sans-serif;padding:11px 20px;border-radius:12px;border:1px solid rgba(255,255,255,.16);box-shadow:0 12px 34px rgba(0,0,0,.55);pointer-events:none;transition:opacity .35s;opacity:0';
      document.body.appendChild(d);
    }
    d.textContent = '✔  ' + m.toast; d.style.opacity = '1';
    clearTimeout(t); t = setTimeout(function(){ d.style.opacity = '0'; }, 3200);
  });
})();";
    }
}

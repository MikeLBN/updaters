// Libre Hardware Monitor Updater: updates a portable Libre Hardware Monitor from the latest GitHub release
// (LibreHardwareMonitor/LibreHardwareMonitor). Put the exe in your LHM folder (or choose the folder in the window).
// Your settings (LibreHardwareMonitor.config) are never touched. Keeps the build you have: the regular one
// (.NET Framework) or the .NET 10 one. Runs as administrator, because LHM does, and restarts LHM if it was running.
//
// Silent mode (no window, e.g. for Task Scheduler):
//   "Libre Hardware Monitor Updater.exe" --silent [--force] [--keep-backup] [--folder "D:\LibreHardwareMonitor"]
//   --force        close a running LHM instead of skipping the update
//   --keep-backup  keep the old version in _backup
//   --folder       LHM folder (default: the one chosen in the window, else the exe's folder)
// Results go to LhmUpdater.log next to the exe. Exit codes: 0 up to date/updated, 1 error, 2 skipped (LHM running).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Libre Hardware Monitor Updater")]
[assembly: AssemblyProduct("Libre Hardware Monitor Updater")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase)))
        {
            string folder = null;
            for (int i = 0; i < args.Length - 1; i++) if (args[i].Equals("--folder", StringComparison.OrdinalIgnoreCase)) folder = args[i + 1];
            return new UpdaterForm().Silent(Has(args, "--force"), Has(args, "--keep-backup"), folder);
        }
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new UpdaterForm());
        return 0;
    }

    static bool Has(string[] args, string a) { return args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase)); }
}

class UpdaterForm : Form
{
    static readonly Color Bg = Hex("#1C1C1E"), Card = Hex("#2C2C2E"), Ctrl = Hex("#3A3A3C"), Txt = Hex("#F2F2F7"),
                          Sub = Hex("#AEAEB2"), Faint = Hex("#8E8E93"), Accent = Hex("#0A84FF"), Green = Hex("#30D158"), Red = Hex("#FF453A");
    static Color Hex(string h) { return ColorTranslator.FromHtml(h); }

    readonly string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    string folderFile { get { return Path.Combine(exeDir, "LhmUpdater.txt"); } }
    string dir;
    Dictionary<string, object> release;

    readonly Label folderLbl = new Label(), instLbl = new Label(), latestLbl = new Label(), statusLbl = new Label();
    readonly Button browseBtn = new Button(), updateBtn = new Button();
    readonly CheckBox keepBox = new CheckBox();
    readonly Panel barTrack = new Panel(), barFill = new Panel();

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    public UpdaterForm()
    {
        Text = "Libre Hardware Monitor Updater";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Font = new Font("Segoe UI", 9.75f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg; ForeColor = Txt;
        ClientSize = new Size(460, 286);

        dir = File.Exists(folderFile) ? File.ReadAllText(folderFile).Trim() : exeDir;

        Controls.Add(Caps("FOLDER", 20, 16));
        var folderBox = new Panel { BackColor = Card, Bounds = new Rectangle(20, 36, 318, 30) };
        folderLbl.Bounds = new Rectangle(8, 0, 304, 30); folderLbl.TextAlign = ContentAlignment.MiddleLeft; folderLbl.AutoEllipsis = true;
        folderBox.Controls.Add(folderLbl);
        Controls.Add(folderBox);
        Style(browseBtn, "Change…", Ctrl, new Rectangle(346, 36, 94, 30));
        browseBtn.Click += delegate { PickFolder(); };

        Controls.Add(VersionCard("INSTALLED", instLbl, 20));
        Controls.Add(VersionCard("LATEST ON GITHUB", latestLbl, 236));

        keepBox.Text = "Keep a copy of the old version (in _backup)";
        keepBox.Bounds = new Rectangle(20, 166, 420, 24);
        keepBox.ForeColor = Txt;
        Controls.Add(keepBox);

        barTrack.BackColor = Ctrl; barTrack.Bounds = new Rectangle(20, 202, 420, 5);
        barFill.BackColor = Accent; barFill.Bounds = new Rectangle(0, 0, 0, 5);
        barTrack.Controls.Add(barFill);
        Controls.Add(barTrack);

        statusLbl.Bounds = new Rectangle(20, 222, 300, 44); statusLbl.ForeColor = Sub; statusLbl.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(statusLbl);
        Style(updateBtn, "Update", Accent, new Rectangle(330, 228, 110, 34));
        updateBtn.ForeColor = Color.White;
        updateBtn.Font = new Font(Font, FontStyle.Bold);
        updateBtn.Enabled = false;
        updateBtn.Click += delegate { RunUpdate(); };

        Shown += async delegate
        {
            statusLbl.Text = "Checking GitHub…";
            try { release = await Task.Run(() => FetchLatest()); }
            catch (Exception e) { statusLbl.Text = "Couldn't reach GitHub: " + e.Message; statusLbl.ForeColor = Red; }
            Refresh2();
        };
        Refresh2();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }   // dark title bar
    }

    Label Caps(string t, int x, int y)
    {
        return new Label { Text = t, Location = new Point(x, y), AutoSize = true, ForeColor = Faint, Font = new Font("Segoe UI", 8f, FontStyle.Bold) };
    }

    Panel VersionCard(string title, Label value, int x)
    {
        var p = new Panel { BackColor = Card, Bounds = new Rectangle(x, 82, 204, 70) };
        p.Controls.Add(Caps(title, 12, 10));
        value.Bounds = new Rectangle(10, 28, 190, 36);
        value.Font = new Font("Segoe UI Semibold", 17f);
        value.ForeColor = Txt;
        p.Controls.Add(value);
        return p;
    }

    void Style(Button b, string text, Color back, Rectangle r)
    {
        b.Text = text; b.Bounds = r; b.BackColor = back; b.ForeColor = Txt;
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0; b.Cursor = Cursors.Hand;
        Controls.Add(b);
    }

    void SetBar(double f) { barFill.Width = (int)(barTrack.Width * Math.Max(0, Math.Min(1, f))); }

    // ---- state ------------------------------------------------------------------------------------

    string ExePath { get { return Path.Combine(dir, "LibreHardwareMonitor.exe"); } }

    /// <summary>"net" for the .NET 10 build (has a runtimeconfig.json), "" for the regular .NET Framework build.</summary>
    string Arch { get { return File.Exists(Path.Combine(dir, "LibreHardwareMonitor.runtimeconfig.json")) ? "net" : ""; } }

    static Version Norm(string s)
    {
        var m = Regex.Match(s ?? "", @"\d+(\.\d+){1,3}");
        if (!m.Success) return null;
        var p = m.Value.Split(new[] { '.' }).ToList();
        while (p.Count < 4) p.Add("0");
        return new Version(string.Join(".", p));
    }
    static string Short(Version v) { return v == null ? "—" : v.Revision > 0 ? v.ToString(4) : v.ToString(3); }

    Version Installed()
    {
        if (!File.Exists(ExePath)) return null;
        var vi = FileVersionInfo.GetVersionInfo(ExePath);
        var v = Norm(vi.ProductVersion) ?? Norm(vi.FileVersion);
        string dll = Path.Combine(dir, "LibreHardwareMonitor.dll");
        if ((v == null || v.Major == 0 && v.Minor == 0) && File.Exists(dll))
        {
            var dv = FileVersionInfo.GetVersionInfo(dll);
            v = Norm(dv.ProductVersion) ?? Norm(dv.FileVersion) ?? v;
        }
        return v ?? new Version(0, 0, 0, 0);
    }

    Version Latest { get { return release == null ? null : Norm(Convert.ToString(release["tag_name"])); } }

    void Refresh2()
    {
        folderLbl.Text = dir;
        var inst = Installed();
        instLbl.Text = File.Exists(ExePath) ? Short(inst) : "Not found";
        latestLbl.Text = Short(Latest);
        updateBtn.Enabled = release != null;
        if (release == null) return;
        if (inst == null) { updateBtn.Text = "Install"; statusLbl.Text = "Libre Hardware Monitor will be installed into this folder."; }
        else if (inst >= Latest) { updateBtn.Text = "Reinstall"; statusLbl.Text = "You have the latest version."; }
        else { updateBtn.Text = "Update"; statusLbl.Text = "A new version is available."; }
        statusLbl.ForeColor = Sub;
    }

    void PickFolder()
    {
        using (var d = new FolderBrowserDialog { Description = "Choose your Libre Hardware Monitor folder", SelectedPath = dir })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            dir = d.SelectedPath;
            try { File.WriteAllText(folderFile, dir); } catch { }
            Refresh2();
        }
    }

    // ---- GitHub ------------------------------------------------------------------------------------

    static HttpWebRequest Req(string url)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "LHM-portable-updater";
        r.Timeout = 20000;
        return r;
    }

    static Dictionary<string, object> FetchLatest()
    {
        using (var resp = Req("https://api.github.com/repos/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest").GetResponse())
        using (var rd = new StreamReader(resp.GetResponseStream()))
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(rd.ReadToEnd());
    }

    // ---- update ------------------------------------------------------------------------------------

    Dictionary<string, object> FindAsset(string arch)
    {
        foreach (var o in (IEnumerable)release["assets"])
        {
            var a = o as Dictionary<string, object>;
            if (a != null && Regex.IsMatch(Convert.ToString(a["name"]), arch == "net" ? @"^LibreHardwareMonitor\.NET\.\d+\.zip$" : @"^LibreHardwareMonitor\.zip$", RegexOptions.IgnoreCase)) return a;
        }
        return null;
    }

    public int Silent(bool force, bool keep, string folder)
    {
        if (!string.IsNullOrEmpty(folder)) dir = folder;
        try
        {
            release = FetchLatest();
            var inst = Installed();
            if (inst != null && inst >= Latest) { Log("Up to date (" + Short(inst) + ") in " + dir); return 0; }
            var asset = FindAsset(Arch);
            if (asset == null) { Log("Error: no matching build zip in release " + Short(Latest)); return 1; }
            var running = Running();
            if (running.Count > 0 && !force) { Log("LHM is running, update to " + Short(Latest) + " skipped (use --force to close it)."); return 2; }
            Log(Short(inst) + " -> " + Short(Latest) + ": " + Install(asset, dir, keep, running, inst));
            return 0;
        }
        catch (Exception e) { Log("Error: " + e.Message); return 1; }
    }

    void Log(string line)
    {
        try { File.AppendAllText(Path.Combine(exeDir, "LhmUpdater.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine); } catch { }
    }

    async void RunUpdate()
    {
        string arch = Arch;
        var asset = FindAsset(arch);
        if (asset == null) { statusLbl.Text = "No " + (arch == "net" ? ".NET " : "regular ") + "build zip in this release."; return; }

        var running = Running();
        if (running.Count > 0 && MessageBox.Show(this, "Libre Hardware Monitor is running. Close it, update, and start it again?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        updateBtn.Enabled = browseBtn.Enabled = keepBox.Enabled = false;
        statusLbl.ForeColor = Sub;
        bool keep = keepBox.Checked;
        string folder = dir;
        var old = Installed();
        try
        {
            string msg = await Task.Run(() => Install(asset, folder, keep, running, old));
            statusLbl.Text = msg; statusLbl.ForeColor = Green; SetBar(1);
        }
        catch (Exception e) { statusLbl.Text = e.Message; statusLbl.ForeColor = Red; SetBar(0); }
        browseBtn.Enabled = keepBox.Enabled = true;
        var c = statusLbl.Text; var col = statusLbl.ForeColor;
        Refresh2();
        statusLbl.Text = c; statusLbl.ForeColor = col;
    }

    void Report(string text, double f)
    {
        if (!IsHandleCreated) return;   // silent mode: no window
        BeginInvoke(new Action(() => { statusLbl.Text = text; if (f >= 0) SetBar(f); }));
    }

    List<Process> Running()
    {
        var list = new List<Process>();
        string full = Path.GetFullPath(dir).TrimEnd(new[] { '\\' }) + "\\";
        foreach (var p in Process.GetProcessesByName("LibreHardwareMonitor"))
        {
            try { if (p.MainModule.FileName.StartsWith(full, StringComparison.OrdinalIgnoreCase)) list.Add(p); } catch { }
        }
        return list;
    }

    string Install(Dictionary<string, object> asset, string folder, bool keep, List<Process> running, Version old)
    {
        string work = Path.Combine(Path.GetTempPath(), "lhm-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            // download
            string zip = Path.Combine(work, "lhm.zip");
            using (var resp = Req(Convert.ToString(asset["browser_download_url"])).GetResponse())
            using (var s = resp.GetResponseStream())
            using (var f = File.Create(zip))
            {
                long total = resp.ContentLength > 0 ? resp.ContentLength : Convert.ToInt64(asset["size"]);
                var buf = new byte[262144]; long got = 0; int n; var sw = Stopwatch.StartNew();
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    f.Write(buf, 0, n); got += n;
                    if (sw.ElapsedMilliseconds > 120) { sw.Restart(); Report(string.Format("Downloading {0:0.0} of {1:0.0} MB", got / 1048576.0, total / 1048576.0), (double)got / total); }
                }
            }

            // checksum, when GitHub publishes one
            bool verified = false;
            object dg;
            string digest = asset.TryGetValue("digest", out dg) ? Convert.ToString(dg) : "";
            if (digest.StartsWith("sha256:"))
            {
                Report("Checking the download", -1);
                using (var sha = SHA256.Create()) using (var f = File.OpenRead(zip))
                    if (!BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").Equals(digest.Substring(7), StringComparison.OrdinalIgnoreCase))
                        throw new Exception("The download is damaged (SHA-256 mismatch). Nothing was changed.");
                verified = true;
            }

            Report("Unpacking", -1);
            string ex = Path.Combine(work, "x");
            ZipFile.ExtractToDirectory(zip, ex);
            string exe = Directory.GetFiles(ex, "LibreHardwareMonitor.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (exe == null) throw new Exception("LibreHardwareMonitor.exe isn't in the downloaded zip.");
            string src = Path.GetDirectoryName(exe);

            if (running.Count > 0)
            {
                Report("Closing Libre Hardware Monitor", -1);
                foreach (var p in running) { try { p.CloseMainWindow(); } catch { } }
                foreach (var p in running) { try { if (!p.WaitForExit(4000)) p.Kill(); p.WaitForExit(3000); } catch { } }
                System.Threading.Thread.Sleep(500);
            }

            // back up what gets replaced, copy, put the old files back if anything fails
            string backup = Path.Combine(work, "backup");
            var files = Directory.GetFiles(src, "*", SearchOption.AllDirectories).Where(p => !Path.GetFileName(p).Equals("LibreHardwareMonitor.config", StringComparison.OrdinalIgnoreCase)).ToList();
            int i = 0;
            try
            {
                foreach (var file in files)
                {
                    string rel = file.Substring(src.Length).TrimStart(new[] { '\\' });
                    string dst = Path.Combine(folder, rel);
                    if (File.Exists(dst))
                    {
                        string b = Path.Combine(backup, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(b));
                        File.Copy(dst, b, true);
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Copy(file, dst, true);
                    Report("Installing", (double)(++i) / files.Count);
                }
            }
            catch (Exception e)
            {
                CopyDir(backup, folder);
                throw new Exception("Copying failed, so the old version was put back. (" + e.Message + ")");
            }

            string note = "";
            if (keep && Directory.Exists(backup))
            {
                string k = Path.Combine(folder, "_backup", old != null ? Short(old) : "previous");
                if (Directory.Exists(k)) k += " " + DateTime.Now.ToString("yyyy-MM-dd HHmmss");
                CopyDir(backup, k);
                note = " Old version kept in _backup.";
            }
            if (running.Count > 0)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(Path.Combine(folder, "LibreHardwareMonitor.exe")) { WorkingDirectory = folder, UseShellExecute = true });
                    note += " Started it again.";
                }
                catch { note += " Couldn't start it again, so start it yourself."; }
            }
            return "Updated." + (verified ? " Download checked." : "") + note;
        }
        finally { try { Directory.Delete(work, true); } catch { } }
    }

    static void CopyDir(string src, string dst)
    {
        if (!Directory.Exists(src)) return;
        foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            string d = Path.Combine(dst, f.Substring(src.Length).TrimStart(new[] { '\\' }));
            Directory.CreateDirectory(Path.GetDirectoryName(d));
            try { File.Copy(f, d, true); } catch { }
        }
    }
}

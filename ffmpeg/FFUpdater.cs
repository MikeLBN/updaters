// FFmpeg Updater: updates a portable FFmpeg from the latest auto-build of FFmpeg-Builds/FFmpeg-Builds.
// Put the exe in your FFmpeg folder (or choose the folder in the window). Works with both layouts:
//   folder\bin\ffmpeg.exe (as in the zip: bin, doc, ...)  or  folder\ffmpeg.exe (just the exes).
//
// Silent mode (no window, e.g. for Task Scheduler):
//   "FFmpeg Updater.exe" --silent [--force] [--keep-backup] [--folder "D:\FFmpeg"] [--build ffmpeg-master-latest-win64-gpl.zip]
//   --force        stop a running ffmpeg/ffprobe/ffplay from this folder instead of skipping the update
//   --keep-backup  keep the old files in _backup
//   --folder       FFmpeg folder (default: the one chosen in the window, else the exe's folder)
//   --build        which zip to install (default: the one chosen in the window, else master win64 gpl)
// Results go to FFUpdater.log next to the exe. Exit codes: 0 up to date/updated, 1 error, 2 skipped (FFmpeg running).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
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

[assembly: AssemblyTitle("FFmpeg Updater")]
[assembly: AssemblyProduct("FFmpeg Updater")]
[assembly: AssemblyVersion("1.0.0.0")]

static class Program
{
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static int Main(string[] args)
    {
        if (Has(args, "--silent"))
        {
            var f = new UpdaterForm();
            return f.Silent(Has(args, "--force"), Has(args, "--keep-backup"), Arg(args, "--folder"), Arg(args, "--build"));
        }
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new UpdaterForm());
        return 0;
    }

    static bool Has(string[] args, string a) { return args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase)); }
    static string Arg(string[] args, string a)
    {
        for (int i = 0; i < args.Length - 1; i++) if (args[i].Equals(a, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}

class UpdaterForm : Form
{
    static readonly Color Bg = Hex("#1C1C1E"), Card = Hex("#2C2C2E"), Ctrl = Hex("#3A3A3C"), Txt = Hex("#F2F2F7"),
                          Sub = Hex("#AEAEB2"), Faint = Hex("#8E8E93"), Accent = Hex("#0A84FF"), Green = Hex("#30D158"), Red = Hex("#FF453A");
    static Color Hex(string h) { return ColorTranslator.FromHtml(h); }

    readonly string exeDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
    string settingsFile { get { return Path.Combine(exeDir, "FFUpdater.txt"); } }
    string dir, build;
    bool filling;
    Dictionary<string, object> release;

    readonly Label folderLbl = new Label(), instLbl = new Label(), instSub = new Label(), latestLbl = new Label(), latestSub = new Label(), statusLbl = new Label();
    readonly Button browseBtn = new Button(), updateBtn = new Button();
    readonly ComboBox buildBox = new ComboBox();
    readonly CheckBox keepBox = new CheckBox();
    readonly Panel barTrack = new Panel(), barFill = new Panel();

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);

    public UpdaterForm()
    {
        Text = "FFmpeg Updater";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Font = new Font("Segoe UI", 9.75f);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg; ForeColor = Txt;
        ClientSize = new Size(460, 360);

        // settings: line 1 folder, line 2 build
        dir = exeDir;
        try
        {
            if (File.Exists(settingsFile))
            {
                var lines = File.ReadAllLines(settingsFile);
                if (lines.Length > 0 && lines[0].Trim().Length > 0) dir = lines[0].Trim();
                if (lines.Length > 1 && lines[1].Trim().Length > 0) build = lines[1].Trim();
            }
        }
        catch { }
        if (string.IsNullOrEmpty(build)) build = DefaultBuild();

        Controls.Add(Caps("FOLDER", 20, 16));
        var folderBox = new Panel { BackColor = Card, Bounds = new Rectangle(20, 36, 318, 30) };
        folderLbl.Bounds = new Rectangle(8, 0, 304, 30); folderLbl.TextAlign = ContentAlignment.MiddleLeft; folderLbl.AutoEllipsis = true;
        folderBox.Controls.Add(folderLbl);
        Controls.Add(folderBox);
        Style(browseBtn, "Change…", Ctrl, new Rectangle(346, 36, 94, 30));
        browseBtn.Click += delegate { PickFolder(); };

        Controls.Add(VersionCard("INSTALLED BUILD", instLbl, instSub, 20));
        Controls.Add(VersionCard("LATEST BUILD", latestLbl, latestSub, 236));

        Controls.Add(Caps("BUILD", 20, 180));
        buildBox.Bounds = new Rectangle(20, 200, 420, 28);
        buildBox.DropDownStyle = ComboBoxStyle.DropDownList;
        buildBox.FlatStyle = FlatStyle.Flat;
        buildBox.BackColor = Card; buildBox.ForeColor = Txt;
        buildBox.Items.Add(build); buildBox.SelectedIndex = 0;
        buildBox.SelectedIndexChanged += delegate { if (filling || buildBox.SelectedItem == null) return; build = (string)buildBox.SelectedItem; SaveSettings(); Refresh2(); };
        Controls.Add(buildBox);

        keepBox.Text = "Keep a copy of the old version (in _backup)";
        keepBox.Bounds = new Rectangle(20, 238, 420, 24);
        keepBox.ForeColor = Txt;
        Controls.Add(keepBox);

        barTrack.BackColor = Ctrl; barTrack.Bounds = new Rectangle(20, 276, 420, 5);
        barFill.BackColor = Accent; barFill.Bounds = new Rectangle(0, 0, 0, 5);
        barTrack.Controls.Add(barFill);
        Controls.Add(barTrack);

        statusLbl.Bounds = new Rectangle(20, 296, 300, 44); statusLbl.ForeColor = Sub; statusLbl.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(statusLbl);
        Style(updateBtn, "Update", Accent, new Rectangle(330, 302, 110, 34));
        updateBtn.ForeColor = Color.White;
        updateBtn.Font = new Font(Font, FontStyle.Bold);
        updateBtn.Enabled = false;
        updateBtn.Click += delegate { RunUpdate(); };

        Shown += async delegate
        {
            statusLbl.Text = "Checking GitHub…";
            try { release = await Task.Run(() => FetchLatest()); FillBuilds(); }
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

    Panel VersionCard(string title, Label value, Label sub, int x)
    {
        var p = new Panel { BackColor = Card, Bounds = new Rectangle(x, 82, 204, 84) };
        p.Controls.Add(Caps(title, 12, 10));
        value.Bounds = new Rectangle(10, 28, 190, 32);
        value.Font = new Font("Segoe UI Semibold", 15f);
        value.ForeColor = Txt;
        sub.Bounds = new Rectangle(12, 60, 186, 18);
        sub.ForeColor = Sub; sub.AutoEllipsis = true;
        p.Controls.Add(value);
        p.Controls.Add(sub);
        return p;
    }

    void Style(Button b, string text, Color back, Rectangle r)
    {
        b.Text = text; b.Bounds = r; b.BackColor = back; b.ForeColor = Txt;
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderSize = 0; b.Cursor = Cursors.Hand;
        Controls.Add(b);
    }

    void SetBar(double f) { barFill.Width = (int)(barTrack.Width * Math.Max(0, Math.Min(1, f))); }

    void SaveSettings()
    {
        try { File.WriteAllLines(settingsFile, new[] { dir, build }); } catch { }
    }

    // ---- installed build ----------------------------------------------------------------------

    string BinDir { get { return Path.Combine(dir, "bin"); } }
    bool Flat { get { return !File.Exists(Path.Combine(BinDir, "ffmpeg.exe")) && File.Exists(Path.Combine(dir, "ffmpeg.exe")); } }
    string FfmpegExe
    {
        get
        {
            string b = Path.Combine(BinDir, "ffmpeg.exe"), f = Path.Combine(dir, "ffmpeg.exe");
            return File.Exists(b) ? b : File.Exists(f) ? f : null;
        }
    }

    /// <summary>The installed variant (shared or not, arm64 or not) as the default master build.</summary>
    string DefaultBuild()
    {
        bool arm = string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432"), "ARM64", StringComparison.OrdinalIgnoreCase);
        bool shared = false;
        try { string exe = FfmpegExe; shared = exe != null && Directory.GetFiles(Path.GetDirectoryName(exe), "avcodec-*.dll").Length > 0; } catch { }
        return "ffmpeg-master-latest-" + (arm ? "winarm64" : "win64") + "-gpl" + (shared ? "-shared" : "") + ".zip";
    }

    /// <summary>First line of "ffmpeg -version", run without a window.</summary>
    string VersionLine()
    {
        string exe = FfmpegExe;
        if (exe == null) return null;
        try
        {
            var psi = new ProcessStartInfo(exe, "-version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (var p = Process.Start(psi))
            {
                string line = p.StandardOutput.ReadLine();
                p.WaitForExit(5000);
                return line;
            }
        }
        catch { return null; }
    }

    // "ffmpeg version N-118000-g1234abcd-20261130 Copyright ..." → N-118000-g1234abcd-20261130
    static string VersionToken(string line)
    {
        var m = Regex.Match(line ?? "", @"version\s+(\S+)");
        return m.Success ? m.Groups[1].Value : null;
    }

    static DateTime? DateIn(string s, string pattern, string format)
    {
        var m = Regex.Match(s ?? "", pattern);
        DateTime d;
        if (m.Success && DateTime.TryParseExact(m.Groups[1].Value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
        return null;
    }

    static DateTime? InstalledDate(string versionLine) { return DateIn(VersionToken(versionLine), @"-(20\d{6})(?:\D|$)", "yyyyMMdd"); }

    DateTime? LatestDate
    {
        get
        {
            if (release == null) return null;
            // "Latest Auto-Build (2026-11-30 12:45)"
            var d = DateIn(Convert.ToString(release["name"]), @"(\d{4}-\d{2}-\d{2})", "yyyy-MM-dd");
            if (d != null) return d;
            DateTime p;
            object o;
            if (release.TryGetValue("published_at", out o) && DateTime.TryParse(Convert.ToString(o), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out p)) return p.Date;
            return null;
        }
    }

    static string Show(DateTime? d) { return d == null ? "—" : d.Value.ToString("d MMM yyyy", CultureInfo.InvariantCulture); }

    void Refresh2()
    {
        folderLbl.Text = dir;
        string line = VersionLine();
        var inst = InstalledDate(line);
        bool exists = FfmpegExe != null;
        instLbl.Text = exists ? (inst != null ? Show(inst) : "Unknown") : "Not found";
        instSub.Text = exists ? (VersionToken(line) ?? "") : "";
        latestLbl.Text = Show(LatestDate);
        latestSub.Text = build;
        updateBtn.Enabled = release != null && FindAsset(build) != null;
        if (release == null) return;
        statusLbl.ForeColor = Sub;
        if (FindAsset(build) == null) { statusLbl.Text = "This build isn't in the latest release. Choose another one."; return; }
        if (!exists) { updateBtn.Text = "Install"; statusLbl.Text = "FFmpeg will be installed into this folder."; }
        else if (inst != null && LatestDate != null && inst.Value.Date >= LatestDate.Value.Date) { updateBtn.Text = "Reinstall"; statusLbl.Text = "You have the latest build."; }
        else { updateBtn.Text = "Update"; statusLbl.Text = "A newer build is available."; }
    }

    void FillBuilds()
    {
        var names = new List<string>();
        foreach (var o in (IEnumerable)release["assets"])
        {
            var a = o as Dictionary<string, object>;
            if (a == null) continue;
            string n = Convert.ToString(a["name"]);
            if (Regex.IsMatch(n, @"^ffmpeg-.*-win(64|arm64)-.*\.zip$", RegexOptions.IgnoreCase)) names.Add(n);
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(build)) names.Insert(0, build);
        filling = true;
        buildBox.Items.Clear();
        foreach (var n in names) buildBox.Items.Add(n);
        buildBox.SelectedItem = build;
        filling = false;
    }

    void PickFolder()
    {
        using (var d = new FolderBrowserDialog { Description = "Choose your FFmpeg folder", SelectedPath = dir })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            dir = d.SelectedPath;
            SaveSettings();
            Refresh2();
        }
    }

    // ---- GitHub -------------------------------------------------------------------------------

    static HttpWebRequest Req(string url)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var r = (HttpWebRequest)WebRequest.Create(url);
        r.UserAgent = "FFmpeg-portable-updater";
        r.Timeout = 20000;
        return r;
    }

    static Dictionary<string, object> FetchLatest()
    {
        using (var resp = Req("https://api.github.com/repos/FFmpeg-Builds/FFmpeg-Builds/releases/latest").GetResponse())
        using (var rd = new StreamReader(resp.GetResponseStream()))
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(rd.ReadToEnd());
    }

    Dictionary<string, object> FindAsset(string name)
    {
        if (release == null) return null;
        foreach (var o in (IEnumerable)release["assets"])
        {
            var a = o as Dictionary<string, object>;
            if (a != null && string.Equals(Convert.ToString(a["name"]), name, StringComparison.OrdinalIgnoreCase)) return a;
        }
        return null;
    }

    // ---- silent mode --------------------------------------------------------------------------

    public int Silent(bool force, bool keep, string folder, string buildName)
    {
        if (!string.IsNullOrEmpty(folder)) dir = folder;
        if (!string.IsNullOrEmpty(buildName)) build = buildName;
        try
        {
            release = FetchLatest();
            var asset = FindAsset(build);
            if (asset == null) { Log("Error: " + build + " isn't in the latest release."); return 1; }
            var inst = InstalledDate(VersionLine());
            if (FfmpegExe != null && inst != null && LatestDate != null && inst.Value.Date >= LatestDate.Value.Date)
            {
                Log("Up to date (" + Show(inst) + ") in " + dir);
                return 0;
            }
            var running = Running();
            if (running.Count > 0 && !force) { Log("FFmpeg is running from " + dir + ", update skipped (use --force to stop it)."); return 2; }
            Log(Show(inst) + " -> " + Show(LatestDate) + ": " + Install(asset, dir, Flat, keep, running, inst));
            return 0;
        }
        catch (Exception e) { Log("Error: " + e.Message); return 1; }
    }

    void Log(string line)
    {
        try { File.AppendAllText(Path.Combine(exeDir, "FFUpdater.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine); } catch { }
    }

    // ---- update -------------------------------------------------------------------------------

    async void RunUpdate()
    {
        var asset = FindAsset(build);
        if (asset == null) return;

        var running = Running();
        if (running.Count > 0 && MessageBox.Show(this, "ffmpeg, ffprobe or ffplay is running from this folder (maybe an encode). Stop it and update?", Text,
                                                 MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        updateBtn.Enabled = browseBtn.Enabled = keepBox.Enabled = buildBox.Enabled = false;
        statusLbl.ForeColor = Sub;
        bool keep = keepBox.Checked, flat = Flat;
        string folder = dir;
        var old = InstalledDate(VersionLine());
        try
        {
            string msg = await Task.Run(() => Install(asset, folder, flat, keep, running, old));
            statusLbl.Text = msg; statusLbl.ForeColor = Green; SetBar(1);
        }
        catch (Exception e) { statusLbl.Text = e.Message; statusLbl.ForeColor = Red; SetBar(0); }
        browseBtn.Enabled = keepBox.Enabled = buildBox.Enabled = true;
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
        foreach (var name in new[] { "ffmpeg", "ffprobe", "ffplay" })
            foreach (var p in Process.GetProcessesByName(name))
            {
                try { if (p.MainModule.FileName.StartsWith(full, StringComparison.OrdinalIgnoreCase)) list.Add(p); } catch { }
            }
        return list;
    }

    string Install(Dictionary<string, object> asset, string folder, bool flat, bool keep, List<Process> running, DateTime? old)
    {
        string work = Path.Combine(Path.GetTempPath(), "ff-update-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            // download
            string zip = Path.Combine(work, "ffmpeg.zip");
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
            string exe = Directory.GetFiles(ex, "ffmpeg.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (exe == null) throw new Exception("ffmpeg.exe isn't in the downloaded zip.");
            string bin = Path.GetDirectoryName(exe);
            string root = string.Equals(Path.GetFileName(bin), "bin", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(bin) : bin;
            string src = flat ? bin : root;   // flat install: only the exes (and DLLs of shared builds)

            if (running.Count > 0)
            {
                Report("Stopping FFmpeg", -1);
                foreach (var p in running) { try { p.Kill(); p.WaitForExit(3000); } catch { } }
                System.Threading.Thread.Sleep(300);
            }

            // back up what gets replaced, copy, put the old files back if anything fails
            string backup = Path.Combine(work, "backup");
            var files = Directory.GetFiles(src, "*", SearchOption.AllDirectories).ToList();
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
                string k = Path.Combine(folder, "_backup", old != null ? old.Value.ToString("yyyy-MM-dd") : "previous");
                if (Directory.Exists(k)) k += " " + DateTime.Now.ToString("HHmmss");
                CopyDir(backup, k);
                note = " Old version kept in _backup.";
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

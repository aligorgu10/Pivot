// Pivot kurulum programı. Her Windows 10/11'de bulunan .NET Framework 4.x ile çalışır (ek bir şey kurmak gerekmez).
// Yönetici izni İSTEMEZ: sadece kullanıcının kendi klasörüne (%LOCALAPPDATA%\Programs\Pivot) kurar,
// kayıt defterinde sadece HKEY_CURRENT_USER kullanır.
//   PivotKurulum.exe            → kurulum penceresi
//   Kaldir.exe /uninstall       → kaldırma (kurulumda program klasörüne kopyalanır)
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PivotSetup
{
    internal static class Program
    {
        internal const string AppName = "Pivot";
        internal const string Version = "1.0.0";
        internal const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Pivot";

        internal static string InstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Pivot"); }
        }
        internal static string ExePath { get { return Path.Combine(InstallDir, "Pivot.exe"); } }
        internal static string UninstallerPath { get { return Path.Combine(InstallDir, "Kaldir.exe"); } }
        internal static string StartMenuLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Pivot.lnk"); }
        }
        internal static string DesktopLink
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Pivot.lnk"); }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Kaldir.exe: aynı kaynak koddan, içine Pivot.exe gömülmeden derlenen küçük kaldırma programı
            bool uninstall = (args.Length > 0 && args[0].Trim().ToLowerInvariant() == "/uninstall")
                             || Path.GetFileNameWithoutExtension(Application.ExecutablePath).ToLowerInvariant() == "kaldir";
            if (uninstall) Uninstaller.Run();
            else if (Assembly.GetExecutingAssembly().GetManifestResourceStream("Pivot.exe") == null)
                MessageBox.Show("Bu dosya sadece Pivot'u kaldırmak içindir. Kurmak için PivotKurulum.exe'yi aç.", "Pivot");
            else Application.Run(new SetupForm());
        }

        /// <summary>Pivot açıksa kullanıcıdan düzgünce kapatmasını ister (zorla kapatmak ayarların geri alınmasını atlar).</summary>
        internal static bool EnsurePivotClosed(IWin32Window owner)
        {
            while (true)
            {
                Process[] running = Process.GetProcessesByName("Pivot");
                if (running.Length == 0) return true;
                var r = MessageBox.Show(owner,
                    "Pivot şu an açık.\n\nSaatin yanındaki Pivot simgesine sağ tıklayıp \"Çıkış\" de, sonra \"Yeniden Dene\"ye bas.\n" +
                    "(Pivot düzgün kapanınca değiştirdiği ayarları eski haline getirir.)",
                    "Pivot", MessageBoxButtons.RetryCancel, MessageBoxIcon.Information);
                if (r != DialogResult.Retry) return false;
                Thread.Sleep(500);
            }
        }

        /// <summary>Windows'un kendi kısayol oluşturucusu (WScript.Shell) ile .lnk yapar.</summary>
        internal static void CreateShortcut(string linkPath, string target, string workDir, string description)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { linkPath });
            Type lt = link.GetType();
            lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { target });
            lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { workDir });
            lt.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { description });
            lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, link, new object[] { target + ",0" });
            lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly CheckBox _desktop = new CheckBox();
        private readonly CheckBox _launch = new CheckBox();
        private readonly Button _install = new Button();
        private readonly Button _cancel = new Button();
        private readonly Label _status = new Label();
        private readonly ProgressBar _bar = new ProgressBar();

        private static readonly Color Bg = Color.FromArgb(0x1B, 0x18, 0x26);
        private static readonly Color Card = Color.FromArgb(0x26, 0x22, 0x33);
        private static readonly Color Accent = Color.FromArgb(0xA9, 0x7B, 0xFF);
        private static readonly Color Muted = Color.FromArgb(0xB9, 0xAE, 0xCF);

        public SetupForm()
        {
            Text = "Pivot Kurulum";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(520, 350);
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            var icon = new PictureBox { Location = new Point(28, 26), Size = new Size(64, 64), SizeMode = PictureBoxSizeMode.StretchImage };
            try { icon.Image = Icon.ExtractAssociatedIcon(Application.ExecutablePath).ToBitmap(); } catch { }
            var title = new Label { Text = "Pivot", Font = new Font("Segoe UI Semibold", 22f), AutoSize = true, Location = new Point(104, 22) };
            var sub = new Label
            {
                Text = "Oyuncular için hepsi bir arada yardımcı · sürüm " + Program.Version,
                ForeColor = Muted, AutoSize = true, Location = new Point(108, 66)
            };

            var info = new Label
            {
                Text = "Pivot bilgisayarına kurulacak:\n" + Program.InstallDir +
                       "\n\nYönetici izni gerekmez. .NET kurmana gerek yok. Oyunlara dokunmaz.",
                ForeColor = Muted, Location = new Point(28, 104), Size = new Size(464, 104), BackColor = Card, Padding = new Padding(10)
            };

            _desktop.Text = "Masaüstüne kısayol koy";
            _desktop.Checked = true;
            _desktop.AutoSize = true;
            _desktop.Location = new Point(30, 222);
            _launch.Text = "Kurulum bitince Pivot'u aç";
            _launch.Checked = true;
            _launch.AutoSize = true;
            _launch.Location = new Point(30, 248);

            _bar.Location = new Point(28, 290);
            _bar.Size = new Size(240, 8);
            _bar.Visible = false;
            _status.Location = new Point(28, 302);
            _status.Size = new Size(260, 40);
            _status.ForeColor = Muted;

            _install.Text = "Kur";
            _install.Size = new Size(110, 38);
            _install.Location = new Point(382, 294);
            _install.FlatStyle = FlatStyle.Flat;
            _install.FlatAppearance.BorderSize = 0;
            _install.BackColor = Accent;
            _install.ForeColor = Color.FromArgb(0x12, 0x06, 0x1F);
            _install.Font = new Font("Segoe UI Semibold", 10.5f);
            _install.Click += delegate { Install(); };

            _cancel.Text = "Vazgeç";
            _cancel.Size = new Size(90, 38);
            _cancel.Location = new Point(284, 294);
            _cancel.FlatStyle = FlatStyle.Flat;
            _cancel.FlatAppearance.BorderColor = Color.FromArgb(0x3A, 0x32, 0x49);
            _cancel.BackColor = Card;
            _cancel.Click += delegate { Close(); };

            AcceptButton = _install;
            CancelButton = _cancel;
            Controls.AddRange(new Control[] { icon, title, sub, info, _desktop, _launch, _bar, _status, _install, _cancel });

            if (File.Exists(Program.ExePath)) _install.Text = "Güncelle";
        }

        private void Install()
        {
            if (!Program.EnsurePivotClosed(this)) return;
            _install.Enabled = _cancel.Enabled = false;
            _bar.Visible = true;
            _bar.Style = ProgressBarStyle.Marquee;
            _status.Text = "Kuruluyor…";
            Refresh();

            try
            {
                Directory.CreateDirectory(Program.InstallDir);

                // 1) Pivot.exe (bu kurulum dosyasının içinde gömülü)
                string tmp = Program.ExePath + ".yeni";
                using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream("Pivot.exe"))
                {
                    if (src == null) throw new InvalidOperationException("Kurulum dosyası bozuk (Pivot.exe bulunamadı).");
                    using (FileStream dst = File.Create(tmp))
                    {
                        byte[] buf = new byte[1 << 20];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            dst.Write(buf, 0, n);
                            Application.DoEvents();
                        }
                    }
                }
                if (File.Exists(Program.ExePath)) File.Delete(Program.ExePath);
                File.Move(tmp, Program.ExePath);

                // Eski (çok dosyalı) sürümden kalanlar: artık hepsi Pivot.exe'nin içinde
                foreach (string pattern in new[] { "*.dll", "*.pdb", "Pivot.deps.json", "Pivot.runtimeconfig.json" })
                    foreach (string f in Directory.GetFiles(Program.InstallDir, pattern))
                        try { File.Delete(f); } catch { }
                try
                {
                    string rt = Path.Combine(Program.InstallDir, "runtimes");
                    if (Directory.Exists(rt)) Directory.Delete(rt, true);
                }
                catch { }

                // 2) Kaldırma programı (küçük, ayrı derlenmiş; bu dosyanın içinde gömülü)
                using (Stream src = Assembly.GetExecutingAssembly().GetManifestResourceStream("Kaldir.exe"))
                {
                    if (src == null) throw new InvalidOperationException("Kurulum dosyası bozuk (Kaldir.exe bulunamadı).");
                    using (FileStream dst = File.Create(Program.UninstallerPath)) src.CopyTo(dst);
                }

                // 3) Kısayollar
                Program.CreateShortcut(Program.StartMenuLink, Program.ExePath, Program.InstallDir, "Pivot");
                if (_desktop.Checked) Program.CreateShortcut(Program.DesktopLink, Program.ExePath, Program.InstallDir, "Pivot");
                else if (File.Exists(Program.DesktopLink)) File.Delete(Program.DesktopLink);

                // 4) Windows "Uygulamalar" listesinde görünsün (sadece HKCU)
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(Program.UninstallKey))
                {
                    k.SetValue("DisplayName", "Pivot");
                    k.SetValue("DisplayVersion", Program.Version);
                    k.SetValue("Publisher", "Pivot");
                    k.SetValue("DisplayIcon", Program.ExePath);
                    k.SetValue("InstallLocation", Program.InstallDir);
                    k.SetValue("UninstallString", "\"" + Program.UninstallerPath + "\" /uninstall");
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    k.SetValue("EstimatedSize", (int)(new FileInfo(Program.ExePath).Length / 1024), RegistryValueKind.DWord);
                }

                _bar.Visible = false;
                _status.Text = "✓ Kurulum tamamlandı.";
                if (_launch.Checked)
                    Process.Start(new ProcessStartInfo(Program.ExePath) { WorkingDirectory = Program.InstallDir, UseShellExecute = true });
                MessageBox.Show(this, "Pivot kuruldu. Başlat menüsünden ya da masaüstündeki kısayoldan açabilirsin.",
                    "Pivot", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                _bar.Visible = false;
                _status.Text = "✗ Kurulamadı.";
                MessageBox.Show(this, "Kurulum tamamlanamadı:\n" + ex.Message, "Pivot", MessageBoxButtons.OK, MessageBoxIcon.Error);
                _install.Enabled = _cancel.Enabled = true;
            }
        }
    }

    internal static class Uninstaller
    {
        public static void Run()
        {
            if (MessageBox.Show("Pivot bilgisayarından kaldırılsın mı?", "Pivot", MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                != DialogResult.Yes) return;
            if (!Program.EnsurePivotClosed(null)) return;

            bool deleteSettings = MessageBox.Show(
                "Ayarların ve profillerin de silinsin mi?\n(Hayır dersen tekrar kurduğunda kaldığın yerden devam edersin.)",
                "Pivot", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;

            TryDelete(Program.StartMenuLink);
            TryDelete(Program.DesktopLink);
            TryDelete(Program.ExePath);
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    if (run != null && run.GetValue("Pivot") != null) run.DeleteValue("Pivot", false);
            }
            catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallKey, false); } catch { }
            if (deleteSettings)
            {
                try
                {
                    string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Pivot");
                    if (Directory.Exists(data)) Directory.Delete(data, true);
                }
                catch { }
            }

            MessageBox.Show("Pivot kaldırıldı.", "Pivot", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // Kaldir.exe çalışırken kendini silemez: kapandıktan sonra klasörü sildir
            try
            {
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + Program.UninstallerPath + "\" & rmdir \"" + Program.InstallDir + "\"")
                { CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, UseShellExecute = false });
            }
            catch { }
        }

        private static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }
}

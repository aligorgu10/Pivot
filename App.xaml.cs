using System.Threading;
using System.Windows;
using GameBooster.Services;
using Forms = System.Windows.Forms;

namespace GameBooster;

public partial class App : Application
{
    public const string Title = "Pivot";

    /// <summary>Uygulama boyunca tek bir Oyun Modu yöneticisi kullanılır.</summary>
    public static BoostService Boost { get; private set; } = null!;

    private Mutex? _single;
    private EventWaitHandle? _showSignal;
    private Forms.NotifyIcon? _tray;
    private bool _exiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Tek kopya: program zaten açıksa onun penceresini öne getir ve çık
        _single = new Mutex(true, "Pivot_SingleInstance", out bool first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Pivot_Show");
        if (!first)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }
        var signal = _showSignal;
        new Thread(() =>
        {
            while (signal.WaitOne())
                Dispatcher.BeginInvoke(ShowMain);
        }) { IsBackground = true }.Start();

        // Beklenmeyen bir hata olursa program kapanmasın, mesaj göstersin
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, Title + " - Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        SettingsService.Load();
        var general = SettingsService.Current.General;
        ThemeService.Apply(general.Theme);
        AutostartService.Sync();

        Boost = new BoostService(SettingsService.Current);
        HotkeyService.Init();
        ColorService.Start();

        base.OnStartup(e);

        var win = new MainWindow();
        MainWindow = win;
        win.Closing += (_, args) =>
        {
            if (_exiting || !SettingsService.Current.General.CloseToTray) return;
            args.Cancel = true; // kapatma, tepsiye küçült
            win.Hide();
        };
        win.Closed += (_, _) => { if (!_exiting) ExitApp(); };

        bool hidden = e.Args.Contains("--tray") && general.StartHidden;
        if (!hidden) win.Show();

        // İlk açılış: donanım özeti (pencere görünür olduğunda bir kez)
        if (!general.WelcomeShown)
        {
            void ShowWelcome()
            {
                if (general.WelcomeShown) return;
                try { new Views.WelcomeWindow { Owner = win }.ShowDialog(); } catch { }
            }
            if (win.IsVisible) win.Dispatcher.BeginInvoke(ShowWelcome, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            else win.IsVisibleChanged += (_, a) => { if (a.NewValue is true) win.Dispatcher.BeginInvoke(ShowWelcome, System.Windows.Threading.DispatcherPriority.ApplicationIdle); };
        }

        CreateTray();

        // Uygulama sesleri: bütün düğme/anahtar tıklamaları tek yerden
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.Primitives.ButtonBase),
            System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(OnAnyClick), true);

        // Crosshair penceresi ana pencereden SONRA oluşturulmalı (yoksa Windows onu ana pencere sanar)
        Dispatcher.BeginInvoke(() =>
        {
            using (SoundService.Mute()) // açılışta kendiliğinden başlayanlar ses çıkarmasın
            {
                CrosshairService.Start();
                VoiceService.Init();
            }
            GameWatcher.Start();
            EyeSchedule.Start();
            UpdateService.StartBackgroundCheck();
        }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// <summary>
    /// Anahtar (CheckBox) açılınca "açma", kapanınca "kapama" sesi; diğer düğmelerde "tık".
    /// Güç kartları (PowerCard) ses çıkarmaz: aç/kapa sesini ilgili özellik kendisi çalar.
    /// </summary>
    private static void OnAnyClick(object sender, RoutedEventArgs e)
    {
        switch (sender)
        {
            case Views.PowerCard:
            case UIElement { Uid: "nosound" }:
                return;
            case System.Windows.Controls.CheckBox cb:
                SoundService.Toggle(cb.IsChecked == true);
                break;
            default:
                SoundService.Click();
                break;
        }
    }

    public void ShowMain()
    {
        if (MainWindow is not { } w) return;
        w.Show();
        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
        w.Activate();
        w.Topmost = true; // öne gelmesi için bir anlık
        w.Topmost = SettingsService.Current.General.Topmost;
    }

    public void ExitApp()
    {
        if (_exiting) return;
        _exiting = true;
        MainWindow?.Close();
        Shutdown();
    }

    // ----- Tepsi simgesi -----

    private void CreateTray()
    {
        var iconStream = GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
        _tray = new Forms.NotifyIcon
        {
            Text = Title,
            Icon = iconStream != null ? new System.Drawing.Icon(iconStream, Forms.SystemInformation.SmallIconSize) : null,
            Visible = true,
        };
        _tray.MouseClick += (_, a) => { if (a.Button == Forms.MouseButtons.Left) ShowMain(); };

        var menu = new Forms.ContextMenuStrip();
        var open = new Forms.ToolStripMenuItem("Aç", null, (_, _) => ShowMain());
        open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold);
        var boost = new Forms.ToolStripMenuItem("Oyun Modu", null, (_, _) => Boost.Toggle());
        var filter = new Forms.ToolStripMenuItem("Filtre", null, (_, _) => ColorService.ToggleFilter());
        var cross = new Forms.ToolStripMenuItem("Crosshair", null, (_, _) => CrosshairService.Toggle());
        var eye = new Forms.ToolStripMenuItem("Göz koruma", null, (_, _) => ColorService.ToggleEye());
        var voice = new Forms.ToolStripMenuItem("Ses değiştirici", null, (_, _) => VoiceService.Toggle());
        var exit = new Forms.ToolStripMenuItem("Çıkış", null, (_, _) => ExitApp());
        var profiles = new Forms.ToolStripMenuItem("Profiller");
        menu.Items.AddRange(new Forms.ToolStripItem[]
        {
            open, new Forms.ToolStripSeparator(), profiles, new Forms.ToolStripSeparator(),
            boost, filter, cross, eye, voice, new Forms.ToolStripSeparator(), exit,
        });
        menu.Opening += (_, _) =>
        {
            profiles.DropDownItems.Clear();
            foreach (var p in ProfileService.Settings.Items)
            {
                var item = new Forms.ToolStripMenuItem(p.Name, null, async (_, _) =>
                {
                    var log = await ProfileService.ApplyAsync(p, MainWindow);
                    _tray?.ShowBalloonTip(2500, $"\"{p.Name}\" yüklendi", string.Join("\n", log.Take(4)), Forms.ToolTipIcon.None);
                })
                { Checked = ProfileService.Settings.Active == p.Name, Enabled = !ProfileService.Busy };
                profiles.DropDownItems.Add(item);
            }
            if (profiles.DropDownItems.Count == 0)
                profiles.DropDownItems.Add(new Forms.ToolStripMenuItem("Henüz profil yok") { Enabled = false });
            boost.Checked = Boost.IsActive;
            filter.Checked = SettingsService.Current.Color.FilterOn;
            cross.Checked = CrosshairService.Settings.Enabled;
            eye.Checked = SettingsService.Current.Eye.Enabled;
            voice.Checked = VoiceService.Running;
        };
        _tray.ContextMenuStrip = menu;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        GameWatcher.Stop();
        CrosshairService.Stop();
        VoiceService.Shutdown();
        TtsService.Stop();
        SoundService.Shutdown();
        HotkeyService.Shutdown();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        base.OnExit(e);
    }
}

using System.Linq;
using System.Threading;
using System.Windows;

namespace ZlayaPanel;

public partial class App : Application
{
    private static Mutex? _mutex;
    private Tray? _tray;

    /// <summary>true — программа действительно завершается (иначе закрытие окна лишь прячет его в фон).</summary>
    public static bool IsExiting { get; set; }

    public static StyleManager Manager { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Только один экземпляр: автозапуск и ручной запуск не должны дублировать док.
        _mutex = new Mutex(true, "ZlayaPanel.SingleInstance", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        base.OnStartup(e);

        SessionEnding += (_, _) => IsExiting = true;
        DispatcherUnhandledException += (_, _) => Manager?.Shutdown();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Manager?.Shutdown();

        var config = AppConfig.Load();
        ThemeApplier.Apply(ThemeService.UiTheme(config));

        Manager = new StyleManager(config);

        var window = new MainWindow(Manager);
        MainWindow = window;

        void ShowSettings()
        {
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }

        Manager.SettingsRequested += ShowSettings;
        Manager.ExitRequested += Quit;

        // Значок в трее: программа работает в фоне, даже когда окно настроек закрыто.
        _tray = new Tray(ShowSettings, Manager.ShowSoundFromTray, Quit);

        // При запуске вместе с Windows окно настроек не показываем.
        if (!e.Args.Contains("--minimized")) window.Show();
    }

    public static void Quit()
    {
        IsExiting = true;
        Current.Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        Manager?.Shutdown();
        base.OnExit(e);
    }
}

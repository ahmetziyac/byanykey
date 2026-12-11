using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace HizliSS;

/// <summary>
/// The application proper: owns the notification-area icon, the global shortcut and the settings window.
/// It has no main form, so closing the window keeps the app alive until "Çıkış" is picked.
/// </summary>
internal sealed class TrayApp : ApplicationContext
{
    public const string AppName = "Hızlı SS";

    // Time given to the desktop to redraw once the window is hidden, before the capture.
    private const int WindowHideDelayMs = 150;

    private readonly Settings _settings;
    private readonly HotkeyWindow _hotkeyWindow = new();
    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _captureMenuItem;
    private readonly RegisteredWaitHandle _showWindowWait;
    private readonly SynchronizationContext _ui;

    private SettingsForm? _form;
    private bool _hiddenToTrayHintShown;

    public TrayApp(EventWaitHandle showWindowEvent)
    {
        _settings = Settings.Load();

        // No control exists yet, so WinForms has not installed its UI-thread context: do it by hand.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        _ui = SynchronizationContext.Current!;

        _hotkeyWindow.Pressed += (_, _) => TakeScreenshot();
        try
        {
            _hotkeyWindow.Register(_settings.Hotkey);
        }
        catch (HotkeyException ex)
        {
            StartupHotkeyError = ex.Message;
        }

        var menu = new ContextMenuStrip();
        menu.Items.Add("Ayarlar", null, (_, _) => ShowSettings());
        _captureMenuItem = new ToolStripMenuItem("Ekran görüntüsü al");
        _captureMenuItem.Click += (_, _) => TakeScreenshot();
        menu.Items.Add(_captureMenuItem);
        menu.Items.Add("Kayıt klasörünü aç", null, (_, _) => OpenFolder());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Çıkış", null, (_, _) => ExitApp());

        _tray = new NotifyIcon
        {
            Icon = LoadIcon(),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ShowSettings();
            }
        };
        _tray.BalloonTipClicked += (_, _) => OpenFolder();
        UpdateShortcutText();

        // Another copy of the exe was started: bring our window up instead.
        _showWindowWait = ThreadPool.RegisterWaitForSingleObject(
            showWindowEvent, (_, _) => _ui.Post(_ => ShowSettings(), null), null, Timeout.Infinite, executeOnlyOnce: false);

        ShowSettings();
    }

    /// <summary>Why the saved shortcut could not be switched on at startup; null when it works.</summary>
    public string? StartupHotkeyError { get; }

    /// <summary>Switches the global shortcut; returns false with a reason if Windows refuses it.</summary>
    public bool TrySetHotkey(Hotkey hotkey, [NotNullWhen(false)] out string? error)
    {
        try
        {
            _hotkeyWindow.Register(hotkey);
        }
        catch (HotkeyException ex)
        {
            error = ex.Message;
            return false;
        }

        _settings.Hotkey = hotkey;
        _settings.Save();
        UpdateShortcutText();
        error = null;
        return true;
    }

    /// <summary>Hides the window if it is open, captures every monitor and saves a PNG without asking.</summary>
    public async void TakeScreenshot()
    {
        bool restoreWindow = _form is { Visible: true };
        if (restoreWindow)
        {
            _form!.Hide(); // keep our own window out of the picture
        }

        try
        {
            if (restoreWindow)
            {
                await Task.Delay(WindowHideDelayMs);
            }

            string folder = _settings.Folder;
            string path = await Task.Run(() => ScreenCapture.SaveScreenshot(folder));

            if (_settings.NotifyOnSave)
            {
                ShowBalloon("Ekran görüntüsü kaydedildi", path, ToolTipIcon.Info);
            }

            _form?.ShowSaved(path);
        }
        catch (Exception ex)
        {
            ShowBalloon("Ekran görüntüsü kaydedilemedi", ex.Message, ToolTipIcon.Error);
            ShowSettings();
            _form?.ShowError(ex.Message);
        }
        finally
        {
            if (restoreWindow && _form is { IsDisposed: false })
            {
                _form.Show();
            }
        }
    }

    public void ShowSettings()
    {
        if (_form is null || _form.IsDisposed)
        {
            _form = new SettingsForm(_settings, this);
        }

        _form.RefreshValues();
        _form.Show();
        _form.Activate();
    }

    public void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_settings.Folder);
            Process.Start(new ProcessStartInfo(_settings.Folder) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowBalloon("Klasör açılamadı", ex.Message, ToolTipIcon.Error);
        }
    }

    /// <summary>Tells the user once that the app is still running after its window was closed.</summary>
    public void NotifyWindowHiddenToTray()
    {
        if (_hiddenToTrayHintShown)
        {
            return;
        }

        _hiddenToTrayHintShown = true;
        ShowBalloon(AppName,
            "Program sistem tepsisinde çalışmaya devam ediyor. Tamamen kapatmak için tepsi simgesine sağ tıklayıp \"Çıkış\" seçin.",
            ToolTipIcon.Info);
    }

    private void ShowBalloon(string title, string text, ToolTipIcon icon)
    {
        // Windows shows the note as a toast; the timeout is a minimum, the system keeps it longer if it wants.
        _tray.ShowBalloonTip(3000, title, text, icon);
    }

    private void UpdateShortcutText()
    {
        Hotkey hotkey = _settings.Hotkey;
        _tray.Text = hotkey.IsNone ? AppName : $"{AppName} — {hotkey}";
        _captureMenuItem.Text = hotkey.IsNone ? "Ekran görüntüsü al" : $"Ekran görüntüsü al\t{hotkey}";
    }

    private void ExitApp()
    {
        _tray.Visible = false; // otherwise the icon lingers in the tray until the mouse passes over it
        ExitThread();
    }

    public static Icon LoadIcon()
    {
        Stream stream = typeof(TrayApp).Assembly.GetManifestResourceStream("HizliSS.app.ico")
            ?? throw new InvalidOperationException("app.ico is not embedded in the assembly.");
        return new Icon(stream);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _showWindowWait.Unregister(null);
            _tray.Dispose();
            _hotkeyWindow.Dispose();
            _form?.Dispose();
        }

        base.Dispose(disposing);
    }
}

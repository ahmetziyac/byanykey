using System.Runtime.InteropServices;

namespace HizliSS;

internal sealed class SettingsForm : Form
{
    private readonly Settings _settings;
    private readonly TrayApp _app;

    private readonly Icon _appIcon = TrayApp.LoadIcon();
    private readonly Font _headerFont = new(SystemFonts.MessageBoxFont!, FontStyle.Bold);
    private readonly ToolTip _toolTip = new();

    private readonly TextBox _folderBox = new() { ReadOnly = true };
    private readonly CheckBox _notifyCheckBox = new() { Text = "Kaydedince bildirim göster", AutoSize = true };
    private readonly TextBox _hotkeyBox = new()
    {
        ReadOnly = true,
        BackColor = SystemColors.Window,
        TextAlign = HorizontalAlignment.Center,
    };
    // Fixed height and stretched to the full width, so a long path or error never resizes the window.
    private readonly Label _statusLabel = new()
    {
        AutoSize = false,
        AutoEllipsis = true,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Size = new Size(100, 16),
        TextAlign = ContentAlignment.MiddleLeft,
    };

    public SettingsForm(Settings settings, TrayApp app)
    {
        _settings = settings;
        _app = app;

        Text = TrayApp.AppName;
        Icon = _appIcon;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(16);

        Controls.Add(BuildLayout());
        RefreshValues();

        if (_app.StartupHotkeyError is { } error)
        {
            SetStatus(error, ok: false);
        }
    }

    // Shown again right after a capture while the user works in another program: never steal focus.
    protected override bool ShowWithoutActivation => true;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ActiveControl = null; // no highlighted path or focus rectangle when the window opens
    }

    /// <summary>Re-reads the values that may have changed since the window was last shown.</summary>
    public void RefreshValues()
    {
        _folderBox.Text = _settings.Folder;
        _toolTip.SetToolTip(_folderBox, _settings.Folder);
        _notifyCheckBox.Checked = _settings.NotifyOnSave;
        ShowCurrentHotkey();
    }

    /// <summary>Notes the last capture in the status line, for when Windows hides the notifications.</summary>
    public void ShowSaved(string path) => SetStatus($"Kaydedildi: {Path.GetFileName(path)}", ok: true);

    public void ShowError(string message) => SetStatus(message, ok: false);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);

        if (e.Cancel || e.CloseReason != CloseReason.UserClosing)
        {
            return;
        }

        // The X button only hides the window; the shortcut keeps working from the notification area.
        e.Cancel = true;
        Hide();
        _app.NotifyWindowHiddenToTray();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
            _headerFont.Dispose();
            _appIcon.Dispose();
        }

        base.Dispose(disposing);
    }

    private TableLayoutPanel BuildLayout()
    {
        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 8,
            Dock = DockStyle.Fill,
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));

        void Place(Control control, int column, int row, int columnSpan = 1)
        {
            layout.Controls.Add(control, column, row);
            layout.SetColumnSpan(control, columnSpan);
        }

        Place(CreateHeader("Kayıt klasörü"), 0, 0, 3);

        _folderBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _folderBox.Margin = new Padding(3, 3, 6, 8);
        Place(_folderBox, 0, 1, 2);

        var browseButton = new Button { Text = "Gözat…", AutoSize = true, Margin = new Padding(3, 3, 3, 8) };
        browseButton.Click += (_, _) => BrowseFolder();
        Place(browseButton, 2, 1);

        _notifyCheckBox.Margin = new Padding(3, 0, 3, 16);
        _notifyCheckBox.CheckedChanged += (_, _) =>
        {
            if (_notifyCheckBox.Checked != _settings.NotifyOnSave) // not just RefreshValues echoing the setting
            {
                _settings.NotifyOnSave = _notifyCheckBox.Checked;
                _settings.Save();
            }
        };
        Place(_notifyCheckBox, 0, 2, 2);

        var openFolderLink = new LinkLabel
        {
            Text = "Klasörü aç",
            AutoSize = true,
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(3, 0, 3, 16),
        };
        openFolderLink.LinkClicked += (_, _) => _app.OpenFolder();
        Place(openFolderLink, 2, 2);

        Place(CreateHeader("Kısayol tuşu"), 0, 3, 3);

        _hotkeyBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _hotkeyBox.Margin = new Padding(3, 3, 6, 3);
        _hotkeyBox.PreviewKeyDown += (_, e) => e.IsInputKey = true; // let Tab and the like reach KeyDown too
        _hotkeyBox.GotFocus += (_, _) =>
        {
            _hotkeyBox.Text = "Tuşa basın…";
            _hotkeyBox.ForeColor = SystemColors.GrayText;
            SetStatus("Kutucuk tuşa tepki vermiyorsa o kısayolu başka bir program kullanıyor olabilir.", ok: true);
        };
        _hotkeyBox.LostFocus += (_, _) => ShowCurrentHotkey();
        _hotkeyBox.KeyDown += HotkeyBox_KeyDown;
        Place(_hotkeyBox, 0, 4);

        var hint = new Label
        {
            Text = "Kutucuğa tıklayıp istediğiniz tuşa basın.\nİptal için Esc.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(6, 4, 3, 3),
        };
        Place(hint, 1, 4, 2);

        var captureButton = new Button
        {
            Text = "Şimdi ekran görüntüsü al",
            AutoSize = true,
            Margin = new Padding(3, 12, 6, 12),
        };
        captureButton.Click += (_, _) => _app.TakeScreenshot();
        Place(captureButton, 0, 5, 2);

        _statusLabel.Margin = new Padding(3, 0, 3, 6);
        Place(_statusLabel, 0, 6, 3);

        var footnote = new Label
        {
            Text = "Pencereyi kapatsanız da program sistem tepsisinde çalışmaya devam eder.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(3),
        };
        Place(footnote, 0, 7, 3);

        return layout;
    }

    private Label CreateHeader(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = _headerFont,
        Margin = new Padding(3, 0, 3, 4),
    };

    private void HotkeyBox_KeyDown(object? sender, KeyEventArgs e)
    {
        e.Handled = e.SuppressKeyPress = true;

        if (e.KeyCode == Keys.Escape)
        {
            ActiveControl = null; // cancel: the current shortcut stays as it is
            return;
        }

        if (e.KeyCode is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin)
        {
            return; // a modifier on its own is not a shortcut, wait for the main key
        }

        var hotkey = new Hotkey(e.KeyCode, ReadModifiers(e));
        if (hotkey.IsBareCharacter)
        {
            string key = Describe(hotkey);
            if (!Confirm(
                    $"{key} tuşunu kısayol yaparsanız bu tuş artık sadece ekran görüntüsü alır; " +
                    "başka hiçbir programda (yazı yazarken bile) çalışmaz.\n\n" +
                    $"Genellikle 'Ctrl + {hotkey}' gibi bir kombinasyon daha kullanışlıdır.\n\n" +
                    $"{key} yine de kısayol olsun mu?"))
            {
                ActiveControl = null;
                return;
            }
        }
        else if (hotkey.IsSystemCombo)
        {
            if (!Confirm(
                    $"'{hotkey}' Windows'un kendi kısayollarından biri olabilir; kısayol olarak atarsanız " +
                    $"Windows'ta artık o işlev çalışmaz.\n\n'{hotkey}' yine de kısayol olsun mu?"))
            {
                ActiveControl = null;
                return;
            }
        }

        if (_app.TrySetHotkey(hotkey, out string? error))
        {
            SetStatus($"Kısayol kaydedildi: {hotkey}", ok: true);
        }
        else
        {
            SetStatus(error, ok: false);
        }

        ActiveControl = null; // otherwise the next key press would be recorded as well
    }

    // 'A' for plain letters and digits; anything else (F9, `"`, …) already reads well on its own.
    private static string Describe(Hotkey hotkey) =>
        hotkey.Key is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 ? $"'{hotkey}'" : hotkey.ToString();

    // Control.ModifierKeys knows nothing about the Windows key, so ask the keyboard directly for it.
    private static HotkeyModifiers ReadModifiers(KeyEventArgs e)
    {
        var modifiers = HotkeyModifiers.None;
        if (e.Alt) modifiers |= HotkeyModifiers.Alt;
        if (e.Control) modifiers |= HotkeyModifiers.Ctrl;
        if (e.Shift) modifiers |= HotkeyModifiers.Shift;
        if (IsKeyDown(Keys.LWin) || IsKeyDown(Keys.RWin)) modifiers |= HotkeyModifiers.Win;
        return modifiers;
    }

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtualKey);

    private static bool IsKeyDown(Keys key) => (GetKeyState((int)key) & 0x8000) != 0;

    private void ShowCurrentHotkey()
    {
        _hotkeyBox.Text = _settings.Hotkey.ToString();
        _hotkeyBox.ForeColor = SystemColors.WindowText;
    }

    private void BrowseFolder()
    {
        string? folder = FolderPicker.Pick(this, "Kayıt klasörünü seçin", _settings.Folder);
        if (folder is null)
        {
            return;
        }

        _settings.Folder = folder;
        _settings.Save();
        RefreshValues();
    }

    private void SetStatus(string text, bool ok)
    {
        _statusLabel.Text = text;
        _toolTip.SetToolTip(_statusLabel, text); // the whole text when it does not fit
        _statusLabel.ForeColor = ok ? SystemColors.GrayText : Color.Firebrick;
    }

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, "Emin misiniz?", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
}

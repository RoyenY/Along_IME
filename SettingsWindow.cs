using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class SettingsWindow : Form
{
    private readonly Font dialogFont = new Font("Microsoft YaHei UI", 9f);
    public readonly KeyboardPreferences Preferences;
    private readonly NumericUpDown candidateCount;
    private readonly NumericUpDown mascotDelay;
    private readonly ComboBox mascotIdleMode;
    private readonly Label delayLabel;
    private readonly CheckBox transparent, showMascot, startAtLogin, launchShortcut;
    private readonly PictureBox mascotPreview, trayPreview;
    private readonly Button color;
    public bool StartAtLogin { get { return startAtLogin.Checked; } }
    public bool CreateLaunchShortcut { get { return launchShortcut.Checked; } }

    public SettingsWindow(KeyboardPreferences current, bool autoStart, bool shortcut)
    {
        Preferences = current.Copy();
        Text = "藏狐拼音设置";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font;
        Font = dialogFont;
        ClientSize = new Size(502, 473);

        var appearance = new GroupBox { Text = "外观", Bounds = new Rectangle(16, 12, 470, 293) };
        Controls.Add(appearance);
        LabelAt(appearance, "每行候选词", 16, 31, 104);
        candidateCount = new NumericUpDown { Minimum = 1, Maximum = 9, Value = Preferences.CandidatesPerPage,
            Bounds = new Rectangle(128, 28, 70, 26), TextAlign = HorizontalAlignment.Center };
        appearance.Controls.Add(candidateCount);
        LabelAt(appearance, "主题颜色", 16, 73, 104);
        color = ButtonAt(appearance, "选颜色…", 128, 68, 108, () => PickColor());
        transparent = CheckAt(appearance, "透明背景", 252, 71, Preferences.TransparentBackground);
        showMascot = CheckAt(appearance, "显示右侧形象", 16, 107, Preferences.ShowMascot);
        LabelAt(appearance, "闲置时", 16, 145, 98);
        mascotIdleMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
            Bounds = new Rectangle(128, 142, 115, 27), AccessibleName = "右侧形象闲置时" };
        mascotIdleMode.Items.AddRange(new object[] { "延时隐藏", "始终显示" });
        mascotIdleMode.SelectedIndex = Preferences.KeepMascotVisible ? 1 : 0;
        appearance.Controls.Add(mascotIdleMode);
        mascotDelay = new NumericUpDown { Minimum = 0, Maximum = 60, DecimalPlaces = 1, Increment = .1m,
            Value = Preferences.MascotHideDelaySeconds, TextAlign = HorizontalAlignment.Center,
            Bounds = new Rectangle(259, 142, 66, 27), AccessibleName = "隐藏延时（秒）" };
        appearance.Controls.Add(mascotDelay);
        delayLabel = new Label { Text = "秒后隐藏", Bounds = new Rectangle(335, 145, 106, 23) };
        appearance.Controls.Add(delayLabel);
        showMascot.CheckedChanged += (sender, e) => RefreshMascotTiming();
        mascotIdleMode.SelectedIndexChanged += (sender, e) => RefreshMascotTiming();
        RefreshMascotTiming();
        LabelAt(appearance, "右侧形象", 16, 193, 104);
        mascotPreview = ImageAt(appearance, 126, 179);
        ButtonAt(appearance, "更换图片…", 184, 185, 107, () => ChooseImage(true));
        ButtonAt(appearance, "恢复默认", 302, 185, 94, () => ResetImage(true));
        LabelAt(appearance, "托盘图标", 16, 243, 104);
        trayPreview = ImageAt(appearance, 126, 229);
        ButtonAt(appearance, "更换图标…", 184, 235, 107, () => ChooseImage(false));
        ButtonAt(appearance, "恢复默认", 302, 235, 94, () => ResetImage(false));
        RefreshArtwork();
        UpdateColorButton();

        var launch = new GroupBox { Text = "启动", Bounds = new Rectangle(16, 317, 470, 99) };
        Controls.Add(launch);
        startAtLogin = CheckAt(launch, "登录 Windows 时启动", 16, 25, autoStart);
        launchShortcut = CheckAt(launch, "创建启动快捷键 Ctrl + Alt + Shift + L", 16, 57, shortcut);
        var save = ButtonAt(this, "保存", 304, 428, 86, SaveSettings);
        var cancel = ButtonAt(this, "取消", 400, 428, 86, () => DialogResult = DialogResult.Cancel);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private static void LabelAt(Control parent, string text, int x, int y, int width)
    {
        parent.Controls.Add(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(x, y, width, 23) });
    }

    private static Button ButtonAt(Control parent, string text, int x, int y, int width, Action click)
    {
        var button = new Button { Text = text, Bounds = new Rectangle(x, y, width, 29) };
        button.Click += (sender, e) => click();
        parent.Controls.Add(button);
        return button;
    }

    private static CheckBox CheckAt(Control parent, string text, int x, int y, bool value)
    {
        var box = new CheckBox { Text = text, Checked = value, Location = new Point(x, y), AutoSize = true };
        parent.Controls.Add(box);
        return box;
    }

    private static PictureBox ImageAt(Control parent, int x, int y)
    {
        var preview = new PictureBox { Bounds = new Rectangle(x, y, 42, 42),
            SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        parent.Controls.Add(preview);
        return preview;
    }

    private void SaveSettings()
    {
        Preferences.CandidatesPerPage = (int)candidateCount.Value;
        Preferences.TransparentBackground = transparent.Checked;
        Preferences.ShowMascot = showMascot.Checked;
        Preferences.KeepMascotVisible = mascotIdleMode.SelectedIndex == 1;
        Preferences.MascotHideDelaySeconds = mascotDelay.Value;
        DialogResult = DialogResult.OK;
    }

    private void RefreshMascotTiming()
    {
        mascotIdleMode.Enabled = showMascot.Checked;
        mascotDelay.Enabled = delayLabel.Enabled = showMascot.Checked && mascotIdleMode.SelectedIndex == 0;
    }

    private void PickColor()
    {
        using (var dialog = new ColorDialog { Color = Color.FromArgb(Preferences.AccentArgb), FullOpen = true })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            Preferences.AccentArgb = dialog.Color.ToArgb();
            UpdateColorButton();
        }
    }

    private void UpdateColorButton()
    {
        color.UseVisualStyleBackColor = false;
        color.BackColor = Color.FromArgb(Preferences.AccentArgb);
        color.ForeColor = color.BackColor.GetBrightness() > .49f ? Color.Black : Color.White;
    }

    private void ChooseImage(bool mascot)
    {
        using (var dialog = new OpenFileDialog { Title = mascot ? "选择右侧形象" : "选择托盘图标",
            Filter = "图片或图标|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico",
            CheckFileExists = true, RestoreDirectory = true })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var image = KeyboardPreferences.ImportPicture(dialog.FileName, mascot ? 160 : 64);
                if (mascot) Preferences.MascotImage = image;
                else Preferences.TrayImage = image;
                RefreshArtwork();
            }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException ||
                    error is ArgumentException || error is ExternalException || error is OutOfMemoryException)) throw;
                MessageBox.Show(this, "无法读取这张图片。请检查图片格式和大小。", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private void ResetImage(bool mascot)
    {
        if (mascot) Preferences.MascotImage = null;
        else Preferences.TrayImage = null;
        RefreshArtwork();
    }

    private void RefreshArtwork()
    {
        SetPreview(mascotPreview, Preferences.MascotImage);
        SetPreview(trayPreview, Preferences.TrayImage);
    }

    private static void SetPreview(PictureBox preview, byte[] image)
    {
        var old = preview.Image;
        preview.Image = KeyboardPreferences.ReadPicture(image) ?? Program.LoadFox("TibetanFoxClosed");
        if (old != null) old.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (mascotPreview != null && mascotPreview.Image != null) mascotPreview.Image.Dispose();
            if (trayPreview != null && trayPreview.Image != null) trayPreview.Image.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) dialogFont.Dispose();
    }
}

using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class SettingsWindow : Form
{
    private readonly Font dialogFont = new Font("Microsoft YaHei UI", 9.5f);
    private readonly Font titleFont = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold);
    private readonly Font sectionFont = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold);
    private static readonly Color Ink = Color.FromArgb(30, 44, 52);
    private static readonly Color Accent = Color.FromArgb(9, 111, 100);
    public readonly KeyboardPreferences Preferences;
    private readonly NumericUpDown candidateCount;
    private readonly NumericUpDown mascotDelay;
    private readonly ComboBox mascotIdleMode;
    private readonly ComboBox mascotStyle;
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
        BackColor = Color.FromArgb(240, 244, 247);
        ForeColor = Ink;
        ClientSize = new Size(560, 565);

        Controls.Add(new Label { Text = "藏狐拼音设置", Font = titleFont, AutoSize = true, Location = new Point(24, 22) });
        var appearance = AddSection("外观", 72, 309);
        LabelAt(appearance, "每行候选词", 16, 31, 104);
        candidateCount = new NumericUpDown { Minimum = 1, Maximum = 9, Value = Preferences.CandidatesPerPage,
            Bounds = new Rectangle(128, 28, 70, 26), TextAlign = HorizontalAlignment.Center };
        appearance.Controls.Add(candidateCount);
        LabelAt(appearance, "主题颜色", 16, 73, 104);
        color = ButtonAt(appearance, "更改颜色…", 128, 68, 108, () => PickColor());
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
        mascotStyle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
            Bounds = new Rectangle(184, 186, 162, 27), AccessibleName = "右侧形象" };
        mascotStyle.Items.AddRange(new object[] { "默认藏狐", "哈欠" });
        if (Preferences.MascotImage != null) mascotStyle.Items.Add("自定义图片");
        mascotStyle.SelectedIndex = Preferences.MascotImage != null ? 2 : Preferences.UseYawningMascot ? 1 : 0;
        mascotStyle.SelectedIndexChanged += (sender, e) => RefreshMascotArtwork();
        appearance.Controls.Add(mascotStyle);
        ButtonAt(appearance, "更换图片…", 356, 185, 110, () => ChooseImage(true));
        LabelAt(appearance, "托盘图标", 16, 243, 104);
        trayPreview = ImageAt(appearance, 126, 229);
        ButtonAt(appearance, "更换图标…", 184, 235, 127, () => ChooseImage(false));
        ButtonAt(appearance, "恢复默认", 323, 235, 109, () =>
        {
            Preferences.TrayImage = null;
            RefreshArtwork();
        });
        RefreshArtwork();
        UpdateColorButton();

        var launch = AddSection("启动", 395, 108);
        startAtLogin = CheckAt(launch, "登录 Windows 时启动", 16, 25, autoStart);
        launchShortcut = CheckAt(launch, "创建启动快捷键 Ctrl + Alt + Shift + L", 16, 57, shortcut);
        var cancel = ButtonAt(this, "取消", 322, 520, 90, () => DialogResult = DialogResult.Cancel);
        var save = ButtonAt(this, "保存设置", 424, 520, 112, SaveSettings);
        save.BackColor = Accent;
        save.ForeColor = Color.White;
        save.FlatAppearance.BorderSize = 0;
        save.FlatAppearance.MouseOverBackColor = Color.FromArgb(8, 91, 83);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private Panel AddSection(string title, int y, int height)
    {
        var section = new Panel { Bounds = new Rectangle(24, y, 512, height), BackColor = Color.White };
        section.Controls.Add(new Label { Text = title, Font = sectionFont, AutoSize = true,
            Location = new Point(16, 6) });
        section.Paint += (sender, e) =>
        {
            using (var border = new Pen(Color.FromArgb(218, 226, 232)))
                e.Graphics.DrawRectangle(border, 0, 0, section.ClientSize.Width - 1, section.ClientSize.Height - 1);
        };
        Controls.Add(section);
        return section;
    }

    private static void LabelAt(Control parent, string text, int x, int y, int width)
    {
        parent.Controls.Add(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft,
            Bounds = new Rectangle(x, y, width, 23) });
    }

    private static Button ButtonAt(Control parent, string text, int x, int y, int width, Action click)
    {
        var button = new Button { Text = text, Bounds = new Rectangle(x, y, width, 30),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(247, 249, 251), ForeColor = Ink };
        button.FlatAppearance.BorderColor = Color.FromArgb(212, 222, 229);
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
            SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(240, 244, 247) };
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
        Preferences.UseYawningMascot = mascotStyle.SelectedIndex == 1;
        if (mascotStyle.SelectedIndex != 2) Preferences.MascotImage = null;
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
                if (mascot)
                {
                    Preferences.MascotImage = image;
                    if (mascotStyle.Items.Count == 2) mascotStyle.Items.Add("自定义图片");
                    mascotStyle.SelectedIndex = 2;
                }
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

    private void RefreshArtwork()
    {
        RefreshMascotArtwork();
        SetPreview(trayPreview, Preferences.TrayImage, "TibetanFoxClosed");
    }

    private void RefreshMascotArtwork()
    {
        SetPreview(mascotPreview, mascotStyle.SelectedIndex == 2 ? Preferences.MascotImage : null,
            mascotStyle.SelectedIndex == 1 ? "TibetanFoxBClosed" : "TibetanFoxClosed");
    }

    private static void SetPreview(PictureBox preview, byte[] image, string resource)
    {
        var old = preview.Image;
        preview.Image = KeyboardPreferences.ReadPicture(image) ?? Program.LoadFox(resource);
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
        if (disposing)
        {
            dialogFont.Dispose();
            titleFont.Dispose();
            sectionFont.Dispose();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class KeyboardWindow : Form
{
    private const int MaximumPageSize = 9;
    private const int MaxSpelling = 40;
    private const int PanelWidth = 820;
    private const int WindowWidth = 944;
    private const int CompactMinimumWidth = 190;
    private const int FoxOverlap = 32;
    private const int CheekOverlap = 28;
    private const int FullHeight = 330;
    private const int CompactHeight = 148;
    private static readonly Color Ink = Color.FromArgb(31, 41, 52);
    private static readonly Color Muted = Color.FromArgb(82, 93, 105);
    private const string Letters = "qwertyuiopasdfghjklzxcvbnm";
    private const string Symbols = "1234567890@#$%&-+()!*\":;/?";
    private const string MoreSymbols = "~`^_{}[]<>\\|€£¥•·…—©®°×÷§∞";
    private readonly string settingsFile = Path.Combine(Program.SettingsDirectory, "accent.txt");
    private readonly Font keyFont = new Font("Segoe UI", 13f);
    private readonly Font candidateFont = new Font("Microsoft YaHei UI", 12f);
    private readonly List<KeyButton> buttons = new List<KeyButton>();
    private readonly List<KeyButton> letters = new List<KeyButton>();
    private readonly List<KeyButton> candidates = new List<KeyButton>();
    private readonly List<KeyButton> onScreenKeys = new List<KeyButton>();
    private readonly Pinyin pinyin;
    private readonly Panel candidateBar;
    private readonly KeyButton space, shift, symbol, comma, period;
    private readonly List<ResizeGrip> grips = new List<ResizeGrip>();
    private readonly FoxPicture fox;
    private readonly Bitmap foxImage;
    private readonly Region foxShape;
    private readonly Bitmap closedFoxImage;
    private readonly FoxAnimation animatedFox;
    private readonly Bitmap yawningFoxImage, restingFoxImage;
    private readonly FoxAnimation yawningFox;
    private readonly Dictionary<Control, Rectangle> baseBounds = new Dictionary<Control, Rectangle>();
    private readonly Dictionary<Control, Font> baseFonts = new Dictionary<Control, Font>();
    private readonly List<Font> scaledFonts = new List<Font>();
    private readonly ToolTip tips = new ToolTip();
    private readonly Timer focusWatcher = new Timer();
    private readonly Timer motionTimer = new Timer { Interval = 15 };
    private readonly Timer dismissTimer = new Timer { Interval = 1500 };
    private readonly Stopwatch motionClock = new Stopwatch();
    private readonly NotifyIcon trayIcon = new NotifyIcon();
    private readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    private readonly PreeditWindow preedit = new PreeditWindow();
    private ToolStripMenuItem layoutMenuItem, languageMenuItem, inputMenuItem;
    private Icon trayArtwork;
    private Color accent;
    private KeyboardPreferences preferences;
    private Bitmap customMascot;
    private Region customMascotShape;
    private bool inputEnabled = true;
    private int PageSize { get { return preferences.CandidatesPerPage; } }
    private bool UsesYawningFox { get { return preferences.UseYawningMascot && customMascot == null && yawningFox != null; } }
    private bool HasMascot { get { return preferences.ShowMascot && (customMascot != null || UsesYawningFox || foxImage != null); } }
    private bool KeepsMascotVisible { get { return HasMascot && preferences.KeepMascotVisible; } }
    private bool HasConnector { get { return HasMascot && customMascot == null && !UsesYawningFox && !preferences.TransparentBackground; } }
    private bool OverlapsCheek { get { return HasMascot && UsesYawningFox; } }
    private int MascotOverlap { get { return OverlapsCheek ? CheekOverlap : HasConnector ? FoxOverlap : 0; } }
    private int CompactRowInset { get { return Scaled(8 + (OverlapsCheek ? CheekOverlap : 0)); } }
    private string PreferencesFile { get { return Path.Combine(Path.GetDirectoryName(settingsFile), "settings.xml"); } }
    private List<Pinyin.Candidate> matches = new List<Pinyin.Candidate>();
    private string composition = "";
    private string chosenSpelling = "", chosenText = "";
    private DateTime saveAfter;
    private IntPtr compositionTarget;
    private IntPtr compositionControl;
    private PhysicalKeyboard physicalKeyboard;
    private bool chinese = true, symbols, shifted, compact = true, choosingColor;
    private int sizePercent = 100;
    private float dpiScale = 1, actualScale = 1;
    private DateTime hideAfter;
    private bool panelOpenedManually;
    private int page, highlightedCandidate;
    private Point dragStart;
    private ResizeGrip resizingGrip;
    private Point resizePointer;
    private Rectangle resizeAnchor;
    private float resizeStartScale;
    private Rectangle candidateBounds;
    private int candidateScreenWidth;
    private double motion;
    private bool opening;
    private bool manuallyPositioned;

    public KeyboardWindow(Pinyin pinyin)
    {
        this.pinyin = pinyin;
        preferences = KeyboardPreferences.Load(PreferencesFile, settingsFile);
        accent = Color.FromArgb(preferences.AccentArgb);
        Text = "Lotus Keyboard";
        AccessibleName = Text;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(WindowWidth, FullHeight);
        DoubleBuffered = true;

        candidateBar = new Panel { Bounds = new Rectangle(20, 62, 800, 52), Visible = false };
        Controls.Add(candidateBar);
        for (int i = 0; i < MaximumPageSize; i++)
        {
            int index = i;
            var button = AddButton(candidateBar, "", 14 + i * 151, 8, 145, 35, () => SelectCandidate(index), "candidate");
            button.Font = candidateFont;
            candidates.Add(button);
        }
        for (int i = 0; i < 10; i++) AddLetter(i, 20 + i * 67, 125);
        AddButton(this, "⌫", 690, 125, 110, 42, Backspace, "secondary", "Backspace");
        for (int i = 10; i < 19; i++) AddLetter(i, 49 + (i - 10) * 67, 175);
        AddButton(this, "Enter", 652, 175, 148, 42, PressEnter, "secondary");
        shift = AddButton(this, "⇧", 20, 225, 91, 42, Shift, "secondary", "Shift");
        for (int i = 19; i < 26; i++) AddLetter(i, 119 + (i - 19) * 67, 225);
        comma = AddButton(this, "，", 588, 225, 59, 42, () => Punctuation(chinese && !symbols ? "，" : ","), "secondary", "Comma");
        period = AddButton(this, "。", 655, 225, 59, 42, () => Punctuation(chinese && !symbols ? "。" : "."), "secondary", "Period");
        AddButton(this, "'", 722, 225, 78, 42, Apostrophe, "secondary", "Apostrophe");

        symbol = AddButton(this, "123", 20, 275, 105, 42, ToggleSymbols, "secondary", "Numbers and symbols");
        space = AddButton(this, "空格", 133, 275, 505, 42, Space, "primary", "Space");
        AddButton(this, "←", 646, 275, 73, 42, () => MoveCaret(Keys.Left), "secondary", "Left arrow");
        AddButton(this, "→", 727, 275, 73, 42, () => MoveCaret(Keys.Right), "secondary", "Right arrow");

        foxImage = Program.LoadFox("TibetanFox");
        closedFoxImage = Program.LoadFox("TibetanFoxClosed");
        if (foxImage != null && closedFoxImage != null)
            animatedFox = new FoxAnimation(closedFoxImage, foxImage);
        yawningFoxImage = Program.LoadFox("TibetanFoxBOpen");
        restingFoxImage = Program.LoadFox("TibetanFoxBClosed");
        if (yawningFoxImage != null && restingFoxImage != null)
            yawningFox = new FoxAnimation(restingFoxImage, yawningFoxImage);
        fox = new FoxPicture(candidateBar) { Bounds = new Rectangle(788, 0, 156, 148),
            Image = foxImage, SizeMode = PictureBoxSizeMode.StretchImage,
            AccessibleName = "Open-mouthed Tibetan fox" };
        if (foxImage != null) foxShape = FoxAnimation.Trace(foxImage);
        if (foxImage != null || yawningFox != null)
        {
            Controls.Add(fox);
            fox.BringToFront();
            fox.Cursor = Cursors.SizeAll;
            fox.MouseDown += (sender, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                dragStart = e.Location;
                fox.Capture = true;
                manuallyPositioned = true;
            };
            fox.MouseUp += (sender, e) => fox.Capture = false;
            fox.MouseMove += (sender, e) =>
            {
                if (e.Button != MouseButtons.Left || !fox.Capture) return;
                Location = new Point(Left + e.X - dragStart.X, Top + e.Y - dragStart.Y);
            };
            tips.SetToolTip(fox, "拖动藏狐移动键盘");
        }

        LoadMascot();
        ApplyTheme();
        RefreshKeys();
        UpdateCandidates();
        focusWatcher.Interval = 140;
        focusWatcher.Tick += (sender, e) => WatchFocusAndIdle();
        preedit.CaretMoved += (sender, e) => PositionAtCaret();
        dismissTimer.Tick += (sender, e) =>
        {
            dismissTimer.Stop();
            if (!opening) FinishDismiss();
        };
        motionTimer.Tick += (sender, e) =>
        {
            double elapsed = motionClock.Elapsed.TotalMilliseconds;
            motionClock.Restart();
            AdvanceMotion(Math.Min(65, elapsed));
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000008; // WS_EX_NOACTIVATE | WS_EX_TOPMOST
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == PhysicalKeyboard.LanguageHotkey)
        {
            if (!choosingColor) SwitchFromShortcut();
            return;
        }
        if (message.Msg == 0x0312 && message.WParam.ToInt32() == PhysicalKeyboard.PanelHotkey)
        {
            if (!choosingColor) TogglePanel();
            return;
        }
        if (message.Msg == 0x0021) // WM_MOUSEACTIVATE
        {
            message.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref message);
    }

    public void Start()
    {
        var handle = Handle;
        PerformAutoScale();
        dpiScale = ClientSize.Width / (float)WindowWidth;
        RememberGeometry(this);
        AddResizeGrips();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        sizePercent = ReadSize();
        ResizePanel(area);
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Bottom - Height - 12);
        physicalKeyboard = new PhysicalKeyboard(handle, HandlePhysicalKey, SwitchFromShortcut, ToggleInput);
        RefreshTrayArtwork();
        trayIcon.ContextMenuStrip = trayMenu;
        inputMenuItem = (ToolStripMenuItem)trayMenu.Items.Add("暂停输入法", null, (sender, e) => ToggleInput());
        languageMenuItem = (ToolStripMenuItem)trayMenu.Items.Add("切换中英文（Shift）", null,
            (sender, e) => SwitchFromShortcut());
        layoutMenuItem = (ToolStripMenuItem)trayMenu.Items.Add("显示屏幕键盘", null, (sender, e) => ToggleLayout());
        trayMenu.Items.Add("设置…", null, (sender, e) => OpenSettings());
        trayMenu.Items.Add("退出", null, (sender, e) => Close());
        trayIcon.DoubleClick += (sender, e) => ToggleLayout();
        RefreshKeys();
        trayIcon.Visible = true;
        focusWatcher.Start();
        if (!physicalKeyboard.Installed)
        {
            compact = false;
            ResizePanel(area);
            ShowFeedback("实体键盘接入失败，可使用屏幕键盘。");
            OpenPanel(true);
        }
        else
        {
            UpdateCandidates();
            if (KeepsMascotVisible) Show();
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateOutline();
    }

    private void UpdateOutline()
    {
        if (ClientSize.Width < 26 || ClientSize.Height < 26) return;
        var body = compact ? candidateBounds : Rectangle.FromLTRB(0, candidateBounds.Top,
            Math.Min(ClientSize.Width, Scaled(PanelWidth)), ClientSize.Height);
        if (body.Width < 12 || body.Height < 12) return;
        double slide = SlideProgress;
        bool hasBar = slide > 0 && (candidateBar.Visible || !compact);
        using (var outline = Rounded(body, Math.Min(10, body.Height / 4)))
        {
            var shape = new Region(outline);
            int exposed = hasBar ? (int)Math.Round(body.Width * slide) : 0;
            shape.Intersect(new Rectangle(body.Right - exposed, body.Top, exposed, body.Height));
            if (HasMascot)
            {
                var artwork = customMascot ?? (UsesYawningFox ? yawningFoxImage : foxImage);
                var originalShape = fox.Animation == null ? foxShape : fox.Animation.SilhouetteAt(fox.Aperture);
                bool useMatte = !fox.TransparentMatte.IsEmpty;
                using (var silhouette = useMatte
                    ? fox.MatteSilhouette() : (customMascotShape ?? originalShape).Clone())
                using (var connectorShape = fox.CreateConnector())
                using (var scale = new Matrix(fox.Width / (float)artwork.Width, 0,
                    0, fox.Height / (float)artwork.Height, 0, 0))
                {
                    if (!useMatte) silhouette.Transform(scale);
                    if (hasBar && HasConnector) silhouette.Union(connectorShape);
                    var imageOutline = silhouette.Clone();
                    if (hasBar && HasConnector)
                    {
                        var connector = Rectangle.Intersect(fox.Bounds, candidateBounds);
                        connector.Offset(-fox.Left, -fox.Top);
                        imageOutline.Union(connector);
                    }
                    var previousImageOutline = fox.Region;
                    fox.Region = imageOutline;
                    if (previousImageOutline != null) previousImageOutline.Dispose();
                    silhouette.Translate(fox.Left, fox.Top);
                    shape.Union(silhouette);
                }
            }
            var previousShape = Region;
            Region = shape;
            if (previousShape != null) previousShape.Dispose();
        }
    }

    private KeyButton AddButton(Control parent, string text, int x, int y, int width, int height,
        Action action, string role, string accessible = null)
    {
        var button = new KeyButton { Text = text, AccessibleName = accessible ?? text,
            Font = keyFont, Role = role, TabStop = false,
            Bounds = new Rectangle(x, y, width, height), Cursor = Cursors.Hand };
        button.Click += (sender, e) => { TouchPanel(); action(); };
        button.MouseMove += (sender, e) => TouchPanel();
        if (accessible != null) tips.SetToolTip(button, accessible);
        buttons.Add(button);
        if (parent == this && y >= 125) onScreenKeys.Add(button);
        parent.Controls.Add(button);
        return button;
    }

    private void AddLetter(int index, int x, int y)
    {
        letters.Add(AddButton(this, "", x, y, 59, 42, () => TypeLetter(index), "key"));
    }

    private IntPtr Target()
    {
        var target = WindowsInput.GetForegroundWindow();
        return target == Handle ? IntPtr.Zero : target;
    }

    private bool CheckTarget()
    {
        if (composition.Length == 0) return true;
        var target = Target();
        if (target == compositionTarget && WindowsInput.FocusedControl(target) == compositionControl) return true;
        SetComposition("");
        return false;
    }

    private bool AddPinyinLetter(char letter)
    {
        var target = Target();
        if (target == IntPtr.Zero) return false;
        if (composition.Length == 0)
        {
            manuallyPositioned = false;
            compositionTarget = target;
            compositionControl = WindowsInput.FocusedControl(target);
        }
        if (composition.Length < MaxSpelling) SetComposition(composition + letter);
        return true;
    }

    private bool HandlePhysicalKey(Keys key, bool shortcut, bool shiftHeld)
    {
        if (choosingColor || !inputEnabled || !chinese || Target() == IntPtr.Zero)
            return false;
        CheckTarget();
        // Keep Windows and application shortcuts available even while composing.
        if (key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey ||
            key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey ||
            key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu ||
            key == Keys.LWin || key == Keys.RWin || key == Keys.Capital)
            return false;
        if (shortcut)
        {
            if (composition.Length != 0) SetComposition("");
            return false;
        }
        if (key >= Keys.A && key <= Keys.Z) return AddPinyinLetter((char)('a' + key - Keys.A));
        if (composition.Length == 0) return false;
        if (!shiftHeld && key >= Keys.D1 && key <= Keys.D9 && key - Keys.D1 < PageSize)
        {
            int index = key - Keys.D1;
            if (page * PageSize + index < matches.Count)
            {
                SelectCandidate(index);
                return true;
            }
        }
        switch (key)
        {
            case Keys.Space: Space(); return true;
            case Keys.Up: MoveCandidate(-1); return true;
            case Keys.Down: MoveCandidate(1); return true;
            case Keys.Enter: PressEnter(); return true;
            case Keys.Back: Backspace(); return true;
            case Keys.Escape: SetComposition(""); return true;
            case Keys.PageUp:
            case Keys.Subtract: ChangePage(-1); return true;
            case Keys.PageDown:
            case Keys.Add:
            case Keys.Oemplus: ChangePage(1); return true;
            case Keys.OemMinus:
                if (!shiftHeld) { ChangePage(-1); return true; }
                break;
            case Keys.OemQuotes:
                if (!shiftHeld) { AppendSeparator(); return true; }
                break;
            case Keys.Oemcomma:
                if (!shiftHeld) { Punctuation("，"); return true; }
                break;
            case Keys.OemPeriod:
                if (!shiftHeld) { Punctuation("。"); return true; }
                break;
        }
        SetComposition("");
        return false;
    }

    private void TypeLetter(int index)
    {
        CheckTarget();
        char letter = symbols ? (shifted ? MoreSymbols[index] : Symbols[index]) : Letters[index];
        if (chinese && !symbols)
        {
            if (!AddPinyinLetter(letter))
            {
                ShowFeedback("请先点击其他应用的输入框。");
                return;
            }
            return;
        }
        if (shifted && !symbols) letter = char.ToUpperInvariant(letter);
        if (!SendText(letter.ToString())) return;
        if (shifted && !symbols)
        {
            shifted = false;
            RefreshKeys();
        }
        UpdateCandidates();
    }

    private void Apostrophe()
    {
        CheckTarget();
        if (chinese && !symbols && composition.Length != 0)
        {
            AppendSeparator();
            return;
        }
        Punctuation("'");
    }

    private void AppendSeparator()
    {
        if (!composition.EndsWith("'") && composition.Length < MaxSpelling)
            SetComposition(composition + "'");
    }

    private void Space()
    {
        if (!CheckTarget()) return;
        if (composition.Length == 0) { if (SendKey(Keys.Space)) UpdateCandidates(); return; }
        if (matches.Count > 0) { SelectCandidate(highlightedCandidate); return; }
        if (SendText(composition)) SetComposition("");
    }

    private void PressEnter()
    {
        if (!CheckTarget()) return;
        if (composition.Length == 0) { if (SendKey(Keys.Enter)) UpdateCandidates(); return; }
        if (SendText(composition)) SetComposition("");
    }

    private void Backspace()
    {
        if (!CheckTarget()) return;
        if (composition.Length != 0) SetComposition(composition.Substring(0, composition.Length - 1));
        else if (SendKey(Keys.Back)) UpdateCandidates();
    }

    private void MoveCaret(Keys key)
    {
        if (CheckTarget() && SendKey(key)) SetComposition("");
    }

    private void Punctuation(string mark)
    {
        if (!CheckTarget()) return;
        if (composition.Length == 0)
        {
            if (SendText(mark)) UpdateCandidates();
            return;
        }
        var best = matches.FirstOrDefault(candidate => candidate.Consumed == composition.Length);
        if (SendText((best == null ? composition : best.Text) + mark)) SetComposition("");
    }

    private bool SendText(string text)
    {
        if (CheckTarget() && WindowsInput.Text(Target(), text)) return true;
        ShowFeedback("未能输入到当前应用。请重新点击输入框。");
        return false;
    }

    private bool SendKey(Keys key)
    {
        if (WindowsInput.Key(Target(), key)) return true;
        ShowFeedback("未能输入到当前应用。请重新点击输入框。");
        return false;
    }

    private void ShowFeedback(string message)
    {
        trayIcon.ShowBalloonTip(2000, "藏狐拼音", message, ToolTipIcon.Info);
    }

    private void SelectCandidate(int index)
    {
        if (!CheckTarget()) return;
        int absoluteIndex = page * PageSize + index;
        if (index >= 0 && index < PageSize && absoluteIndex < matches.Count) Commit(matches[absoluteIndex]);
    }

    private void Commit(Pinyin.Candidate candidate)
    {
        if (!SendText(candidate.Text)) return;
        string spelling = composition.Substring(0, candidate.Consumed);
        pinyin.Learn(spelling, candidate.Text);
        string rest = composition.Substring(candidate.Consumed);
        if (rest.Length != 0)
        {
            chosenSpelling += spelling;
            chosenText += candidate.Text;
        }
        else if (chosenText.Length != 0)
            pinyin.Learn(chosenSpelling + spelling, chosenText + candidate.Text);
        saveAfter = DateTime.UtcNow.AddSeconds(1);
        SetComposition(rest);
    }

    private void ChangePage(int direction)
    {
        if (!CheckTarget()) return;
        page = Math.Max(0, Math.Min((matches.Count - 1) / PageSize, page + direction));
        highlightedCandidate = 0;
        UpdateCandidates();
        if (composition.Length != 0) OpenPanel(false);
    }

    private void MoveCandidate(int direction)
    {
        if (!CheckTarget() || matches.Count == 0) return;
        int index = Math.Max(0, Math.Min(matches.Count - 1, page * PageSize + highlightedCandidate + direction));
        page = index / PageSize;
        highlightedCandidate = index % PageSize;
        UpdateCandidates();
    }

    private void SetComposition(string text)
    {
        composition = text;
        matches = pinyin.Find(text);
        page = highlightedCandidate = 0;
        if (text.Length == 0)
        {
            chosenSpelling = chosenText = "";
            UpdatePreedit();
            if (compact && !panelOpenedManually && opening)
            {
                HidePanel();
                return;
            }
        }
        UpdateCandidates();
        if (text.Length != 0) OpenPanel(false);
        UpdatePreedit();
    }

    private void UpdatePreedit()
    {
        preedit.Display(opening ? composition : "", compositionTarget, compositionControl, accent);
    }

    private void PositionAtCaret()
    {
        var caret = preedit.CaretBounds;
        if (!compact || !opening || manuallyPositioned || caret.IsEmpty) return;
        var area = Screen.FromRectangle(caret).WorkingArea;
        if (candidateScreenWidth != area.Width)
        {
            LayoutCandidates(area);
            RenderMotion();
        }
        int x = caret.Left - Scaled(8);
        int y = caret.Bottom + 7 - candidateBounds.Top;
        if (y + Height > area.Bottom) y = caret.Top - 7 - candidateBounds.Bottom;
        Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, x)),
            Math.Max(area.Top, Math.Min(area.Bottom - Height, y)));
    }

    private void UpdateCandidates()
    {
        candidateBar.Visible = matches.Count > 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            int index = page * PageSize + i;
            var button = candidates[i];
            bool visible = i < PageSize && index < matches.Count;
            button.Visible = visible;
            if (!visible) continue;
            button.Text = (i + 1) + ". " + matches[index].Text;
            button.AccessibleName = button.Text;
            tips.SetToolTip(button, matches[index].Text);
            button.Role = i == highlightedCandidate ? "primary" : "candidate";
            button.Invalidate();
        }
        if (baseBounds.Count == 0 || (composition.Length == 0 && !opening && Visible &&
            (motionTimer.Enabled || dismissTimer.Enabled || KeepsMascotVisible))) return;
        var area = CandidateWorkingArea();
        LayoutCandidates(area);
        PositionAtCaret();
        RenderMotion();
    }

    private void Shift()
    {
        if (chinese && !symbols) return;
        shifted = !shifted;
        RefreshKeys();
    }

    private void ToggleLanguage()
    {
        if (chinese && composition.Length != 0 && CheckTarget())
            SendText(composition);
        chinese = !chinese;
        symbols = shifted = false;
        SetComposition("");
        RefreshKeys();
    }

    private void ToggleSymbols()
    {
        CheckTarget();
        if (composition.Length != 0)
        {
            var best = matches.FirstOrDefault(candidate => candidate.Consumed == composition.Length);
            if (!SendText(best == null ? composition : best.Text)) return;
        }
        symbols = !symbols;
        shifted = false;
        SetComposition("");
        RefreshKeys();
    }

    private void RefreshKeys()
    {
        for (int i = 0; i < letters.Count; i++)
        {
            char character = symbols ? (shifted ? MoreSymbols[i] : Symbols[i]) :
                shifted ? char.ToUpperInvariant(Letters[i]) : Letters[i];
            letters[i].Text = letters[i].AccessibleName = character.ToString();
        }
        shift.Enabled = !chinese || symbols;
        shift.Role = shifted ? "active" : "secondary";
        shift.Text = symbols ? (shifted ? "123" : "#+=") : "⇧";
        shift.Invalidate();
        trayIcon.Text = !inputEnabled ? "藏狐拼音 · 已暂停" : chinese ? "藏狐拼音 · 中文" : "藏狐拼音 · English";
        if (languageMenuItem != null) languageMenuItem.Checked = chinese;
        if (inputMenuItem != null) inputMenuItem.Text = inputEnabled ? "暂停输入法" : "启用输入法";
        space.Text = chinese && !symbols ? "空格" : "Space";
        comma.Text = chinese && !symbols ? "，" : ",";
        period.Text = chinese && !symbols ? "。" : ".";
        symbol.Text = symbols ? "ABC" : "123";
    }

    private void TouchPanel() { hideAfter = DateTime.UtcNow.AddSeconds(6); }

    private void OpenPanel(bool manual)
    {
        panelOpenedManually |= manual;
        TouchPanel();
        dismissTimer.Stop();
        if (!opening || !Visible)
        {
            opening = true;
            if (composition.Length != 0)
            {
                UpdatePreedit();
                PositionAtCaret();
            }
            RenderMotion();
            if (!Visible) Show();
            BeginMotion();
        }
    }

    private void HidePanel()
    {
        if (!opening) return;
        panelOpenedManually = false;
        opening = false;
        UpdatePreedit();
        BeginMotion();
    }

    private void BeginMotion()
    {
        if (motionTimer.Enabled) return;
        motionClock.Restart();
        motionTimer.Start();
    }

    private static double Ease(double amount)
    {
        double value = Math.Max(0, Math.Min(1, amount));
        return value * value * (3 - 2 * value);
    }

    private double SlideProgress { get { return Ease((motion - .24) / .76); } }

    private void AdvanceMotion(double milliseconds)
    {
        if (opening)
        {
            motion = Math.Min(1, motion + milliseconds / 360);
            RenderMotion();
            if (motion == 1) motionTimer.Stop();
            return;
        }
        if (motion > 0)
        {
            motion = Math.Max(0, motion - milliseconds / 300);
            RenderMotion();
            return;
        }
        motionTimer.Stop();
        candidateBar.Visible = false;
        if (KeepsMascotVisible)
        {
            if (!compact)
            {
                Point mascotLocation = fox.PointToScreen(Point.Empty);
                compact = true;
                ResizePanel(Screen.FromPoint(mascotLocation).WorkingArea);
                Location = mascotLocation - new Size(fox.Location);
            }
            return;
        }
        int delay = (int)Math.Round(preferences.MascotHideDelaySeconds * 1000m);
        if (!HasMascot || delay == 0) FinishDismiss();
        else
        {
            dismissTimer.Interval = delay;
            dismissTimer.Start();
        }
    }

    private void FinishDismiss()
    {
        Hide();
        if (!compact)
        {
            compact = true;
            ResizePanel(Screen.FromRectangle(Bounds).WorkingArea);
        }
        UpdateCandidates();
    }

    private void RenderMotion()
    {
        if (candidateBounds.Width == 0) return;
        double slide = SlideProgress;
        candidateBar.Left = candidateBounds.Left + (int)Math.Round(candidateBounds.Width * .2 * (1 - slide));
        var previousClip = candidateBar.Region;
        var exposedRow = new Rectangle(0, 0, Math.Max(0, candidateBounds.Right - candidateBar.Left), candidateBar.Height);
        if (OverlapsCheek && preferences.TransparentBackground)
        {
            // Color-key pixels in the strip would also erase the fox beneath it.
            // Clip the strip to the painted choices so the gaps show the fox.
            var clip = new Region();
            clip.MakeEmpty();
            foreach (var button in candidates)
            {
                if (!button.Visible || button.Width < 6 || button.Height < 6) continue;
                var bounds = button.FaceBounds;
                bounds.Offset(button.Location);
                using (var face = Rounded(bounds, button.FaceRadius))
                    clip.Union(face);
            }
            clip.Intersect(exposedRow);
            candidateBar.Region = clip;
        }
        else if (OverlapsCheek && candidateBar.Height >= 4)
        {
            using (var outline = Rounded(candidateBar.ClientRectangle, Math.Min(10, candidateBar.Height / 4)))
            {
                var clip = new Region(outline);
                clip.Intersect(exposedRow);
                candidateBar.Region = clip;
            }
        }
        else candidateBar.Region = slide == 1 ? null : new Region(exposedRow);
        if (previousClip != null) previousClip.Dispose();
        fox.Aperture = Ease(motion / .62);
        fox.Slide = HasConnector && (candidateBar.Visible || !compact) ? slide : 0;
        fox.SuggestionBounds = candidateBounds;
        foreach (var grip in grips)
            grip.Visible = resizingGrip == grip || (opening && slide == 1 && (candidateBar.Visible || !compact));
        fox.Invalidate();
        UpdateOutline();
    }

    private void TogglePanel()
    {
        ToggleLayout();
    }

    private void SwitchFromShortcut()
    {
        if (!choosingColor && inputEnabled) ToggleLanguage();
    }

    private void ToggleInput()
    {
        if (choosingColor) return;
        inputEnabled = !inputEnabled;
        if (!inputEnabled)
        {
            SetComposition("");
            HidePanel();
        }
        RefreshKeys();
    }

    private void WatchFocusAndIdle()
    {
        if (saveAfter != DateTime.MinValue && DateTime.UtcNow >= saveAfter)
        {
            pinyin.SaveMemory();
            saveAfter = DateTime.MinValue;
        }
        if (choosingColor) return;
        CheckTarget();
        if (opening && composition.Length == 0 && !fox.Capture && resizingGrip == null && DateTime.UtcNow >= hideAfter)
            HidePanel();
        else if (opening && composition.Length != 0) UpdatePreedit();
    }

    private int ReadSize()
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(settingsFile), "size.txt");
            int saved;
            if (File.Exists(path) && int.TryParse(File.ReadAllText(path), out saved))
                return Math.Max(70, Math.Min(140, saved));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return 100;
    }

    private void RememberGeometry(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            baseBounds.Add(control, control.Bounds);
            baseFonts.Add(control, control.Font);
            RememberGeometry(control);
        }
    }

    private void ResizePanel(Rectangle area)
    {
        int center = Left + Width / 2;
        int bottom = Bottom;
        int extension = HasMascot ? 156 - MascotOverlap : 0;
        int designWidth = compact ? CompactMinimumWidth : PanelWidth + extension;
        int designHeight = compact ? CompactHeight : FullHeight;
        actualScale = Math.Min(sizePercent / 100f,
            Math.Min(area.Width / (designWidth * dpiScale), area.Height / (designHeight * dpiScale)));
        float pixels = actualScale * dpiScale;
        SuspendLayout();
        var previousFonts = scaledFonts.ToArray();
        scaledFonts.Clear();
        var resizeFonts = new Dictionary<Font, Font>();
        foreach (var entry in baseBounds)
        {
            var control = entry.Key;
            var bounds = entry.Value;
            control.Bounds = new Rectangle((int)Math.Round(bounds.X * actualScale),
                (int)Math.Round(bounds.Y * actualScale), (int)Math.Round(bounds.Width * actualScale),
                (int)Math.Round(bounds.Height * actualScale));
            var font = baseFonts[control];
            if (!resizeFonts.ContainsKey(font))
            {
                var scaled = new Font(font.FontFamily, Math.Max(6, font.Size * actualScale), font.Style, font.Unit);
                resizeFonts.Add(font, scaled);
                scaledFonts.Add(scaled);
            }
            control.Font = resizeFonts[font];
        }
        candidateBounds = candidateBar.Bounds;
        int width = Scaled(PanelWidth + extension);
        int height = (int)Math.Round(designHeight * pixels);
        ClientSize = new Size(width, height);
        LayoutCandidates(area);
        Left = Math.Max(area.Left, Math.Min(area.Right - Width, center - Width / 2));
        Top = Math.Max(area.Top, Math.Min(area.Bottom, bottom) - Height);
        foreach (var key in onScreenKeys) key.Visible = !compact;
        if (layoutMenuItem != null) layoutMenuItem.Text = compact ? "显示屏幕键盘" : "收起屏幕键盘";
        PositionGrips();
        ResumeLayout(false);
        RenderMotion();
        foreach (var font in previousFonts) font.Dispose();
    }

    private Rectangle CandidateWorkingArea()
    {
        var caret = preedit.CaretBounds;
        return compact && !manuallyPositioned && !caret.IsEmpty
            ? Screen.FromRectangle(caret).WorkingArea : Screen.FromRectangle(Bounds).WorkingArea;
    }

    private void LayoutCandidates(Rectangle area)
    {
        candidateScreenWidth = area.Width;
        int count = Math.Max(0, Math.Min(PageSize, matches.Count - page * PageSize));
        int left = compact ? CompactRowInset : Scaled(20);
        int overlap = Scaled(MascotOverlap);
        int extension = HasMascot ? fox.Width - overlap : 0;
        int maxRow = compact ? area.Width - left - extension : Scaled(PanelWidth) - left;
        int start = Scaled(13);
        int end = Scaled(13) + (HasConnector ? overlap : 0);
        int gap = Scaled(4);
        int available = Math.Max(count, maxRow - start - end - gap * Math.Max(0, count - 1));
        var widths = new int[count];
        for (int i = 0; i < count; i++)
        {
            var candidate = candidates[i];
            var size = TextRenderer.MeasureText(candidate.Text, candidate.Font, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            widths[i] = Math.Max(Scaled(34), size.Width + Scaled(14));
        }
        // Keep shorter choices readable when long phrases compete for the remaining space.
        int remaining = count;
        foreach (int index in Enumerable.Range(0, count).OrderBy(index => widths[index]).ToArray())
        {
            widths[index] = Math.Min(widths[index], available / remaining);
            available -= widths[index];
            remaining--;
        }
        int x = start;
        for (int i = 0; i < count; i++)
        {
            candidates[i].Left = x;
            candidates[i].Width = widths[i];
            x += widths[i] + gap;
        }
        int rowWidth = x + end - (count > 0 ? gap : 0);
        if (!compact) left = Scaled(PanelWidth) - rowWidth;
        candidateBounds = new Rectangle(left, candidateBounds.Top, rowWidth, candidateBounds.Height);
        candidateBar.Bounds = candidateBounds;
        fox.Left = candidateBounds.Right - overlap;
        ClientSize = new Size(candidateBounds.Right + extension, Scaled(compact ? CompactHeight : FullHeight));
        if (compact && manuallyPositioned)
        {
            Left = Math.Max(area.Left, Math.Min(area.Right - Width, Left));
        }
        PositionGrips();
    }

    private int Scaled(int length) { return (int)Math.Round(length * dpiScale * actualScale); }

    private void AddResizeGrips()
    {
        foreach (bool top in new[] { true, false })
        foreach (bool left in new[] { true, false })
        {
            var grip = new ResizeGrip(left, top) { Visible = false };
            grip.MouseDown += (sender, e) =>
            {
                if (e.Button == MouseButtons.Left) StartResize(grip, Cursor.Position);
            };
            grip.MouseMove += (sender, e) =>
            {
                if (resizingGrip == grip && grip.Capture) DragResize(Cursor.Position);
            };
            grip.MouseUp += (sender, e) => grip.Capture = false;
            grip.MouseCaptureChanged += (sender, e) =>
            {
                if (!grip.Capture && resizingGrip == grip) EndResize();
            };
            Controls.Add(grip);
            grip.BringToFront();
            grips.Add(grip);
        }
        UpdateMascotLayers();
    }

    private void PositionGrips()
    {
        int size = Math.Max(10, Scaled(compact ? 11 : 16));
        int inset = Math.Max(2, Scaled(3));
        var body = ResizeBody();
        foreach (var grip in grips)
        {
            grip.BackColor = compact ? candidateBar.BackColor : BackColor;
            grip.Bounds = new Rectangle(grip.OnLeft ? body.Left + inset : body.Right - size - inset,
                grip.OnTop ? body.Top + inset : body.Bottom - size - inset, size, size);
        }
    }

    private Rectangle ResizeBody()
    {
        return compact ? candidateBounds : Rectangle.FromLTRB(0, candidateBounds.Top,
            Scaled(PanelWidth), Scaled(FullHeight));
    }

    private void StartResize(ResizeGrip grip, Point pointer)
    {
        manuallyPositioned = true;
        resizingGrip = grip;
        resizePointer = pointer;
        resizeAnchor = ResizeBody();
        resizeAnchor.Offset(Location);
        resizeStartScale = actualScale;
        grip.Capture = true;
        TouchPanel();
    }

    private void DragResize(Point pointer)
    {
        var grip = resizingGrip;
        int dx = (pointer.X - resizePointer.X) * (grip.OnLeft ? -1 : 1);
        int dy = (pointer.Y - resizePointer.Y) * (grip.OnTop ? -1 : 1);
        double originalHeight = resizeAnchor.Height / (resizeStartScale * dpiScale);
        double originalWidth = resizeAnchor.Width / (resizeStartScale * dpiScale);
        double delta = (dx * originalWidth + dy * originalHeight) /
            (dpiScale * (originalWidth * originalWidth + originalHeight * originalHeight));
        int requested = Math.Max(70, Math.Min(140, (int)Math.Round(100 * (resizeStartScale + delta))));
        TouchPanel();
        if (requested == sizePercent) return;
        sizePercent = requested;
        var area = Screen.FromRectangle(resizeAnchor).WorkingArea;
        ResizePanel(area);
        var body = ResizeBody();
        int x = grip.OnLeft ? resizeAnchor.Right - body.Right : resizeAnchor.Left - body.Left;
        int y = grip.OnTop ? resizeAnchor.Bottom - body.Bottom : resizeAnchor.Top - body.Top;
        Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, x)),
            Math.Max(area.Top, Math.Min(area.Bottom - Height, y)));
    }

    private void EndResize()
    {
        resizingGrip = null;
        TouchPanel();
        SavePreference("size.txt", sizePercent.ToString(CultureInfo.InvariantCulture), "Size");
    }

    private void ToggleLayout()
    {
        if (compact)
        {
            compact = false;
            ResizePanel(Screen.FromRectangle(Bounds).WorkingArea);
            OpenPanel(true);
        }
        else if (composition.Length == 0) HidePanel();
        else
        {
            compact = true;
            panelOpenedManually = false;
            ResizePanel(Screen.FromRectangle(Bounds).WorkingArea);
            PositionAtCaret();
        }
    }

    private void SavePreference(string file, string value, string label)
    {
        try
        {
            string directory = Path.GetDirectoryName(settingsFile);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, file), value);
        }
        catch (IOException) { ShowFeedback(label + " applied for this session."); }
        catch (UnauthorizedAccessException) { ShowFeedback(label + " applied for this session."); }
    }

    private void OpenSettings()
    {
        if (choosingColor) return;
        SetComposition("");
        choosingColor = true;
        try
        {
            bool previousRun = LaunchOptions.StartsAtLogin;
            bool previousShortcut = File.Exists(LaunchOptions.ShortcutPath);
            using (var dialog = new SettingsWindow(preferences, previousRun, previousShortcut))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                dialog.Preferences.Save(PreferencesFile);
                ApplyPreferences(dialog.Preferences);
                if (dialog.StartAtLogin || previousRun)
                    LaunchOptions.SetStartAtLogin(dialog.StartAtLogin);
                if (dialog.CreateLaunchShortcut || previousShortcut)
                    LaunchOptions.SetShortcut(dialog.CreateLaunchShortcut);
            }
        }
        catch (Exception error)
        {
            if (!(error is IOException || error is UnauthorizedAccessException ||
                error is System.Security.SecurityException || error is InvalidOperationException ||
                error is System.Runtime.InteropServices.COMException || error is System.Reflection.TargetInvocationException)) throw;
            MessageBox.Show("有些设置未能保存。\n" + error.GetBaseException().Message,
                "藏狐拼音", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { choosingColor = false; TouchPanel(); }
    }

    private void ApplyPreferences(KeyboardPreferences updated)
    {
        bool idle = composition.Length == 0 && !panelOpenedManually;
        Point? mascotLocation = idle && Visible && HasMascot ? (Point?)fox.PointToScreen(Point.Empty) : null;
        preferences = updated;
        accent = Color.FromArgb(255, Color.FromArgb(preferences.AccentArgb));
        page = highlightedCandidate = 0;
        LoadMascot();
        RefreshTrayArtwork();
        ApplyTheme();
        if (idle)
        {
            motionTimer.Stop();
            dismissTimer.Stop();
            opening = false;
            motion = 0;
            compact = true;
            if (!KeepsMascotVisible) Hide();
        }
        UpdateCandidates();
        ResizePanel(CandidateWorkingArea());
        if (idle && KeepsMascotVisible)
        {
            if (mascotLocation.HasValue) Location = mascotLocation.Value - new Size(fox.Location);
            if (!Visible) Show();
        }
        PositionAtCaret();
    }

    private void LoadMascot()
    {
        var old = customMascot;
        var oldShape = customMascotShape;
        customMascot = KeyboardPreferences.ReadPicture(preferences.MascotImage);
        customMascotShape = customMascot == null ? null : FoxAnimation.Trace(customMascot);
        fox.Replacement = customMascot;
        fox.Animation = UsesYawningFox ? yawningFox : animatedFox;
        fox.ClearMatteFrames();
        fox.Visible = HasMascot;
        UpdateMascotLayers();
        if (oldShape != null) oldShape.Dispose();
        if (old != null) old.Dispose();
    }

    private void UpdateMascotLayers()
    {
        if (fox.Parent == this) fox.BringToFront();
        if (OverlapsCheek) candidateBar.BringToFront();
        if (OverlapsCheek && preferences.TransparentBackground) return;
        foreach (var grip in grips) grip.BringToFront();
    }

    private void RefreshTrayArtwork()
    {
        var previous = trayArtwork;
        trayArtwork = Program.LoadTrayIcon(preferences.TrayImage);
        trayIcon.Icon = trayArtwork ?? SystemIcons.Application;
        if (previous != null) previous.Dispose();
    }

    private void ApplyTheme()
    {
        Color key = Color.FromArgb(255, 1, 254);
        if (accent.ToArgb() == key.ToArgb()) key = Color.FromArgb(254, 1, 255);
        TransparencyKey = preferences.TransparentBackground ? key : Color.Empty;
        fox.TransparentMatte = TransparencyKey;
        fox.ClearMatteFrames();
        BackColor = preferences.TransparentBackground ? key : Blend(Color.FromArgb(238, 242, 246), accent, .13);
        candidateBar.BackColor = preferences.TransparentBackground ? key : Blend(Color.White, accent, .09);
        foreach (var button in buttons)
        {
            button.Accent = accent;
            button.FloatingFace = preferences.TransparentBackground;
            button.Invalidate();
        }
        fox.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (physicalKeyboard != null) physicalKeyboard.Dispose();
            pinyin.SaveMemory();
            focusWatcher.Dispose();
            motionTimer.Dispose();
            dismissTimer.Dispose();
            tips.Dispose();
            trayIcon.Dispose();
            trayMenu.Dispose();
            preedit.Dispose();
            if (trayArtwork != null) trayArtwork.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
        {
            if (foxImage != null) foxImage.Dispose();
            if (foxShape != null) foxShape.Dispose();
            if (closedFoxImage != null) closedFoxImage.Dispose();
            if (animatedFox != null) animatedFox.Dispose();
            if (yawningFox != null) yawningFox.Dispose();
            if (yawningFoxImage != null) yawningFoxImage.Dispose();
            if (restingFoxImage != null) restingFoxImage.Dispose();
            if (customMascot != null) customMascot.Dispose();
            if (customMascotShape != null) customMascotShape.Dispose();
            foreach (var font in scaledFonts) font.Dispose();
            keyFont.Dispose();
            candidateFont.Dispose();
        }
    }

    private static Color Blend(Color a, Color b, double t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    private static double Linear(int value)
    {
        double channel = value / 255.0;
        return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static Color OnAccent(Color color)
    {
        double luminance = 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        return luminance > 0.179 ? Color.Black : Color.White;
    }

    private static GraphicsPath Rounded(Rectangle area, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(area.Left, area.Top, diameter, diameter, 180, 90);
        path.AddArc(area.Right - diameter, area.Top, diameter, diameter, 270, 90);
        path.AddArc(area.Right - diameter, area.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(area.Left, area.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private sealed class FoxPicture : PictureBox
    {
        private readonly Panel suggestions;
        public FoxAnimation Animation;
        private readonly Dictionary<Image, Bitmap> matteFrames = new Dictionary<Image, Bitmap>();
        private readonly Dictionary<Image, Region> matteSilhouettes = new Dictionary<Image, Region>();
        private Size matteSize;
        public double Aperture, Slide;
        public Bitmap Replacement;
        public Rectangle SuggestionBounds;
        public Color TransparentMatte { get; set; }
        private Image CurrentFrame { get { return Replacement ?? (Animation == null ? Image : Animation.ImageAt(Aperture)); } }

        public FoxPicture(Panel suggestions)
        {
            this.suggestions = suggestions;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (!TransparentMatte.IsEmpty)
            {
                e.Graphics.Clear(TransparentMatte);
                return;
            }
            base.OnPaintBackground(e);
            if (Slide == 0) return;
            var overlap = Rectangle.Intersect(Bounds, SuggestionBounds);
            overlap.Offset(-Left, -Top);
            using (var brush = new SolidBrush(suggestions.BackColor))
            using (var connector = CreateConnector())
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillRectangle(brush, overlap);
                e.Graphics.FillPath(brush, connector);
            }
        }

        public GraphicsPath CreateConnector()
        {
            var shape = new GraphicsPath();
            float tip = (float)(.46 * Slide);
            shape.AddBezier(0, Height * .36f, Width * .16f, Height * .36f,
                Width * tip * .63f, Height * .53f, Width * tip, Height * .61f);
            shape.AddBezier(Width * tip, Height * .61f, Width * tip * 1.1f, Height * .66f,
                Width * tip * .5f, Height * .77f, 0, Height * .77f);
            shape.CloseFigure();
            return shape;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var frame = CurrentFrame;
            if (frame != null)
            {
                if (TransparentMatte.IsEmpty) e.Graphics.DrawImage(frame, ClientRectangle);
                else if (Width > 0 && Height > 0)
                {
                    e.Graphics.CompositingMode = CompositingMode.SourceCopy;
                    e.Graphics.DrawImageUnscaled(MatteFrame(frame), Point.Empty);
                }
            }
            if (Slide == 0) return;
            using (var shape = CreateConnector())
            using (var mouth = new GraphicsPath())
            using (var brush = new SolidBrush(suggestions.BackColor))
            {
                // Put the tip in front of the mouth interior without covering the muzzle.
                mouth.AddPolygon(new[] { new PointF(0, Height * .53f),
                    new PointF(Width * .45f, Height * .55f),
                    new PointF(Width * .51f, Height * .69f),
                    new PointF(0, Height * .78f) });
                var state = e.Graphics.Save();
                e.Graphics.SetClip(mouth, CombineMode.Intersect);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(brush, shape);
                e.Graphics.Restore(state);
            }
        }

        private Bitmap MatteFrame(Image frame)
        {
            if (matteSize != ClientSize)
            {
                ClearMatteFrames();
                matteSize = ClientSize;
            }
            Bitmap bitmap;
            if (matteFrames.TryGetValue(frame, out bitmap)) return bitmap;

            bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(frame, ClientRectangle);
            }
            // Flatten the alpha mask without blending fur against the window's color key.
            int key = TransparentMatte.ToArgb();
            var data = bitmap.LockBits(ClientRectangle, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                var row = new int[bitmap.Width];
                for (int y = 0; y < bitmap.Height; y++)
                {
                    IntPtr start = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(start, row, 0, row.Length);
                    for (int x = 0; x < row.Length; x++)
                    {
                        int pixel = row[x];
                        int solid = pixel | unchecked((int)0xff000000);
                        row[x] = (uint)pixel >> 24 < 128 ? key : solid == key ? solid ^ 1 : solid;
                    }
                    Marshal.Copy(row, 0, start, row.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }
            matteFrames.Add(frame, bitmap);
            return bitmap;
        }

        public Region MatteSilhouette()
        {
            var frame = CurrentFrame;
            var matte = MatteFrame(frame);
            Region silhouette;
            if (!matteSilhouettes.TryGetValue(frame, out silhouette))
            {
                // Use the exact device-pixel mask used for painting, including during closing.
                silhouette = FoxAnimation.Trace(matte, TransparentMatte);
                matteSilhouettes.Add(frame, silhouette);
            }
            return silhouette.Clone();
        }

        public void ClearMatteFrames()
        {
            foreach (var bitmap in matteFrames.Values) bitmap.Dispose();
            matteFrames.Clear();
            foreach (var silhouette in matteSilhouettes.Values) silhouette.Dispose();
            matteSilhouettes.Clear();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearMatteFrames();
            base.Dispose(disposing);
        }
    }

    private sealed class ResizeGrip : Control
    {
        public readonly bool OnLeft, OnTop;

        public ResizeGrip(bool left, bool top)
        {
            OnLeft = left;
            OnTop = top;
            AccessibleName = "Resize from " + (top ? "top " : "bottom ") + (left ? "left" : "right");
            Cursor = left == top ? Cursors.SizeNWSE : Cursors.SizeNESW;
            SetStyle(ControlStyles.Selectable, false);
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
        }

    }

    private sealed class KeyButton : Button
    {
        public string Role;
        public Color Accent;
        public bool FloatingFace;
        private bool hover, pressed;
        public Rectangle FaceBounds { get { return new Rectangle(1, 0, Width - 3, Height - 2); } }
        public int FaceRadius { get { return Math.Min(9, (Height - 3) / 2); } }

        public KeyButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0021)
            {
                message.Result = new IntPtr(3);
                return;
            }
            base.WndProc(ref message);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); pressed = true; Invalidate(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); pressed = false; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 6 || Height < 6) return;
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = FloatingFace ? SmoothingMode.None : SmoothingMode.AntiAlias;
            Color face;
            switch (Role)
            {
                case "primary": face = Accent; break;
                case "active": face = Blend(Color.White, Accent, .22); break;
                case "secondary": face = Blend(Color.White, Accent, 0.09); break;
                case "candidate": face = FloatingFace ? Blend(Color.White, Accent, .06) : Parent.BackColor; break;
                default: face = Color.White; break;
            }
            if (Enabled && (pressed || hover))
                face = Blend(face, Role == "primary" ? OnAccent(face) : Ink, pressed ? 0.18 : 0.08);
            Rectangle rect = FaceBounds;
            using (var shape = Rounded(rect, FaceRadius))
            using (var brush = new SolidBrush(face))
            {
                e.Graphics.FillPath(brush, shape);
                if (Role == "key" || Role == "secondary")
                    using (var border = new Pen(Blend(face, Ink, 0.11)))
                        e.Graphics.DrawPath(border, shape);
            }
            Color foreground = Role == "primary" ? OnAccent(face) : Enabled ? Ink : Color.FromArgb(132, 142, 150);
            TextRenderer.DrawText(e.Graphics, Text, Font, rect, foreground,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }
}

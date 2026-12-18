using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Windows.Forms;

internal sealed class PreeditWindow : Form
{
    private Font spellingFont = new Font("Segoe UI", 14f, GraphicsUnit.Pixel);
    private string spelling = "";
    private IntPtr target, inputControl;
    private Rectangle? accessibleCaret;
    private Color underline;
    private bool querying;
    private DateTime nextQuery;
    public Rectangle CaretBounds { get; private set; }
    public event EventHandler CaretMoved;

    public PreeditWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        AccessibleName = "拼音预编辑";
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var result = base.CreateParams;
            result.ExStyle |= 0x08000000 | 0x00000008 | 0x00000080 | 0x00000020;
            return result;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0084) // WM_NCHITTEST
        {
            message.Result = new IntPtr(-1); // HTTRANSPARENT
            return;
        }
        base.WndProc(ref message);
    }

    public void Display(string text, IntPtr foreground, IntPtr focused, Color color)
    {
        bool textChanged = spelling != text;
        spelling = text;
        if (text.Length == 0 || foreground == IntPtr.Zero)
        {
            if (Visible) Hide();
            CaretBounds = Rectangle.Empty;
            accessibleCaret = null;
            nextQuery = DateTime.MinValue;
            return;
        }
        if (foreground != target || focused != inputControl)
        {
            target = foreground;
            inputControl = focused;
            CaretBounds = Rectangle.Empty;
            accessibleCaret = null;
            nextQuery = DateTime.MinValue;
        }
        Point position;
        int height;
        Rectangle caret;
        if (WindowsInput.TryCaret(target, out position, out height))
            caret = new Rectangle(position, new Size(1, height));
        else
        {
            caret = accessibleCaret ?? new Rectangle(Cursor.Position + new Size(2, 2), new Size(1, 18));
            // Keep the initial fallback still while an application reports its text position.
            if (!CaretBounds.IsEmpty && !accessibleCaret.HasValue) caret = CaretBounds;
            QueryAccessibleCaret(target, inputControl, color);
        }
        if (caret.Height <= 0) return;
        bool colorChanged = underline != color;
        underline = color;
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.WindowText;
        float pixels = Math.Max(11, Math.Min(36, caret.Height - 2));
        bool geometryChanged = CaretBounds != caret;
        if (pixels != spellingFont.Size)
        {
            spellingFont.Dispose();
            spellingFont = new Font("Segoe UI", pixels, GraphicsUnit.Pixel);
        }
        var area = Screen.FromPoint(caret.Location).WorkingArea;
        if (textChanged || geometryChanged || !Visible)
        {
            var measured = TextRenderer.MeasureText(spelling, spellingFont, Size.Empty, TextFormatFlags.NoPadding);
            int width = Math.Max(5, Math.Min(measured.Width + 4, area.Right - caret.X));
            int lineHeight = Math.Max(caret.Height, measured.Height);
            ClientSize = new Size(width, lineHeight);
            Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, caret.X)),
                Math.Max(area.Top, Math.Min(area.Bottom - Height, caret.Y)));
        }
        CaretBounds = caret;
        if (!Visible) Show();
        if (textChanged || geometryChanged || colorChanged) Invalidate();
        if (geometryChanged && CaretMoved != null) CaretMoved(this, EventArgs.Empty);
    }

    private async void QueryAccessibleCaret(IntPtr foreground, IntPtr focused, Color color)
    {
        if (querying || DateTime.UtcNow < nextQuery) return;
        querying = true;
        nextQuery = DateTime.UtcNow.AddMilliseconds(300);
        try
        {
            Rectangle? found = await Task.Run(() => ReadAccessibleCaret(foreground));
            if (!IsDisposed && found.HasValue && target == foreground && inputControl == focused &&
                spelling.Length != 0 && WindowsInput.GetForegroundWindow() == foreground)
            {
                accessibleCaret = found;
                Display(spelling, foreground, focused, color);
            }
        }
        finally { querying = false; }
    }

    private static Rectangle? ReadAccessibleCaret(IntPtr foreground)
    {
        try
        {
            if (WindowsInput.GetForegroundWindow() != foreground) return null;
            var element = AutomationElement.FocusedElement;
            for (int level = 0; level < 4 && element != null; level++)
            {
                object value;
                if (element.TryGetCurrentPattern(TextPattern.Pattern, out value))
                {
                    var selection = ((TextPattern)value).GetSelection();
                    if (selection.Length == 0) return null;
                    var range = selection[0].Clone();
                    range.MoveEndpointByRange(TextPatternRangeEndpoint.Start, range, TextPatternRangeEndpoint.End);
                    var insertion = range.GetBoundingRectangles();
                    if (insertion.Length > 0 && !insertion[0].IsEmpty && insertion[0].Height > 0)
                        return new Rectangle((int)insertion[0].Left, (int)insertion[0].Top, 1,
                            Math.Max(1, (int)Math.Ceiling(insertion[0].Height)));
                    bool leftEdge = range.MoveEndpointByUnit(TextPatternRangeEndpoint.End, TextUnit.Character, 1) != 0;
                    if (!leftEdge) range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start, TextUnit.Character, -1);
                    var bounds = range.GetBoundingRectangles();
                    if (bounds.Length == 0 || bounds[0].IsEmpty) return null;
                    return new Rectangle((int)(leftEdge ? bounds[0].Left : bounds[0].Right),
                        (int)bounds[0].Top, 1, Math.Max(1, (int)Math.Ceiling(bounds[0].Height)));
                }
                element = TreeWalker.ControlViewWalker.GetParent(element);
            }
        }
        catch (ElementNotAvailableException) { }
        catch (InvalidOperationException) { }
        catch (NotSupportedException) { }
        catch (UnauthorizedAccessException) { }
        catch (COMException) { }
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, spelling, spellingFont, new Rectangle(1, 0, Width - 3, Height),
            ForeColor, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        using (var pen = new Pen(underline, 1))
            e.Graphics.DrawLine(pen, 1, Height - 1, Width - 3, Height - 1);
        using (var pen = new Pen(ForeColor, 1))
            e.Graphics.DrawLine(pen, Width - 2, 1, Width - 2, Height - 2);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) spellingFont.Dispose();
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

public sealed class KeyboardPreferences
{
    public int AccentArgb = Color.FromArgb(9, 111, 100).ToArgb();
    public bool TransparentBackground;
    public int CandidatesPerPage = 5;
    public bool ShowMascot = true;
    public bool KeepMascotVisible;
    public decimal MascotHideDelaySeconds = 1.5m;
    public bool UseYawningMascot;
    public byte[] MascotImage;
    public byte[] TrayImage;

    internal KeyboardPreferences Copy() { return (KeyboardPreferences)MemberwiseClone(); }

    internal static KeyboardPreferences Load(string file, string legacyAccent)
    {
        try
        {
            if (File.Exists(file))
            {
                using (var stream = File.OpenRead(file))
                {
                    var result = (KeyboardPreferences)new XmlSerializer(typeof(KeyboardPreferences)).Deserialize(stream);
                    result.CandidatesPerPage = Math.Max(1, Math.Min(9, result.CandidatesPerPage));
                    result.MascotHideDelaySeconds = Math.Max(0m, Math.Min(60m, result.MascotHideDelaySeconds));
                    return result;
                }
            }
            int rgb;
            if (File.Exists(legacyAccent) && int.TryParse(File.ReadAllText(legacyAccent),
                NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                return new KeyboardPreferences { AccentArgb = Color.FromArgb(255, Color.FromArgb(rgb)).ToArgb() };
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (InvalidOperationException) { }
        return new KeyboardPreferences();
    }

    internal void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var temp = file + ".tmp";
        using (var stream = File.Create(temp))
            new XmlSerializer(typeof(KeyboardPreferences)).Serialize(stream, this);
        if (File.Exists(file)) File.Replace(temp, file, null);
        else File.Move(temp, file);
    }

    internal static byte[] ImportPicture(string path, int edge)
    {
        if (new FileInfo(path).Length > 20 * 1024 * 1024)
            throw new IOException("请选择小于 20 MB 的图片。");
        using (var image = OpenPicture(path))
        using (var bitmap = new Bitmap(edge, edge, PixelFormat.Format32bppArgb))
        using (var png = new MemoryStream())
        {
            double scale = Math.Min((double)edge / image.Width, (double)edge / image.Height);
            int width = Math.Max(1, (int)Math.Round(image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(image.Height * scale));
            using (var painter = Graphics.FromImage(bitmap))
            {
                painter.InterpolationMode = InterpolationMode.HighQualityBicubic;
                painter.DrawImage(image, (edge - width) / 2, (edge - height) / 2, width, height);
            }
            bitmap.Save(png, ImageFormat.Png);
            return png.ToArray();
        }
    }

    private static Image OpenPicture(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
            return Image.FromFile(path);
        using (var icon = new Icon(path))
            return icon.ToBitmap();
    }

    internal static Bitmap ReadPicture(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0) return null;
        try
        {
            using (var stream = new MemoryStream(bytes, false))
            using (var image = Image.FromStream(stream))
                return new Bitmap(image);
        }
        catch (ArgumentException) { return null; }
    }
}

internal static class LaunchOptions
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "LotusKeyboard";
    public static string ShortcutPath
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "藏狐拼音 - 快捷启动.lnk"); }
    }

    public static bool StartsAtLogin
    {
        get
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && key.GetValue(RunName) is string;
        }
    }

    public static void SetStartAtLogin(bool enabled)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
            WriteRunEntry(key, Application.ExecutablePath, enabled);
    }

    internal static void WriteRunEntry(RegistryKey key, string executable, bool enabled)
    {
        if (enabled) key.SetValue(RunName, "\"" + executable + "\"", RegistryValueKind.String);
        else key.DeleteValue(RunName, false);
    }

    public static void SetShortcut(bool enabled)
    {
        if (enabled) WriteShortcut(ShortcutPath, Application.ExecutablePath);
        else if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
    }

    internal static void WriteShortcut(string file, string executable)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(shellType);
        object link = null;
        try
        {
            link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
            var type = link.GetType();
            type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { executable });
            type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(executable) });
            type.InvokeMember("Hotkey", BindingFlags.SetProperty, null, link, new object[] { "CTRL+ALT+SHIFT+L" });
            type.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "藏狐拼音键盘" });
            type.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
        finally
        {
            if (link != null) Marshal.FinalReleaseComObject(link);
            Marshal.FinalReleaseComObject(shell);
        }
    }
}

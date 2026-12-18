using System;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    internal static readonly string SettingsDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LotusKeyboard");
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var instance = new Mutex(true, @"Local\LotusKeyboard", out first))
        {
            if (!first)
            {
                MessageBox.Show("Lotus Keyboard is already open.", "Lotus Keyboard");
                return;
            }
            using (var window = new KeyboardWindow(LoadPinyin()))
            {
                window.FormClosed += (sender, args) => Application.ExitThread();
                window.Start();
                Application.Run();
            }
        }
    }

    internal static Pinyin LoadPinyin(string memoryPath = null)
    {
        var assembly = Assembly.GetExecutingAssembly();
        using (var dictionary = new StreamReader(assembly.GetManifestResourceStream("Characters")))
        using (var phrases = new StreamReader(assembly.GetManifestResourceStream("Phrases")))
        using (var archive = new GZipStream(assembly.GetManifestResourceStream("Vocabulary"), CompressionMode.Decompress))
        using (var vocabulary = new StreamReader(archive))
            return new Pinyin(dictionary, phrases, vocabulary, memoryPath ?? Path.Combine(SettingsDirectory, "words.tsv"));
    }

    internal static Bitmap LoadFox(string resource)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        {
            if (stream == null) return null;
            using (var original = Image.FromStream(stream))
                return new Bitmap(original, new Size(160, 160));
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    internal static Icon LoadTrayIcon(byte[] replacement = null)
    {
        using (var source = KeyboardPreferences.ReadPicture(replacement) ?? LoadFox("TibetanFoxClosed"))
        {
            if (source == null) return null;
            using (var small = new Bitmap(source, SystemInformation.SmallIconSize))
            {
                IntPtr handle = small.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }
    }
}

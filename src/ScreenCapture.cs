using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HizliSS;

/// <summary>Captures the whole desktop, every monitor included, into a PNG file.</summary>
internal static class ScreenCapture
{
    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;

    // Asking for real pixels whatever the process DPI awareness is.
    private static readonly IntPtr PerMonitorV2 = new(-4);

    private static readonly object FileGate = new();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    /// <summary>Captures the screen right now and returns the path of the saved PNG.</summary>
    public static string SaveScreenshot(string folder)
    {
        IntPtr previousContext = SetThreadDpiAwarenessContext(PerMonitorV2);
        try
        {
            int x = GetSystemMetrics(SM_XVIRTUALSCREEN);
            int y = GetSystemMetrics(SM_YVIRTUALSCREEN);
            int width = GetSystemMetrics(SM_CXVIRTUALSCREEN);
            int height = GetSystemMetrics(SM_CYVIRTUALSCREEN);

            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(x, y, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);
            }

            Directory.CreateDirectory(folder);
            using FileStream file = ReserveFile(folder);
            bitmap.Save(file, ImageFormat.Png);
            return file.Name;
        }
        finally
        {
            SetThreadDpiAwarenessContext(previousContext);
        }
    }

    // Creating the file is what claims the name, so captures running at the same time can never
    // overwrite each other; a second capture within the same second gets " (2)" appended, and so on.
    private static FileStream ReserveFile(string folder)
    {
        string stem = Path.Combine(folder, "Ekran_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        lock (FileGate)
        {
            for (int copy = 1; ; copy++)
            {
                string path = copy == 1 ? stem + ".png" : $"{stem} ({copy}).png";
                try
                {
                    return new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Name already taken, try the next one.
                }
            }
        }
    }
}

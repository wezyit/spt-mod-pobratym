using System.Diagnostics;

namespace Pobratym.Panel;

public static class PanelWindow
{
    /// <summary>Shows the panel in a window without address bar or tabs, as large as the screen, or in the usual browser when it can't.</summary>
    public static void Open(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows() && AppBrowser() is { } browser)
            {
                Process.Start(new ProcessStartInfo(browser) { ArgumentList = { $"--app={url}", "--start-maximized" } });
                return;
            }

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            Console.Error.WriteLine($"Apri il pannello da qui: {url}");
        }
    }

    // Edge ships with Windows 10 and 11; Chrome has the same app mode
    private static string? AppBrowser()
    {
        string[] roots =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        ];
        string[] browsers = [@"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe"];
        return browsers.SelectMany(browser => roots.Where(root => root.Length > 0).Select(root => Path.Combine(root, browser))).FirstOrDefault(File.Exists);
    }
}

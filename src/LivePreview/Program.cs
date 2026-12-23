using System.Diagnostics;
using System.Drawing;
using Windows.Win32;

namespace LivePreview;

internal static class Program
{
    [STAThread] // IShellBrowser::GetWindow fails with 8001010D when called from an MTA thread
    private static void Main(string[] args)
    {
        if (args.Contains("--probe")) { Probe(args); return; }

        if (args.Contains("--player"))
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new PlayerHost(Settings.Load()));
            return;
        }

        using var single = new Mutex(true, @"Local\LivePreview", out bool first);
        if (!first) return;
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayIcon(Settings.Load()));
    }

    /// <summary>Diagnostics: prints the file under the cursor whenever it changes. Stop with Ctrl+C.</summary>
    private static void Probe(string[] args)
    {
        PInvoke.AttachConsole(unchecked((uint)-1));
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var resolver = new ExplorerItemResolver();

        // "--probe hwnd:123": resolves every item in a window.
        foreach (string arg in args.Where(a => a.StartsWith("hwnd:")))
        {
            foreach (string line in resolver.ProbeWindow(nint.Parse(arg[5..]))) Console.WriteLine(line);
            return;
        }

        // "--probe 100,200 300,400": resolves the given points without moving the mouse.
        string[] points = args.Where(a => a.Contains(',')).ToArray();
        foreach (string text in points)
        {
            int[] xy = text.Split(',').Select(int.Parse).ToArray();
            long begin = Stopwatch.GetTimestamp();
            HoveredItem? hit = resolver.Resolve(new Point(xy[0], xy[1]));
            Console.WriteLine($"{text} => {hit?.ToString() ?? "- " + resolver.Trace} {Stopwatch.GetElapsedTime(begin).TotalMilliseconds:F1} ms");
        }
        if (points.Length > 0) return;

        HoveredItem? last = null;
        while (true)
        {
            PInvoke.GetCursorPos(out Point cursor);
            long start = Stopwatch.GetTimestamp();
            HoveredItem? item = resolver.Resolve(cursor);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (item != last)
            {
                Console.WriteLine(item is null
                    ? "-"
                    : $"{item.Path}  [name={item.Name} id={item.AutomationId} match={item.Match} {ms:F1} ms]");
                last = item;
            }
            Thread.Sleep(50);
        }
    }
}

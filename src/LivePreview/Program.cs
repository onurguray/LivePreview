using System.Diagnostics;
using System.Drawing;
using Windows.Win32;

namespace LivePreview;

internal static class Program
{
    [STAThread] // IShellBrowser::GetWindow MTA'dan çağrılınca 8001010D verir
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

    /// <summary>Faz 0: imlecin altındaki dosyayı, değiştikçe konsola yazar. Ctrl+C ile kapanır.</summary>
    private static void Probe(string[] args)
    {
        PInvoke.AttachConsole(unchecked((uint)-1));
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var resolver = new ExplorerItemResolver();

        // "--probe hwnd:123": penceredeki tüm öğeleri dener.
        foreach (string arg in args.Where(a => a.StartsWith("hwnd:")))
        {
            foreach (string line in resolver.ProbeWindow(nint.Parse(arg[5..]))) Console.WriteLine(line);
            return;
        }

        // "--probe 100,200 300,400": fareyi oynatmadan verilen noktaları dener.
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
                    : $"{item.Path}  [ad={item.Name} id={item.AutomationId} eşleme={item.Match} {ms:F1} ms]");
                last = item;
            }
            Thread.Sleep(50);
        }
    }
}

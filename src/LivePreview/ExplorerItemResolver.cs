using System.Drawing;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace LivePreview;

/// <summary>İmlecin altındaki dosya. Match, öğenin nasıl eşlendiğini gösterir (yalnızca tanılama için).</summary>
internal sealed record HoveredItem(string Path, string Name, string AutomationId, string Match);

/// <summary>
/// İmlecin altındaki Gezgin veya masaüstü öğesinin tam yolunu bulur.
/// Gezgin meşgulken çağrılar bloklanabilir; arayüz iş parçacığında kullanılmamalıdır.
/// </summary>
internal sealed class ExplorerItemResolver
{
    private static readonly Guid SidTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");

    private readonly IUIAutomation _automation = (IUIAutomation)new CUIAutomation();
    private readonly IUIAutomationTreeWalker _walker;
    private readonly IShellWindows _shellWindows = (IShellWindows)new ShellWindows();

    /// <summary>Son sorgunun durduğu adım; yalnızca --probe çıktısında kullanılır.</summary>
    public string Trace { get; private set; } = "";

    public ExplorerItemResolver() => _walker = _automation.ControlViewWalker;

    public HoveredItem? Resolve(Point cursor)
    {
        HWND under = PInvoke.WindowFromPoint(cursor);
        HWND root = PInvoke.GetAncestor(under, GET_ANCESTOR_FLAGS.GA_ROOT);
        string rootClass = ClassNameOf(root);
        Trace = $"kök={rootClass} alt={ClassNameOf(under)}";
        bool desktop = rootClass is "Progman" or "WorkerW";
        if (!desktop && rootClass != "CabinetWClass") return null;

        try
        {
            IUIAutomationElement? element = FindListItem(cursor);
            if (element is null) { Trace += " | ListItem yok"; return null; }

            return ResolveElement(element, under, desktop);
        }
        catch (COMException e)
        {
            Trace += $" | {e.HResult:X8} {e.TargetSite?.Name}";
            // Pencere veya öğe sorgu sırasında kapanmış olabilir.
            return null;
        }
    }

    private HoveredItem? ResolveElement(IUIAutomationElement element, HWND under, bool desktop)
    {
        string name = element.CurrentName.ToString();
        // Gezgin'de AutomationId öğenin sırasıdır; masaüstünde boştur, orada kardeşler sayılır.
        string id = element.CurrentAutomationId.ToString();
        if (desktop && id.Length == 0) id = SiblingIndex(element).ToString();

        IFolderView2? view = desktop ? DesktopView() : ExplorerView(under);
        if (view is null) { Trace += " | görünüm yok"; return null; }
        return Match(view, name, id);
    }

    private int SiblingIndex(IUIAutomationElement element)
    {
        int index = 0;
        for (var e = _walker.GetPreviousSiblingElement(element); e is not null; e = _walker.GetPreviousSiblingElement(e))
            if (e.CurrentControlType == UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId) index++;
        return index;
    }

    /// <summary>Tanılama: verilen pencerenin tüm öğelerini, pencere arkada kalsa bile çözer.</summary>
    public IEnumerable<string> ProbeWindow(nint handle)
    {
        var window = (HWND)handle;
        bool desktop = ClassNameOf(window) is "Progman" or "WorkerW";
        IUIAutomationCondition isItem = _automation.CreatePropertyCondition(
            UIA_PROPERTY_ID.UIA_ControlTypePropertyId, (int)UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId);
        IUIAutomationElementArray items = _automation.ElementFromHandle(window).FindAll(TreeScope.TreeScope_Descendants, isItem);
        for (int i = 0; i < items.Length; i++)
        {
            IUIAutomationElement item = items.GetElement(i);
            HWND host = default;
            for (var e = item; e is not null && host.IsNull; e = _walker.GetParentElement(e)) host = e.CurrentNativeWindowHandle;
            Trace = "";
            string result;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            try { result = ResolveElement(item, host, desktop)?.ToString() ?? "- " + Trace; }
            catch (COMException e) { result = $"{e.HResult:X8} {e.TargetSite?.Name}"; }
            yield return $"{item.CurrentName} => {result} {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms";
        }
    }

    /// <summary>Ucuz ön kontrol: imleç Gezgin veya masaüstü üzerinde mi?</summary>
    public static bool IsShellWindowAt(Point cursor) =>
        ClassNameOf(PInvoke.GetAncestor(PInvoke.WindowFromPoint(cursor), GET_ANCESTOR_FLAGS.GA_ROOT))
            is "CabinetWClass" or "Progman" or "WorkerW";

    private IUIAutomationElement? FindListItem(Point cursor)
    {
        IUIAutomationElement? element = _automation.ElementFromPoint(cursor);
        for (int depth = 0; element is not null && depth < 6; depth++)
        {
            if (element.CurrentControlType == UIA_CONTROLTYPE_ID.UIA_ListItemControlTypeId) return element;
            element = _walker.GetParentElement(element);
        }
        return null;
    }

    /// <summary>Etkin sekme, imlecin altındaki pencereyi içeren sekmedir; z-sırasına bakmaya gerek kalmaz.</summary>
    private IFolderView2? ExplorerView(HWND under)
    {
        int count = _shellWindows.Count;
        for (int i = 0; i < count; i++)
        {
            object? window = _shellWindows.Item(i);
            if (window is null || BrowserOf(window) is not { } browser) continue;

            HWND tab;
            unsafe { browser.GetWindow(&tab); }
            if (tab == under || PInvoke.IsChild(tab, under)) return ViewOf(browser);
        }
        return null;
    }

    private IFolderView2? DesktopView()
    {
        object location = 0; // CSIDL_DESKTOP
        object empty = null!;
        object? window = _shellWindows.FindWindowSW(location, empty, ShellWindowTypeConstants.SWC_DESKTOP, out _, ShellWindowFindWindowOptions.SWFO_NEEDDISPATCH);
        return window is not null && BrowserOf(window) is { } browser ? ViewOf(browser) : null;
    }

    private static unsafe IShellBrowser? BrowserOf(object window)
    {
        if (window is not Windows.Win32.System.Com.IServiceProvider provider) return null;
        Guid service = SidTopLevelBrowser, iid = typeof(IShellBrowser).GUID;
        provider.QueryService(&service, &iid, out void* browser);
        return Take<IShellBrowser>(browser);
    }

    private static IFolderView2? ViewOf(IShellBrowser browser)
    {
        browser.QueryActiveShellView(out IShellView view);
        return view as IFolderView2;
    }

    private static HoveredItem? Match(IFolderView2 view, string name, string id)
    {
        view.ItemCount(_SVGIO.SVGIO_ALLVIEW, out int count);

        if (int.TryParse(id, out int index) && index >= 0 && index < count
            && ItemAt(view, index) is { } direct && DisplayName(direct) == name)
        {
            return PathOf(direct) is { } path ? new HoveredItem(path, name, id, "sıra") : null;
        }

        // Ada göre arama: aynı ad iki kez geçiyorsa yanlış video açmaktansa hiç açma.
        IShellItem? found = null;
        for (int i = 0; i < count; i++)
        {
            if (ItemAt(view, i) is not { } item || DisplayName(item) != name) continue;
            if (found is not null) return null;
            found = item;
        }
        return found is not null && PathOf(found) is { } p ? new HoveredItem(p, name, id, "ad") : null;
    }

    private static unsafe IShellItem? ItemAt(IFolderView2 view, int index)
    {
        Guid iid = typeof(IShellItem).GUID;
        view.GetItem(index, &iid, out void* item);
        return Take<IShellItem>(item);
    }

    /// <summary>Ham COM işaretçisini sarmalar ve çağırana ait referansı bırakır.</summary>
    private static unsafe T? Take<T>(void* pointer) where T : class
    {
        if (pointer is null) return null;
        try { return Marshal.GetObjectForIUnknown((nint)pointer) as T; }
        finally { Marshal.Release((nint)pointer); }
    }

    private static string? DisplayName(IShellItem item) => NameOf(item, SIGDN.SIGDN_NORMALDISPLAY);

    private static string? PathOf(IShellItem item) => NameOf(item, SIGDN.SIGDN_FILESYSPATH);

    private static unsafe string? NameOf(IShellItem item, SIGDN kind)
    {
        try
        {
            PWSTR text;
            item.GetDisplayName(kind, &text);
            string value = text.ToString();
            Marshal.FreeCoTaskMem((nint)text.Value);
            return value;
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return null; // Dosya sisteminde karşılığı olmayan öğe (ör. Bu Bilgisayar)
        }
    }

    private static unsafe string ClassNameOf(HWND window)
    {
        const int capacity = 64;
        char* buffer = stackalloc char[capacity];
        int length = PInvoke.GetClassName(window, buffer, capacity);
        return new string(buffer, 0, length);
    }
}

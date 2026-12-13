using System.Threading;

namespace AllyOS.Services;

public static class Maintenance
{
    /// <summary>Run by the uninstaller: close the app and undo the Windows settings it changed.</summary>
    public static void PrepareUninstall()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting("AllyOS.Quit", out var quit))
            {
                quit.Set();
                for (var i = 0; i < 50 && Mutex.TryOpenExisting("AllyOS.Single", out var m); i++)
                {
                    m.Dispose();
                    Thread.Sleep(100);
                }
            }
            var settings = Settings.Load();
            if (settings.OriginalTaskbarState is { } state)
            {
                Native.SetTaskbarState(state);
                settings.OriginalTaskbarState = null;
                settings.Save();
            }
            Native.Autostart = false;
        }
        catch (Exception ex) { Log.Error("uninstall", ex); }
    }
}

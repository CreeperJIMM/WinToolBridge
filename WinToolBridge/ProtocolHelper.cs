using System.Diagnostics;
using Microsoft.Win32;

namespace WinToolBridge;

public static class ProtocolHelper
{
    public const string Scheme = "wintoolbridge";
    private const string ProtocolKeyPath = @"Software\Classes\" + Scheme;

    public static void EnsureRegistered()
    {
#if DEBUG
        return;
#else
        RegisterProtocol();
#endif
    }

    private static void RegisterProtocol()
    {
        if (Debugger.IsAttached) return;

        var exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath)) return;

        var command = $"\"{exePath}\" -silent";
        var icon = $"\"{exePath}\",0";

        try {
            using var protocolKey = Registry.CurrentUser.CreateSubKey(ProtocolKeyPath);
            if (protocolKey == null) return;

            protocolKey.SetValue(null, "URL:WinToolBridge Protocol");
            protocolKey.SetValue("URL Protocol", string.Empty);

            using var iconKey = protocolKey.CreateSubKey("DefaultIcon");
            iconKey?.SetValue(null, icon);

            using var commandKey = protocolKey.CreateSubKey(@"shell\open\command");
            commandKey?.SetValue(null, command);
        }
        catch (Exception ex) {
            ConsoleHelper.WriteLog($"[{DateTime.Now:HH:mm:ss}] [Protocol] Failed to register {Scheme}://: {ex.Message}");
        }
    }
}

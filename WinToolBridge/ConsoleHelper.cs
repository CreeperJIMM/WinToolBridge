using System.Runtime.InteropServices;
using System.Text;
using WinToolBridge.Resources;

namespace WinToolBridge;

public static class ConsoleHelper
{
    private const int SW_HIDE = 0;
    private const int SW_RESTORE = 9;
    private const int MAX_QUEUED_LOGS = 1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleOutputCP(uint wCodePageID);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCP(uint wCodePageID);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

    [DllImport("user32.dll")]
    private static extern bool DeleteMenu(IntPtr hMenu, uint uPosition, uint uFlags);

    private const uint SC_CLOSE = 0xF060;
    private const uint MF_BYCOMMAND = 0x00000000;

    private readonly record struct LogSegment(string Text, ConsoleColor? Color);

    private static bool _isAllocated = false;
    private static bool _writerStarted = false;
    private static readonly object _logLock = new();
    private static readonly Queue<LogSegment[]> _logQueue = new();
    private static System.Windows.Forms.Timer? _minimizeCheckTimer;

    public static void WriteLog(string message)
    {
        EnqueueSegments([new LogSegment(message + Environment.NewLine, null)]);
    }

    public static void WriteColoredLog(params (string Text, ConsoleColor? Color)[] segments)
    {
        var items = new LogSegment[segments.Length];
        for (int i = 0; i < segments.Length; i++) {
            items[i] = new LogSegment(segments[i].Text, segments[i].Color);
        }
        EnqueueSegments(items);
    }

    private static void EnqueueSegments(LogSegment[] segments)
    {
        lock (_logLock) {
            if (_logQueue.Count >= MAX_QUEUED_LOGS) {
                _logQueue.Dequeue();
            }
            _logQueue.Enqueue(segments);
            if (_isAllocated) {
                Monitor.Pulse(_logLock);
            }
        }
    }

    private static void EnsureWriterStarted()
    {
        if (_writerStarted) return;
        _writerStarted = true;
        var writer = new Thread(ProcessLogQueue) {
            IsBackground = true,
            Name = "WinToolBridge.ConsoleWriter"
        };
        writer.Start();
    }

    private static void ProcessLogQueue()
    {
        while (true) {
            LogSegment[] entry;
            lock (_logLock) {
                while (!_isAllocated || _logQueue.Count == 0) {
                    Monitor.Wait(_logLock);
                }
                entry = _logQueue.Dequeue();
            }

            try {
                bool changedColor = false;
                foreach (var segment in entry) {
                    if (segment.Color.HasValue) {
                        Console.ForegroundColor = segment.Color.Value;
                        changedColor = true;
                    }
                    Console.Write(segment.Text);
                }
                if (changedColor) {
                    Console.ResetColor();
                }
            }
            catch {
                // Ignore transient console output errors during shutdown or detached handles.
            }
        }
    }

    /// <summary>
    /// 即時查詢控制台是否正顯示在螢幕上且未被最小化
    /// </summary>
    public static bool IsVisible {
        get {
            IntPtr hWnd = GetConsoleWindow();
            if (hWnd == IntPtr.Zero) return false;
            return IsWindowVisible(hWnd) && !IsIconic(hWnd);
        }
    }

    /// <summary>
    /// 雙擊切換
    /// </summary>
    public static void ToggleConsole()
    {
        if (IsVisible) {
            HideConsole();
        }
        else {
            ShowConsole();
        }
    }

    public static void ShowConsole()
    {
        if (!_isAllocated) {
            AllocConsole();
            SetConsoleOutputCP(65001);
            SetConsoleCP(65001);
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            var standardOutput = new StreamWriter(Console.OpenStandardOutput(), Encoding.UTF8) { AutoFlush = true };
            Console.SetOut(standardOutput);

            IntPtr handle = GetConsoleWindow();
            if (handle != IntPtr.Zero) {
                IntPtr sysMenu = GetSystemMenu(handle, false);
                if (sysMenu != IntPtr.Zero) {
                    DeleteMenu(sysMenu, SC_CLOSE, MF_BYCOMMAND);
                }
            }

            Console.Title = string.Format(Strings.ConsoleTitle, LocalBridgeServer.SERVER_VERSION);

            Console.WriteLine();
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("========================================");
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine(Strings.ConsoleStarted);
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"localhost:{LocalBridgeServer.DEFAULT_PORT}");
            Console.WriteLine($"127.0.0.1:{LocalBridgeServer.DEFAULT_PORT}");
            Console.ForegroundColor = ConsoleColor.Cyan;
            Console.WriteLine("========================================\n");
            Console.ResetColor();

            StartMinimizeWatcher();
            lock (_logLock) {
                _isAllocated = true;
                EnsureWriterStarted();
                Monitor.Pulse(_logLock);
            }
        }

        IntPtr hWnd = GetConsoleWindow();
        if (hWnd != IntPtr.Zero) {
            ShowWindow(hWnd, SW_RESTORE);
            SetForegroundWindow(hWnd);
        }
    }

    public static void HideConsole()
    {
        IntPtr hWnd = GetConsoleWindow();
        if (hWnd != IntPtr.Zero) {
            ShowWindow(hWnd, SW_HIDE);
        }
    }

    private static void StartMinimizeWatcher()
    {
        _minimizeCheckTimer = new System.Windows.Forms.Timer {
            Interval = 200
        };
        _minimizeCheckTimer.Tick += (s, e) => {
            IntPtr hWnd = GetConsoleWindow();
            if (hWnd != IntPtr.Zero && IsIconic(hWnd)) {
                HideConsole();
            }
        };
        _minimizeCheckTimer.Start();
    }
}

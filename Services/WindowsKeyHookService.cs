using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using OurDock.Native;

namespace OurDock.Services;

public sealed class WindowsKeyHookService : IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly Win32.LowLevelKeyboardProc _proc;
    private IntPtr _hookHandle;
    private bool _winKeyDown;
    private bool _otherKeyPressed;
    private bool _disposed;

    public event Action? WindowsKeyTapped;

    public bool IsEnabled => _hookHandle != IntPtr.Zero;

    public WindowsKeyHookService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _proc = HookCallback;
    }

    public void SetEnabled(bool enabled)
    {
        if (_disposed) return;
        if (enabled && _hookHandle == IntPtr.Zero)
        {
            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            IntPtr hMod = Win32.GetModuleHandle(curModule?.ModuleName);
            _hookHandle = Win32.SetWindowsHookEx(Win32.WH_KEYBOARD_LL, _proc, hMod, 0);
            if (_hookHandle == IntPtr.Zero)
                LogService.Warn("WindowsKeyHook", $"SetWindowsHookEx failed (err={Marshal.GetLastWin32Error()}).");
        }
        else if (!enabled && _hookHandle != IntPtr.Zero)
        {
            Win32.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
            _winKeyDown = false;
            _otherKeyPressed = false;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var kb = Marshal.PtrToStructure<Win32.KBDLLHOOKSTRUCT>(lParam);
            bool injected = (kb.flags & Win32.LLKHF_INJECTED) != 0;

            if (!injected)
            {
                int msg = wParam.ToInt32();
                bool isDown = msg == Win32.WM_KEYDOWN || msg == Win32.WM_SYSKEYDOWN;
                bool isUp = msg == Win32.WM_KEYUP || msg == Win32.WM_SYSKEYUP;
                bool isWinKey = kb.vkCode == Win32.VK_LWIN || kb.vkCode == Win32.VK_RWIN;

                if (isWinKey)
                {
                    if (isDown)
                    {
                        if (!_winKeyDown)
                        {
                            _winKeyDown = true;
                            _otherKeyPressed = false;
                        }
                    }
                    else if (isUp && _winKeyDown)
                    {
                        _winKeyDown = false;
                        if (!_otherKeyPressed)
                        {
                            // Inject an unassigned key tap (0xFF) so Windows treats the Win press as a cancelled combo
                            // instead of opening the native Start Menu on keyup, while still releasing Win cleanly.
                            Win32.keybd_event(0xFF, 0, 0, UIntPtr.Zero);
                            Win32.keybd_event(0xFF, 0, Win32.KEYEVENTF_KEYUP, UIntPtr.Zero);
                            _dispatcher.BeginInvoke(() => WindowsKeyTapped?.Invoke());
                        }
                        _otherKeyPressed = false;
                    }
                }
                else if (_winKeyDown && isDown)
                {
                    _otherKeyPressed = true;
                }
            }
        }

        return Win32.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        SetEnabled(false);
        _disposed = true;
    }
}

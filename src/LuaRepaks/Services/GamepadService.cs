using System.Runtime.InteropServices;
using System.Windows;

namespace LuaToolsGui.Services;

public enum GamepadButtonAction
{
    Left,
    Right,
    Up,
    Down,
    Confirm,     // A
    Cancel,      // B
    Details,     // X
    Favorite,    // Y
    TabPrev,     // LB
    TabNext,     // RB
    Surprise,    // Start / Menu
}

/// <summary>
/// Native XInput gamepad poller (xinput1_4.dll with xinput9_1_0.dll fallback) with
/// console-feel hold-to-repeat directional scrolling for Big Picture mode.
/// </summary>
public sealed class GamepadService : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint dwPacketNumber;
        public XInputGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState910(uint dwUserIndex, out XInputState pState);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private static readonly uint CurrentProcessId = (uint)Environment.ProcessId;

    private const ushort DpadUp = 0x0001;
    private const ushort DpadDown = 0x0002;
    private const ushort DpadLeft = 0x0004;
    private const ushort DpadRight = 0x0008;
    private const ushort ButtonStart = 0x0010;
    private const ushort LeftShoulder = 0x0100;
    private const ushort RightShoulder = 0x0200;
    private const ushort ButtonA = 0x1000;
    private const ushort ButtonB = 0x2000;
    private const ushort ButtonX = 0x4000;
    private const ushort ButtonY = 0x8000;

    private CancellationTokenSource? _cts;
    private Task? _pollTask;
    private ushort _prevButtons;
    private int _prevNavDir;
    private int _holdTicks;
    private bool _useLegacyDll;
    private bool _wasForeground = true;
    private DateTime _regainedFocusUtc = DateTime.MinValue;

    public bool IsConnected { get; private set; }
    public bool IsAppForeground { get; private set; } = true;
    public event Action<GamepadButtonAction>? ButtonPressed;
    public event Action<bool>? ConnectionChanged;
    public event Action<bool>? ForegroundChanged;

    /// <summary>True only when a window belonging to this LuaRepaks process currently owns Windows foreground focus.</summary>
    public static bool CheckIsCurrentProcessForeground()
    {
        try
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            _ = GetWindowThreadProcessId(fg, out uint pid);
            return pid == CurrentProcessId;
        }
        catch { return false; }
    }

    public void Start()
    {
        if (_cts is not null) return;
        _cts = new CancellationTokenSource();
        _prevButtons = 0;
        _prevNavDir = 0;
        _holdTicks = 0;
        _pollTask = Task.Run(() => PollLoopAsync(_cts.Token), _cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _pollTask = null;
    }

    public void Dispose() => Stop();

    private uint TryGetState(uint index, out XInputState state)
    {
        try
        {
            return _useLegacyDll ? XInputGetState910(index, out state) : XInputGetState14(index, out state);
        }
        catch (DllNotFoundException) when (!_useLegacyDll)
        {
            _useLegacyDll = true;
            try { return XInputGetState910(index, out state); }
            catch { state = default; return 1167; }
        }
        catch
        {
            state = default;
            return 1167;
        }
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(50));
        while (await timer.WaitForNextTickAsync(ct))
        {
            bool fg = CheckIsCurrentProcessForeground();
            if (fg != _wasForeground)
            {
                _wasForeground = fg;
                IsAppForeground = fg;
                if (fg) _regainedFocusUtc = DateTime.UtcNow;
                Dispatch(() => ForegroundChanged?.Invoke(fg));
            }

            uint res = TryGetState(0, out var state);
            bool connected = res == 0;
            if (connected != IsConnected)
            {
                IsConnected = connected;
                Dispatch(() => ConnectionChanged?.Invoke(connected));
            }
            if (!connected)
            {
                _prevButtons = 0;
                _prevNavDir = 0;
                _holdTicks = 0;
                continue;
            }

            ushort cur = state.Gamepad.wButtons;

            // Ignore ALL controller input while another app or launched game owns the foreground,
            // and absorb already-held buttons for 350ms right after returning to LuaRepaks!
            if (!fg || (DateTime.UtcNow - _regainedFocusUtc).TotalMilliseconds < 350)
            {
                _prevButtons = cur;
                _prevNavDir = 0;
                _holdTicks = 0;
                continue;
            }

            ushort rising = (ushort)(cur & ~_prevButtons);
            _prevButtons = cur;

            // Console hold-to-repeat on horizontal D-pad / Left Stick
            int navDir = 0;
            if ((cur & DpadLeft) != 0 || state.Gamepad.sThumbLX < -15000) navDir = -1;
            else if ((cur & DpadRight) != 0 || state.Gamepad.sThumbLX > 15000) navDir = 1;

            if (navDir != 0)
            {
                if (navDir != _prevNavDir)
                {
                    _holdTicks = 0;
                    Emit(navDir < 0 ? GamepadButtonAction.Left : GamepadButtonAction.Right);
                }
                else
                {
                    _holdTicks++;
                    // Repeat after 350ms (7 ticks), then every 150ms (3 ticks)
                    if (_holdTicks >= 7 && (_holdTicks - 7) % 3 == 0)
                        Emit(navDir < 0 ? GamepadButtonAction.Left : GamepadButtonAction.Right);
                }
            }
            else
            {
                _holdTicks = 0;
            }
            _prevNavDir = navDir;

            if ((rising & DpadUp) != 0) Emit(GamepadButtonAction.Up);
            if ((rising & DpadDown) != 0) Emit(GamepadButtonAction.Down);
            if ((rising & ButtonA) != 0) Emit(GamepadButtonAction.Confirm);
            if ((rising & ButtonB) != 0) Emit(GamepadButtonAction.Cancel);
            if ((rising & ButtonX) != 0) Emit(GamepadButtonAction.Details);
            if ((rising & ButtonY) != 0) Emit(GamepadButtonAction.Favorite);
            if ((rising & LeftShoulder) != 0) Emit(GamepadButtonAction.TabPrev);
            if ((rising & RightShoulder) != 0) Emit(GamepadButtonAction.TabNext);
            if ((rising & ButtonStart) != 0) Emit(GamepadButtonAction.Surprise);
        }
    }

    private void Emit(GamepadButtonAction action) => Dispatch(() => ButtonPressed?.Invoke(action));

    private static void Dispatch(Action a)
    {
        var d = Application.Current?.Dispatcher;
        if (d is null || d.CheckAccess()) a();
        else d.BeginInvoke(a);
    }
}

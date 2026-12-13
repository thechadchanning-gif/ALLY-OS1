using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace AllyOS.Services;

[Flags]
public enum Pad
{
    None = 0, Up = 0x1, Down = 0x2, Left = 0x4, Right = 0x8, Menu = 0x10, View = 0x20,
    LB = 0x100, RB = 0x200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000
}

public class Gamepad
{
    [StructLayout(LayoutKind.Sequential)]
    private struct State { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
    [DllImport("xinput1_4.dll")] private static extern uint XInputGetState(uint index, out State state);

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private Pad _previous;
    private DateTime _repeatAt;

    public event Action<Pad>? Pressed;
    public bool SwapAB { get; set; }
    /// <summary>How far the left stick must move before it counts (0-32767).</summary>
    public int DeadZone { get; set; } = 16000;

    /// <summary>Input is ignored unless this returns true, so a running game never drives the shell.</summary>
    public Gamepad(Func<bool> isActive)
    {
        _timer.Tick += (_, _) =>
        {
            var active = isActive();
            var interval = TimeSpan.FromMilliseconds(active ? 30 : 250);
            if (_timer.Interval != interval) _timer.Interval = interval;
            var now = Read(DeadZone);
            if (!active) { _previous = now; return; }

            var fresh = now & ~_previous;
            var held = now & (Pad.Up | Pad.Down | Pad.Left | Pad.Right);
            if (fresh != Pad.None) _repeatAt = DateTime.UtcNow.AddMilliseconds(400);
            else if (held != Pad.None && DateTime.UtcNow >= _repeatAt)
            {
                fresh = held;
                _repeatAt = DateTime.UtcNow.AddMilliseconds(120);
            }
            _previous = now;

            foreach (var button in Enum.GetValues<Pad>())
                if (button != Pad.None && fresh.HasFlag(button))
                    Pressed?.Invoke(SwapAB && button is Pad.A or Pad.B ? button ^ (Pad.A | Pad.B) : button);
        };
        _timer.Start();
    }

    private static Pad Read(int zone)
    {
        var result = Pad.None;
        for (uint i = 0; i < 4; i++)
        {
            if (XInputGetState(i, out var s) != 0) continue;
            result |= (Pad)s.Buttons;
            if (s.LY > zone) result |= Pad.Up;
            if (s.LY < -zone) result |= Pad.Down;
            if (s.LX < -zone) result |= Pad.Left;
            if (s.LX > zone) result |= Pad.Right;
        }
        return result;
    }
}

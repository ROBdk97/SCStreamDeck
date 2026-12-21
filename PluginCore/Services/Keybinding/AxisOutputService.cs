using WindowsInput;
using WindowsInput.Native;

namespace SCStreamDeck.Services.Keybinding;

internal sealed class AxisOutputService(IInputSimulator inputSimulator)
{
    private static readonly object s_axisLock = new();

    internal void Rotate(string output, IReadOnlyList<DirectInputKeyCode> keys, int ticks, int sensitivity, bool reverse)
    {
        if (ticks == 0) return;
        lock (s_axisLock)
        {
            int pressed = 0;
            try
            {
                foreach (DirectInputKeyCode key in keys)
                {
                    inputSimulator.Keyboard.KeyDown(key);
                    pressed++;
                }
                Rotate(output, ticks, sensitivity, reverse);
            }
            finally
            {
                for (int i = pressed - 1; i >= 0; i--)
                    inputSimulator.Keyboard.KeyUp(keys[i]);
            }
        }
    }

    internal void Rotate(string output, int ticks, int sensitivity, bool reverse)
    {
        if (ticks == 0) return;

        int multiplier = Math.Clamp(sensitivity, 1, 5) * (reverse ? -1 : 1);
        int amount = (int)Math.Clamp((long)ticks * multiplier, -500L, 500L);
        switch (output)
        {
            case "maxis_x":
                inputSimulator.Mouse.MoveMouseBy(amount, 0);
                break;
            case "maxis_y":
                inputSimulator.Mouse.MoveMouseBy(0, amount);
                break;
            case "maxis_z" or "mwheel" or "mwheel_up" or "mwheel_down":
                int direction = Math.Sign(amount) * (output == "mwheel_down" ? -1 : 1);
                for (int i = 0; i < Math.Abs(amount); i++)
                    inputSimulator.Mouse.VerticalScroll(direction);
                break;
        }
    }
}

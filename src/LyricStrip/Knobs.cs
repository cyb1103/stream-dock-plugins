using System.Runtime.InteropServices;
using System.Text.Json;

// Commands are emitted only for a visible lyric segment, on a host event.
static class Knobs
{
    const ushort Previous = 0xB1, PlayPause = 0xB3, Next = 0xB0, Mute = 0xAD;
    const ushort Quieter = 0xAE, Louder = 0xAF;
    static readonly ushort[] Press = { Previous, PlayPause, Next, Mute };
    static readonly long[] LastPress = new long[4];

    // Keep decoding separate from SendInput so synthetic messages can be tested
    // without changing the user's playback state or volume.
    internal static ushort Decode(int part, JsonElement message, long now)
    {
        if ((uint)part >= Press.Length || message.ValueKind != JsonValueKind.Object ||
            !message.TryGetProperty("event", out var ev) || ev.ValueKind != JsonValueKind.String)
            return 0;
        switch (ev.GetString())
        {
            case "dialDown":
            case "keyDown":
                // Some hosts also route the same press as a keypad event.
                if (LastPress[part] != 0 && now - LastPress[part] < 180) return 0;
                LastPress[part] = now;
                return Press[part];
            case "dialRotate":
                if (!message.TryGetProperty("payload", out var p) || p.ValueKind != JsonValueKind.Object ||
                    (p.TryGetProperty("pressed", out var held) && held.ValueKind == JsonValueKind.True) ||
                    !p.TryGetProperty("ticks", out var ticks) || ticks.ValueKind != JsonValueKind.Number ||
                    !ticks.TryGetInt32(out int amount) || amount == 0)
                    return 0;
                // One native step per packet, including accelerated knob turns.
                return amount < 0 ? Quieter : Louder;
            default:
                return 0;
        }
    }

    public static void Handle(int part, JsonElement message)
    {
        ushort key = Decode(part, message, Environment.TickCount64);
        if (key == 0) return;
        // Batch the press and release. No foreground switching or global hook.
        var down = new Input { Type = 1, Data = new Key { VirtualKey = key, Flags = 1 } };
        var up = down;
        up.Data.Flags |= 2;
        if (SendInput(2, new[] { down, up }, Marshal.SizeOf<Input>()) == 1)
            SendInput(1, new[] { up }, Marshal.SizeOf<Input>());
    }

    [DllImport("user32.dll")]
    static extern uint SendInput(uint count, [In] Input[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public Key Data;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Key
    {
        public ushort VirtualKey, Scan;
        public uint Flags, Time;
        public nuint ExtraInfo;
        // INPUT's union must have space for MOUSEINPUT even with INPUT_KEYBOARD.
        public uint Padding1, Padding2;
    }
}

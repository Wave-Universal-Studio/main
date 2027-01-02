using System.Runtime.InteropServices;

namespace WaveStudio.Desktop;

// Modificadores do RegisterHotKey. NoRepeat evita disparos pela repetição automática do teclado.
[Flags]
internal enum HotkeyModifiers : uint
{
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    NoRepeat = 0x4000,
}

// Atalhos globais do soundboard (F8-I15), substituíveis nos testes. Usar só na thread da interface.
internal interface ISoundboardHotkeys : IDisposable
{
    event Action<int>? Pressed;
    // Falso quando a combinação já está em uso por outro programa ou é reservada pelo Windows.
    bool Register(int id, HotkeyModifiers modifiers, Keys key);
    void Unregister(int id);
}

// Janela invisível, só de mensagens, que recebe WM_HOTKEY. Ela só é criada no primeiro registro, então
// com os atalhos globais desligados nada é pedido ao Windows.
internal sealed class SoundboardHotkeys : NativeWindow, ISoundboardHotkeys
{
    private const int HotkeyMessage = 0x0312;
    private static readonly nint MessageOnlyParent = -3;
    private readonly HashSet<int> registered = [];
    private bool disposed;

    public event Action<int>? Pressed;

    public bool Register(int id, HotkeyModifiers modifiers, Keys key)
    {
        if (disposed) return false;
        if (Handle == 0) CreateHandle(new CreateParams { Parent = MessageOnlyParent });
        if (!RegisterHotKey(Handle, id, (uint)modifiers, (uint)key)) return false;
        registered.Add(id);
        return true;
    }

    public void Unregister(int id)
    {
        if (registered.Remove(id)) UnregisterHotKey(Handle, id);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (int id in registered.ToArray()) Unregister(id);
        if (Handle != 0) DestroyHandle();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == HotkeyMessage && registered.Contains((int)m.WParam)) Pressed?.Invoke((int)m.WParam);
        else base.WndProc(ref m);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}

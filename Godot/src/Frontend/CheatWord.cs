using Godot;

namespace SpiderBrowser.Frontend;

internal static class CheatWord
{
    private const string Word = "wetcatsky";
    private const int Short = 6;
    private const ulong Patience = 900;
    private static ulong s_event, s_at;
    private static bool s_fits;

    internal static int Cats { get; private set; }
    internal static int Skies { get; private set; }
    internal static int Far { get; private set; }
    internal static int Reached { get; private set; }
    internal static bool Done => Reached == Short || Reached == Word.Length;
    internal static bool Stale => Far == 0 || Time.GetTicksMsec() - s_at > Patience;
    internal static string Since(int from) => Reached > from ? Word[from..Reached] : "";

    internal static bool Hear(InputEventKey key)
    {
        if (!key.Pressed || key.Echo) return false;
        if (key.GetInstanceId() == s_event) return s_fits;
        s_event = key.GetInstanceId();
        if (Stale) Far = 0;
        bool plain = !key.CtrlPressed && !key.AltPressed && !key.MetaPressed;
        s_fits = plain && Is(key, Word[Far]);
        if (s_fits) Reached = ++Far;
        else Far = plain && Is(key, Word[0]) ? 1 : 0;
        s_at = Time.GetTicksMsec();
        if (!s_fits) return false;
        if (Far == Short) ++Cats;
        if (Far < Word.Length) return true;
        Far = 0;
        ++Cats;
        ++Skies;
        return true;
    }

    private static bool Is(InputEventKey key, char letter)
    {
        var wanted = (Key)char.ToUpperInvariant(letter);
        return key.Keycode == wanted || key.PhysicalKeycode == wanted;
    }
}

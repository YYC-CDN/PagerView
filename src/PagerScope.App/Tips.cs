// Produced by MrBungle
// 2026-12-21

namespace PagerScope.App;

// Tooltips that pop up straight away and stay up long enough to read (MrBungle, 2026-12-21: the Windows default
// half-second wait meant a quick mouse never saw them).
public static class Tips
{
    public static ToolTip Fast() => new()
    {
        InitialDelay = 1,
        ReshowDelay = 1,
        AutoPopDelay = 30000,
        ShowAlways = true,
    };
}

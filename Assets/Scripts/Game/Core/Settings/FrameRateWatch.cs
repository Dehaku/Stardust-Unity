/// <summary>
/// Watches the frame rate for a player's first two minutes in a game and says when it is too slow (pure, tested in EditMode). GraphicsOptimizer feeds it every
/// frame. The rate is taken over whole seconds, so one long frame is not a slow game: only SlowSeconds slow ones in a row are.
/// </summary>
public sealed class FrameRateWatch
{
    /// <summary>How long it watches, in seconds of play.</summary>
    public const float WatchSeconds = 120f;
    /// <summary>
    /// A second under this many frames is slow. The aim is 60, but a browser on a 60 Hz screen never shows more than that and a healthy game there measures 59 and
    /// a bit, so 60 itself would call every such machine slow.
    /// </summary>
    public const float SlowFps = 57f;
    /// <summary>This many slow seconds in a row are too slow.</summary>
    public const int SlowSeconds = 4;
    /// <summary>After loading, or after the player was away, the rate is not judged for this long: the nearest rocks are still being built.</summary>
    public const float SettleSeconds = 5f;
    /// <summary>A frame longer than this is the page having been hidden, not a slow game.</summary>
    public const float AwaySeconds = 1f;

    float watched, settle = SettleSeconds, second;
    int frames, slow;

    /// <summary>The two minutes are up, or it has said the game is too slow: nothing more to watch.</summary>
    public bool Over { get; private set; }

    /// <summary>The game is loading or the player is away: what was measured is dropped, and it settles again. The time already watched counts.</summary>
    public void Interrupt()
    {
        settle = SettleSeconds;
        second = 0f;
        frames = slow = 0;
    }

    /// <summary>One frame of play took this long. True once, when the game has been too slow for too long.</summary>
    public bool Frame(float seconds)
    {
        if (Over) return false;
        if (seconds > AwaySeconds) { Interrupt(); return false; }
        watched += seconds;
        if (watched >= WatchSeconds) { Over = true; return false; }
        if (settle > 0f) { settle -= seconds; return false; }
        second += seconds;
        frames++;
        if (second < 1f) return false;
        slow = frames / second < SlowFps ? slow + 1 : 0;
        second = 0f;
        frames = 0;
        if (slow < SlowSeconds) return false;
        Over = true;
        return true;
    }
}

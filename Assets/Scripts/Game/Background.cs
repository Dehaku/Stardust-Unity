using System;
using System.Threading.Tasks;

/// <summary>
/// Work that runs on a worker thread where there are threads, and right away (on the calling thread) where there are none: a web build has
/// no thread pool, so a Task.Run there never starts and whatever waits on it waits for ever (sectors never generated, saves never decoded).
/// </summary>
public static class Background
{
    /// <summary>False in a web build: work handed to Run is done before Run returns, so callers should hand it over a little at a time.</summary>
#if UNITY_WEBGL && !UNITY_EDITOR
    public const bool HasThreads = false;
#else
    public const bool HasThreads = true;
#endif

    /// <summary>Task.Run where there are threads; otherwise does the work now and returns it as a finished (or faulted) task.</summary>
    public static Task<T> Run<T>(Func<T> work)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        try { return Task.FromResult(work()); }
        catch (Exception e) { return Task.FromException<T>(e); }
#else
        return Task.Run(work);
#endif
    }
}

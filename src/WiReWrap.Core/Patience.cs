namespace WiReWrap.Core;

/// <summary>
/// Virus scanners and the search of Windows open a file that has just been written, for a moment. That is no reason to
/// give up on a game, and even less to leave it changed by half.
/// </summary>
internal static class Patience
{
    /// <summary>Does something with a file, and again a little later if it is taken: 10 ms, then twice as long each time.</summary>
    /// <param name="step">It must be possible to do it again after it has failed.</param>
    public static void Try(Action step, int tries = 5)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                step();
                return;
            }
            // (ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION; a file that is deleted while somebody has it open denies access)
            catch (Exception e) when (i < tries && (e is UnauthorizedAccessException || e is IOException && (e.HResult & 0xFFFF) is 32 or 33)) { Thread.Sleep(5 << i); }
        }
    }

    public static void Move(string from, string to, bool overwrite = false) => Try(() => File.Move(from, to, overwrite));
    public static void Delete(string file) => Try(() => File.Delete(file));
}

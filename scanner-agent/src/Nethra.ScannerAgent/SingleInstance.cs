namespace Nethra.ScannerAgent;

internal static class SingleInstance
{
    /// <summary>Returns null when another agent on this PC already works for this API. Two agents would take each other's jobs.</summary>
    public static Mutex? TryAcquire(string apiUrl)
    {
        try
        {
            // "Global" covers the Windows service too, which runs in another session than a console window.
            var mutex = new Mutex(false, $@"Global\NethraScannerAgent-{new Uri(apiUrl).Authority}", out var createdNew);
            if (createdNew)
                return mutex;

            mutex.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // It exists, but belongs to another account, such as that of the service.
            return null;
        }
    }
}

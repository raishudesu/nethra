using System.Runtime.InteropServices;

namespace Nethra.WifiHelper;

/// <summary>A profile as Windows names it: the adapter that it belongs to, and its name.</summary>
internal readonly record struct ProfileName(Guid Adapter, string Name);

internal interface ISavedNetworks
{
    IReadOnlyList<ProfileName> GetNames();

    /// <summary>Returns the profile as XML, or null when Windows does not give it.</summary>
    string? GetProfile(ProfileName profile, bool withPassword);
}

/// <summary>The few Wi-Fi calls of Windows that the helper needs. None of them changes anything.</summary>
internal sealed class SavedNetworks : ISavedNetworks
{
    private const int MaxItems = 1000;
    private const int ListHeader = 8, AdapterSize = 532, ProfileSize = 516, NameChars = 256;
    private const uint PlaintextKey = 4;

    public IReadOnlyList<ProfileName> GetNames() => WithHandle(handle =>
    {
        var names = new List<ProfileName>();
        Check(WlanEnumInterfaces(handle, 0, out var adapters));
        foreach (var item in Items(adapters, AdapterSize))
        {
            var adapter = Marshal.PtrToStructure<Guid>(item);
            // An adapter that was just removed has no list.
            if (WlanGetProfileList(handle, adapter, 0, out var profiles) != 0)
                continue;
            foreach (var profile in Items(profiles, ProfileSize))
                names.Add(new ProfileName(adapter, Marshal.PtrToStringUni(profile, NameChars).Split('\0')[0]));
        }
        // With two adapters, most networks are saved for both.
        return names.DistinctBy(profile => profile.Name).ToList();
    });

    public string? GetProfile(ProfileName profile, bool withPassword) => WithHandle(handle =>
    {
        var flags = withPassword ? PlaintextKey : 0;
        if (WlanGetProfile(handle, profile.Adapter, profile.Name, 0, out var xml, ref flags, 0) != 0)
            return null;
        try
        {
            return Marshal.PtrToStringUni(xml);
        }
        finally
        {
            WlanFreeMemory(xml);
        }
    });

    private static T WithHandle<T>(Func<nint, T> read)
    {
        Check(WlanOpenHandle(2, 0, out _, out var handle));
        try
        {
            return read(handle);
        }
        finally
        {
            _ = WlanCloseHandle(handle, 0);
        }
    }

    /// <summary>The addresses of the items in a list that Windows allocated. Frees the list after the last one.</summary>
    private static IEnumerable<nint> Items(nint list, int size)
    {
        try
        {
            var count = Math.Clamp(Marshal.ReadInt32(list), 0, MaxItems);
            for (var i = 0; i < count; i++)
                yield return list + ListHeader + i * size;
        }
        finally
        {
            WlanFreeMemory(list);
        }
    }

    private static void Check(uint error)
    {
        if (error != 0)
            throw new InvalidOperationException($"Windows could not read the saved networks (error {error}).");
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiatedVersion, out nint handle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(nint handle, nint reserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(nint handle, nint reserved, out nint list);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanGetProfileList(nint handle, in Guid adapter, nint reserved, out nint list);

    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
    private static extern uint WlanGetProfile(nint handle, in Guid adapter, string name, nint reserved, out nint xml, ref uint flags, nint grantedAccess);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(nint memory);
}

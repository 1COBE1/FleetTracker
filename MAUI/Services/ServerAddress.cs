namespace MAUI.Services;

/// <summary>Where the API is. On a phone that is never the phone itself, so it can be changed in the menu.</summary>
public static class ServerAddress
{
    private const string Key = "server";

    // An Android emulator reaches the PC it runs on at this address
    private static string Default => DeviceInfo.Platform == DevicePlatform.Android && DeviceInfo.DeviceType == DeviceType.Virtual
        ? "http://10.0.2.2:5108"
        : "http://localhost:5108";

    public static string Current => Preferences.Default.Get(Key, Default);

    /// <summary>False when this isn't an address. It is used from the next start of the app.</summary>
    public static bool TrySave(string address)
    {
        if (!Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return false;
        Preferences.Default.Set(Key, uri.GetLeftPart(UriPartial.Authority));
        return true;
    }
}

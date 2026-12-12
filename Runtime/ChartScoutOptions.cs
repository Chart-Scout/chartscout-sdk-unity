/// <summary>Options for <see cref="ChartScout.Init"/>.</summary>
public sealed class ChartScoutOptions
{
    /// <summary>Where the SDK sends to. Change it only for testing. Default https://chartscout.com.</summary>
    public string BaseAddress { get; set; } = ChartScout.DefaultBaseAddress;

    /// <summary>Writes what the SDK does to the Unity console. Problems that need fixing are always logged.</summary>
    public bool DebugLogging { get; set; }

    /// <summary>
    /// Marks this build as a development build: ChartScout still answers (settings, kids-safe) and shows that the
    /// app was heard from, but keeps none of its usage or crashes. The Editor is always treated this way.
    /// Off by default; Debug.isDebugBuild is one way to set it.
    /// </summary>
    public bool Development { get; set; }

    /// <summary>
    /// Where this build is sold, for its cross-promotion: appstore, googleplay, amazon, samsung, meta, steam or
    /// other. Leave it unset to go by the platform: appstore on iOS and macOS, googleplay on Android, meta on Meta
    /// Quest, other elsewhere (in the Editor, by the build target). Set it for builds sold elsewhere, like "amazon"
    /// for an Android build for the Amazon Appstore. An unknown value is ignored.
    /// </summary>
    public string Store { get; set; }

    /// <summary>
    /// On desktop and WebGL, losing window focus counts as going to the background (no play time is counted, and an
    /// app that ends then isn't reported as having closed unexpectedly), except while an XR headset is in use. Set
    /// this to ignore window focus altogether and say yourself when the app goes to the background and comes back,
    /// with <see cref="ChartScout.SetForeground"/>: for example a PC VR app following its OpenXR session's focus.
    /// Pausing still counts either way. Off by default.
    /// </summary>
    public bool IgnoreWindowFocus { get; set; }
}

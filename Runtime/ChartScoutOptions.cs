/// <summary>Options for <see cref="ChartScout.Init"/>.</summary>
public sealed class ChartScoutOptions
{
    /// <summary>Where the SDK sends to. Change it only for testing. Default https://chartscout.com.</summary>
    public string BaseAddress { get; set; } = ChartScout.DefaultBaseAddress;

    /// <summary>Writes what the SDK does to the Unity console. Problems that need fixing are always logged.</summary>
    public bool DebugLogging { get; set; }
}

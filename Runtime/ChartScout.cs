using System;
using System.IO;
using System.Threading;
using ChartScoutSdk;

/// <summary>
/// ChartScout: usage counts, crash reports and remote settings for your app. Call <see cref="Init"/> once, as early
/// as you can. No identifiers are sent. None of these calls ever throws into your app.
/// </summary>
public static class ChartScout
{
    internal const string DefaultBaseAddress = "https://chartscout.com";

    static readonly object gate = new object();
    static Engine engine;
    static ChartScoutRunner runner;
    static UnityLog log;
    static int mainThreadId = -1;
    static bool warnedInternal;
    [ThreadStatic] static bool inLogHandler;

    /// <summary>
    /// Called on the main thread when new remote settings arrive and differ from the ones stored on the device.
    /// </summary>
    public static event Action SettingsChanged;

    /// <summary>
    /// Starts ChartScout. Call it once, from the main thread, as early as you can (a
    /// [RuntimeInitializeOnLoadMethod] or the first scene's Awake). Calling it again does nothing.
    /// </summary>
    /// <param name="appId">The app ID from the app's Usage &amp; crashes page in ChartScout (Set up tab), like csa_k3v9q2m8x4w7r1t6p5z0.</param>
    /// <param name="options">Optional: another base address for testing, debug logging.</param>
    public static void Init(string appId, ChartScoutOptions options = null)
    {
        Engine started = null;
        try
        {
            lock (gate)
            {
                if (engine != null)
                {
                    if (runner != null)
                    {
                        log.Info("Init was called again; ChartScout is already running.");
                        return;
                    }
                    StopLocked(false); // left over from an earlier play session
                }
                if (!UnityEngine.Application.isPlaying)
                {
                    UnityEngine.Debug.LogWarning("[ChartScout] Init only works while the app is playing.");
                    return;
                }
                if (!Text.IsValidAppId(appId))
                {
                    UnityEngine.Debug.LogWarning("[ChartScout] Init: \"" + appId + "\" is not an app ID. App IDs are csa_ followed by 20 " +
                                     "lowercase letters and digits; copy yours from the app's Usage & crashes page (Set up tab) in ChartScout.");
                    return;
                }
                options = options ?? new ChartScoutOptions();
                string baseAddress = Text.CleanBaseAddress(options.BaseAddress);
                if (baseAddress == null)
                {
                    UnityEngine.Debug.LogWarning("[ChartScout] Init: the base address \"" + options.BaseAddress + "\" isn't an http(s) address; using " + DefaultBaseAddress + ".");
                    baseAddress = DefaultBaseAddress;
                }

                mainThreadId = Thread.CurrentThread.ManagedThreadId;
                string rawModel = UnityEngine.SystemInfo.deviceModel;
                string platform = DeviceInfo.Platform(UnityEngine.Application.platform, rawModel);
                string version = UnityEngine.Application.version;
                var cfg = new EngineConfig
                {
                    AppId = appId,
                    Url = baseAddress + "/sdk/v1/send",
                    AppVersion = Text.Truncate(string.IsNullOrEmpty(version) ? "0" : version.Trim(), Text.MaxAppVersion),
                    Platform = platform,
                    Os = Text.ParseOsVersion(UnityEngine.SystemInfo.operatingSystem),
                    Model = DeviceInfo.Model(rawModel),
                    // Closing a browser tab can't be told apart from a crash, so WebGL sends no "exit" reports;
                    // nor does the Editor, where nothing is kept anyway.
                    DetectExits = platform != "webgl" && !UnityEngine.Application.isEditor,
                    // Editor sessions and development builds don't count as usage.
                    Dev = UnityEngine.Application.isEditor || options.Development,
                };
                // persistentDataPath can only be read on the main thread: kept here for crashes on other threads.
                var storage = new FileStorage(Path.Combine(UnityEngine.Application.persistentDataPath, "ChartScout"));

                var go = new UnityEngine.GameObject("ChartScout");
                go.hideFlags = UnityEngine.HideFlags.HideInHierarchy | UnityEngine.HideFlags.HideInInspector;
                UnityEngine.Object.DontDestroyOnLoad(go);
                var newRunner = go.AddComponent<ChartScoutRunner>();
                var newLog = new UnityLog(options.DebugLogging);
                var newEngine = new Engine(cfg, storage, newRunner, () => DateTime.UtcNow, newLog, RaiseSettingsChanged);
                newRunner.Log = newLog;
                newRunner.FocusLossIsBackground = DeviceInfo.FocusLossIsBackground(platform);

                newEngine.Start();
                newRunner.Engine = newEngine;
                engine = newEngine;
                runner = newRunner;
                log = newLog;
                UnityEngine.Application.logMessageReceivedThreaded -= OnLog;
                UnityEngine.Application.logMessageReceivedThreaded += OnLog;
                newLog.Info("Started for " + appId + ": " + platform + " " + cfg.Os + ", app version " + cfg.AppVersion + ".");
                started = newEngine;
            }
            started.Send(true);
        }
        catch (Exception e)
        {
            InternalError(e);
        }
    }

    /// <summary>Counts one of your app's events. Names are 1 to 40 of A-Z a-z 0-9 _ . : - (like "level_complete").</summary>
    public static void Track(string name)
    {
        try
        {
            var e = engine;
            if (e != null) e.Track(name);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    /// <summary>Reports an exception your app caught. Set fatal when the app can't go on.</summary>
    public static void ReportError(Exception exception, bool fatal = false)
    {
        try
        {
            var e = engine;
            if (e == null || exception == null) return;
            string stack = exception.StackTrace;
            if (string.IsNullOrEmpty(stack)) stack = CallerStack();
            if (e.RecordCrash(CrashRecord.KindError, fatal, exception.GetType().Name, exception.Message, stack)) SendIfMainThread(e);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    /// <summary>Reports a problem your app found, as a message. Set fatal when the app can't go on.</summary>
    public static void ReportError(string message, bool fatal = false)
    {
        try
        {
            var e = engine;
            if (e == null) return;
            if (e.RecordCrash(CrashRecord.KindError, fatal, "Error", message ?? "", CallerStack())) SendIfMainThread(e);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    /// <summary>A true/false remote setting, or the fallback when there is none.</summary>
    public static bool GetBool(string key, bool fallback = false)
    {
        try
        {
            JsonValue v;
            if (TryGet(key, out v) && v.Type == JsonType.Bool) return v.Bool;
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return fallback;
    }

    /// <summary>A number remote setting, or the fallback when there is none.</summary>
    public static double GetNumber(string key, double fallback = 0)
    {
        try
        {
            JsonValue v;
            if (TryGet(key, out v) && v.Type == JsonType.Number) return v.Number;
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return fallback;
    }

    /// <summary>A text remote setting, or the fallback when there is none.</summary>
    public static string GetString(string key, string fallback = null)
    {
        try
        {
            JsonValue v;
            if (TryGet(key, out v) && v.Type == JsonType.String) return v.String;
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return fallback;
    }

    /// <summary>The raw JSON text of a remote setting of any type (null when there is none).</summary>
    public static string GetJson(string key)
    {
        try
        {
            JsonValue v;
            if (TryGet(key, out v)) return v.Raw;
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return null;
    }

    /// <summary>Sends what is waiting now, from the main thread. Rarely needed: ChartScout sends on its own.</summary>
    public static void Flush()
    {
        try
        {
            var e = engine;
            if (e == null) return;
            if (Thread.CurrentThread.ManagedThreadId != mainThreadId)
            {
                log.Info("Flush is ignored off the main thread.");
                return;
            }
            e.Send(false);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    // ---- Internals ----

    static bool TryGet(string key, out JsonValue value)
    {
        value = null;
        var e = engine;
        return e != null && e.TryGetSetting(key, out value);
    }

    static void SendIfMainThread(Engine e)
    {
        // Off the main thread the runner sends it on the next frame.
        if (Thread.CurrentThread.ManagedThreadId == mainThreadId) e.Send(false);
    }

    /// <summary>Unhandled exceptions, from any thread. Other handlers keep working: this only listens.</summary>
    static void OnLog(string condition, string stackTrace, UnityEngine.LogType type)
    {
        if (type != UnityEngine.LogType.Exception || inLogHandler) return;
        var e = engine;
        if (e == null) return;
        inLogHandler = true;
        try
        {
            string exceptionType, message;
            Text.SplitCondition(condition, out exceptionType, out message);
            e.RecordCrash(CrashRecord.KindException, false, exceptionType, message, stackTrace);
        }
        catch (Exception)
        {
            // Never throw from Unity's log callback.
        }
        finally
        {
            inLogHandler = false;
        }
    }

    static string CallerStack()
    {
        string stack = null;
        try { stack = UnityEngine.StackTraceUtility.ExtractStackTrace(); }
        catch (Exception) { }
        if (string.IsNullOrEmpty(stack))
        {
            try { stack = new System.Diagnostics.StackTrace(1, true).ToString(); }
            catch (Exception) { }
        }
        return Text.WithoutSdkFrames(stack);
    }

    static void RaiseSettingsChanged()
    {
        var handlers = SettingsChanged;
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception e)
            {
                // The app's own handler failed: shown (and reported) like any other exception.
                UnityEngine.Debug.LogException(e);
            }
        }
    }

    /// <summary>The runner is going away (the app quits, or the object was destroyed).</summary>
    internal static void Stopped(ChartScoutRunner from, bool quitting)
    {
        try
        {
            lock (gate)
            {
                if (engine == null || !ReferenceEquals(runner, from)) return;
                StopLocked(quitting);
            }
        }
        catch (Exception e)
        {
            InternalError(e);
        }
    }

    static void StopLocked(bool quitting)
    {
        UnityEngine.Application.logMessageReceivedThreaded -= OnLog;
        var e = engine;
        var l = log;
        var r = runner;
        engine = null;
        runner = null;
        log = null;
        if (r != null) r.Engine = null;
        if (e != null) e.Quit();
        if (l != null) l.Flush();
        // Without a domain reload between play sessions in the Editor, old handlers would stay subscribed.
        if (quitting) SettingsChanged = null;
    }

    internal static void InternalError(Exception e)
    {
        try
        {
            if (inLogHandler) return;
            if (!warnedInternal)
            {
                warnedInternal = true;
                UnityEngine.Debug.LogWarning("[ChartScout] Internal problem (your app is not affected): " + e);
            }
            else
            {
                var l = log;
                if (l != null) l.Info("Internal problem: " + e.Message);
            }
        }
        catch (Exception)
        {
            // Nothing more to do.
        }
    }
}

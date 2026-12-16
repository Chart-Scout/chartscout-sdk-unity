using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ChartScoutSdk;

/// <summary>
/// ChartScout: usage counts, crash reports, remote settings and cross-promotion for your app. Call <see cref="Init"/>
/// once, as early as you can. No identifiers are sent. None of these calls ever throws into your app.
/// </summary>
public static class ChartScout
{
    internal const string DefaultBaseAddress = "https://chartscout.com";

    static readonly object gate = new object();
    static Engine engine;
    static ChartScoutRunner runner;
    static UnityLog log;
    static int mainThreadId = -1;
    static string promoImageFolder;
    static bool warnedInternal;
    static readonly object randomGate = new object();
    static readonly Random random = new Random();
    static readonly IReadOnlyList<ChartScoutPromo> NoPromos = new List<ChartScoutPromo>().AsReadOnly();
    [ThreadStatic] static bool inLogHandler;

    /// <summary>
    /// Called on the main thread when new remote settings arrive and differ from the ones stored on the device.
    /// </summary>
    public static event Action SettingsChanged;

    /// <summary>
    /// Called on the main thread when new promos or links arrive (their promoRev differs from the one stored on the
    /// device). Read them again with <see cref="GetPromos"/> and <see cref="GetLink"/>.
    /// </summary>
    public static event Action PromosChanged;

    /// <summary>
    /// Starts ChartScout. Call it once, from the main thread, as early as you can (a
    /// [RuntimeInitializeOnLoadMethod] or the first scene's Awake). Calling it again does nothing.
    /// </summary>
    /// <param name="appId">The ChartScout ID from the app's Usage &amp; crashes page in ChartScout (Set up tab), like csa_k3v9q2m8x4w7r1t6p5z0.</param>
    /// <param name="options">Optional: the store this build is sold in, development builds, debug logging, another base address for testing.</param>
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
                    UnityEngine.Debug.LogWarning("[ChartScout] Init: \"" + appId + "\" is not a ChartScout ID. ChartScout IDs are csa_ followed by 20 " +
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
                // In the Editor the store follows the build target, so Play mode gets the promos being built for.
                string storePlatform = UnityEngine.Application.isEditor ? DeviceInfo.EditorBuildTarget() ?? platform : platform;
                bool unknownStore;
                string store = DeviceInfo.Store(options.Store, storePlatform, out unknownStore);
                var cfg = new EngineConfig
                {
                    AppId = appId,
                    Url = baseAddress + "/sdk/v1/send",
                    AppVersion = Text.Truncate(string.IsNullOrEmpty(version) ? "0" : version.Trim(), Text.MaxAppVersion),
                    Platform = platform,
                    Os = Text.ParseOsVersion(UnityEngine.SystemInfo.operatingSystem),
                    Model = DeviceInfo.Model(rawModel),
                    DeviceType = DeviceInfo.Type(platform, rawModel, UnityEngine.SystemInfo.deviceType == UnityEngine.DeviceType.Desktop,
                        DeviceInfo.XrHeadsetActive(), DeviceInfo.ShortSideDp(UnityEngine.Screen.width, UnityEngine.Screen.height, UnityEngine.Screen.dpi)),
                    // Closing a browser tab can't be told apart from a crash, so WebGL sends no "exit" reports;
                    // nor does the Editor, where nothing is kept anyway.
                    DetectExits = platform != "webgl" && !UnityEngine.Application.isEditor,
                    // Editor sessions and development builds don't count as usage.
                    Dev = UnityEngine.Application.isEditor || options.Development,
                    Store = store,
                };
                var newLog = new UnityLog(options.DebugLogging);
                // persistentDataPath can only be read on the main thread: kept here for crashes on other threads.
                // A folder per ChartScout ID (apps with the same company and product names share persistentDataPath),
                // and another for development runs, so they never use up a real install's counts.
                var storage = new FileStorage(FileStorage.AppFolder(
                    Path.Combine(UnityEngine.Application.persistentDataPath, "ChartScout"), appId, cfg.Dev, newLog.Info));
                // Images can be downloaded again, so they go in the cache folder (on iOS, out of the iCloud backup).
                // WebGL can't read files through an address; there the browser keeps the images instead.
                promoImageFolder = platform == "webgl" ? null
                    : Path.Combine(UnityEngine.Application.temporaryCachePath, "ChartScout", appId, "promo-images");

                var go = new UnityEngine.GameObject("ChartScout");
                go.hideFlags = UnityEngine.HideFlags.HideInHierarchy | UnityEngine.HideFlags.HideInInspector;
                UnityEngine.Object.DontDestroyOnLoad(go);
                var newRunner = go.AddComponent<ChartScoutRunner>();
                var newEngine = new Engine(cfg, storage, newRunner, () => DateTime.UtcNow, newLog, RaiseSettingsChanged, RaisePromosChanged);
                newRunner.Log = newLog;
                newRunner.FocusLossIsBackground = DeviceInfo.FocusLossIsBackground(platform);
                newRunner.IgnoreWindowFocus = options.IgnoreWindowFocus;

                newEngine.Start();
                newRunner.Engine = newEngine;
                engine = newEngine;
                runner = newRunner;
                log = newLog;
                UnityEngine.Application.logMessageReceivedThreaded -= OnLog;
                UnityEngine.Application.logMessageReceivedThreaded += OnLog;
                if (unknownStore)
                    newLog.Info("Store \"" + options.Store + "\" isn't one of " + string.Join(", ", DeviceInfo.Stores) + "; using " + store + ".");
                newLog.Info("Started for " + appId + ": " + platform + " " + cfg.Os + ", app version " + cfg.AppVersion + ", store " + store + ".");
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

    /// <summary>
    /// Tells ChartScout the app is in the foreground (true) or has gone to the background (false), when the app knows
    /// better than Unity's pause and window focus: for example a PC VR app following its OpenXR session's focus (with
    /// <see cref="ChartScoutOptions.IgnoreWindowFocus"/>). Play time is counted only in the foreground, and an app
    /// that ends in the foreground without closing is reported as having closed unexpectedly. Call it from the main
    /// thread; calling it twice the same way does nothing.
    /// </summary>
    public static void SetForeground(bool foreground)
    {
        try
        {
            var e = engine;
            if (e == null) return;
            if (Thread.CurrentThread.ManagedThreadId != mainThreadId)
            {
                if (log != null) log.Warn("SetForeground was called off the main thread and was ignored.");
                return;
            }
            if (foreground) e.Foreground();
            else e.Background();
            if (log != null) log.Info(foreground ? "The app says it's in the foreground." : "The app says it went to the background.");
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

    // ---- Cross-promotion ----

    /// <summary>
    /// The app's promos for its store, in the order set in ChartScout (maybe none). They come with each answer and
    /// are kept on the device, so the last ones are there at once on the next start, offline too.
    /// </summary>
    public static IReadOnlyList<ChartScoutPromo> GetPromos()
    {
        try
        {
            var e = engine;
            if (e != null) return e.Promos;
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
        return NoPromos;
    }

    /// <summary>One promo picked at random by weight (a weight of 0 or less is never picked), or null when there are none.</summary>
    public static ChartScoutPromo PickPromo()
    {
        try
        {
            var promos = GetPromos();
            if (promos.Count == 0) return null;
            double roll;
            lock (randomGate) roll = random.NextDouble();
            return PromoSet.Pick(promos, roll);
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return null;
    }

    /// <summary>
    /// A promo's image address for a scale (1, 2 or 4): that scale when there is one, else the smallest larger one,
    /// else the largest smaller one. Null when the promo has no images.
    /// </summary>
    public static string PromoImageUrl(ChartScoutPromo promo, int scale)
    {
        try
        {
            return PromoSet.ImageUrl(promo, scale);
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        return null;
    }

    /// <summary>Loads a promo's image, from the main thread. Images are kept on the device after the first load.</summary>
    /// <param name="promo">One of <see cref="GetPromos"/>.</param>
    /// <param name="done">Called on the main thread with the texture, or null when it can't be had (offline and never
    /// loaded, for example). The texture is yours: Destroy it when it's no longer shown.</param>
    /// <param name="scale">1, 2 or 4; 0 picks by the screen's shorter side in pixels: 1440 or more gives 4, 640 or more gives 2, else 1.</param>
    public static void LoadPromoImage(ChartScoutPromo promo, Action<UnityEngine.Texture2D> done, int scale = 0)
    {
        if (done == null) return;
        string url = null;
        ChartScoutRunner r = null;
        try
        {
            r = runner;
            if (r != null && Thread.CurrentThread.ManagedThreadId != mainThreadId)
            {
                log.Info("LoadPromoImage only works from the main thread.");
                r = null;
            }
            if (r != null && promo != null)
            {
                if (scale <= 0) scale = PromoImages.ScaleForScreen(UnityEngine.Screen.width, UnityEngine.Screen.height);
                url = PromoSet.ImageUrl(promo, scale);
            }
            if (url != null)
            {
                r.LoadImage(url, promoImageFolder, done);
                return;
            }
        }
        catch (Exception e)
        {
            InternalError(e);
        }
        try
        {
            done(null);
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogException(e);
        }
    }

    /// <summary>Counts that a promo was put on screen: call it once each time it appears.</summary>
    /// <param name="id">The promo's <see cref="ChartScoutPromo.Id"/>.</param>
    public static void PromoShown(string id)
    {
        try
        {
            var e = engine;
            if (e != null) e.CountPromo(id, false);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    /// <summary>
    /// Counts that a promo's link was opened. The SDK never opens it: your app does, and in a kids app only after its
    /// parental gate. Call this when the link is actually opened.
    /// </summary>
    /// <param name="id">The promo's <see cref="ChartScoutPromo.Id"/>.</param>
    public static void PromoTapped(string id)
    {
        try
        {
            var e = engine;
            if (e != null) e.CountPromo(id, true);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
    }

    /// <summary>One of the app's links for its store, set in ChartScout (like "rateThisAppURL" or "moreURL"), or null.</summary>
    public static string GetLink(string name)
    {
        try
        {
            var e = engine;
            if (e != null) return e.GetLink(name);
        }
        catch (Exception ex)
        {
            InternalError(ex);
        }
        return null;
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
        RaiseEvent(SettingsChanged);
    }

    static void RaisePromosChanged()
    {
        RaiseEvent(PromosChanged);
    }

    static void RaiseEvent(Action handlers)
    {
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
        if (quitting)
        {
            SettingsChanged = null;
            PromosChanged = null;
        }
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

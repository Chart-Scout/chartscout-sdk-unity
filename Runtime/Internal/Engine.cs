using System;
using System.Collections.Generic;
using System.Text;

namespace ChartScoutSdk
{
    /// <summary>Reads and writes the SDK's two small files.</summary>
    internal interface IStorage
    {
        /// <summary>The file's text, or null when there is none.</summary>
        string Read(string name);
        void Write(string name, string text);
    }

    /// <summary>Posts JSON. Must call done exactly once, on the main thread: status 0 when there was no answer.</summary>
    internal interface ITransport
    {
        void Post(string url, byte[] body, Action<int, string> done);
    }

    internal interface ILog
    {
        /// <summary>Only shown with debug logging on.</summary>
        void Info(string message);
        /// <summary>Always shown.</summary>
        void Warn(string message);
    }

    internal sealed class EngineConfig
    {
        public string AppId;
        /// <summary>Full address of the send endpoint.</summary>
        public string Url;
        public string AppVersion;
        public string Platform;
        public string Os;
        public string Model;
        /// <summary>phone, tablet, headset, tv, computer or other: sent for every app, unlike the model.</summary>
        public string DeviceType;
        /// <summary>Off where the SDK can't see the app close (WebGL: closing the tab looks like a crash).</summary>
        public bool DetectExits = true;
        /// <summary>From the Editor or a development build: ChartScout answers but keeps no usage or crashes.</summary>
        public bool Dev;
        /// <summary>Where this build is sold (one of the protocol's stores), sent on every request.</summary>
        public string Store;
    }

    /// <summary>
    /// The SDK's behaviour from the protocol, with no Unity in it: counts, flags, the queue, when to send and what
    /// to do with each answer. Every method is safe to call from any thread except where it says main thread.
    /// </summary>
    internal sealed class Engine
    {
        public const string SdkVersion = "1.2.0";
        public const string StateFile = "state.json";
        public const string SettingsFile = "settings.json";
        public const int MaxRequestBytes = 64000;
        public const int MaxUsagePerRequest = 31;
        public const int MaxCrashesPerRequest = 10;
        public const int MaxSessionsPerRequest = 20;

        public static readonly TimeSpan NewSessionAfter = TimeSpan.FromMinutes(30);
        public static readonly TimeSpan BackgroundSendAfter = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);
        public static readonly TimeSpan SameCrashWindow = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);
        /// <summary>A request with no answer by then is given up (the transport's own timeout is 15 seconds).</summary>
        public static readonly TimeSpan GiveUpAfter = TimeSpan.FromSeconds(60);

        static readonly Dictionary<string, JsonValue> NoSettings = new Dictionary<string, JsonValue>();

        readonly object gate = new object();
        readonly EngineConfig cfg;
        readonly IStorage storage;
        readonly ITransport transport;
        readonly Func<DateTime> clock;
        readonly ILog log;
        readonly Action settingsChanged;
        readonly Action promosChanged;

        SdkState state = new SdkState();
        volatile Dictionary<string, JsonValue> settings = NoSettings;
        long settingsRev = -1;
        volatile PromoSet promos = PromoSet.None;

        bool started;
        bool foreground;
        DateTime foregroundSince;
        DateTime? backgroundSince;
        DateTime nextSave;
        /// <summary>When the running session started.</summary>
        DateTime sessionStart;
        bool dirty;

        bool inFlight;
        int sendNumber;
        DateTime sendStarted;
        DateTime? lastSend;
        bool leftOver;
        DateTime retryNotBefore = DateTime.MinValue;
        bool stoppedUntilRestart;
        int itemCap = int.MaxValue;
        /// <summary>Session events per request, less after ChartScout said a request was too large.</summary>
        int sessionEventCap = int.MaxValue;
        int sentSessions, sentSessionEvents;
        bool warned400, warned404, warnedSave, warnedPromoId, warnedPromoLimit;

        volatile bool crashSignal;
        readonly Dictionary<string, DateTime> recentCrashes = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        readonly HashSet<string> warnedNames = new HashSet<string>(StringComparer.Ordinal);

        public Engine(EngineConfig cfg, IStorage storage, ITransport transport, Func<DateTime> clock, ILog log,
                      Action settingsChanged, Action promosChanged = null)
        {
            this.cfg = cfg;
            this.storage = storage;
            this.transport = transport;
            this.clock = clock;
            this.log = log;
            this.settingsChanged = settingsChanged;
            this.promosChanged = promosChanged;
        }

        /// <summary>A crash was recorded off the main thread and waits to be sent (checked each frame).</summary>
        public bool CrashSignal { get { return crashSignal; } }

        public bool KidsSafe { get { lock (gate) return state.KidsSafe; } }

        // ---- Start, background, foreground, quit ----

        /// <summary>Main thread. Loads what is stored, notes an unseen exit, counts the session. Call Send(true) after.</summary>
        public void Start()
        {
            lock (gate)
            {
                if (started) return;
                started = true;
                var now = clock();
                state = LoadState();
                LoadSettings();

                if (cfg.DetectExits && state.Mark != null && !state.Mark.Fatal)
                {
                    state.AddCrash(new CrashRecord
                    {
                        At = state.Mark.Seen ?? state.Mark.At ?? Days.Timestamp(now),
                        Version = state.Mark.Version,
                        Kind = CrashRecord.KindExit,
                        Fatal = true,
                        Type = "AppExit",
                        Message = "The app ended while in the foreground without closing (a native crash, the system ending it, or a freeze the user quit).",
                        Stack = "",
                        Trail = state.KidsSafe || state.Trail.Count == 0 ? null : new List<string>(state.Trail),
                        Session = state.KidsSafe || state.Running == null ? null : state.Running.Id,
                    });
                    log.Info("The last run ended unseen in the foreground; queued an exit report.");
                }
                state.Trail.Clear();

                SetMark(now);
                foreground = true;
                foregroundSince = now;
                nextSave = now + SaveEvery;
                BeginSession(now);
                Save();
            }
        }

        /// <summary>Main thread. The app went to the background.</summary>
        public void Background()
        {
            bool send;
            lock (gate)
            {
                if (!started || !foreground) return;
                var now = clock();
                Accrue(now);
                foreground = false;
                backgroundSince = now;
                state.Mark = null;
                Save();
                send = state.Crashes.Count > 0
                       || (state.HasWaiting && (lastSend == null || now - lastSend.Value >= BackgroundSendAfter));
            }
            if (send) Send(false);
        }

        /// <summary>Main thread. The app came back to the foreground; a new session is sent at once, as at the start.</summary>
        public void Foreground()
        {
            bool newSession;
            lock (gate)
            {
                if (!started || foreground) return;
                var now = clock();
                foreground = true;
                foregroundSince = now;
                nextSave = now + SaveEvery;
                SetMark(now);
                newSession = backgroundSince.HasValue && now - backgroundSince.Value >= NewSessionAfter;
                if (newSession)
                {
                    BeginSession(now);
                    if (inFlight) leftOver = true; // sent once the request on its way is answered
                }
                backgroundSince = null;
                Save();
            }
            if (newSession) Send(false);
        }

        /// <summary>Main thread. The app is closing: add the seconds, clear the mark, save. No send.</summary>
        public void Quit()
        {
            lock (gate)
            {
                if (!started) return;
                var now = clock();
                Accrue(now);
                foreground = false;
                state.Mark = null;
                Save();
            }
        }

        /// <summary>Main thread, about once a second: sends a waiting crash, saves now and then.</summary>
        public void Tick()
        {
            bool sendCrash = false;
            lock (gate)
            {
                if (!started) return;
                var now = clock();
                if (inFlight && (now - sendStarted > GiveUpAfter || now < sendStarted))
                {
                    inFlight = false;
                    state.ReturnSending();
                    retryNotBefore = now + RetryAfter;
                    dirty = true;
                    log.Info("No answer; will try again later.");
                }
                if (foreground && (now >= nextSave || now < nextSave - SaveEvery - SaveEvery))
                {
                    nextSave = now + SaveEvery;
                    Accrue(now);
                    if (state.Mark != null) { state.Mark.Seen = Days.Timestamp(now); dirty = true; }
                }
                if (dirty) Save();
                if (crashSignal)
                {
                    crashSignal = false;
                    sendCrash = state.Crashes.Count > 0;
                }
            }
            if (sendCrash) Send(false);
        }

        // ---- Events and crashes ----

        /// <summary>Counts a promo put on screen (tapped: its link was opened) in today's entry, like events.</summary>
        public void CountPromo(string id, bool tapped)
        {
            string what = tapped ? "PromoTapped" : "PromoShown";
            if (!Text.IsValidPromoId(id))
            {
                bool warn;
                lock (gate) { warn = !warnedPromoId; warnedPromoId = true; }
                if (warn) log.Warn(what + "(\"" + Text.Truncate(id, 120) + "\") ignored: promo ids are 1 to 100 characters; pass the promo's Id.");
                return;
            }
            bool warnDropped = false;
            lock (gate)
            {
                if (!started) return;
                if (state.Entry(clock(), cfg.AppVersion).AddPromo(id, tapped ? 0 : 1, tapped ? 1 : 0)) dirty = true;
                else
                {
                    warnDropped = !warnedPromoLimit;
                    warnedPromoLimit = true;
                }
            }
            if (warnDropped) log.Info(what + "(\"" + id + "\") not counted: at most " + UsageEntry.MaxPromoIds + " promos are counted per day.");
        }

        public void Track(string name)
        {
            if (!Text.IsValidEventName(name))
            {
                bool warn;
                lock (gate) warn = warnedNames.Count < 50 && warnedNames.Add(name ?? "");
                if (warn) log.Warn("Track(\"" + name + "\") ignored: event names are 1 to 40 of A-Z a-z 0-9 _ . : -");
                return;
            }
            lock (gate)
            {
                if (!started) return;
                var now = clock();
                state.Entry(now, cfg.AppVersion).AddEvent(name, 1);
                var session = state.Running;
                if (session != null) session.AddEvent(name, (long)Math.Floor((now - sessionStart).TotalSeconds));
                if (!state.KidsSafe) state.PushTrail(name);
                dirty = true;
            }
        }

        /// <summary>
        /// Any thread. Writes the crash to storage; the main thread sends it (see CrashSignal). The same type and
        /// stack within 10 seconds is counted once. Returns false when it was a repeat.
        /// </summary>
        public bool RecordCrash(string kind, bool fatal, string type, string message, string stack)
        {
            lock (gate)
            {
                if (!started) return false;
                var now = clock();
                type = Text.Truncate(string.IsNullOrEmpty(type) ? "Error" : type, Text.MaxType);
                stack = Text.Truncate(Text.CleanStack(stack), Text.MaxStack);
                string key = type + "\n" + stack;
                DateTime last;
                if (recentCrashes.TryGetValue(key, out last) && now >= last && now - last < SameCrashWindow) return false;
                if (recentCrashes.Count >= 100) PruneRecentCrashes(now);
                recentCrashes[key] = now;

                state.AddCrash(new CrashRecord
                {
                    At = Days.Timestamp(now),
                    Version = cfg.AppVersion,
                    Kind = kind,
                    Fatal = fatal,
                    Type = type,
                    Message = Text.Truncate(message ?? "", Text.MaxMessage),
                    Stack = stack,
                    Trail = state.KidsSafe || state.Trail.Count == 0 ? null : new List<string>(state.Trail),
                    Session = state.KidsSafe || state.Running == null ? null : state.Running.Id,
                });
                if (fatal && state.Mark != null) state.Mark.Fatal = true;
                Accrue(now);
                Save();
                crashSignal = true;
                return true;
            }
        }

        void PruneRecentCrashes(DateTime now)
        {
            var old = new List<string>();
            foreach (var pair in recentCrashes)
                if (now - pair.Value >= SameCrashWindow || now < pair.Value) old.Add(pair.Key);
            foreach (var key in old) recentCrashes.Remove(key);
            if (recentCrashes.Count >= 100) recentCrashes.Clear();
        }

        // ---- Settings and promos ----

        public bool TryGetSetting(string key, out JsonValue value)
        {
            value = null;
            return key != null && settings.TryGetValue(key, out value);
        }

        /// <summary>The promos from the last answer that had them, kept on the device. Any thread.</summary>
        public IReadOnlyList<ChartScoutPromo> Promos { get { return promos.Promos; } }

        /// <summary>One of the app's links for its store, or null. Any thread.</summary>
        public string GetLink(string name)
        {
            string url;
            return name != null && promos.Links.TryGetValue(name, out url) ? url : null;
        }

        // ---- Sending ----

        /// <summary>Main thread. Sends what is waiting (oldest first, within the limits). start: send even if empty.</summary>
        public void Send(bool start)
        {
            byte[] body;
            int number;
            int usageCount, crashCount, sessionCount;
            lock (gate)
            {
                if (!started || inFlight || stoppedUntilRestart) return;
                var now = clock();
                if (now < retryNotBefore) return;
                Accrue(now);
                if (!start && !state.HasWaiting) return;

                string json = BuildRequest(out usageCount, out crashCount);
                sessionCount = sentSessions;
                state.SendingUsage.AddRange(state.Usage.GetRange(0, usageCount));
                state.Usage.RemoveRange(0, usageCount);
                state.SendingCrashes.AddRange(state.Crashes.GetRange(0, crashCount));
                state.Crashes.RemoveRange(0, crashCount);
                leftOver = state.HasWaiting;

                inFlight = true;
                number = ++sendNumber;
                sendStarted = now;
                lastSend = now;
                Save();
                body = Encoding.UTF8.GetBytes(json);
            }
            log.Info("Sending " + usageCount + " usage entries, " + sessionCount + " sessions and " + crashCount + " crashes (" + body.Length + " bytes).");
            try
            {
                transport.Post(cfg.Url, body, (status, text) => OnAnswer(number, status, text));
            }
            catch (Exception e)
            {
                log.Info("Could not send: " + e.Message);
                OnAnswer(number, 0, null);
            }
        }

        /// <summary>
        /// The request JSON with as many waiting items as fit (and the counts taken from the front of each list).
        /// The sessions in it are marked as being sent.
        /// </summary>
        internal string BuildRequest(out int usageCount, out int crashCount)
        {
            var w = new JsonWriter();
            w.BeginObject()
                .Prop("appId", cfg.AppId)
                .Prop("sdk", "unity/" + SdkVersion);
            if (cfg.Dev) w.Prop("dev", true);
            if (!string.IsNullOrEmpty(cfg.Store)) w.Prop("store", cfg.Store);
            w.Name("app").BeginObject().Prop("version", cfg.AppVersion).EndObject();
            w.Name("device").BeginObject().Prop("platform", cfg.Platform);
            if (!string.IsNullOrEmpty(cfg.DeviceType)) w.Prop("type", cfg.DeviceType);
            if (!string.IsNullOrEmpty(cfg.Os)) w.Prop("os", cfg.Os);
            if (!state.KidsSafe && !string.IsNullOrEmpty(cfg.Model)) w.Prop("model", cfg.Model);
            w.EndObject();
            string head = w.ToString();

            // Room for ,"usage":[] ,"crashes":[] ,"sessions":[] and the closing brace.
            int size = Encoding.UTF8.GetByteCount(head) + 45;
            int cap = itemCap;
            bool withTrail = !state.KidsSafe;

            var usage = new List<string>();
            for (int i = 0; i < state.Usage.Count && i < MaxUsagePerRequest && usage.Count < cap; i++)
            {
                string s = state.Usage[i].ToJson();
                int bytes = Encoding.UTF8.GetByteCount(s) + 1;
                if (size + bytes > MaxRequestBytes) break;
                size += bytes;
                usage.Add(s);
            }
            var crashes = new List<string>();
            for (int i = 0; i < state.Crashes.Count && i < MaxCrashesPerRequest && usage.Count + crashes.Count < cap; i++)
            {
                string s = state.Crashes[i].ToJson(withTrail);
                int bytes = Encoding.UTF8.GetByteCount(s) + 1;
                if (size + bytes > MaxRequestBytes) break;
                size += bytes;
                crashes.Add(s);
            }

            // Sessions last: what they hold is in the usage counts too.
            var sessions = new List<string>();
            int eventsLeft = sessionEventCap;
            sentSessionEvents = 0;
            foreach (var session in state.Sessions)
            {
                if (sessions.Count >= MaxSessionsPerRequest || usage.Count + crashes.Count + sessions.Count >= cap) break;
                if (!session.Waiting) continue;
                int events = Math.Min(session.Events.Count, eventsLeft);
                string s = session.ToJson(events);
                int bytes = Encoding.UTF8.GetByteCount(s) + 1;
                // Too long for what's left: as many of its events as fit, the rest in the next request.
                while (size + bytes > MaxRequestBytes && events > 1)
                {
                    events /= 2;
                    s = session.ToJson(events);
                    bytes = Encoding.UTF8.GetByteCount(s) + 1;
                }
                if (size + bytes > MaxRequestBytes) break;
                size += bytes;
                sessions.Add(s);
                session.MarkSending(events);
                sentSessionEvents += events;
                eventsLeft -= events;
                // A session goes in order, so one cut short ends the list.
                if (events < session.Events.Count) break;
            }
            sentSessions = sessions.Count;

            if (usage.Count > 0)
            {
                w.Name("usage").BeginArray();
                foreach (var s in usage) w.RawValue(s);
                w.EndArray();
            }
            if (crashes.Count > 0)
            {
                w.Name("crashes").BeginArray();
                foreach (var s in crashes) w.RawValue(s);
                w.EndArray();
            }
            if (sessions.Count > 0)
            {
                w.Name("sessions").BeginArray();
                foreach (var s in sessions) w.RawValue(s);
                w.EndArray();
            }
            w.EndObject();
            usageCount = usage.Count;
            crashCount = crashes.Count;
            return w.ToString();
        }

        /// <summary>Main thread. What to do with each answer, from the protocol.</summary>
        internal void OnAnswer(int number, int status, string text)
        {
            bool changed = false, newPromos = false, sendMore = false;
            lock (gate)
            {
                if (!inFlight || number != sendNumber) return; // given up on earlier
                inFlight = false;
                var now = clock();
                int sent = state.SendingUsage.Count + state.SendingCrashes.Count + sentSessions;

                if (status == 200)
                {
                    state.DropSending();
                    changed = ApplyAnswer(text, out newPromos);
                    sendMore = leftOver || state.Crashes.Count > 0;
                    log.Info("Sent.");
                }
                else if (status == 400)
                {
                    state.DropSending();
                    if (!warned400)
                    {
                        warned400 = true;
                        log.Warn("ChartScout refused the data as wrong and it was dropped: " + ErrorText(text));
                    }
                }
                else if (status == 404)
                {
                    state.ReturnSending();
                    stoppedUntilRestart = true;
                    if (!warned404)
                    {
                        warned404 = true;
                        log.Warn("No app in ChartScout has the ChartScout ID " + cfg.AppId +
                                 ". Check it on the app's Usage & crashes page (Set up tab). The data is kept and sent on the next start.");
                    }
                }
                else if (status == 413)
                {
                    if (sent <= 1 && sentSessionEvents > 1)
                    {
                        state.ReturnSending();
                        sessionEventCap = sentSessionEvents / 2;
                    }
                    else if (sent <= 1) state.DropSending();
                    else
                    {
                        state.ReturnSending();
                        itemCap = Math.Max(1, sent / 2);
                    }
                    sendMore = true;
                    log.Info("Too large; sending fewer items at a time.");
                }
                else
                {
                    state.ReturnSending();
                    retryNotBefore = now + RetryAfter;
                    log.Info(status == 0 ? "No answer; will try again later." : "Answer " + status + "; will try again later.");
                }
                Save();
            }
            if (changed) Raise(settingsChanged, "SettingsChanged");
            if (newPromos) Raise(promosChanged, "PromosChanged");
            if (sendMore) Send(false);
        }

        static string ErrorText(string text)
        {
            JsonValue root;
            if (JsonReader.TryParse(text, out root) && root.Type == JsonType.Object && root.GetString("error") != null)
                return root.GetString("error");
            return string.IsNullOrEmpty(text) ? "(no details)" : Text.Truncate(text, 300);
        }

        /// <summary>
        /// Takes kidsSafe, the settings and the promos from a 200 answer. True when the settings changed;
        /// promoRevChanged when the answer's promoRev differs from the stored one.
        /// </summary>
        bool ApplyAnswer(string text, out bool promoRevChanged)
        {
            promoRevChanged = false;
            JsonValue root;
            if (!JsonReader.TryParse(text, out root) || root.Type != JsonType.Object) return false;

            var kidsSafe = root.Get("kidsSafe");
            if (kidsSafe != null && kidsSafe.Type == JsonType.Bool)
            {
                state.KidsSafe = kidsSafe.Bool;
                if (state.KidsSafe) state.ForgetTrails();
            }

            bool changed = false, write = false;
            var values = root.Get("settings");
            if (values != null && values.Type == JsonType.Object)
            {
                long rev = root.GetLong("settingsRev", -1);
                var map = new Dictionary<string, JsonValue>(values.Members, StringComparer.Ordinal);
                changed = !SameSettings(settings, map);
                if (changed || rev != settingsRev)
                {
                    settings = map;
                    settingsRev = rev;
                    write = true;
                }
            }

            var newPromos = PromoSet.Read(root);
            if (newPromos != null)
            {
                promoRevChanged = !string.Equals(newPromos.Rev, promos.Rev, StringComparison.Ordinal);
                if (promoRevChanged || newPromos.ToJson() != promos.ToJson())
                {
                    promos = newPromos;
                    write = true;
                }
            }

            if (write) SaveSettings();
            return changed;
        }

        /// <summary>The settings file: the settings and the promos, so both can be read at once on the next start.</summary>
        void SaveSettings()
        {
            try
            {
                var w = new JsonWriter();
                w.BeginObject().Prop("settingsRev", settingsRev).Name("settings").BeginObject();
                foreach (var pair in settings) w.Name(pair.Key).RawValue(pair.Value.Raw);
                w.EndObject();
                promos.WriteProps(w);
                w.EndObject();
                storage.Write(SettingsFile, w.ToString());
            }
            catch (Exception e)
            {
                WarnSaveOnce(e);
            }
        }

        static bool SameSettings(Dictionary<string, JsonValue> a, Dictionary<string, JsonValue> b)
        {
            if (a.Count != b.Count) return false;
            foreach (var pair in a)
            {
                JsonValue other;
                if (!b.TryGetValue(pair.Key, out other) || !JsonValue.DeepEquals(pair.Value, other)) return false;
            }
            return true;
        }

        void Raise(Action handler, string what)
        {
            if (handler == null) return;
            try { handler(); }
            catch (Exception e) { log.Info(what + ": " + e.Message); }
        }

        // ---- Internals (called with the gate held) ----

        /// <summary>Counts a session for today and starts its record.</summary>
        void BeginSession(DateTime now)
        {
            state.Entry(now, cfg.AppVersion).Sessions++;
            state.BeginSession(SessionRecord.Begin(now, cfg.AppVersion, cfg.Os));
            sessionStart = now;
        }

        void SetMark(DateTime now)
        {
            string at = Days.Timestamp(now);
            state.Mark = new ForegroundMark { Version = cfg.AppVersion, At = at, Seen = at };
        }

        /// <summary>Adds the whole seconds spent in the foreground since the last time to today's entry.</summary>
        void Accrue(DateTime now)
        {
            if (!foreground) return;
            if (now < foregroundSince) { foregroundSince = now; return; }
            long seconds = (long)Math.Floor((now - foregroundSince).TotalSeconds);
            if (seconds <= 0) return;
            if (seconds > UsageEntry.MaxSeconds)
            {
                seconds = UsageEntry.MaxSeconds;
                foregroundSince = now;
            }
            else
            {
                foregroundSince = foregroundSince.AddSeconds(seconds);
            }
            state.Entry(now, cfg.AppVersion).AddSeconds(seconds);
            var session = state.Running;
            if (session != null) session.AddSeconds(seconds);
            dirty = true;
        }

        void Save()
        {
            try
            {
                storage.Write(StateFile, state.ToJson());
                dirty = false;
            }
            catch (Exception e)
            {
                WarnSaveOnce(e);
            }
        }

        void WarnSaveOnce(Exception e)
        {
            if (warnedSave) { log.Info("Could not save: " + e.Message); return; }
            warnedSave = true;
            log.Warn("Could not save its data on the device: " + e.Message);
        }

        SdkState LoadState()
        {
            string text = null;
            try { text = storage.Read(StateFile); }
            catch (Exception e) { log.Info("Could not read stored data: " + e.Message); }
            var loaded = text == null ? null : SdkState.FromJson(text);
            if (text != null && loaded == null) log.Info("Stored data was unreadable; starting fresh.");
            return loaded ?? new SdkState();
        }

        void LoadSettings()
        {
            try
            {
                JsonValue root;
                string text = storage.Read(SettingsFile);
                if (text == null || !JsonReader.TryParse(text, out root) || root.Type != JsonType.Object) return;
                var values = root.Get("settings");
                if (values != null && values.Type == JsonType.Object)
                {
                    settings = new Dictionary<string, JsonValue>(values.Members, StringComparer.Ordinal);
                    settingsRev = root.GetLong("settingsRev", -1);
                }
                promos = PromoSet.Read(root) ?? PromoSet.None;
            }
            catch (Exception e)
            {
                log.Info("Could not read stored settings: " + e.Message);
            }
        }

        /// <summary>For tests: a copy of the stored state as JSON.</summary>
        internal string StateJson { get { lock (gate) return state.ToJson(); } }

        internal SdkState StateForTests { get { return state; } }
    }
}

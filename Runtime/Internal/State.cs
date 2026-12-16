using System;
using System.Collections.Generic;

namespace ChartScoutSdk
{
    /// <summary>What changed for one UTC day and app version since the device last sent for that day.</summary>
    internal sealed class UsageEntry
    {
        public const int MaxSeconds = 86400;
        /// <summary>Names per entry, "other" included, so the entry never has more than 50.</summary>
        public const int MaxEventNames = 50;
        public const string OtherEvent = "other";
        /// <summary>Promo ids per entry; past that, extra ids are dropped.</summary>
        public const int MaxPromoIds = 20;

        public string Day;
        public string Version;
        public int Active;
        public int Week;
        public int Month;
        public int New;
        public int Age;
        public long Sessions;
        public long Seconds;
        public readonly Dictionary<string, long> Events = new Dictionary<string, long>(StringComparer.Ordinal);
        /// <summary>Cross-promotion counts by promo id.</summary>
        public readonly Dictionary<string, PromoCount> Promos = new Dictionary<string, PromoCount>(StringComparer.Ordinal);

        public void AddSeconds(long seconds)
        {
            if (seconds <= 0) return;
            Seconds = Math.Min(MaxSeconds, Seconds + seconds);
        }

        /// <summary>Counts an event. Past 49 names, new names are counted under "other" (50 names at most).</summary>
        public void AddEvent(string name, long count)
        {
            long have;
            if (Events.TryGetValue(name, out have)) { Events[name] = have + count; return; }
            if (name != OtherEvent)
            {
                int named = Events.Count - (Events.ContainsKey(OtherEvent) ? 1 : 0);
                if (named >= MaxEventNames - 1) name = OtherEvent;
            }
            Events[name] = (Events.TryGetValue(name, out have) ? have : 0) + count;
        }

        /// <summary>Counts a promo shown or tapped. Past 20 ids, new ids are dropped: false when this one was.</summary>
        public bool AddPromo(string id, long shown, long taps)
        {
            PromoCount have;
            if (!Promos.TryGetValue(id, out have))
            {
                if (Promos.Count >= MaxPromoIds) return false;
                have = new PromoCount();
                Promos[id] = have;
            }
            have.Shown += shown;
            have.Taps += taps;
            return true;
        }

        /// <summary>Adds another entry for the same day and version into this one.</summary>
        public void MergeFrom(UsageEntry o)
        {
            if (o.Active == 1) { Active = 1; Age = o.Age; }
            Week = Math.Max(Week, o.Week);
            Month = Math.Max(Month, o.Month);
            New = Math.Max(New, o.New);
            Sessions += o.Sessions;
            AddSeconds(o.Seconds);
            foreach (var pair in o.Events) AddEvent(pair.Key, pair.Value);
            foreach (var pair in o.Promos) AddPromo(pair.Key, pair.Value.Shown, pair.Value.Taps);
        }

        public void Write(JsonWriter w)
        {
            w.BeginObject()
                .Prop("day", Day)
                .Prop("version", Version)
                .Prop("active", Active)
                .Prop("week", Week)
                .Prop("month", Month)
                .Prop("new", New);
            if (Active == 1) w.Prop("age", Age);
            w.Prop("sessions", Sessions)
                .Prop("seconds", Seconds);
            if (Events.Count > 0)
            {
                w.Name("events").BeginObject();
                foreach (var pair in Events) w.Prop(pair.Key, pair.Value);
                w.EndObject();
            }
            if (Promos.Count > 0)
            {
                w.Name("promos").BeginObject();
                foreach (var pair in Promos)
                    w.Name(pair.Key).BeginObject().Prop("shown", pair.Value.Shown).Prop("taps", pair.Value.Taps).EndObject();
                w.EndObject();
            }
            w.EndObject();
        }

        public string ToJson()
        {
            var w = new JsonWriter();
            Write(w);
            return w.ToString();
        }

        public static UsageEntry Read(JsonValue v)
        {
            if (v == null || v.Type != JsonType.Object) return null;
            var e = new UsageEntry
            {
                Day = v.GetString("day"),
                Version = v.GetString("version"),
                Active = v.GetLong("active", 0) == 1 ? 1 : 0,
                Week = v.GetLong("week", 0) == 1 ? 1 : 0,
                Month = v.GetLong("month", 0) == 1 ? 1 : 0,
                New = v.GetLong("new", 0) == 1 ? 1 : 0,
                Age = (int)Math.Max(0, Math.Min(int.MaxValue, v.GetLong("age", 0))),
                Sessions = Math.Max(0, v.GetLong("sessions", 0)),
                Seconds = Math.Max(0, Math.Min(MaxSeconds, v.GetLong("seconds", 0))),
            };
            if (e.Day == null || e.Version == null) return null;
            var events = v.Get("events");
            if (events != null && events.Type == JsonType.Object)
            {
                foreach (var pair in events.Members)
                    if (pair.Value.Type == JsonType.Number && pair.Value.Number > 0 && Text.IsValidEventName(pair.Key))
                        e.AddEvent(pair.Key, (long)pair.Value.Number);
            }
            var promos = v.Get("promos");
            if (promos != null && promos.Type == JsonType.Object)
            {
                foreach (var pair in promos.Members)
                {
                    if (pair.Value.Type != JsonType.Object || !Text.IsValidPromoId(pair.Key)) continue;
                    long shown = Math.Max(0, pair.Value.GetLong("shown", 0));
                    long taps = Math.Max(0, pair.Value.GetLong("taps", 0));
                    if (shown > 0 || taps > 0) e.AddPromo(pair.Key, shown, taps);
                }
            }
            return e;
        }
    }

    /// <summary>How often one promo was shown and tapped.</summary>
    internal sealed class PromoCount
    {
        public long Shown;
        public long Taps;
    }

    /// <summary>One crash or reported error, as sent.</summary>
    internal sealed class CrashRecord
    {
        public const string KindException = "exception";
        public const string KindExit = "exit";
        public const string KindError = "error";

        public string At;
        public string Version;
        public string Kind;
        public bool Fatal;
        public string Type;
        public string Message;
        public string Stack;
        /// <summary>Null while the app is kids-safe.</summary>
        public List<string> Trail;
        /// <summary>The session it happened in; null while the app is kids-safe.</summary>
        public string Session;

        public void Write(JsonWriter w, bool withTrail)
        {
            w.BeginObject()
                .Prop("at", At)
                .Prop("version", Version)
                .Prop("kind", Kind)
                .Prop("fatal", Fatal)
                .Prop("type", Type)
                .Prop("message", Message)
                .Prop("stack", Stack);
            if (withTrail && Session != null) w.Prop("session", Session);
            if (withTrail && Trail != null && Trail.Count > 0)
            {
                w.Name("trail").BeginArray();
                foreach (var name in Trail) w.Value(name);
                w.EndArray();
            }
            w.EndObject();
        }

        public string ToJson(bool withTrail)
        {
            var w = new JsonWriter();
            Write(w, withTrail);
            return w.ToString();
        }

        public static CrashRecord Read(JsonValue v)
        {
            if (v == null || v.Type != JsonType.Object) return null;
            var c = new CrashRecord
            {
                At = v.GetString("at"),
                Version = v.GetString("version"),
                Kind = v.GetString("kind"),
                Fatal = v.GetBool("fatal", false),
                Type = v.GetString("type") ?? "Error",
                Message = v.GetString("message") ?? "",
                Stack = v.GetString("stack") ?? "",
                Session = v.GetString("session"),
            };
            if (c.At == null || c.Version == null || c.Kind == null) return null;
            var trail = v.GetArray("trail");
            if (trail != null)
            {
                c.Trail = new List<string>();
                foreach (var item in trail)
                    if (item.Type == JsonType.String) c.Trail.Add(item.String);
            }
            return c;
        }
    }

    /// <summary>Set while the app is in the foreground; still set at the next start means the app ended unseen.</summary>
    internal sealed class ForegroundMark
    {
        public string Version;
        /// <summary>When the mark was set.</summary>
        public string At;
        /// <summary>The last time the SDK saved while in the foreground: the best guess of when the app ended.</summary>
        public string Seen;
        /// <summary>A fatal crash was recorded in this run, so no "exit" is needed.</summary>
        public bool Fatal;
    }

    /// <summary>Everything the SDK keeps on the device (besides the settings): counts, flags and the queue.</summary>
    internal sealed class SdkState
    {
        public const int MaxUsageDays = 31;
        public const int MaxCrashesWaiting = 20;
        public const int MaxTrail = 20;
        public const int MaxSessionsWaiting = 20;

        /// <summary>Until ChartScout has answered, act as kids-safe.</summary>
        public bool KidsSafe = true;
        public string FirstDay;
        public bool NewGiven;
        public string LastDay;
        public string LastWeek;
        public string LastMonth;
        public ForegroundMark Mark;
        public readonly List<string> Trail = new List<string>();
        /// <summary>Waiting, oldest day first.</summary>
        public readonly List<UsageEntry> Usage = new List<UsageEntry>();
        /// <summary>Waiting, oldest first.</summary>
        public readonly List<CrashRecord> Crashes = new List<CrashRecord>();
        /// <summary>Oldest first: those with something to send, and the running one (the last, not Over).</summary>
        public readonly List<SessionRecord> Sessions = new List<SessionRecord>();
        /// <summary>In the request on its way. Removed on 200, put back otherwise.</summary>
        public readonly List<UsageEntry> SendingUsage = new List<UsageEntry>();
        public readonly List<CrashRecord> SendingCrashes = new List<CrashRecord>();

        /// <summary>
        /// The waiting entry for this day and version, made if needed. A new entry carries the day, week, month
        /// and new-install flags when it is the first for its day, week, month or ever.
        /// </summary>
        public UsageEntry Entry(DateTime now, string version)
        {
            string day = Days.Day(now);
            foreach (var existing in Usage)
                if (existing.Day == day && existing.Version == version) return existing;

            if (FirstDay == null) FirstDay = day;
            var e = new UsageEntry { Day = day, Version = version };
            if (LastDay != day) { e.Active = 1; e.Age = Days.Between(FirstDay, day); LastDay = day; }
            string week = Days.Week(now);
            if (LastWeek != week) { e.Week = 1; LastWeek = week; }
            string month = Days.Month(now);
            if (LastMonth != month) { e.Month = 1; LastMonth = month; }
            if (!NewGiven) { e.New = 1; NewGiven = true; }
            InsertUsage(e);
            return e;
        }

        void InsertUsage(UsageEntry e)
        {
            int i = Usage.Count;
            while (i > 0 && string.CompareOrdinal(Usage[i - 1].Day, e.Day) > 0) i--;
            Usage.Insert(i, e);
            TrimUsage();
        }

        /// <summary>At most 31 days waiting; the oldest go.</summary>
        void TrimUsage()
        {
            while (true)
            {
                int days = 0;
                string last = null;
                foreach (var e in Usage)
                    if (e.Day != last) { days++; last = e.Day; }
                if (days <= MaxUsageDays) return;
                string oldest = Usage[0].Day;
                Usage.RemoveAll(e => e.Day == oldest);
            }
        }

        public void AddCrash(CrashRecord c)
        {
            Crashes.Add(c);
            TrimCrashes();
        }

        void TrimCrashes()
        {
            if (Crashes.Count > MaxCrashesWaiting) Crashes.RemoveRange(0, Crashes.Count - MaxCrashesWaiting);
        }

        public void PushTrail(string name)
        {
            Trail.Add(name);
            if (Trail.Count > MaxTrail) Trail.RemoveRange(0, Trail.Count - MaxTrail);
        }

        /// <summary>The session running now, or at the last save; null before the first.</summary>
        public SessionRecord Running
        {
            get
            {
                var last = Sessions.Count > 0 ? Sessions[Sessions.Count - 1] : null;
                return last != null && !last.Over ? last : null;
            }
        }

        /// <summary>A new session starts: the one before is over.</summary>
        public void BeginSession(SessionRecord s)
        {
            foreach (var old in Sessions) old.Over = true;
            Sessions.Add(s);
            DropDoneSessions();
            if (Sessions.Count > MaxSessionsWaiting) Sessions.RemoveRange(0, Sessions.Count - MaxSessionsWaiting);
        }

        void DropDoneSessions()
        {
            Sessions.RemoveAll(s => s.Over && !s.Fresh);
        }

        /// <summary>Kids-safe: keep no event trail anywhere, and no session on a crash.</summary>
        public void ForgetTrails()
        {
            Trail.Clear();
            foreach (var c in Crashes) { c.Trail = null; c.Session = null; }
            foreach (var c in SendingCrashes) { c.Trail = null; c.Session = null; }
        }

        /// <summary>The request was answered 200 (or must be dropped): forget what was in it.</summary>
        public void DropSending()
        {
            SendingUsage.Clear();
            SendingCrashes.Clear();
            foreach (var s in Sessions) s.Confirm();
            DropDoneSessions();
        }

        /// <summary>The request failed: put what was in it back in the queue, oldest first.</summary>
        public void ReturnSending()
        {
            foreach (var sent in SendingUsage)
            {
                UsageEntry live = null;
                foreach (var e in Usage)
                    if (e.Day == sent.Day && e.Version == sent.Version) { live = e; break; }
                if (live != null)
                {
                    sent.MergeFrom(live);
                    Usage.Remove(live);
                }
                InsertUsage(sent);
            }
            SendingUsage.Clear();
            Crashes.InsertRange(0, SendingCrashes);
            SendingCrashes.Clear();
            TrimCrashes();
            foreach (var s in Sessions) s.Return();
        }

        public bool HasWaiting { get { return Usage.Count > 0 || Crashes.Count > 0 || Sessions.Exists(s => s.Waiting); } }

        public string ToJson()
        {
            var w = new JsonWriter();
            w.BeginObject()
                .Prop("format", 1)
                .Prop("kidsSafe", KidsSafe)
                .Prop("firstDay", FirstDay)
                .Prop("newGiven", NewGiven)
                .Prop("lastDay", LastDay)
                .Prop("lastWeek", LastWeek)
                .Prop("lastMonth", LastMonth);
            w.Name("mark");
            if (Mark == null) w.Null();
            else
                w.BeginObject()
                    .Prop("version", Mark.Version)
                    .Prop("at", Mark.At)
                    .Prop("seen", Mark.Seen)
                    .Prop("fatal", Mark.Fatal)
                    .EndObject();
            w.Name("trail").BeginArray();
            foreach (var name in Trail) w.Value(name);
            w.EndArray();
            w.Name("usage").BeginArray();
            foreach (var e in Usage) e.Write(w);
            w.EndArray();
            w.Name("crashes").BeginArray();
            foreach (var c in Crashes) c.Write(w, true);
            w.EndArray();
            w.Name("sessions").BeginArray();
            foreach (var s in Sessions) s.Write(w, s.Events.Count, true);
            w.EndArray();
            w.Name("sendingUsage").BeginArray();
            foreach (var e in SendingUsage) e.Write(w);
            w.EndArray();
            w.Name("sendingCrashes").BeginArray();
            foreach (var c in SendingCrashes) c.Write(w, true);
            w.EndArray();
            w.EndObject();
            return w.ToString();
        }

        /// <summary>Reads stored state; anything sent but never answered goes back in the queue. Null if unreadable.</summary>
        public static SdkState FromJson(string json)
        {
            JsonValue root;
            if (!JsonReader.TryParse(json, out root) || root.Type != JsonType.Object) return null;
            var s = new SdkState
            {
                KidsSafe = root.GetBool("kidsSafe", true),
                FirstDay = root.GetString("firstDay"),
                NewGiven = root.GetBool("newGiven", false),
                LastDay = root.GetString("lastDay"),
                LastWeek = root.GetString("lastWeek"),
                LastMonth = root.GetString("lastMonth"),
            };
            var mark = root.Get("mark");
            if (mark != null && mark.Type == JsonType.Object && mark.GetString("version") != null)
            {
                s.Mark = new ForegroundMark
                {
                    Version = mark.GetString("version"),
                    At = mark.GetString("at"),
                    Seen = mark.GetString("seen"),
                    Fatal = mark.GetBool("fatal", false),
                };
            }
            var trail = root.GetArray("trail");
            if (trail != null && !s.KidsSafe)
                foreach (var item in trail)
                    if (item.Type == JsonType.String) s.PushTrail(item.String);
            ReadList(root.GetArray("usage"), s.Usage, UsageEntry.Read);
            ReadList(root.GetArray("sendingUsage"), s.SendingUsage, UsageEntry.Read);
            ReadList(root.GetArray("crashes"), s.Crashes, CrashRecord.Read);
            ReadList(root.GetArray("sessions"), s.Sessions, SessionRecord.Read);
            ReadList(root.GetArray("sendingCrashes"), s.SendingCrashes, CrashRecord.Read);

            // Keep the queue in order and one entry per day and version, whatever the file held.
            var usage = new List<UsageEntry>(s.Usage);
            s.Usage.Clear();
            foreach (var e in usage) s.SendingUsage.Add(e);
            s.ReturnSending();
            if (s.KidsSafe) s.ForgetTrails();
            return s;
        }

        static void ReadList<T>(List<JsonValue> items, List<T> into, Func<JsonValue, T> read) where T : class
        {
            if (items == null) return;
            foreach (var item in items)
            {
                var value = read(item);
                if (value != null) into.Add(value);
            }
        }
    }
}

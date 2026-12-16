using System;
using System.Collections.Generic;

namespace ChartScoutSdk
{
    /// <summary>
    /// One session as ChartScout lists it: when it started, the app and OS version, and its events in order. Its ID is
    /// random, made for it alone and forgotten with it, so nothing says which sessions came from the same device.
    /// Only what ChartScout hasn't confirmed is kept.
    /// </summary>
    internal sealed class SessionRecord
    {
        /// <summary>Events listed per session; later ones only raise its total.</summary>
        public const int MaxEvents = 500;
        public const int MaxSeconds = 86400;

        public string Id;
        public string Start;
        public string Version;
        public string Os;
        /// <summary>In the foreground so far.</summary>
        public long Seconds;
        /// <summary>Events so far, listed or not.</summary>
        public long Total;
        /// <summary>Listed events ChartScout has confirmed; Events holds the ones after them.</summary>
        public int From;
        public readonly List<KeyValuePair<string, long>> Events = new List<KeyValuePair<string, long>>();
        /// <summary>Something in it hasn't been confirmed yet.</summary>
        public bool Fresh = true;
        /// <summary>Another session has started since: once confirmed, it goes.</summary>
        public bool Over;

        /// <summary>How many of Events are in the request on its way; -1 when it isn't in one. Not stored.</summary>
        int sending = -1;
        long sentSeconds, sentTotal;

        public static SessionRecord Begin(DateTime now, string version, string os)
        {
            // A version 4 GUID is random; the fixed digits (its version and variant) are left out.
            string random = Guid.NewGuid().ToString("N");
            return new SessionRecord { Id = random.Substring(0, 12) + random.Substring(20, 4), Start = Days.Timestamp(now), Version = version, Os = os };
        }

        public void AddEvent(string name, long secondsIn)
        {
            Total++;
            Fresh = true;
            if (From + Events.Count < MaxEvents)
                Events.Add(new KeyValuePair<string, long>(name, Math.Max(0, Math.Min(MaxSeconds, secondsIn))));
        }

        public void AddSeconds(long seconds)
        {
            if (seconds <= 0) return;
            Seconds = Math.Min(MaxSeconds, Seconds + seconds);
            Fresh = true;
        }

        /// <summary>It has something to send that isn't in the request on its way.</summary>
        public bool Waiting { get { return Fresh && (sending < 0 || Events.Count > sending); } }

        /// <summary>The first events are in the request being sent, with the seconds and total of this moment.</summary>
        public void MarkSending(int events)
        {
            sending = events;
            sentSeconds = Seconds;
            sentTotal = Total;
        }

        /// <summary>The request was answered (or must be dropped): what it held is done with.</summary>
        public void Confirm()
        {
            if (sending < 0) return;
            From += sending;
            Events.RemoveRange(0, sending);
            Fresh = Events.Count > 0 || Seconds != sentSeconds || Total != sentTotal;
            sending = -1;
        }

        /// <summary>The request failed: all of it waits again, from the same event.</summary>
        public void Return()
        {
            sending = -1;
        }

        /// <summary>The piece to send, with at most this many of its waiting events.</summary>
        public string ToJson(int events)
        {
            var w = new JsonWriter();
            Write(w, events, false);
            return w.ToString();
        }

        public void Write(JsonWriter w, int events, bool stored)
        {
            w.BeginObject()
                .Prop("id", Id)
                .Prop("start", Start)
                .Prop("version", Version);
            if (!string.IsNullOrEmpty(Os)) w.Prop("os", Os);
            w.Prop("seconds", Seconds)
                .Prop("total", Total)
                .Prop("from", From);
            if (stored) w.Prop("fresh", Fresh).Prop("over", Over);
            w.Name("events").BeginArray();
            for (int i = 0; i < events && i < Events.Count; i++)
                w.BeginArray().Value(Events[i].Key).RawValue(Events[i].Value.ToString(System.Globalization.CultureInfo.InvariantCulture)).EndArray();
            w.EndArray();
            w.EndObject();
        }

        public static SessionRecord Read(JsonValue v)
        {
            if (v == null || v.Type != JsonType.Object) return null;
            var s = new SessionRecord
            {
                Id = v.GetString("id"),
                Start = v.GetString("start"),
                Version = v.GetString("version"),
                Os = v.GetString("os"),
                Seconds = Math.Max(0, Math.Min(MaxSeconds, v.GetLong("seconds", 0))),
                Total = Math.Max(0, v.GetLong("total", 0)),
                From = (int)Math.Max(0, Math.Min(MaxEvents, v.GetLong("from", 0))),
                Fresh = v.GetBool("fresh", true),
                Over = v.GetBool("over", false),
            };
            if (s.Id == null || s.Start == null || s.Version == null) return null;
            var events = v.GetArray("events");
            if (events != null)
            {
                foreach (var e in events)
                {
                    if (e.Type != JsonType.Array || e.Items.Count != 2 || e.Items[0].Type != JsonType.String || e.Items[1].Type != JsonType.Number) continue;
                    if (Text.IsValidEventName(e.Items[0].String))
                        s.Events.Add(new KeyValuePair<string, long>(e.Items[0].String, (long)e.Items[1].Number));
                }
            }
            return s;
        }
    }
}

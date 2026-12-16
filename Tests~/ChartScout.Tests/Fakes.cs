using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ChartScoutSdk;

namespace ChartScoutTests
{
    sealed class FakeStorage : IStorage
    {
        public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
        public bool Broken;

        public string Read(string name)
        {
            if (Broken) throw new IOException("disk gone");
            string text;
            return Files.TryGetValue(name, out text) ? text : null;
        }

        public void Write(string name, string text)
        {
            if (Broken) throw new IOException("disk full");
            Files[name] = text;
        }
    }

    sealed class SentRequest
    {
        public string Url;
        public string Json;
        public int Bytes;
        public Action<int, string> Done;

        public JsonValue Body { get { return JsonReader.Parse(Json); } }
        public List<JsonValue> Usage { get { return Body.GetArray("usage") ?? new List<JsonValue>(); } }
        public List<JsonValue> Crashes { get { return Body.GetArray("crashes") ?? new List<JsonValue>(); } }
        public List<JsonValue> Sessions { get { return Body.GetArray("sessions") ?? new List<JsonValue>(); } }
        public JsonValue Device { get { return Body.Get("device"); } }

        public void Answer(int status, string text = null) { Done(status, text); }

        /// <param name="extra">More of the answer's fields, as JSON without the braces (promoRev, promos, links).</param>
        public void Ok(bool kidsSafe = false, string settings = "{}", int rev = 1, string extra = null)
        {
            Done(200, "{\"ok\":true,\"kidsSafe\":" + (kidsSafe ? "true" : "false") + ",\"settingsRev\":" + rev + ",\"settings\":" + settings +
                      (extra == null ? "" : "," + extra) + "}");
        }
    }

    sealed class FakeTransport : ITransport
    {
        public readonly List<SentRequest> Sent = new List<SentRequest>();

        public SentRequest Last { get { return Sent.Last(); } }

        public void Post(string url, byte[] body, Action<int, string> done)
        {
            var json = Encoding.UTF8.GetString(body);
            Check.True(body.Length <= Engine.MaxRequestBytes, "request within 64 KB, was " + body.Length);
            JsonReader.Parse(json); // must be valid JSON
            Sent.Add(new SentRequest { Url = url, Json = json, Bytes = body.Length, Done = done });
        }
    }

    sealed class FakeLog : ILog
    {
        public readonly List<string> Infos = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public void Info(string message) { Infos.Add(message); }
        public void Warn(string message) { Warnings.Add(message); }
    }

    /// <summary>One device: storage and clock survive restarts of the app (new Engine instances).</summary>
    sealed class Device
    {
        public readonly FakeStorage Storage = new FakeStorage();
        public FakeTransport Transport = new FakeTransport();
        public FakeLog Log = new FakeLog();
        public DateTime Now = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc); // a Friday
        public int SettingsChanges;
        public int PromosChanges;
        public Engine Engine;
        public string AppVersion = "1.4.2";
        public bool DetectExits = true;
        public bool Dev;
        public string Store = "meta";

        public const string AppId = "csa_k3v9q2m8x4w7r1t6p5z0";

        /// <summary>Starts the app (a new Engine on the same storage) and sends the start request.</summary>
        public Engine Launch()
        {
            Transport = new FakeTransport();
            Log = new FakeLog();
            var cfg = new EngineConfig
            {
                AppId = AppId,
                Url = "https://chartscout.test/sdk/v1/send",
                AppVersion = AppVersion,
                Platform = "quest",
                Os = "14",
                Model = "Quest 3",
                DeviceType = "headset",
                DetectExits = DetectExits,
                Dev = Dev,
                Store = Store,
            };
            Engine = new Engine(cfg, Storage, Transport, () => Now, Log, () => SettingsChanges++, () => PromosChanges++);
            Engine.Start();
            Engine.Send(true);
            return Engine;
        }

        public void Wait(TimeSpan time) { Now += time; }

        public SdkState Stored { get { return SdkState.FromJson(Storage.Files[Engine.StateFile]); } }
    }
}

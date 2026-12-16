using System;
using System.Collections.Generic;
using System.Linq;
using ChartScoutSdk;

namespace ChartScoutTests
{
    static class SessionTests
    {
        static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
        static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

        static string Names(JsonValue session) { return string.Join(",", session.GetArray("events").Select(e => e.Items[0].String + "@" + e.Items[1].Number)); }
        static string Id(JsonValue session) { return session.GetString("id"); }

        static Device Heard(bool kidsSafe = false)
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(kidsSafe: kidsSafe);
            return d;
        }

        [Test]
        static void TheStartSaysTheDeviceAndVersions()
        {
            var d = new Device();
            d.Launch();
            var r = d.Transport.Last;
            Check.Equal("headset", r.Device.GetString("type"), "type before ChartScout has said anything");
            Check.Equal(null, r.Device.Get("model"), "no model yet");
            Check.Equal(1, r.Sessions.Count, "one session");
            var s = r.Sessions[0];
            Check.True(Id(s).Length == 16 && Id(s).All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')), "id is 16 of a-z0-9");
            Check.Equal("2026-12-11T10:00:00Z", s.GetString("start"), "start");
            Check.Equal("1.4.2", s.GetString("version"), "version");
            Check.Equal("14", s.GetString("os"), "os");
            Check.Equal(0L, s.GetLong("seconds", -1) + s.GetLong("total", -1) + s.GetLong("from", -1), "nothing in it yet");
            Check.Equal(0, s.GetArray("events").Count, "an empty list of events");
        }

        [Test]
        static void PiecesHoldWhatIsNew()
        {
            var d = Heard();
            string id = d.Stored.Running.Id;
            d.Wait(Second * 12.7);
            d.Engine.Track("level_start");
            d.Wait(Minute * 10);
            d.Engine.Background();
            var s = d.Transport.Last.Sessions.Single();
            Check.Equal(id, Id(s), "same session");
            Check.Equal("level_start@12", Names(s), "event and time");
            Check.Equal(0L, s.GetLong("from", -1), "from the first");
            Check.Equal(612L, s.GetLong("seconds", -1), "seconds so far");
            // Tracked while the request is on its way: in the next piece.
            d.Engine.Track("late");
            d.Transport.Last.Ok();
            d.Wait(Minute * 6);
            d.Engine.Foreground();
            d.Wait(Minute);
            d.Engine.Background();
            s = d.Transport.Last.Sessions.Single();
            Check.Equal(id, Id(s), "still the same session after 6 minutes away");
            Check.Equal(1L, s.GetLong("from", -1), "after the first event");
            Check.Equal(2L, s.GetLong("total", -1), "total");
            Check.Equal("late@612", Names(s), "only the new event");
            Check.Equal(672L, s.GetLong("seconds", -1), "all the seconds");
        }

        [Test]
        static void AFailedPieceIsSentAgainFromTheSameEvent()
        {
            var d = Heard();
            d.Engine.Track("a");
            d.Engine.Send(false);
            d.Transport.Last.Answer(500);
            d.Engine.Track("b");
            d.Wait(Minute * 2);
            d.Engine.Send(false);
            var s = d.Transport.Last.Sessions.Single();
            Check.Equal(0L, s.GetLong("from", -1), "from the start again");
            Check.Equal("a@0,b@0", Names(s), "both events");
            // The app ends before the answer: sent again at the next start, next to the new session.
            string old = Id(s);
            d.Engine.Quit();
            d.Launch();
            var both = d.Transport.Last.Sessions;
            Check.Equal(2, both.Count, "the old and the new session");
            Check.Equal(old, Id(both[0]), "the old one first");
            Check.Equal("a@0,b@0", Names(both[0]), "nothing lost");
            Check.True(Id(both[1]) != old, "a new id");
            d.Transport.Last.Ok();
            Check.Equal(1, d.Stored.Sessions.Count, "the old one is gone once confirmed");
            Check.True(d.Stored.Running != null, "the running one stays");
        }

        [Test]
        static void ComingBackAfterHalfAnHourStartsAndSends()
        {
            var d = Heard();
            string first = d.Stored.Running.Id;
            d.Engine.Background();
            int sent = d.Transport.Sent.Count;
            if (d.Transport.Sent.Count > 1) d.Transport.Last.Ok();
            d.Wait(Minute * 31);
            d.Engine.Foreground();
            Check.True(d.Transport.Sent.Count > sent, "sent at once");
            var s = d.Transport.Last.Sessions.Last();
            Check.True(Id(s) != first, "a new id");
            Check.Equal("2026-12-11T10:31:00Z", s.GetString("start"), "its own start");
            Check.Equal("headset", d.Transport.Last.Device.GetString("type"), "with the device");
        }

        [Test]
        static void ComingBackWhileARequestIsOutSendsAfterItsAnswer()
        {
            var d = new Device();
            d.Launch();
            d.Engine.Background();
            d.Wait(Minute * 31);
            d.Engine.Foreground();
            Check.Equal(1, d.Transport.Sent.Count, "one request at a time");
            string id = d.Stored.Running.Id;
            d.Transport.Last.Ok();
            Check.Equal(2, d.Transport.Sent.Count, "then the new session");
            Check.Equal(id, Id(d.Transport.Last.Sessions.Last()), "the new one");
        }

        [Test]
        static void ListsStopAtTheirLimits()
        {
            var d = Heard();
            for (int i = 0; i < 620; i++) d.Engine.Track("tap");
            d.Engine.Send(false);
            var s = d.Transport.Last.Sessions.Single();
            Check.Equal(500, s.GetArray("events").Count, "500 listed");
            Check.Equal(620L, s.GetLong("total", -1), "all counted");
            d.Transport.Last.Ok();
            d.Engine.Track("tap");
            d.Wait(Second);
            d.Engine.Send(false);
            s = d.Transport.Last.Sessions.Single();
            Check.Equal(0, s.GetArray("events").Count, "no more listed");
            Check.Equal(500L, s.GetLong("from", -1), "from 500");
            Check.Equal(621L, s.GetLong("total", -1), "still counted");

            var offline = new Device();
            for (int i = 0; i < 25; i++)
            {
                offline.Launch();
                offline.Transport.Last.Answer(0);
                offline.Engine.Quit();
                offline.Wait(Minute * 40);
            }
            Check.Equal(20, offline.Stored.Sessions.Count, "20 wait");
            offline.Launch();
            Check.Equal(20, offline.Transport.Last.Sessions.Count, "20 in a request");
            Check.Equal("2026-12-12T02:40:00Z", offline.Transport.Last.Sessions.Last().GetString("start"), "the latest are kept");
        }

        [Test]
        static void LongSessionsGoInParts()
        {
            var d = Heard();
            string name = new string('n', 40);
            // Crashes fill most of the request, so the events don't fit whole.
            for (int i = 0; i < 7; i++) d.Engine.RecordCrash("exception", false, "E" + i, "m", new string('s', 7900));
            for (int i = 0; i < 400; i++) d.Engine.Track(name);
            var seen = 0;
            d.Engine.Send(false);
            for (int guard = 0; guard < 20 && seen < 400; guard++)
            {
                foreach (var s in d.Transport.Last.Sessions)
                {
                    Check.Equal((long)seen, s.GetLong("from", -1), "each part after the one before");
                    seen += s.GetArray("events").Count;
                }
                d.Transport.Last.Ok();
            }
            Check.Equal(400, seen, "every event once");

            var big = Heard();
            for (int i = 0; i < 100; i++) big.Engine.Track("e");
            big.Engine.Send(false);
            big.Transport.Last.Answer(413);
            for (int guard = 0; guard < 20 && big.Transport.Last.Body.GetArray("sessions") == null; guard++) big.Transport.Last.Ok();
            big.Transport.Last.Answer(413);
            Check.Equal(50, big.Transport.Last.Sessions.Single().GetArray("events").Count, "half the events after 413");
        }

        [Test]
        static void CrashesNameTheirSessionUnlessKidsSafe()
        {
            foreach (bool kids in new[] { false, true })
            {
                var d = Heard(kids);
                string id = d.Stored.Running.Id;
                d.Engine.RecordCrash("exception", false, "E", "m", "s");
                d.Engine.Tick();
                Check.Equal(kids ? null : id, d.Transport.Last.Crashes.Single().GetString("session"), "session on a crash");
                Check.Equal(kids ? null : "Quest 3", d.Transport.Last.Device.GetString("model"), "model");
                Check.Equal("headset", d.Transport.Last.Device.GetString("type"), "type");
                d.Transport.Last.Ok(kidsSafe: kids);
                // Ended without closing: the next start reports the session that was running.
                d.Wait(Minute);
                d.Launch();
                Check.Equal(kids ? null : id, d.Transport.Last.Crashes.Single().GetString("session"), "session on an exit");
                Check.True(Id(d.Transport.Last.Sessions.Last()) != id, "the new run has its own");
            }
            // Kids-safe from now on: what was stored forgets its session.
            var turned = Heard();
            turned.Engine.RecordCrash("exception", false, "E", "m", "s");
            turned.Engine.Send(false);
            turned.Transport.Last.Answer(0);
            turned.Engine.RecordCrash("exception", false, "E2", "m", "s2");
            turned.Wait(Minute * 2);
            turned.Engine.Send(false);
            turned.Transport.Last.Ok(kidsSafe: true);
            Check.True(turned.Stored.Crashes.All(c => c.Session == null), "no session kept on crashes");
        }

        [Test]
        static void StateFrom110Loads()
        {
            var d = new Device();
            d.Storage.Files[Engine.StateFile] =
                "{\"format\":1,\"kidsSafe\":false,\"firstDay\":\"2026-12-01\",\"newGiven\":true,\"lastDay\":\"2026-12-10\",\"lastWeek\":null,\"lastMonth\":null," +
                "\"mark\":{\"version\":\"1.4.1\",\"at\":\"2026-12-10T09:00:00Z\",\"seen\":\"2026-12-10T09:05:00Z\",\"fatal\":false},\"trail\":[\"x\"]," +
                "\"usage\":[{\"day\":\"2026-12-10\",\"version\":\"1.4.1\",\"active\":1,\"sessions\":1,\"seconds\":300,\"age\":9}],\"crashes\":[],\"sendingUsage\":[],\"sendingCrashes\":[]}";
            d.Launch();
            var r = d.Transport.Last;
            Check.Equal(2, r.Usage.Count, "the day that waited and today");
            Check.Equal("exit", r.Crashes.Single().GetString("kind"), "the exit is found");
            Check.Equal(null, r.Crashes.Single().Get("session"), "with no session to name");
            Check.Equal(1, r.Sessions.Count, "today's session");
        }

        [Test]
        static void TypesOfDevice()
        {
            Func<string, string, float, string> type = (platform, model, dp) => DeviceInfo.Type(platform, model, false, false, dp);
            Check.Equal("tablet", type("ios", "iPad13,18", 0), "iPad");
            Check.Equal("phone", type("ios", "iPhone15,2", 0), "iPhone");
            Check.Equal("headset", type("quest", "Oculus Quest 3", 0), "Quest");
            Check.Equal("tablet", type("android", "samsung SM-X200", DeviceInfo.ShortSideDp(1920, 1200, 225)), "Android tablet");
            Check.Equal("phone", type("android", "Google Pixel 8", DeviceInfo.ShortSideDp(1080, 2400, 420)), "Android phone");
            Check.Equal("tv", type("android", "Amazon AFTKRT", 540), "Fire TV");
            Check.Equal("other", type("android", "x", DeviceInfo.ShortSideDp(1080, 2400, 0)), "Android with no density");
            Check.Equal("headset", DeviceInfo.Type("android", "Pico A8110", false, true, 700), "another Android headset");
            Check.Equal("computer", DeviceInfo.Type("windows", "PC", true, true, 0), "PC VR is a computer");
            Check.Equal("computer", DeviceInfo.Type("webgl", "", true, false, 0), "a browser on a computer");
            Check.Equal("tv", type("other", "AppleTV11,1", 0), "Apple TV");
        }
    }
}

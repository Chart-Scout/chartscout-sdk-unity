using System;
using System.Collections.Generic;
using System.Linq;
using ChartScoutSdk;

namespace ChartScoutTests
{
    static class EngineTests
    {
        static readonly TimeSpan Second = TimeSpan.FromSeconds(1);
        static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
        static readonly TimeSpan Day = TimeSpan.FromDays(1);

        static long N(JsonValue v, string key) { return v.GetLong(key, -1); }

        /// <summary>A device that has started once and heard back (not kids-safe).</summary>
        static Device Heard()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(kidsSafe: false);
            return d;
        }

        [Test]
        static void FirstStartSendsAllFlags()
        {
            var d = new Device();
            d.Launch();
            Check.Equal(1, d.Transport.Sent.Count, "one request at start");
            var r = d.Transport.Last;
            Check.Equal("https://chartscout.test/sdk/v1/send", r.Url, "address");
            var body = r.Body;
            Check.Equal(Device.AppId, body.GetString("appId"), "appId");
            Check.Equal("unity/1.2.0", body.GetString("sdk"), "sdk");
            Check.Equal("meta", body.GetString("store"), "store");
            Check.Equal("1.4.2", body.Get("app").GetString("version"), "app version");
            Check.Equal("quest", r.Device.GetString("platform"), "platform");
            Check.Equal("14", r.Device.GetString("os"), "os");
            Check.Equal(null, r.Device.Get("model"), "no model until ChartScout says the app isn't kids-safe");
            Check.Equal(1, r.Usage.Count, "one usage entry");
            var u = r.Usage[0];
            Check.Equal("2026-12-11", u.GetString("day"), "day");
            Check.Equal("1.4.2", u.GetString("version"), "entry version");
            Check.Equal(1L, N(u, "active"), "active");
            Check.Equal(1L, N(u, "week"), "week");
            Check.Equal(1L, N(u, "month"), "month");
            Check.Equal(1L, N(u, "new"), "new");
            Check.Equal(0L, N(u, "age"), "age");
            Check.Equal(1L, N(u, "sessions"), "sessions");
            Check.Equal(0L, N(u, "seconds"), "seconds");
            Check.Equal(null, u.Get("events"), "no events key when none");
            Check.Equal(null, body.Get("crashes"), "no crashes key when none");
        }

        [Test]
        static void DevFlagOnlyWhenDevelopment()
        {
            var d = new Device();
            d.Launch();
            Check.Equal(null, d.Transport.Last.Body.Get("dev"), "no dev key in a release build");

            var dev = new Device { Dev = true };
            dev.Launch();
            Check.True(dev.Transport.Last.Body.GetBool("dev", false), "dev: true at start");
            dev.Transport.Last.Ok(settings: "{\"max_hints\":5}");
            JsonValue v;
            Check.True(dev.Engine.TryGetSetting("max_hints", out v) && v.Number == 5, "settings still arrive");
            dev.Engine.RecordCrash("exception", false, "E", "m", "s");
            dev.Engine.Tick();
            Check.True(dev.Transport.Last.Body.GetBool("dev", false), "dev: true on every request");
        }

        [Test]
        static void FlagsFollowDaysWeeksAndMonths()
        {
            var d = Heard();
            d.Engine.Quit();

            d.Wait(TimeSpan.FromHours(2)); // same day
            d.Launch();
            var u = d.Transport.Last.Usage[0];
            Check.Equal(0L, N(u, "active"), "same day: not active again");
            Check.Equal(-1L, N(u, "age"), "age only with active");
            Check.Equal(0L, N(u, "week") + N(u, "month") + N(u, "new"), "no other flags");
            Check.Equal("Quest 3", d.Transport.Last.Device.GetString("model"), "model once not kids-safe");
            d.Transport.Last.Ok();
            d.Engine.Quit();

            d.Wait(Day); // Saturday, same ISO week
            d.Launch();
            u = d.Transport.Last.Usage[0];
            Check.Equal(1L, N(u, "active"), "next day active");
            Check.Equal(1L, N(u, "age"), "age 1");
            Check.Equal(0L, N(u, "week"), "same week");
            d.Transport.Last.Ok();
            d.Engine.Quit();

            d.Wait(Day + Day); // Monday
            d.Launch();
            u = d.Transport.Last.Usage[0];
            Check.Equal(1L, N(u, "week"), "new week");
            Check.Equal(0L, N(u, "month"), "same month");
            Check.Equal(3L, N(u, "age"), "age 3");
            d.Transport.Last.Ok();
            d.Engine.Quit();

            d.Now = new DateTime(2027, 1, 4, 9, 0, 0, DateTimeKind.Utc);
            d.Launch();
            u = d.Transport.Last.Usage[0];
            Check.Equal(1L, N(u, "month"), "new month");
            Check.Equal(1L, N(u, "week"), "new week too");
            Check.Equal(24L, N(u, "age"), "age 24");
            Check.Equal(0L, N(u, "new"), "new only ever once");
        }

        [Test]
        static void SessionsAndSeconds()
        {
            var d = Heard();
            d.Wait(3 * Minute);
            d.Engine.Background();
            Check.Equal(1, d.Transport.Sent.Count, "no send: last send under 5 minutes ago");
            d.Wait(10 * Minute);
            d.Engine.Foreground(); // 10 minutes away: same session
            d.Wait(2 * Minute);
            d.Engine.Background();
            Check.Equal(2, d.Transport.Sent.Count, "send: last send 15 minutes ago");
            var u = d.Transport.Last.Usage[0];
            Check.Equal(300L, N(u, "seconds"), "3 + 2 minutes in the foreground");
            Check.Equal(0L, N(u, "sessions"), "no new session");
            d.Transport.Last.Ok();

            d.Wait(40 * Minute);
            d.Engine.Foreground(); // 40 minutes away: new session, sent at once
            d.Wait(Minute);
            d.Engine.Quit();
            Check.Equal(3, d.Transport.Sent.Count, "the new session is sent; quit sends nothing");
            d.Transport.Last.Answer(0);
            var e = d.Stored.Usage.Single();
            Check.Equal(1L, e.Sessions, "new session after 30 minutes away");
            Check.Equal(60L, e.Seconds, "a minute");
            Check.True(d.Stored.Mark == null, "mark cleared on quit");
        }

        [Test]
        static void SecondsAtMostADay()
        {
            var d = Heard();
            d.Wait(TimeSpan.FromHours(30));
            d.Engine.Tick();
            Check.True(d.Engine.StateForTests.Usage.All(e => e.Seconds <= 86400), "at most 86400");
        }

        [Test]
        static void TickSavesSecondsAndTheMark()
        {
            var d = Heard();
            d.Wait(31 * Second);
            d.Engine.Tick();
            var stored = d.Stored;
            Check.Equal(31L, stored.Usage.Single().Seconds, "seconds saved");
            Check.Equal("2026-12-11T10:00:31Z", stored.Mark.Seen, "last seen saved");
        }

        [Test]
        static void AtMost31DaysWaiting()
        {
            var s = new SdkState();
            var day0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < 40; i++) s.Entry(day0.AddDays(i), "1.0").Sessions++;
            s.Entry(day0.AddDays(39), "1.1").Sessions++; // same day, other version: still 31 days
            Check.Equal(32, s.Usage.Count, "31 days, one with two versions");
            Check.Equal("2026-01-10", s.Usage[0].Day, "oldest went");
            Check.Equal("2026-02-09", s.Usage.Last().Day, "newest kept");
        }

        [Test]
        static void AtMost50EventNames()
        {
            var e = new UsageEntry { Day = "2026-12-11", Version = "1" };
            for (int i = 0; i < 60; i++) e.AddEvent("e" + i, 1);
            e.AddEvent("e0", 2);
            Check.Equal(50, e.Events.Count, "50 names with other");
            Check.Equal(11L, e.Events["other"], "11 past the limit");
            Check.Equal(3L, e.Events["e0"], "known names still count");
            var json = JsonReader.Parse(e.ToJson());
            Check.Equal(50, json.Get("events").Members.Count, "50 written");
        }

        [Test]
        static void TrackCountsAndRefusesBadNames()
        {
            var d = Heard();
            d.Engine.Track("level_complete");
            d.Engine.Track("level_complete");
            d.Engine.Track("store_opened");
            d.Engine.Track("bad name");
            d.Engine.Track("bad name");
            d.Engine.Track(null);
            var e = d.Engine.StateForTests.Usage.Single();
            Check.Equal(2L, e.Events["level_complete"], "counted");
            Check.Equal(2, e.Events.Count, "bad names not counted");
            Check.Equal(2, d.Log.Warnings.Count, "one warning per bad name");
        }

        [Test]
        static void CrashesWaitingAtMost20()
        {
            var d = Heard();
            for (int i = 0; i < 25; i++) d.Engine.RecordCrash("exception", false, "E", "m", "stack " + i);
            var crashes = d.Stored.Crashes;
            Check.Equal(20, crashes.Count, "20 waiting");
            Check.Equal("stack 5", crashes[0].Stack, "oldest went");
        }

        [Test]
        static void SameCrashCountedOnceIn10Seconds()
        {
            var d = Heard();
            Check.True(d.Engine.RecordCrash("exception", false, "E", "first", "a\nb"), "first counted");
            d.Wait(5 * Second);
            Check.True(!d.Engine.RecordCrash("exception", false, "E", "other message", "a\nb"), "repeat not counted");
            Check.True(d.Engine.RecordCrash("exception", false, "E", "m", "a\nc"), "other stack counted");
            Check.True(d.Engine.RecordCrash("exception", false, "F", "m", "a\nb"), "other type counted");
            d.Wait(6 * Second);
            Check.True(d.Engine.RecordCrash("exception", false, "E", "m", "a\nb"), "counted again after 10 s");
            Check.Equal(4, d.Engine.StateForTests.Crashes.Count, "4 waiting");
        }

        [Test]
        static void CrashIsWrittenThenSent()
        {
            var d = Heard();
            d.Engine.Track("level_start");
            d.Engine.RecordCrash("exception", false, "NullReferenceException", "Object reference not set", "Player.Jump ()\r\nPlayer.Update ()\n");
            Check.Equal(1, d.Stored.Crashes.Count, "on disk before sending");
            Check.True(d.Engine.CrashSignal, "main thread told");
            d.Engine.Tick();
            Check.Equal(2, d.Transport.Sent.Count, "sent at once");
            var c = d.Transport.Last.Crashes.Single();
            Check.Equal("2026-12-11T10:00:00Z", c.GetString("at"), "at");
            Check.Equal("1.4.2", c.GetString("version"), "version");
            Check.Equal("exception", c.GetString("kind"), "kind");
            Check.True(!c.GetBool("fatal", true), "Unity exceptions aren't fatal");
            Check.Equal("NullReferenceException", c.GetString("type"), "type");
            Check.Equal("Player.Jump ()\nPlayer.Update ()", c.GetString("stack"), "stack frames");
            Check.Equal("level_start", c.GetArray("trail").Single().String, "trail");
            d.Transport.Last.Ok();
            Check.Equal(0, d.Stored.Crashes.Count, "gone after 200");
        }

        [Test]
        static void CrashFieldsAreCut()
        {
            var d = Heard();
            d.Engine.RecordCrash("error", false, new string('T', 200), new string('m', 900), new string('s', 9000));
            var c = d.Engine.StateForTests.Crashes.Single();
            Check.Equal(120, c.Type.Length, "type 120");
            Check.Equal(500, c.Message.Length, "message 500");
            Check.Equal(8000, c.Stack.Length, "stack 8000");
        }

        [Test]
        static void RequestLimits()
        {
            var d = Heard();
            for (int i = 0; i < 15; i++) d.Engine.RecordCrash("exception", false, "E", "m", "stack " + i);
            d.Engine.Tick();
            var first = d.Transport.Last;
            Check.Equal(10, first.Crashes.Count, "at most 10 crashes per request");
            Check.Equal("stack 0", first.Crashes[0].GetString("stack"), "oldest first");
            first.Ok();
            Check.Equal(3, d.Transport.Sent.Count, "the rest sent next");
            Check.Equal(5, d.Transport.Last.Crashes.Count, "the other 5");
            Check.Equal("stack 10", d.Transport.Last.Crashes[0].GetString("stack"), "in order");
        }

        [Test]
        static void RequestAtMost64KB()
        {
            var d = Heard();
            string big = new string('€', 7900); // 3 bytes each in UTF-8
            for (int i = 0; i < 6; i++) d.Engine.RecordCrash("exception", false, "E", "m", big + i);
            d.Engine.Tick();
            var r = d.Transport.Last;
            Check.True(r.Bytes <= 64000, "within the limit");
            Check.Equal(2, r.Crashes.Count, "two ~24 KB crashes fit");
            r.Ok();
            Check.Equal(2, d.Transport.Last.Crashes.Count, "next two follow");
            d.Transport.Last.Ok();
            d.Transport.Last.Ok();
            Check.Equal(0, d.Engine.StateForTests.Crashes.Count, "all sent");
        }

        [Test]
        static void SettingsAreStoredAndChangesTold()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(settings: "{\"show_holiday_theme\":true,\"max_hints\":3,\"welcome_text\":\"Happy holidays!\",\"layout\":{\"cols\": [1,2]}}", rev: 12);
            Check.Equal(1, d.SettingsChanges, "told once");
            JsonValue v;
            Check.True(d.Engine.TryGetSetting("max_hints", out v) && v.Number == 3, "number");
            Check.True(d.Engine.TryGetSetting("layout", out v) && v.Raw == "{\"cols\": [1,2]}", "raw JSON kept");
            d.Engine.Quit();

            d.SettingsChanges = 0;
            d.Launch();
            Check.True(d.Engine.TryGetSetting("welcome_text", out v) && v.String == "Happy holidays!", "readable at once from storage");
            d.Transport.Last.Ok(settings: "{\"layout\":{\"cols\":[1,2]},\"welcome_text\":\"Happy holidays!\",\"max_hints\":3.0,\"show_holiday_theme\":true}", rev: 12);
            Check.Equal(0, d.SettingsChanges, "same settings: not told");
            int sent = d.Transport.Sent.Count;
            d.Engine.Send(false);
            Check.Equal(sent, d.Transport.Sent.Count, "nothing waiting: nothing sent");
            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(settings: "{\"max_hints\":5}", rev: 13);
            Check.Equal(1, d.SettingsChanges, "changed: told");
            Check.True(!d.Engine.TryGetSetting("welcome_text", out v), "keys not in the answer are gone");
            Check.True(d.Storage.Files[Engine.SettingsFile].Contains("\"settingsRev\":13"), "stored");
        }

        [Test]
        static void Answer400DropsAndWarnsOnce()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Answer(400, "{\"error\":\"usage: bad day\"}");
            Check.Equal(0, d.Engine.StateForTests.Usage.Count, "dropped");
            Check.Equal(1, d.Log.Warnings.Count, "warned");
            Check.True(d.Log.Warnings[0].Contains("usage: bad day"), "with the error");
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Tick();
            d.Transport.Last.Answer(400, "{\"error\":\"again\"}");
            Check.Equal(1, d.Log.Warnings.Count, "only once");
        }

        [Test]
        static void Answer404KeepsDataUntilNextStart()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Answer(404, "{\"error\":\"unknown app\"}");
            Check.Equal(1, d.Engine.StateForTests.Usage.Count, "kept");
            Check.Equal(1, d.Log.Warnings.Count, "warned");
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Tick();
            d.Wait(10 * Minute);
            d.Engine.Background();
            Check.Equal(1, d.Transport.Sent.Count, "no more tries this run");
            d.Engine.Quit();
            d.Launch();
            Check.Equal(1, d.Transport.Last.Crashes.Count, "crash sent on next start");
            Check.Equal(1L, N(d.Transport.Last.Usage[0], "new"), "first entry kept its flags");
        }

        [Test]
        static void Answer413SendsHalf()
        {
            var d = Heard();
            for (int i = 0; i < 8; i++) d.Engine.RecordCrash("exception", false, "E", "m", "s" + i);
            d.Engine.Track("x"); // one usage entry
            d.Engine.Send(false);
            Check.Equal(9, d.Transport.Last.Usage.Count + d.Transport.Last.Crashes.Count, "9 items");
            d.Transport.Last.Answer(413);
            var r = d.Transport.Last;
            Check.Equal(5, r.Usage.Count + r.Crashes.Count, "half as many next (the session was the tenth item)");
            r.Answer(413);
            r = d.Transport.Last;
            Check.Equal(2, r.Usage.Count + r.Crashes.Count, "half again");
            r.Answer(413);
            r = d.Transport.Last;
            Check.Equal(1, r.Usage.Count + r.Crashes.Count, "one");
            r.Answer(413);
            var st = d.Engine.StateForTests;
            Check.Equal(8, st.Usage.Count + st.Crashes.Count + st.SendingUsage.Count + st.SendingCrashes.Count, "a single item too large is dropped");
            Check.Equal(1, d.Transport.Last.Usage.Count + d.Transport.Last.Crashes.Count, "the rest go one at a time");
        }

        [Test]
        static void FailuresKeepDataAndWaitAMinute()
        {
            var d = Heard();
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Tick();
            d.Transport.Last.Answer(503);
            Check.Equal(1, d.Engine.StateForTests.Crashes.Count, "kept");
            d.Engine.RecordCrash("exception", false, "E", "m", "t");
            d.Engine.Tick();
            Check.Equal(2, d.Transport.Sent.Count, "not again within a minute");
            d.Wait(61 * Second);
            d.Engine.Send(false);
            Check.Equal(3, d.Transport.Sent.Count, "tried again");
            Check.Equal(2, d.Transport.Last.Crashes.Count, "both");
            d.Transport.Last.Answer(0); // no network
            Check.Equal(2, d.Engine.StateForTests.Crashes.Count, "kept offline");
        }

        [Test]
        static void FailedEntryMergesWithNewCounts()
        {
            var d = new Device();
            d.Launch();
            d.Engine.Track("a"); // while the start request is on its way
            d.Transport.Last.Answer(500);
            var e = d.Engine.StateForTests.Usage.Single();
            Check.Equal(1, e.Active, "flags kept");
            Check.Equal(1L, e.Sessions, "session kept");
            Check.Equal(1L, e.Events["a"], "new counts kept");
        }

        [Test]
        static void NoAnswerIsGivenUpAndLateAnswersIgnored()
        {
            var d = new Device();
            d.Launch();
            var r = d.Transport.Last;
            d.Wait(61 * Second);
            d.Engine.Tick();
            Check.Equal(1, d.Engine.StateForTests.Usage.Count, "back in the queue");
            r.Ok();
            Check.Equal(1, d.Engine.StateForTests.Usage.Count, "late answer ignored");
        }

        [Test]
        static void KidsSafeSendsNoModelAndNoTrail()
        {
            var d = new Device();
            d.Launch();
            d.Engine.Track("a");
            d.Engine.RecordCrash("exception", false, "E", "m", "s1");
            d.Transport.Last.Ok(kidsSafe: true);
            d.Engine.Tick();
            var r = d.Transport.Last;
            Check.Equal(null, r.Device.Get("model"), "no model");
            Check.Equal(null, r.Crashes.Single().Get("trail"), "no trail");
            r.Ok(kidsSafe: false);

            for (int i = 0; i < 25; i++) d.Engine.Track("e" + i);
            d.Engine.RecordCrash("exception", false, "E", "m", "s2");
            d.Engine.Tick();
            r = d.Transport.Last;
            Check.Equal("Quest 3", r.Device.GetString("model"), "model");
            var trail = r.Crashes.Single().GetArray("trail");
            Check.Equal(20, trail.Count, "last 20 names");
            Check.Equal("e5", trail[0].String, "oldest first");
            r.Ok(kidsSafe: true);

            d.Engine.RecordCrash("exception", false, "E", "m", "s3");
            Check.Equal(0, d.Engine.StateForTests.Trail.Count, "trail forgotten");
            d.Engine.Tick();
            Check.Equal(null, d.Transport.Last.Device.Get("model"), "kids-safe again: no model");
        }

        [Test]
        static void ExitFoundOnNextStart()
        {
            var d = Heard();
            d.AppVersion = "1.4.1";
            d.Engine.Quit();
            d.Launch(); // runs 1.4.1
            d.Transport.Last.Ok();
            d.Engine.Track("level_start");
            d.Wait(31 * Second);
            d.Engine.Tick(); // saves; then the app dies without pause or quit

            d.AppVersion = "1.4.2";
            d.Wait(Minute);
            d.Launch();
            var c = d.Transport.Last.Crashes.Single();
            Check.Equal("exit", c.GetString("kind"), "exit");
            Check.True(c.GetBool("fatal", false), "fatal");
            Check.Equal("AppExit", c.GetString("type"), "type");
            Check.Equal("1.4.1", c.GetString("version"), "the version that was running");
            Check.Equal("2026-12-11T10:00:31Z", c.GetString("at"), "last seen");
            Check.Equal("level_start", c.GetArray("trail").Single().String, "trail saved at the time");
        }

        [Test]
        static void NoExitAfterBackgroundQuitOrFatal()
        {
            var d = Heard();
            d.Engine.Background(); // then killed in the background
            d.Launch();
            Check.Equal(0, d.Transport.Last.Crashes.Count, "after background");
            d.Transport.Last.Ok();

            d.Engine.RecordCrash("error", true, "Error", "can't go on", "s");
            d.Launch();
            var crashes = d.Transport.Last.Crashes;
            Check.Equal(1, crashes.Count, "only the fatal error");
            Check.Equal("error", crashes[0].GetString("kind"), "kind error");
            d.Transport.Last.Ok();

            d.DetectExits = false; // WebGL
            d.Launch();
            d.Transport.Last.Ok();
            d.Launch();
            Check.Equal(0, d.Transport.Last.Crashes.Count, "not on WebGL");
        }

        [Test]
        static void BackgroundSendsWaitingCrash()
        {
            var d = Heard();
            d.Wait(Minute);
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Background();
            Check.Equal(2, d.Transport.Sent.Count, "sent although the last send was a minute ago");
            Check.Equal(1, d.Transport.Last.Crashes.Count, "the crash");
        }

        [Test]
        static void BrokenStorageNeverThrows()
        {
            var d = new Device();
            d.Storage.Broken = true;
            d.Launch();
            d.Engine.Track("a");
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Tick();
            d.Engine.Background();
            d.Engine.Quit();
            Check.True(d.Transport.Sent.Count >= 1, "still sends");
            Check.Equal(1, d.Log.Warnings.Count, "warned once");
        }

        [Test]
        static void UnreadableStorageStartsFresh()
        {
            var d = new Device();
            d.Storage.Files[Engine.StateFile] = "{not json";
            d.Storage.Files[Engine.SettingsFile] = "[1,";
            d.Launch();
            Check.Equal(1L, N(d.Transport.Last.Usage[0], "new"), "fresh");
        }

        [Test]
        static void StateSurvivesWriteAndRead()
        {
            var s = new SdkState { KidsSafe = false, FirstDay = "2026-12-01", NewGiven = true, LastDay = "2026-12-11" };
            var e = s.Entry(new DateTime(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc), "1.0");
            e.Sessions = 2;
            e.AddSeconds(90);
            e.AddEvent("a", 3);
            s.PushTrail("a");
            s.AddCrash(new CrashRecord { At = "2026-12-11T01:00:00Z", Version = "1.0", Kind = "exception", Type = "E", Message = "m\n\"q\"", Stack = "x\ny", Trail = new List<string> { "a" } });
            s.Mark = new ForegroundMark { Version = "1.0", At = "2026-12-11T01:00:00Z", Seen = "2026-12-11T01:00:30Z" };
            var sending = new UsageEntry { Day = "2026-12-11", Version = "1.0", Active = 1, Age = 10, Sessions = 1 };
            s.SendingUsage.Add(sending);

            var back = SdkState.FromJson(s.ToJson());
            Check.True(!back.KidsSafe, "kids-safe flag");
            Check.Equal("2026-12-01", back.FirstDay, "first day");
            Check.Equal(1, back.Usage.Count, "sending merged back into one entry");
            Check.Equal(3L, back.Usage[0].Sessions, "sessions summed");
            Check.Equal(1, back.Usage[0].Active, "flag kept");
            Check.Equal(10, back.Usage[0].Age, "age kept");
            Check.Equal(90L, back.Usage[0].Seconds, "seconds");
            Check.Equal(3L, back.Usage[0].Events["a"], "events");
            Check.Equal("m\n\"q\"", back.Crashes[0].Message, "crash message");
            Check.Equal("a", back.Crashes[0].Trail.Single(), "crash trail");
            Check.Equal("2026-12-11T01:00:30Z", back.Mark.Seen, "mark");
            Check.Equal("a", back.Trail.Single(), "trail");
        }
    }
}

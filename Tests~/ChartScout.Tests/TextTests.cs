using System;
using System.Globalization;
using ChartScoutSdk;
using UnityEngine;

namespace ChartScoutTests
{
    static class TextTests
    {
        static DateTime Utc(int y, int m, int d, int h = 0, int min = 0, int s = 0)
        {
            return new DateTime(y, m, d, h, min, s, DateTimeKind.Utc);
        }

        [Test]
        static void IsoWeeks()
        {
            Check.Equal("2026-W50", Days.Week(Utc(2026, 12, 11)), "Friday 2026-12-11");
            Check.Equal("2026-W50", Days.Week(Utc(2026, 12, 7)), "its Monday");
            Check.Equal("2026-W51", Days.Week(Utc(2026, 12, 14)), "next Monday");
            Check.Equal("2020-W53", Days.Week(Utc(2021, 1, 1)), "early January in last year's week");
            Check.Equal("2025-W01", Days.Week(Utc(2024, 12, 30)), "late December in next year's week");
            Check.Equal("2026-W01", Days.Week(Utc(2026, 1, 1)), "Thursday Jan 1");
            Check.Equal("2026-W53", Days.Week(Utc(2027, 1, 3)), "53-week year");
        }

        [Test]
        static void DaysMonthsAndTimes()
        {
            CultureInfo.CurrentCulture = new CultureInfo("th-TH"); // Buddhist calendar: must not leak in
            Check.Equal("2026-12-11", Days.Day(Utc(2026, 12, 11, 23, 59, 59)), "day");
            Check.Equal("2026-12", Days.Month(Utc(2026, 12, 11)), "month");
            Check.Equal("2026-12-11T14:03:22Z", Days.Timestamp(Utc(2026, 12, 11, 14, 3, 22)), "timestamp");
            DateTime t;
            Check.True(Days.TryParseTimestamp("2026-12-11T14:03:22Z", out t) && t == Utc(2026, 12, 11, 14, 3, 22), "parse timestamp");
            Check.Equal(10, Days.Between("2026-12-01", "2026-12-11"), "age");
            Check.Equal(0, Days.Between("2026-12-11", "2026-12-01"), "never below 0");
            Check.Equal(0, Days.Between(null, "2026-12-01"), "unknown");
            Check.Equal(366, Days.Between("2024-01-01", "2025-01-01"), "leap year");
        }

        [Test]
        static void OsVersions()
        {
            Check.Equal("14", Text.ParseOsVersion("Android OS 14 / API-34 (UP1A.231005.007/eng.build)"), "Android");
            Check.Equal("8.1.0", Text.ParseOsVersion("Android OS 8.1.0 / API-27 (OPM1.171019.026/4565142)"), "old Android");
            Check.Equal("17.2", Text.ParseOsVersion("iOS 17.2"), "iOS");
            Check.Equal("17.2.1", Text.ParseOsVersion("iPadOS 17.2.1"), "iPadOS");
            Check.Equal("11", Text.ParseOsVersion("Windows 11  (10.0.22631) 64bit"), "Windows 11");
            Check.Equal("11", Text.ParseOsVersion("Windows 10  (10.0.22000) 64bit"), "Windows 11 called 10");
            Check.Equal("10", Text.ParseOsVersion("Windows 10  (10.0.19045) 64bit"), "Windows 10");
            Check.Equal("14.2.1", Text.ParseOsVersion("Mac OS X 14.2.1"), "macOS");
            Check.Equal("10.15.7", Text.ParseOsVersion("Mac OS X 10_15_7"), "macOS from a browser");
            Check.Equal("6.5.0", Text.ParseOsVersion("Linux 6.5.0-14-generic Ubuntu 22.04 64bit"), "Linux");
            Check.Equal(null, Text.ParseOsVersion("Unknown OS"), "no number");
            Check.Equal(null, Text.ParseOsVersion(""), "empty");
            Check.True(Text.ParseOsVersion("X " + new string('1', 50)).Length == 32, "at most 32");
        }

        [Test]
        static void TruncateKeepsSurrogatePairs()
        {
            Check.Equal("ab", Text.Truncate("ab😀", 3), "pair not split");
            Check.Equal("ab😀", Text.Truncate("ab😀", 4), "fits");
            Check.Equal("abc", Text.Truncate("abcdef", 3), "plain");
            Check.Equal(null, Text.Truncate(null, 3), "null");
        }

        [Test]
        static void EventNamesAndAppIds()
        {
            foreach (var ok in new[] { "level_complete", "a", "A.b:c-d_9", new string('x', 40) })
                Check.True(Text.IsValidEventName(ok), "valid name " + ok);
            foreach (var bad in new[] { null, "", new string('x', 41), "level complete", "é", "a/b" })
                Check.True(!Text.IsValidEventName(bad), "invalid name " + bad);
            Check.True(Text.IsValidAppId("csa_k3v9q2m8x4w7r1t6p5z0"), "valid ChartScout ID");
            foreach (var bad in new[] { null, "", "csa_K3V9Q2M8X4W7R1T6P5Z0", "csa_k3v9q2m8x4w7r1t6p5z", "csb_k3v9q2m8x4w7r1t6p5z0", "csa_k3v9q2m8x4w7r1t6p5z0 " })
                Check.True(!Text.IsValidAppId(bad), "invalid ChartScout ID " + bad);
        }

        [Test]
        static void ExceptionLines()
        {
            string type, message;
            Text.SplitCondition("NullReferenceException: Object reference not set to an instance of an object", out type, out message);
            Check.Equal("NullReferenceException", type, "type");
            Check.Equal("Object reference not set to an instance of an object", message, "message");
            Text.SplitCondition("System.InvalidOperationException: bad: thing", out type, out message);
            Check.Equal("InvalidOperationException", type, "namespace dropped");
            Check.Equal("bad: thing", message, "rest is the message");
            Text.SplitCondition("Something went wrong: badly", out type, out message);
            Check.Equal("Exception", type, "not a type");
            Check.Equal("Something went wrong: badly", message, "whole line");
            Text.SplitCondition("MyException", out type, out message);
            Check.Equal("MyException", type, "type alone");
            Check.Equal("", message, "no message");
        }

        [Test]
        static void Stacks()
        {
            Check.Equal("a\nb", Text.CleanStack("a\r\n  b\n\n"), "clean");
            Check.Equal("", Text.CleanStack(null), "none");
            string captured = "UnityEngine.StackTraceUtility:ExtractStackTrace ()\nChartScout:CallerStack ()\n" +
                              "ChartScout:ReportError (string,bool)\nChartScoutManager:Start () (at Assets/M.cs:3)\nPlayer:Update ()";
            Check.Equal("ChartScoutManager:Start () (at Assets/M.cs:3)\nPlayer:Update ()", Text.WithoutSdkFrames(captured), "SDK frames dropped");
            Check.Equal("at App.Run()", Text.WithoutSdkFrames("   at ChartScout.ReportError(String message)\n   at App.Run()"), ".NET format");
        }

        [Test]
        static void BaseAddresses()
        {
            Check.Equal("https://chartscout.com", Text.CleanBaseAddress("https://chartscout.com/"), "slash removed");
            Check.Equal("http://localhost:8787", Text.CleanBaseAddress(" http://localhost:8787 "), "local");
            Check.Equal(null, Text.CleanBaseAddress("ftp://x.com"), "not http");
            Check.Equal(null, Text.CleanBaseAddress(""), "empty");
        }

        [Test]
        static void Platforms()
        {
            Check.Equal("quest", DeviceInfo.Platform(RuntimePlatform.Android, "Oculus Quest"), "Quest");
            Check.Equal("quest", DeviceInfo.Platform(RuntimePlatform.Android, "Meta Quest 3"), "Quest 3");
            Check.Equal("android", DeviceInfo.Platform(RuntimePlatform.Android, "samsung SM-G991B"), "phone");
            Check.Equal("ios", DeviceInfo.Platform(RuntimePlatform.IPhonePlayer, "iPhone15,2"), "iPhone");
            Check.Equal("windows", DeviceInfo.Platform(RuntimePlatform.WindowsEditor, "PC"), "Editor");
            Check.Equal("windows", DeviceInfo.Platform(RuntimePlatform.WSAPlayerX64, "PC"), "UWP");
            Check.Equal("mac", DeviceInfo.Platform(RuntimePlatform.OSXPlayer, "MacBookPro18,3"), "Mac");
            Check.Equal("linux", DeviceInfo.Platform(RuntimePlatform.LinuxPlayer, "PC"), "Linux");
            Check.Equal("webgl", DeviceInfo.Platform(RuntimePlatform.WebGLPlayer, "n/a"), "WebGL");
            Check.Equal("other", DeviceInfo.Platform(RuntimePlatform.tvOS, "AppleTV11,1"), "tvOS");
            Check.Equal("other", DeviceInfo.Platform(RuntimePlatform.Switch, "Switch"), "console");
            Check.Equal(null, DeviceInfo.Model("n/a"), "no model");
            Check.Equal(64, DeviceInfo.Model(new string('m', 70)).Length, "model at most 64");
            Check.True(!DeviceInfo.FocusLossIsBackground("quest") && DeviceInfo.FocusLossIsBackground("windows"), "focus rule");
        }
    }
}

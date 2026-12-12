using System;
using System.Collections.Generic;
using System.Linq;
using ChartScoutSdk;

namespace ChartScoutTests
{
    static class PromoTests
    {
        static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);

        const string Img = "https://chartscout.com/sdk/v1/promo/csa_k3v9q2m8x4w7r1t6p5z0/";

        /// <summary>The answer's promo fields, as in the protocol's example (two promos, two links).</summary>
        static string PromoFields(string rev = "3f9a1c2e")
        {
            return "\"promoRev\":\"" + rev + "\"," +
                   "\"promos\":[" +
                   "{\"id\":\"Animal First Grade Math Games\",\"url\":\"https://play.google.com/store/apps/details?id=com.eggrollgames.animalmathgrade1free\"," +
                   "\"weight\":1,\"width\":100,\"height\":173,\"images\":{\"1\":\"" + Img + "a.png?v=1\",\"2\":\"" + Img + "a@2x.png?v=2\",\"4\":\"" + Img + "a@4x.png?v=4\"}}," +
                   "{\"id\":\"Website\",\"url\":\"https://example.com/\",\"weight\":2.5,\"width\":50,\"height\":50,\"images\":{\"2\":\"" + Img + "w@2x.png?v=9\"}}" +
                   "]," +
                   "\"links\":{\"rateThisAppURL\":\"https://play.google.com/store/apps/details?id=com.eggrollgames.mathgamespaid\",\"moreURL\":\"https://play.google.com/store/apps/developer?id=Eggroll+Games\"}";
        }

        static Device Heard()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok();
            return d;
        }

        static ChartScoutPromo Promo(double weight, string id = "p", params int[] scales)
        {
            var images = new SortedDictionary<int, string>();
            foreach (int s in scales) images[s] = "https://x.test/" + id + "@" + s + "x.png";
            return new ChartScoutPromo(id, "https://store.test/" + id, weight, 10, 10, new System.Collections.ObjectModel.ReadOnlyDictionary<int, string>(images));
        }

        // ---- store ----

        [Test]
        static void StoreDefaultsByPlatform()
        {
            Check.Equal("appstore", DeviceInfo.DefaultStore("ios"), "iOS");
            Check.Equal("appstore", DeviceInfo.DefaultStore("mac"), "macOS");
            Check.Equal("googleplay", DeviceInfo.DefaultStore("android"), "Android");
            Check.Equal("meta", DeviceInfo.DefaultStore("quest"), "Meta Quest");
            foreach (var p in new[] { "windows", "linux", "webgl", "other", null })
                Check.Equal("other", DeviceInfo.DefaultStore(p), "elsewhere: " + p);
            Check.Equal(null, DeviceInfo.EditorBuildTarget(), "no build target outside Unity");
        }

        [Test]
        static void StoreOverride()
        {
            bool unknown;
            Check.Equal("amazon", DeviceInfo.Store("amazon", "android", out unknown), "Amazon Appstore build");
            Check.True(!unknown, "known");
            Check.Equal("samsung", DeviceInfo.Store(" Samsung ", "android", out unknown), "any case, trimmed");
            Check.True(!unknown, "known in any case");
            foreach (var store in DeviceInfo.Stores)
                Check.Equal(store, DeviceInfo.Store(store, "ios", out unknown), "every store: " + store);

            Check.Equal("googleplay", DeviceInfo.Store("itch", "android", out unknown), "unknown: the default");
            Check.True(unknown, "unknown is told (logged once at Init)");
            Check.Equal("appstore", DeviceInfo.Store(null, "ios", out unknown), "unset: the default");
            Check.True(!unknown, "unset isn't unknown");
            Check.Equal("meta", DeviceInfo.Store("  ", "quest", out unknown), "blank: the default");
            Check.True(!unknown, "blank isn't unknown");
        }

        [Test]
        static void StoreSentOnEveryRequest()
        {
            var d = new Device { Store = "amazon" };
            d.Launch();
            Check.Equal("amazon", d.Transport.Last.Body.GetString("store"), "at start");
            d.Transport.Last.Ok();
            d.Engine.RecordCrash("exception", false, "E", "m", "s");
            d.Engine.Tick();
            Check.Equal(2, d.Transport.Sent.Count, "crash sent");
            Check.Equal("amazon", d.Transport.Last.Body.GetString("store"), "with a crash");
        }

        // ---- the answer's promos and links ----

        [Test]
        static void PromosAreReadStoredAndReadyAtOnce()
        {
            var d = new Device();
            d.Launch();
            Check.Equal(0, d.Engine.Promos.Count, "none before the first answer");
            d.Transport.Last.Ok(extra: PromoFields());

            var promos = d.Engine.Promos;
            Check.Equal(2, promos.Count, "two promos");
            var p = promos[0];
            Check.Equal("Animal First Grade Math Games", p.Id, "id");
            Check.Equal("https://play.google.com/store/apps/details?id=com.eggrollgames.animalmathgrade1free", p.Url, "url");
            Check.Equal(1.0, p.Weight, "weight");
            Check.Equal(100, p.Width, "width");
            Check.Equal(173, p.Height, "height");
            Check.Equal(3, p.Images.Count, "three images");
            Check.Equal(Img + "a@2x.png?v=2", p.Images[2], "scale 2");
            Check.Equal(2.5, promos[1].Weight, "fractional weight");
            Check.Equal("Website", promos[1].Id, "in the answer's order");
            Check.Equal("https://play.google.com/store/apps/developer?id=Eggroll+Games", d.Engine.GetLink("moreURL"), "link");
            Check.Equal(null, d.Engine.GetLink("privacyPolicy"), "no such link");
            Check.Equal(null, d.Engine.GetLink(null), "no name");
            Check.True(d.Storage.Files[Engine.SettingsFile].Contains("\"promoRev\":\"3f9a1c2e\""), "stored with the settings");
            d.Engine.Quit();

            d.Launch(); // next start: ready before any answer
            Check.Equal(2, d.Engine.Promos.Count, "read at once from storage");
            Check.Equal(Img + "a@4x.png?v=4", d.Engine.Promos[0].Images[4], "images kept");
            Check.Equal("https://play.google.com/store/apps/details?id=com.eggrollgames.mathgamespaid", d.Engine.GetLink("rateThisAppURL"), "links kept");
            d.Transport.Last.Answer(0); // offline
            Check.Equal(2, d.Engine.Promos.Count, "still there offline");
            Check.Equal(1, d.PromosChanges, "told once, for the first promos");
        }

        [Test]
        static void PromosChangedOnlyWhenTheRevChanges()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(extra: PromoFields("a"));
            Check.Equal(1, d.PromosChanges, "first promos: told");

            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(extra: PromoFields("a"));
            Check.Equal(1, d.PromosChanges, "same rev: not told");

            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(); // an answer without promos
            Check.Equal(1, d.PromosChanges, "no promos in the answer: not told");
            Check.Equal(2, d.Engine.Promos.Count, "and the stored ones are kept");

            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(extra: "\"promoRev\":\"b\",\"promos\":[],\"links\":{}");
            Check.Equal(2, d.PromosChanges, "new rev: told");
            Check.Equal(0, d.Engine.Promos.Count, "replaced: none now");
            Check.Equal(null, d.Engine.GetLink("moreURL"), "links replaced too");
            Check.Equal(0, d.SettingsChanges, "settings didn't change");
            d.Engine.Quit();

            d.Launch();
            d.Transport.Last.Ok(extra: "\"promoRev\":\"b\",\"promos\":[],\"links\":{}");
            Check.Equal(2, d.PromosChanges, "the stored rev counts across starts");
        }

        [Test]
        static void MalformedPromoFieldsAreTolerated()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(extra: "\"promoRev\":{},\"promos\":\"nope\",\"links\":[1]");
            Check.Equal(0, d.Engine.Promos.Count, "nothing usable");
            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(extra:
                "\"promoRev\":7,\"promos\":[null,5,\"x\",{\"id\":7,\"url\":\"u\"},{\"id\":\"no url\"},{\"id\":\"\",\"url\":\"u\"}," +
                "{\"id\":\"" + new string('i', 101) + "\",\"url\":\"u\"}," +
                "{\"id\":\"ok\",\"url\":\"https://x.test/\",\"weight\":\"2\",\"width\":-5,\"height\":\"3\"," +
                "\"images\":{\"1\":5,\"0\":\"https://x.test/0.png\",\"two\":\"https://x.test/t.png\",\"2\":\"javascript:alert(1)\",\"4\":\"https://x.test/4.png\"}}]," +
                "\"links\":{\"a\":\"https://a.test/\",\"b\":3,\"c\":null}");
            var promos = d.Engine.Promos;
            Check.Equal(1, promos.Count, "only the promo with an id and a url");
            var p = promos.Single();
            Check.Equal(1.0, p.Weight, "a weight that isn't a number counts as 1");
            Check.Equal(0, p.Width, "a negative width is 0");
            Check.Equal(0, p.Height, "a height that isn't a number is 0");
            Check.Equal("https://x.test/4.png", p.Images.Single().Value, "only good images");
            Check.Equal("https://a.test/", d.Engine.GetLink("a"), "good link");
            Check.Equal(null, d.Engine.GetLink("b"), "link that isn't text left out");
            Check.True(d.Storage.Files[Engine.SettingsFile].Contains("\"promoRev\":\"7\""), "a numeric rev is kept as text");

            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Answer(200, "{\"ok\":true,\"promos\":[{\"id\":\"only\",\"url\":\"u\"}]}"); // no settings, no rev
            Check.Equal("only", d.Engine.Promos.Single().Id, "promos taken without settings in the answer");
            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Answer(200, "not json");
            Check.Equal("only", d.Engine.Promos.Single().Id, "a broken answer changes nothing");

            d.Storage.Files[Engine.SettingsFile] = "{\"settingsRev\":1,\"settings\":{},\"promoRev\":\"z\",\"promos\":{\"bad\":1}}";
            d.Engine.Quit();
            d.Launch();
            Check.Equal(0, d.Engine.Promos.Count, "a damaged stored file gives no promos");
            Check.Equal(0, d.Log.Warnings.Count, "and no warnings");
        }

        [Test]
        static void SettingsAndPromosShareTheStoredFile()
        {
            var d = new Device();
            d.Launch();
            d.Transport.Last.Ok(settings: "{\"max_hints\":3,\"layout\":{\"cols\":[1,2]}}", rev: 1, extra: PromoFields("a"));
            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Ok(settings: "{\"max_hints\":5,\"layout\":{\"cols\":[1,2]}}", rev: 2); // settings change, no promos
            Check.Equal(2, d.SettingsChanges, "settings told twice");
            d.Engine.Track("x");
            d.Engine.Send(false);
            d.Transport.Last.Answer(200, "{\"ok\":true,\"promoRev\":\"b\",\"promos\":[],\"links\":{\"moreURL\":\"https://m.test/\"}}"); // promos, no settings
            d.Engine.Quit();

            d.SettingsChanges = 0;
            d.PromosChanges = 0;
            d.Launch();
            JsonValue v;
            Check.True(d.Engine.TryGetSetting("max_hints", out v) && v.Number == 5, "settings kept when promos changed");
            Check.True(d.Engine.TryGetSetting("layout", out v) && v.Raw == "{\"cols\":[1,2]}", "JSON setting kept as it was");
            Check.Equal("https://m.test/", d.Engine.GetLink("moreURL"), "promos kept when settings changed");
            d.Transport.Last.Ok(settings: "{\"max_hints\":5,\"layout\":{\"cols\":[1,2]}}", rev: 2, extra: "\"promoRev\":\"b\",\"promos\":[],\"links\":{\"moreURL\":\"https://m.test/\"}");
            Check.Equal(0, d.SettingsChanges + d.PromosChanges, "nothing new after the restart");
        }

        [Test]
        static void PromosChangedHandlerFailureIsContained()
        {
            var d = new Device();
            var cfg = new EngineConfig { AppId = Device.AppId, Url = "https://chartscout.test/sdk/v1/send", AppVersion = "1", Platform = "ios", Store = "appstore" };
            var transport = new FakeTransport();
            var engine = new Engine(cfg, d.Storage, transport, () => d.Now, d.Log, null, () => { throw new InvalidOperationException("app bug"); });
            engine.Start();
            engine.Send(true);
            transport.Last.Ok(extra: PromoFields());
            Check.Equal(2, engine.Promos.Count, "promos taken although the app's handler threw");
        }

        // ---- picking ----

        [Test]
        static void PickPromoByWeight()
        {
            var a = Promo(1, "a");
            var b = Promo(3, "b");
            var zero = Promo(0, "zero");
            var negative = Promo(-2, "negative");
            var list = new List<ChartScoutPromo> { zero, a, negative, b };
            Check.Equal("a", PromoSet.Pick(list, 0.0).Id, "start of a's share");
            Check.Equal("a", PromoSet.Pick(list, 0.2499).Id, "end of a's quarter");
            Check.Equal("b", PromoSet.Pick(list, 0.25).Id, "b's three quarters start");
            Check.Equal("b", PromoSet.Pick(list, 0.9999).Id, "end of b's share");
            Check.Equal("a", PromoSet.Pick(list, double.NaN).Id, "a bad roll counts as 0");

            var random = new Random(12345);
            var counts = new Dictionary<string, int> { { "a", 0 }, { "b", 0 } };
            for (int i = 0; i < 20000; i++) counts[PromoSet.Pick(list, random.NextDouble()).Id]++;
            Check.Equal(20000, counts["a"] + counts["b"], "weight 0 or less never picked");
            double share = counts["b"] / 20000.0;
            Check.True(share > 0.73 && share < 0.77, "b about 75%, was " + share);

            Check.Equal(null, PromoSet.Pick(new List<ChartScoutPromo>(), 0.5), "none: null");
            Check.Equal(null, PromoSet.Pick(new List<ChartScoutPromo> { zero, negative }, 0.5), "none with weight: null");
            Check.Equal(null, PromoSet.Pick(null, 0.5), "no list: null");
        }

        [Test]
        static void PromoImageUrlScaleChoice()
        {
            var all = Promo(1, "all", 1, 2, 4);
            Check.Equal("https://x.test/all@1x.png", PromoSet.ImageUrl(all, 1), "exact 1");
            Check.Equal("https://x.test/all@2x.png", PromoSet.ImageUrl(all, 2), "exact 2");
            Check.Equal("https://x.test/all@4x.png", PromoSet.ImageUrl(all, 3), "3: the smallest larger");
            Check.Equal("https://x.test/all@4x.png", PromoSet.ImageUrl(all, 8), "8: the largest smaller");
            Check.Equal("https://x.test/all@1x.png", PromoSet.ImageUrl(all, 0), "0 counts as 1");

            var high = Promo(1, "high", 2, 4);
            Check.Equal("https://x.test/high@2x.png", PromoSet.ImageUrl(high, 1), "no 1: the smallest larger");
            var gap = Promo(1, "gap", 1, 4);
            Check.Equal("https://x.test/gap@4x.png", PromoSet.ImageUrl(gap, 2), "no 2: larger before smaller");
            var low = Promo(1, "low", 1);
            Check.Equal("https://x.test/low@1x.png", PromoSet.ImageUrl(low, 4), "only 1: the largest smaller");
            Check.Equal(null, PromoSet.ImageUrl(Promo(1, "none"), 2), "no images: null");
            Check.Equal(null, PromoSet.ImageUrl(null, 2), "no promo: null");
        }

        [Test]
        static void ImageScaleForScreenAndFileNames()
        {
            Check.Equal(1, PromoImages.ScaleForScreen(480, 800), "small phone");
            Check.Equal(2, PromoImages.ScaleForScreen(750, 1334), "iPhone SE");
            Check.Equal(2, PromoImages.ScaleForScreen(2400, 1080), "typical phone, landscape");
            Check.Equal(2, PromoImages.ScaleForScreen(1920, 1080), "HD screen");
            Check.Equal(4, PromoImages.ScaleForScreen(2048, 2732), "large tablet");
            Check.Equal(4, PromoImages.ScaleForScreen(3840, 2160), "4K screen");

            string a = PromoImages.FileName(Img + "a.png?v=1");
            Check.Equal(32, a.Length, "32 hex digits");
            Check.True(a.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')), "hex");
            Check.Equal(a, PromoImages.FileName(Img + "a.png?v=1"), "same address, same file");
            Check.True(a != PromoImages.FileName(Img + "a.png?v=2"), "a new v is a new file");
        }

        // ---- counting ----

        [Test]
        static void PromoShownAndTappedAreCounted()
        {
            var d = Heard();
            d.Engine.CountPromo("Animal First Grade Math Games", false);
            d.Engine.CountPromo("Animal First Grade Math Games", false);
            d.Engine.CountPromo("Animal First Grade Math Games", true);
            d.Engine.CountPromo("Website", true);
            string longest = new string('i', 100);
            d.Engine.CountPromo(longest, false);
            foreach (var bad in new[] { null, "", "   ", new string('i', 101), "a\nb" })
            {
                d.Engine.CountPromo(bad, false);
                d.Engine.CountPromo(bad, true);
            }
            var e = d.Engine.StateForTests.Usage.Single();
            Check.Equal(3, e.Promos.Count, "three ids");
            Check.Equal(2L, e.Promos["Animal First Grade Math Games"].Shown, "shown twice");
            Check.Equal(1L, e.Promos["Animal First Grade Math Games"].Taps, "tapped once");
            Check.Equal(0L, e.Promos["Website"].Shown, "tapped without being counted shown");
            Check.Equal(1L, e.Promos[longest].Shown, "100 characters is fine");
            Check.Equal(1, d.Log.Warnings.Count, "bad ids warned once");
            Check.Equal(0, e.Events.Count, "not counted as events");
            Check.Equal(0, d.Engine.StateForTests.Trail.Count, "not in the trail");

            var json = JsonReader.Parse(e.ToJson()).Get("promos");
            var counts = json.Get("Animal First Grade Math Games");
            Check.Equal(2L, counts.GetLong("shown", -1), "written shown");
            Check.Equal(1L, counts.GetLong("taps", -1), "written taps");
            Check.Equal(0L, json.Get("Website").GetLong("shown", -1), "both counts always written");
            d.Engine.Tick();
            Check.Equal(2L, d.Stored.Usage.Single().Promos["Animal First Grade Math Games"].Shown, "saved and read back");
        }

        [Test]
        static void AtMost20PromoIdsPerEntry()
        {
            var d = Heard();
            for (int i = 0; i < 25; i++) d.Engine.CountPromo("p" + i, false);
            d.Engine.CountPromo("p0", true);
            d.Engine.CountPromo("p24", true);
            var e = d.Engine.StateForTests.Usage.Single();
            Check.Equal(20, e.Promos.Count, "20 ids");
            Check.True(!e.Promos.ContainsKey("p20") && !e.Promos.ContainsKey("p24"), "extra ids dropped");
            Check.Equal(1L, e.Promos["p0"].Taps, "known ids still count");
            Check.Equal(1, d.Log.Infos.Count(m => m.Contains("not counted")), "told once");
            Check.Equal(0, d.Log.Warnings.Count, "not a warning");

            var merged = new UsageEntry { Day = "2026-12-11", Version = "1" };
            for (int i = 0; i < 15; i++) merged.AddPromo("a" + i, 1, 0);
            var other = new UsageEntry { Day = "2026-12-11", Version = "1" };
            for (int i = 0; i < 15; i++) other.AddPromo("b" + i, 1, 0);
            other.AddPromo("a0", 2, 1);
            merged.MergeFrom(other);
            Check.Equal(20, merged.Promos.Count, "20 after merging");
            Check.Equal(3L, merged.Promos["a0"].Shown, "merged counts add up");

            var tooMany = new System.Text.StringBuilder("{\"day\":\"2026-12-11\",\"version\":\"1\",\"promos\":{");
            for (int i = 0; i < 25; i++) tooMany.Append(i == 0 ? "" : ",").Append("\"s" + i + "\":{\"shown\":1,\"taps\":0}");
            tooMany.Append(",\"zero\":{\"shown\":0,\"taps\":0},\"bad\":3}}");
            Check.Equal(20, UsageEntry.Read(JsonReader.Parse(tooMany.ToString())).Promos.Count, "20 when read from storage");
        }

        [Test]
        static void EntryWithOnlyPromoCountsIsSent()
        {
            var d = Heard();
            d.Engine.Background(); // nothing waiting: nothing sent
            Check.Equal(1, d.Transport.Sent.Count, "nothing new");
            d.Wait(10 * Minute);
            d.Engine.Foreground(); // under 30 minutes: no new session
            d.Engine.CountPromo("Website", false);
            d.Engine.Background();
            Check.Equal(2, d.Transport.Sent.Count, "sent");
            var u = d.Transport.Last.Usage.Single();
            Check.Equal(0L, u.GetLong("sessions", -1), "no sessions");
            Check.Equal(0L, u.GetLong("seconds", -1), "no seconds");
            Check.Equal(0L, u.GetLong("active", -1), "no flags");
            Check.Equal(null, u.Get("events"), "no events");
            Check.Equal(1L, u.Get("promos").Get("Website").GetLong("shown", -1), "only the promo count");
            d.Transport.Last.Ok();
            Check.Equal(0, d.Engine.StateForTests.Usage.Count, "gone after 200");

            var s = new SdkState();
            s.Entry(new DateTime(2026, 12, 11, 1, 0, 0, DateTimeKind.Utc), "1.0").AddPromo("Website", 0, 1);
            var back = SdkState.FromJson(s.ToJson());
            Check.Equal(1L, back.Usage.Single().Promos["Website"].Taps, "a promo-only entry is kept in storage");
        }

        [Test]
        static void PromoCountsKeptWhenSendingFails()
        {
            var d = Heard();
            d.Engine.CountPromo("Website", false);
            d.Engine.Send(false);
            d.Engine.CountPromo("Website", false); // while on its way
            d.Engine.CountPromo("Website", true);
            d.Transport.Last.Answer(503);
            var e = d.Engine.StateForTests.Usage.Single();
            Check.Equal(2L, e.Promos["Website"].Shown, "sent and new counts merged");
            Check.Equal(1L, e.Promos["Website"].Taps, "taps kept");
        }

        // ---- the public calls ----

        [Test]
        static void PublicPromoCallsNeverThrowBeforeInit()
        {
            Check.Equal(0, ChartScout.GetPromos().Count, "no promos");
            Check.Equal(null, ChartScout.PickPromo(), "nothing to pick");
            Check.Equal(null, ChartScout.PromoImageUrl(null, 2), "no promo, no address");
            Check.Equal("https://x.test/p@2x.png", ChartScout.PromoImageUrl(Promo(1, "p", 1, 2), 2), "works without Init");
            Check.Equal(null, ChartScout.GetLink("moreURL"), "no links");
            ChartScout.PromoShown("x");
            ChartScout.PromoTapped(null);
            bool called = false;
            UnityEngine.Texture2D got = new UnityEngine.Texture2D(1, 1);
            ChartScout.LoadPromoImage(Promo(1, "p", 1), t => { called = true; got = t; });
            Check.True(called && got == null, "LoadPromoImage gives null before Init");
            ChartScout.LoadPromoImage(null, null);
        }
    }
}

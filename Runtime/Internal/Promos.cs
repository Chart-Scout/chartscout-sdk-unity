using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace ChartScoutSdk
{
    /// <summary>
    /// The app's cross-promotion from the last answer that had it: promoRev, promos and links. Never changed once
    /// made, so it can be read from any thread while a new one replaces it.
    /// </summary>
    internal sealed class PromoSet
    {
        public const int MaxImageScale = 16;

        static readonly ChartScoutPromo[] NoPromos = new ChartScoutPromo[0];

        /// <summary>Nothing heard yet.</summary>
        public static readonly PromoSet None = new PromoSet(null, NoPromos, new Dictionary<string, string>(StringComparer.Ordinal), false);

        /// <summary>Changes whenever the promos or links change in ChartScout; null when the answer had none.</summary>
        public readonly string Rev;
        public readonly IReadOnlyList<ChartScoutPromo> Promos;
        public readonly IReadOnlyDictionary<string, string> Links;
        /// <summary>False for None: there is nothing to store.</summary>
        public readonly bool Received;

        PromoSet(string rev, IList<ChartScoutPromo> promos, IDictionary<string, string> links, bool received)
        {
            Rev = rev;
            Promos = new ReadOnlyCollection<ChartScoutPromo>(promos);
            Links = new ReadOnlyDictionary<string, string>(links);
            Received = received;
        }

        /// <summary>
        /// The promoRev, promos and links of an answer (or of the stored file). Null when it has none of them.
        /// Anything malformed is left out: a promo needs an id and a url; a missing weight counts as 1.
        /// </summary>
        public static PromoSet Read(JsonValue root)
        {
            if (root == null || root.Type != JsonType.Object) return null;
            var revValue = root.Get("promoRev");
            var promosValue = root.Get("promos");
            var linksValue = root.Get("links");
            if (revValue == null && promosValue == null && linksValue == null) return null;

            string rev = null;
            if (revValue != null && revValue.Type == JsonType.String) rev = revValue.String;
            else if (revValue != null && revValue.Type == JsonType.Number) rev = revValue.Raw;

            var promos = new List<ChartScoutPromo>();
            if (promosValue != null && promosValue.Type == JsonType.Array)
                foreach (var item in promosValue.Items)
                {
                    var promo = ReadPromo(item);
                    if (promo != null) promos.Add(promo);
                }

            var links = new Dictionary<string, string>(StringComparer.Ordinal);
            if (linksValue != null && linksValue.Type == JsonType.Object)
                foreach (var pair in linksValue.Members)
                    if (pair.Value.Type == JsonType.String) links[pair.Key] = pair.Value.String;

            return new PromoSet(rev, promos, links, true);
        }

        static ChartScoutPromo ReadPromo(JsonValue v)
        {
            if (v == null || v.Type != JsonType.Object) return null;
            string id = v.GetString("id");
            string url = v.GetString("url");
            if (!Text.IsValidPromoId(id) || string.IsNullOrEmpty(url)) return null;
            var weightValue = v.Get("weight");
            double weight = weightValue != null && weightValue.Type == JsonType.Number ? weightValue.Number : 1;
            var images = new SortedDictionary<int, string>();
            var imagesValue = v.Get("images");
            if (imagesValue != null && imagesValue.Type == JsonType.Object)
                foreach (var pair in imagesValue.Members)
                {
                    int scale;
                    if (pair.Value.Type == JsonType.String && IsHttp(pair.Value.String)
                        && int.TryParse(pair.Key, NumberStyles.None, CultureInfo.InvariantCulture, out scale)
                        && scale >= 1 && scale <= MaxImageScale)
                        images[scale] = pair.Value.String;
                }
            return new ChartScoutPromo(id, url, weight, Size(v, "width"), Size(v, "height"),
                new ReadOnlyDictionary<int, string>(images));
        }

        static int Size(JsonValue v, string key)
        {
            long n = v.GetLong(key, 0);
            return n <= 0 ? 0 : n >= 100000 ? 100000 : (int)n;
        }

        static bool IsHttp(string address)
        {
            return address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                   || address.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Adds promoRev, promos and links to an object being written (nothing for None).</summary>
        public void WriteProps(JsonWriter w)
        {
            if (!Received) return;
            w.Prop("promoRev", Rev);
            w.Name("promos").BeginArray();
            foreach (var p in Promos)
            {
                w.BeginObject().Prop("id", p.Id).Prop("url", p.Url);
                w.Name("weight").Value(p.Weight);
                w.Prop("width", p.Width).Prop("height", p.Height);
                w.Name("images").BeginObject();
                foreach (var image in p.Images) w.Prop(image.Key.ToString(CultureInfo.InvariantCulture), image.Value);
                w.EndObject().EndObject();
            }
            w.EndArray();
            w.Name("links").BeginObject();
            foreach (var link in Links) w.Prop(link.Key, link.Value);
            w.EndObject();
        }

        /// <summary>The whole set as JSON, to tell whether a new one differs from the stored one.</summary>
        public string ToJson()
        {
            var w = new JsonWriter();
            w.BeginObject();
            WriteProps(w);
            return w.EndObject().ToString();
        }

        /// <summary>
        /// One promo picked by weight; promos with a weight of 0 or less are never picked. roll is a random number
        /// from 0 up to (not including) 1. Null when no promo can be picked.
        /// </summary>
        public static ChartScoutPromo Pick(IReadOnlyList<ChartScoutPromo> promos, double roll)
        {
            if (promos == null) return null;
            double total = 0;
            ChartScoutPromo last = null;
            foreach (var p in promos)
            {
                if (p == null || !(p.Weight > 0)) continue;
                total += p.Weight;
                last = p;
            }
            if (last == null) return null;
            if (!(roll >= 0) || roll >= 1) roll = 0;
            double target = roll * total;
            double sum = 0;
            foreach (var p in promos)
            {
                if (p == null || !(p.Weight > 0)) continue;
                sum += p.Weight;
                if (target < sum) return p;
            }
            return last; // rounding at the very end
        }

        /// <summary>
        /// The image address for a scale: that scale if there is one, else the smallest larger one, else the largest
        /// smaller one. Scales below 1 count as 1. Null when the promo has no images.
        /// </summary>
        public static string ImageUrl(ChartScoutPromo promo, int scale)
        {
            if (promo == null || promo.Images == null || promo.Images.Count == 0) return null;
            if (scale < 1) scale = 1;
            string exact;
            if (promo.Images.TryGetValue(scale, out exact)) return exact;
            int larger = int.MaxValue, smaller = 0;
            foreach (var key in promo.Images.Keys)
            {
                if (key > scale && key < larger) larger = key;
                if (key < scale && key > smaller) smaller = key;
            }
            return larger != int.MaxValue ? promo.Images[larger] : promo.Images[smaller];
        }
    }
}

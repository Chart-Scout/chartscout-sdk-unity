using System.Globalization;
using System.Text;
using ChartScoutSdk;

namespace ChartScoutTests
{
    static class JsonTests
    {
        [Test]
        static void WriterEscapesText()
        {
            string json = new JsonWriter().BeginObject().Prop("a", "q\"b\\n\n\r\t\u0001é😀").EndObject().ToString();
            Check.Equal("{\"a\":\"q\\\"b\\\\n\\n\\r\\t\\u0001é😀\"}", json, "escaped");
            string lone = new JsonWriter().Value("x\uD800y").ToString();
            Check.Equal("\"x\uFFFDy\"", lone, "lone surrogate replaced");
        }

        [Test]
        static void WriterPlacesCommas()
        {
            var w = new JsonWriter();
            w.BeginObject()
                .Name("a").BeginArray().Value(1).Value(2).BeginObject().Prop("b", true).EndObject().EndArray()
                .Name("c").Null()
                .Name("d").BeginObject().EndObject()
                .Name("e").BeginArray().EndArray()
                .EndObject();
            Check.Equal("{\"a\":[1,2,{\"b\":true}],\"c\":null,\"d\":{},\"e\":[]}", w.ToString(), "nested");
        }

        [Test]
        static void NumbersIgnoreTheDeviceLanguage()
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Check.Equal("[1.5,3,-0.25,0,123456789012]",
                new JsonWriter().BeginArray().Value(1.5).Value(3.0).Value(-0.25).Value(double.NaN).Value(123456789012L).EndArray().ToString(),
                "written");
            Check.Equal(1.5, JsonReader.Parse("1.5").Number, "read");
            Check.Equal(-2.5e-3, JsonReader.Parse("-2.5E-3").Number, "exponent");
        }

        [Test]
        static void ReaderReadsEverything()
        {
            var v = JsonReader.Parse(" { \"s\" : \"a\\\"\\\\\\/\\b\\f\\n\\r\\t\\u00e9\\ud83d\\ude00\", \"n\": -12.5, \"t\": true, \"f\": false, \"z\": null, \"arr\": [1, [2], {}], \"o\": {\"k\": \"v\"} } ");
            Check.Equal(JsonType.Object, v.Type, "object");
            Check.Equal("a\"\\/\b\f\n\r\té😀", v.GetString("s"), "string escapes");
            Check.Equal(-12.5, v.Get("n").Number, "number");
            Check.True(v.GetBool("t", false), "true");
            Check.True(!v.GetBool("f", true), "false");
            Check.Equal(JsonType.Null, v.Get("z").Type, "null");
            Check.Equal(3, v.GetArray("arr").Count, "array");
            Check.Equal("v", v.Get("o").GetString("k"), "nested object");
            Check.Equal(null, v.Get("missing"), "missing key");
        }

        [Test]
        static void ReaderKeepsRawText()
        {
            var v = JsonReader.Parse("{\"x\": {\"b\" : 1.50 }, \"y\":[1, 2], \"s\":\"hi\"}");
            Check.Equal("{\"b\" : 1.50 }", v.Get("x").Raw, "object raw");
            Check.Equal("[1, 2]", v.Get("y").Raw, "array raw");
            Check.Equal("\"hi\"", v.Get("s").Raw, "string raw");
        }

        [Test]
        static void ReaderRefusesBadJson()
        {
            var deep = new StringBuilder();
            for (int i = 0; i < 100; i++) deep.Append('[');
            for (int i = 0; i < 100; i++) deep.Append(']');
            string[] bad =
            {
                "", "{", "}", "[1,]", "{\"a\":}", "{\"a\" 1}", "{a:1}", "tru", "nul", "01x", "1.", "-", "1e",
                "\"abc", "\"\\x\"", "\"\\u12\"", "{} x", "[1 2]", "'a'", "\"a\nb\"", deep.ToString(),
            };
            foreach (var text in bad)
            {
                JsonValue v;
                Check.True(!JsonReader.TryParse(text, out v), "should refuse: " + text);
            }
        }

        [Test]
        static void DeepEqualsIgnoresKeyOrder()
        {
            var a = JsonReader.Parse("{\"a\":1,\"b\":[true,{\"c\":\"x\"}]}");
            var b = JsonReader.Parse("{\"b\":[true,{\"c\":\"x\"}],\"a\":1.0}");
            var c = JsonReader.Parse("{\"b\":[true,{\"c\":\"y\"}],\"a\":1}");
            Check.True(JsonValue.DeepEquals(a, b), "same");
            Check.True(!JsonValue.DeepEquals(a, c), "different");
        }

        [Test]
        static void WrittenValuesReadBack()
        {
            var original = JsonReader.Parse("{\"a\":[1,2.5,\"x\\ny\",null,false],\"b\":{\"c\":-3}}");
            var again = JsonReader.Parse(JsonWriter.Serialize(original));
            Check.True(JsonValue.DeepEquals(original, again), "round trip");
        }
    }
}

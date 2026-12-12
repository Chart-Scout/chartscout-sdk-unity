using System;

namespace ChartScoutSdk
{
    /// <summary>Limits and small text helpers from the protocol.</summary>
    internal static class Text
    {
        public const int MaxAppVersion = 32;
        public const int MaxOs = 32;
        public const int MaxModel = 64;
        public const int MaxType = 120;
        public const int MaxMessage = 500;
        public const int MaxStack = 8000;
        public const int MaxEventName = 40;
        public const int MaxPromoId = 100;

        /// <summary>Cuts text to at most max characters without splitting a surrogate pair.</summary>
        public static string Truncate(string s, int max)
        {
            if (s == null || s.Length <= max) return s;
            int cut = max;
            if (cut > 0 && char.IsHighSurrogate(s[cut - 1])) cut--;
            return s.Substring(0, cut);
        }

        /// <summary>1 to 40 of A-Za-z0-9_.:-</summary>
        public static bool IsValidEventName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > MaxEventName) return false;
            foreach (char c in name)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                          || c == '_' || c == '.' || c == ':' || c == '-';
                if (!ok) return false;
            }
            return true;
        }

        /// <summary>A promo's id as the answer gives it: 1 to 100 characters, not all spaces, no control characters.</summary>
        public static bool IsValidPromoId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > MaxPromoId) return false;
            foreach (char c in id)
                if (c < ' ' || c == '\u007f') return false;
            return true;
        }

        /// <summary>csa_ followed by 20 lowercase letters and digits.</summary>
        public static bool IsValidAppId(string id)
        {
            if (id == null || id.Length != 24 || !id.StartsWith("csa_", StringComparison.Ordinal)) return false;
            for (int i = 4; i < id.Length; i++)
            {
                char c = id[i];
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))) return false;
            }
            return true;
        }

        /// <summary>
        /// The OS version from Unity's SystemInfo.operatingSystem: "Android OS 14 / API-34 (...)" gives "14",
        /// "iOS 17.2" gives "17.2", "Windows 11  (10.0.22631) 64bit" gives "11", "Mac OS X 10_15_7" gives "10.15.7".
        /// </summary>
        public static string ParseOsVersion(string os)
        {
            if (string.IsNullOrEmpty(os)) return null;

            // Some Unity versions call Windows 11 "Windows 10"; the build number tells them apart.
            if (os.StartsWith("Windows", StringComparison.OrdinalIgnoreCase))
            {
                int p = os.IndexOf("10.0.", StringComparison.Ordinal);
                if (p >= 0)
                {
                    int build = 0, i = p + 5, n = 0;
                    while (i < os.Length && os[i] >= '0' && os[i] <= '9' && n < 9) { build = build * 10 + (os[i] - '0'); i++; n++; }
                    if (build >= 22000) return "11";
                }
            }

            // The first number, with its dots ("_" between digits counts as a dot, as browsers write it).
            int start = -1;
            for (int i = 0; i < os.Length; i++)
                if (os[i] >= '0' && os[i] <= '9') { start = i; break; }
            if (start < 0) return null;
            int end = start;
            while (end < os.Length)
            {
                char c = os[end];
                if (c >= '0' && c <= '9') { end++; continue; }
                if ((c == '.' || c == '_') && end + 1 < os.Length && os[end + 1] >= '0' && os[end + 1] <= '9') { end++; continue; }
                break;
            }
            return Truncate(os.Substring(start, end - start).Replace('_', '.'), MaxOs);
        }

        /// <summary>
        /// Splits Unity's exception log line ("NullReferenceException: Object reference not set...") into the
        /// type and the message. The type is given without its namespace.
        /// </summary>
        public static void SplitCondition(string condition, out string type, out string message)
        {
            condition = condition ?? "";
            int p = condition.IndexOf(": ", StringComparison.Ordinal);
            string head = p > 0 ? condition.Substring(0, p) : condition.Trim();
            if (LooksLikeTypeName(head))
            {
                type = ShortTypeName(head);
                message = p > 0 ? condition.Substring(p + 2) : "";
            }
            else
            {
                type = "Exception";
                message = condition;
            }
        }

        static bool LooksLikeTypeName(string s)
        {
            if (s.Length == 0 || s.Length > 200) return false;
            if (!(char.IsLetter(s[0]) || s[0] == '_')) return false;
            foreach (char c in s)
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '.' || c == '+' || c == '`')) return false;
            return true;
        }

        static string ShortTypeName(string s)
        {
            int dot = s.LastIndexOf('.');
            return dot >= 0 && dot < s.Length - 1 ? s.Substring(dot + 1) : s;
        }

        /// <summary>The address without a trailing "/", or null when it isn't http(s).</summary>
        public static string CleanBaseAddress(string address)
        {
            if (string.IsNullOrEmpty(address)) return null;
            address = address.Trim().TrimEnd('/');
            bool ok = address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                      || address.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            return ok && address.Length > 8 ? address : null;
        }

        /// <summary>A stack captured inside the SDK, without the SDK's own frames at the top.</summary>
        public static string WithoutSdkFrames(string stack)
        {
            var lines = CleanStack(stack).Split('\n');
            int first = 0;
            while (first < lines.Length && IsSdkFrame(lines[first])) first++;
            return string.Join("\n", lines, first, lines.Length - first);
        }

        static bool IsSdkFrame(string line)
        {
            if (line.StartsWith("at ", StringComparison.Ordinal)) line = line.Substring(3);
            return line.StartsWith("ChartScout:", StringComparison.Ordinal)
                   || line.StartsWith("ChartScout.", StringComparison.Ordinal)
                   || line.StartsWith("ChartScoutSdk.", StringComparison.Ordinal)
                   || line.StartsWith("UnityEngine.StackTraceUtility", StringComparison.Ordinal);
        }

        /// <summary>Frames separated by "\n", no blank lines at the ends, each frame trimmed.</summary>
        public static string CleanStack(string stack)
        {
            if (string.IsNullOrEmpty(stack)) return "";
            var lines = stack.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new System.Text.StringBuilder(stack.Length);
            foreach (var line in lines)
            {
                var t = line.Trim();
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(t);
            }
            return sb.ToString();
        }
    }
}

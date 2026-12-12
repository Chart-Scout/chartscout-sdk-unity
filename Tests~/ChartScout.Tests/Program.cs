using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace ChartScoutTests
{
    [AttributeUsage(AttributeTargets.Method)]
    sealed class TestAttribute : Attribute { }

    static class Program
    {
        static int Main()
        {
            var tests = typeof(Program).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.MetadataToken)
                .ToList();
            int passed = 0, failed = 0;
            foreach (var test in tests)
            {
                string name = test.DeclaringType.Name + "." + test.Name;
                var culture = CultureInfo.CurrentCulture;
                try
                {
                    test.Invoke(null, null);
                    passed++;
                    Console.WriteLine("  ok    " + name);
                }
                catch (TargetInvocationException e)
                {
                    failed++;
                    Console.WriteLine("  FAIL  " + name + ": " + e.InnerException.Message);
                }
                finally
                {
                    CultureInfo.CurrentCulture = culture;
                }
            }
            Console.WriteLine();
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }
    }

    static class Check
    {
        public static void True(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new Exception(what + ": expected " + Show(expected) + ", got " + Show(actual));
        }

        static string Show(object o)
        {
            return o == null ? "null" : "\"" + o + "\"";
        }
    }
}

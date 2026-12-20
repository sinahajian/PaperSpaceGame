using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

/// <summary>
/// A tiny stand-in for Unity's Test Runner: finds NUnit [Test] and [TestCase] methods by reflection,
/// runs each on a fresh fixture instance (with [SetUp] / [TearDown]) and prints a summary.
/// Arguments: part of a test name to filter by, and --verbose to list passing tests too.
/// </summary>
internal static class Runner
{
    private static int Main(string[] args)
    {
        bool verbose = args.Contains("--verbose");
        var filters = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
        int passed = 0, failed = 0, skipped = 0;
        Console.WriteLine("native library loaded: " + PaperToWorld.Processing.NativePaperProcessor.IsAvailable);
        foreach (var type in typeof(Runner).Assembly.GetTypes().Where(t => t.IsClass && !t.IsAbstract).OrderBy(t => t.FullName))
        {
            var setUp = type.GetMethods().Where(m => HasAttribute(m, "SetUpAttribute")).ToArray();
            var tearDown = type.GetMethods().Where(m => HasAttribute(m, "TearDownAttribute")).ToArray();
            foreach (var method in type.GetMethods().OrderBy(m => m.Name))
            {
                foreach (var arguments in Cases(method))
                {
                    string name = type.Name + "." + method.Name + (arguments.Length > 0 ? "(" + string.Join(", ", arguments) + ")" : "");
                    if (filters.Length > 0 && !filters.Any(f => name.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    var watch = Stopwatch.StartNew();
                    var instance = Activator.CreateInstance(type);
                    try
                    {
                        foreach (var m in setUp) m.Invoke(instance, null);
                        method.Invoke(instance, Convert(method, arguments));
                        passed++;
                        if (verbose) Console.WriteLine($"PASS {name} ({watch.ElapsedMilliseconds} ms)");
                    }
                    catch (TargetInvocationException e) when (e.InnerException?.GetType().Name == "SuccessException")
                    { passed++; if (verbose) Console.WriteLine($"PASS {name}"); }
                    catch (TargetInvocationException e) when (e.InnerException?.GetType().Name == "IgnoreException" ||
                                                              e.InnerException?.GetType().Name == "InconclusiveException")
                    { skipped++; Console.WriteLine($"SKIP {name}: {e.InnerException.Message}"); }
                    catch (TargetInvocationException e)
                    { failed++; Console.WriteLine($"FAIL {name}: {e.InnerException?.GetType().Name}: {e.InnerException?.Message}"); }
                    finally
                    {
                        foreach (var m in tearDown) { try { m.Invoke(instance, null); } catch (Exception) { } }
                    }
                }
            }
        }
        Console.WriteLine($"passed={passed} failed={failed} skipped={skipped}");
        return failed == 0 ? 0 : 1;
    }

    private static bool HasAttribute(MemberInfo member, string name) =>
        member.GetCustomAttributes(true).Any(a => a.GetType().Name == name);

    private static object[][] Cases(MethodInfo method)
    {
        var attributes = method.GetCustomAttributes(true);
        var cases = attributes.Where(a => a.GetType().Name == "TestCaseAttribute")
            .Select(a => (object[])a.GetType().GetProperty("Arguments").GetValue(a)).ToArray();
        if (cases.Length > 0) return cases;
        return attributes.Any(a => a.GetType().Name == "TestAttribute") ? new[] { new object[0] } : new object[0][];
    }

    private static object[] Convert(MethodInfo method, object[] arguments)
    {
        var parameters = method.GetParameters();
        var result = new object[arguments.Length];
        for (int i = 0; i < arguments.Length; i++)
            result[i] = arguments[i] != null && parameters[i].ParameterType != arguments[i].GetType() && arguments[i] is IConvertible
                ? System.Convert.ChangeType(arguments[i], parameters[i].ParameterType)
                : arguments[i];
        return result;
    }
}

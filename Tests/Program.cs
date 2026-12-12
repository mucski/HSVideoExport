using System;

internal static partial class Program
{
    private static int _failed, _passed;

    private static void Check(bool condition, string name)
    {
        if (condition) { _passed++; return; }
        _failed++;
        Console.WriteLine("FAIL: " + name);
    }

    private static bool Near(float a, float b, float eps = 1e-3f) { return Math.Abs(a - b) <= eps; }

    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "smoke") return Smoke(args[1], args[2]);
        foreach (var m in typeof(Program).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic))
            if (m.Name.StartsWith("Test") && m.GetParameters().Length == 0)
            {
                try { m.Invoke(null, null); }
                catch (Exception e) { _failed++; Console.WriteLine("FAIL: " + m.Name + " threw " + (e.InnerException ?? e).Message); }
            }
        Console.WriteLine(_passed + " passed, " + _failed + " failed");
        return _failed == 0 ? 0 : 1;
    }
}

using System;
using System.Collections.Generic;

namespace HexOrb.Tests;

/// <summary>极简断言与用例注册（测试工程不依赖 xUnit；构建机离线也能跑）。</summary>
public static class TestRunner
{
    private static readonly List<(string Name, Action Body)> Cases = new();
    private static int _failed;
    private static int _passed;

    public static void Run(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine($"  PASS {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"  FAIL {name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
        }
    }

    public static void Equal<T>(T expected, T actual, string? label = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{label ?? "value"}: expected {expected}, got {actual}");
    }

    public static void True(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void Near(float expected, float actual, float eps, string label)
    {
        if (MathF.Abs(expected - actual) > eps)
            throw new Exception($"{label}: expected {expected:F4}, got {actual:F4}");
    }

    public static int Summary()
    {
        Console.WriteLine($"passed {_passed}, failed {_failed}");
        return _failed == 0 ? 0 : 1;
    }
}

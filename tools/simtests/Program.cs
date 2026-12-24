using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using FullEnvelope.Tests;

/// <summary>Runs every check of the simulation. Usage: dotnet run -c Release --project tools/simtests [part of a name] [-v]</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at != null && !Directory.Exists(Path.Combine(at.FullName, "Assets", "FullEnvelope"))) at = at.Parent;
        if (at == null) { Console.Error.WriteLine("Run this from inside the repository."); return 2; }
        SimChecks.goldenFolder = Path.Combine(at.FullName, "Assets", "FullEnvelope", "Tests", "Golden");

        bool wordy = args.Contains("-v");
        string only = args.FirstOrDefault(a => a != "-v") ?? "";
        var cases = SimChecks.All().Where(c => c.name.Contains(only, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (cases.Length == 0) { Console.Error.WriteLine($"No check has \"{only}\" in its name."); return 2; }
        var said = new string[cases.Length];
        var failed = new bool[cases.Length];
        var clock = Stopwatch.StartNew();
        // Read the recorded flights once before the threads start.
        cases[0].Try(out said[0], out failed[0]);
        Parallel.For(1, cases.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
            i => cases[i].Try(out said[i], out failed[i]));
        for (int i = 0; i < cases.Length; i++)
            if (failed[i] || wordy) Console.WriteLine($"{(failed[i] ? "FAILED" : "ok    ")} {cases[i].name}: {said[i]}");
        int bad = failed.Count(f => f);
        Console.WriteLine($"{cases.Length} checks, {bad} failed, {clock.Elapsed.TotalSeconds:0.0} s");
        return bad == 0 ? 0 : 1;
    }

    private static void Try(this SimChecks.Case c, out string said, out bool failed)
    {
        try { said = c.run(); failed = false; }
        catch (Exception e) { said = e is SimChecks.Failed ? e.Message : e.ToString(); failed = true; }
    }
}

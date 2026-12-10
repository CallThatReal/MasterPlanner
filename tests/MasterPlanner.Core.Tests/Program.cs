// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Linq;

namespace MasterPlanner.Core.Tests;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (!TryReadFilter(args, out var filter, out var exactMatch))
        {
            Console.Error.WriteLine("Use --filter <test name>, FullyQualifiedName~<name>, or FullyQualifiedName=<name>.");
            return 1;
        }

        var tests = ProductionModelTests.Cases.Select(test => ($"{typeof(ProductionModelTests).FullName}.{test.Name}", test.Run))
            .Concat(ProductionChainTests.Cases.Select(test => ($"{typeof(ProductionChainTests).FullName}.{test.Name}", test.Run)))
            .Concat(PlanButtonLayoutTests.Cases.Select(test => ($"{typeof(PlanButtonLayoutTests).FullName}.{test.Name}", test.Run)))
            .Concat(AstrologyStudyTimingTests.Cases.Select(test => ($"{typeof(AstrologyStudyTimingTests).FullName}.{test.Name}", test.Run)))
            .Concat(ThievingTrainingTests.Cases.Select(test => ($"{typeof(ThievingTrainingTests).FullName}.{test.Name}", test.Run)))
            .Concat(StoppingTimeTests.Cases.Select(test => ($"{typeof(StoppingTimeTests).FullName}.{test.Name}", test.Run)))
            .Where(test =>
        {
            var (name, _) = test;
            return exactMatch
                ? name.Equals(filter, StringComparison.Ordinal)
                : name.Contains(filter, StringComparison.OrdinalIgnoreCase);
        }).ToArray();
        if (tests.Length == 0)
        {
            Console.Error.WriteLine($"No tests matched '{filter}'.");
            return 1;
        }

        var failures = 0;
        foreach (var (name, run) in tests)
        {
            try
            {
                run();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception error)
            {
                failures++;
                Console.Error.WriteLine($"FAIL {name}: {error.Message}");
            }
        }

        Console.WriteLine($"{tests.Length - failures} passed, {failures} failed.");
        return failures == 0 ? 0 : 1;
    }

    private static bool TryReadFilter(string[] args, out string filter, out bool exactMatch)
    {
        filter = "";
        exactMatch = false;
        if (args.Length == 0)
            return true;

        if (args is not ["--filter", var expression])
            return false;

        const string fullyQualifiedName = "FullyQualifiedName";
        if (expression.StartsWith(fullyQualifiedName, StringComparison.Ordinal))
        {
            if (expression.Length <= fullyQualifiedName.Length || expression[fullyQualifiedName.Length] is not ('~' or '='))
                return false;
            exactMatch = expression[fullyQualifiedName.Length] == '=';
            expression = expression[(fullyQualifiedName.Length + 1)..];
        }

        filter = expression;
        return !string.IsNullOrWhiteSpace(filter);
    }
}

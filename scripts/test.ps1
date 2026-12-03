# Copyright (C) 2026 MasterPlanner contributors.
# SPDX-License-Identifier: GPL-3.0-or-later

#Requires -Version 5.1
param()

$ErrorActionPreference = 'Stop'

$testDirectory = Join-Path $PSScriptRoot '..\tests'
$projects = @(Get-ChildItem -LiteralPath $testDirectory -Recurse -Filter '*.csproj' -File -ErrorAction SilentlyContinue |
    Sort-Object FullName)
if ($projects.Count -eq 0) {
    [Console]::Error.WriteLine('No test projects found under tests/.')
    exit 1
}

foreach ($project in $projects) {
    [xml]$definition = Get-Content -LiteralPath $project.FullName -Raw
    if ($definition.SelectSingleNode("/Project/PropertyGroup/MasterPlannerTestRunner[text()='true']")) {
        $runOptions = @($args | Where-Object { $_ -in '--no-build', '--no-restore' })
        $testOptions = @($args | Where-Object { $_ -notin '--no-build', '--no-restore' })
        & dotnet run --project $project.FullName -c Release @runOptions -- @testOptions
    }
    else {
        & dotnet test $project.FullName -c Release @args
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
exit 0

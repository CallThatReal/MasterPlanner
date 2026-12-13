// Copyright (C) 2026 MasterPlanner contributors.
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;

namespace MasterPlanner.Core;

public enum ProductionMaterialKind { Item, Currency }

public sealed record ProductionMaterialEstimate(
    ProductionMaterialKind Kind,
    string Id,
    decimal? RequiredQuantity,
    long? AvailableQuantity,
    decimal? ShortageQuantity)
{
    internal decimal? ConsumedQuantity { get; init; }
}

public sealed record ProductionDataGap(string SubjectId, string Reason);

public sealed record ProductionOutputEstimate(string ItemId, decimal? Quantity);

public sealed record BrewingEstimate(long? BottlingTicks, long? Batches);

/// <summary>Unknown quantities, material lists and durations are represented by null.</summary>
public sealed record ProductionEstimate(
    IReadOnlyList<ProductionMaterialEstimate>? Materials,
    TimeSpan? PreparationDuration,
    TimeSpan? ProductionDuration,
    IReadOnlyList<ProductionDataGap> DataGaps)
{
    public long? CraftsRequired { get; init; }
    internal decimal? ExpectedCrafts { get; init; }
    internal int? ConfidenceAttempts { get; init; }
    public BrewingEstimate? Brewing { get; init; }
    public IReadOnlyList<ProductionOutputEstimate>? Outputs { get; init; }
}

public sealed record ProductionPlanEstimates(ProductionEstimate Expected, ProductionEstimate Conservative);

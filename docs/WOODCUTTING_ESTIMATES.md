# Master Planner Woodcutting estimates

Woodcutting estimates use the live wrapper's effective maximum tree health, hit interval, primary log yield and modifier chances. The model starts each tree at full health and credits one primary reward per completed cut. It excludes current partial damage and incidental per-hit or per-cut rewards.

## Hits per tree

The model treats an ordinary hit as one damage. For a standalone Double Damage or Weak Spot roll with chance `p` and total damage `d`, expected hits at remaining health `h` follow `E(h) = 1 + (1 − p) × E(h − 1) + p × E(max(0, h − d))`, with `E(0) = 0`.

- Double Damage uses `d = 2`.
- Weak Spot uses `d = floor(3 + 0.1 × effective max HP)`. The tooltip establishes the damage formula. Rounding down and treating it as total hit damage are modeling assumptions.
- Instant Cut uses `[1 − (1 − p)^H] / p` expected hits for a tree with `H` HP. At confirmed zero chance, it takes `H` hits.

When multiple hit modifiers are active, the expected scenario uses the lowest of their standalone hit estimates. This credits one speedup without assuming joint rolls or stacked damage. The conservative scenario uses one hit per HP. Missing hit modifier values leave expected timing unavailable when they could affect the result.

## Logs and duration

Let `Q` be the effective primary quantity including the flat extra quantity `F`, and `p` the output doubling chance. Expected yield per tree is `Q + (Q − F) × p`. Flat extras are granted after output doubling. Confirmed zero doubling requires only `Q`; missing doubling leaves expected yield unavailable. The conservative scenario uses `Q` and excludes random doubling.

The planner rounds the shortage divided by yield up to whole trees, then multiplies by the hits estimate and effective hit interval. The output estimate assumes the same primary reward rules regardless of how the tree reaches zero HP.

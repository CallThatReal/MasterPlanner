# Master Planner Fishing estimates

Catch counts, item yields and GP mastery use the same final catch distribution. An ordinary draw uses the effective fish chance multiplied by each fish's share of positive catch weights. Item and GP forecasts use the midpoint of each applicable quantity range and apply ordinary doubling once. An expected cast uses the midpoint of the effective interval range. The conservative estimate uses the maximum interval and guaranteed rewards. It gives no credit for beneficial redraws, doubling or special duplication.

## Priority and junk

- The native Priority Fishing help says to keep the first draw if it matches the priority fish. Every other result gets one ordinary redraw, which replaces the first result. If the priority fish has ordinary probability `p`, multiply the ordinary expected target yield by `2 − p` for the priority fish or `1 − p` for another fish. This also applies to a single-species spot when the first draw can yield junk.
- With no priority fish, the model treats a successful junk reroll as one ordinary redraw with no further retries. Multiply ordinary expected target yield by `1 + effective junk chance × effective junk reroll chance`. Priority Fishing takes precedence, so the model credits no additional junk reroll when priority is active. Redraws use the same cast interval.
- The calculator treats a missing chance as unavailable when it could affect the estimate. Confirmed zero junk chance or zero reroll chance eliminates the extra redraw. Only the final ordinary draw can award Junk.

## GP mastery

All six objectives use native base sell value for each awarded fish, Junk and special item. The model uses one Junk item before doubling. When Junk converts to GP, currency replaces the item and credits mastery without extra doubling. Installed Junk is worth 5 GP and the two native conversion sources, Mackerel Bait and Lost Fishing Ring, each contribute 13.8×, giving 69 GP with one or 138 GP with both. These native amounts are whole GP, so rounding cannot affect them. Fractional payouts remain unavailable because rounding has not been verified.

The special table runs once per completed cast, independently of the final fish or Junk outcome. Use effective quantities and chances, order by increasing effective chance, retain native row order for ties, and award the first success. Ameria Major 1 duplicates that award. The expected special value multiplies by both the ordinary doubling factor and the effective duplication factor. The combination and special order are modeling assumptions. Rare high-value items can make live completion times vary substantially. Quest-only spots are excluded and dedicated incidental-reward objectives remain deferred.

## Finite bait

The model budgets one bait per cast, including failed catches, with no extra cost for retries. The last bait applies to the full cast. After the guaranteed coverage runs out, forecasts continue using unbaited rates. Preservation can extend live coverage. It contributes no guaranteed casts to the model. Fishing branches share bait with other dependency inputs and release reservations when a route is rejected.

The native wrapper exposes one effective stat set. The reader isolates the selected bait's contribution using registered modifier identities, the bait definition and native modifier sources. Reconstructed chance formulas must agree with the live baited rates, including clamps. If attribution or reconstruction cannot be verified, stocked-bait forecasts remain unavailable. Selected bait with zero stock uses ordinary rates. The planner does not change the native selection.

Fishing mastery plans default to the native bait choice. The planner selector offers None and the native compatible bait list, with current stock beside each bait. A planner choice persists across refreshes and compatible Fishing spots while the window stays open. Zero-stock choices forecast unbaited casts until stock becomes available. Selecting None removes the native bait contribution for the estimate.

Alternative bait forecasts remove only attributable native modifiers and apply the planner bait's structured bonus against the same live totals. Chance changes must reconcile with the native fish, junk or special reward values. Ambiguous chance formulas or unsupported modifier definitions leave the affected forecast unavailable. The selector applies to catch-count and GP mastery. Fishing used in production dependencies continues to use native bait settings and existing shared stock reservations.

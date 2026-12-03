# Master Planner Hunting estimates

The planner starts a fresh hunt using current effective statistics. Each hunt has capped surveying, initial tracking and one or more trapping attempts. Tracking actions always succeed. A failed attempt retracks unless it triggers an immediate reattempt. A successful capture resets the consecutive-failure bonus.

## Timing and rewards

Expected timing uses midpoints for effective tracking and trapping intervals. Surveying uses the effective scalar interval and succeeds by the third attempt. Effective initial tracking steps are modeled as inclusive uniform once discovered. Undiscovered animals use four times the effective maximum, and retracking adds the effective minimum. Tracking step skipping affects the number of actions and each action awards journal XP once.

With fresh trapping success chance `p` and a verified flat bonus `b` per consecutive failure, attempt `k + 1` succeeds with probability `min(1, p + k × b)`. Expected attempts sum the probabilities of reaching each attempt. With zero bonus the model reduces to `1 / p` attempts. The conservative path uses upper endpoints and requires guaranteed trapping. Progression starts from effective stats, then applies future journal bonuses to subsequent actions. Already rolled targets and intervals are retained.

Item acquisition retains its existing effective primary quantity × reward chance and rounds up to whole captures. Ordinary capture objectives count one per success regardless of reward quantities or existing stock.

## Failure-free mastery

The exact-animal goals count only successful first trapping attempts. Finishing a hunt after a failed trap still uses time, traps and enabled bait, awards journal XP and can discover the animal. Clean Trapless captures qualify. The forecast treats survey misses as irrelevant to qualification and assumes an immediate reattempt after a failed trap remains ineligible. Both assumptions await live verification.

At a fixed level, expected time and attempts per credit equal the full hunt averages divided by first-attempt success chance. Finite bait coverage follows the attempt distribution through qualifying and nonqualifying hunts. If the exact forecast reaches its work limit, the marked approximation advances journal XP and expected credit in whole-hunt batches. Finite bait savings can be understated when coverage exceeds the work limit or the approximate batches leave fractional expected credit.

## Bait-required mastery

Only successful attempts using the animal's preferred bait earn credit. A successful attempt that spends the final bait qualifies. If the final bait is spent on a failed attempt, an ensuing unbaited capture earns no credit. The completion forecast assumes replenishment as needed and prices every attempt at its effective baited interval, including failures. The material estimate rounds up expected bait use without preservation credit. Eligible Trapless plans budget bait only. Physical trap requirements use effective trap preservation and the minimum starting supply. The estimate excludes obtaining additional supplies.

The animal's designated trap family stays the same when switching between a compatible trap and Trapless. Family-scoped modifiers therefore stay in the effective totals used by bait and journal reconstruction. Item-scoped modifiers require separate attribution. A source tied to a different physical item blocks a substitution when its contribution cannot be reconciled.

## GP mastery

All six GP objectives use native base sell prices for every effective primary product and Survey Findings. At journal level `L`, the model uses the guide's two independent uniform size and weight rolls from `0.5 + L/100` to `1.3 + L/100`. Their mean is triangular. The forecast integrates the whole-number payout over that distribution, applying the minimum of one and flooring before multipliers. At level 11 the native Thornback quantities of 10 spikes and 2 bones give 12 spikes and 2 bones at 124.07%, and 9 spikes and 1 bone at 92.48%, matching the observed awards.

Ordinary doubling and rare capture doubling stack independently. The rare roll is made at entry to trapping and retained through retries. Species eligibility is resolved from native conditions. Quest animals and species are excluded. Ordinary locked animals remain selectable with their prerequisites. Species collectable value is omitted pending credit verification. Survey Findings can roll on each survey, including the final survey, until the first finding. The model checks rewards in native order, assumes one successful finding per hunt, and applies ordinary doubling. It values the awarded container at base sell price. Primary and survey credit use the level at the award event. A capture's XP applies to subsequent actions.

The planner accumulates expected GP over whole hunts while forecasting time, trapping attempts, bait and future journal levels. Short forecasts can integrate reward changes within a hunt. Larger forecasts or requests exceeding the search budget average journal gains and batch hunts at each level. Plans can finish earlier in practice if a survey or rare payout reaches the goal before the forecast's final capture. Temporary modifiers such as tools, potions and Aurora stay fixed at snapshot values. Alternate trap doubling is reconciled against native modifier sources, including the Black Spirit Box's failure penalty. Unreconciled reward statistics leave the GP estimate unavailable.

## Traps, bait and unavailable estimates

Every trapping attempt can consume one trap, including failures. Expected trap stock is expected attempts multiplied by one minus effective trap preservation, rounded up. At least one trap is required to start. The planner reserves the rounded expected consumption across production branches. Guaranteed preservation still requires starting stock, which can be reused in a later branch. No Preservation and conservative calculations budget full trap consumption. Expected preservation is a planning estimate and stock can run out sooner. Mastery estimates can be conditional on obtaining missing traps and exclude acquisition time. Production dependencies stay untimed when trap stock is insufficient.

The calculator models finite bait across trapping attempts when the effective baited and unbaited ranges can be reconciled. It budgets one bait per attempt, includes failures, and gives no preservation credit to bait. Exhaustion can occur before a retry. Enabled bait with zero stock uses the unbaited estimate.

Animal choices follow the native Hunting configuration order. Trap choices come from the live compatible list, include zero-stock options, and default to the native choice when available or the first compatible choice with satisfied requirements. Supported animals also offer Trapless Hunting with any unmet native prerequisites shown. No trap selected is distinct from enabled Trapless Hunting. Planner choices never change the native trap or bait settings.

The native wrapper supplies effective values for its current setup only. Alternative traps and Trapless Hunting are forecast when their effective stats can be reconciled. A live failure streak is normalized using attributable native bonuses. Unconditional flat failure bonuses are supported when no increased trapping chance changes their contribution. Dedicated rare-capture and incidental objectives remain outside this model.

# Master Planner Mining estimates

The planner uses effective Mining stats from the live activity wrapper. The same break model drives rock-break mastery, primary product acquisition and GP-value mastery.

## Time per break

For each fresh rock, the model starts the break bar at effective minimum prospecting `s`. Each hit has an early break chance `p`. A failed roll advances the bar by `p`. The forced-break threshold is 0.9999.

For `p > 0`, the hit cap is `N = max(1, ceil((0.9999 − s) / p))`. Expected hits are `[1 − (1 − p)^N] / p`. Starting at or above the threshold, or having a guaranteed early break, takes one hit. Zero break chance below the threshold leaves the duration unavailable. Estimates start from a fresh rock and use the effective interval.

## Product per break

Let `Q` be the effective on-break quantity, `B` its base portion before flat bonuses, and `d`, `h` and `e` the effective doubling, Shatter and extra-product chances. The expected yield is `(Q − B) + (B + e) × (1 + d) × (1 + 2h)`. The model treats the rolls as independent. The approved order adds the +1 before doubling and Shatter. Flat bonuses stay outside both multipliers pending verification. The primary reward is awarded once per break.

## GP objectives and sightings logs

GP estimates apply native base sell prices to primary yield, effective hit rewards on every hit including the breaking hit, and one bonus bar per successful bar roll. Bonus bar mastery credit is assumed. Bonus Stone awards one item and can double. Ordinary Geode doubling is live verified and included. Scorched Geodes and other incidental rewards use undoubled values pending verification. Incidental rewards receive no assumed Shatter benefit. An active bonus Essence chance makes the GP estimate unavailable until the item selection and quantity are verified. Dedicated incidental-reward objectives remain deferred.

The planner rounds to whole breaks. A hit reward can finish a GP objective earlier. The conservative scenario excludes beneficial random output rolls and uses the guaranteed hit cap. A missing or invalid chance leaves the expected yield unavailable, while a confirmed zero contributes zero.

Sightings routes budget one log per hit, successful or otherwise. The last equipped log still grants the full hit rewards. Estimates use equipped logs first, then separately reserve bank stock across dependencies. Mining stops when equipped logs run out. The forecast assumes the player manually equips more and resumes with the same prospecting progress. If stock is short, the time is conditional on supplying the missing logs and excludes obtaining or equipping them. The expected log requirement rounds up expected hits. Actual use varies with break rolls. General temporary modifier depletion and game tick quantization are outside this model.

# Master Planner Thieving estimates

The planner covers 58 ordinary target-type objectives, 16 heist-count objectives, six GP objectives with ordinary and heist routes, 60 ordinary rare-item objectives and 20 heist completion-item objectives in v0.11.8. Target-type goals apply both native location and target-type filters. Item goals use the exact reward ID and native progress. Quest-only routes are excluded. Locked routes retain native recipe, location and access requirements, including the lockpick-or-key alternatives.

Timed plans use effective success chance and attempt interval from the live wrapper. Failed attempts add effective stun time weighted by failure chance and stun avoidance. Each ordinary primary success earns one target-count credit. The forecast uses current effective stats, including native distractions, and holds temporary modifiers fixed. It assumes uninterrupted play and does not forecast food, survival, recovery or death.

## Rewards

Currency, common loot and rare loot use independent gates. Each item table selects one weighted row. The model averages the inclusive quantity range after flooring each quantity with Fortune, then applies ordinary item doubling once. Currency uses its effective payout range and does not double. GP mastery credits awarded currency and the base sell value of awarded items.

Ko Major 2 does not add target-count credit. All secondary loot counts for GP, and secondary-item credit is an approved assumption. The available public data does not resolve whether the selected primary target can be rolled again or how secondary success checks work. GP estimates therefore include only the primary target's rewards when Ko may apply, with a visible exclusion. Rare-item odds likewise cover the selected target only.

Rare-item plans show source, location, remaining progress, the chance on a successful pickpocket and the chance per attempt. They have no completion timer. Citizen is the only installed Thieving source for Lemon. Its base rare gate is 1%, with Lemon at 10 of 1,000 table weight. That is 0.01% per success before modifiers, multiplied by effective success chance for per-attempt odds.

## Lockpicks

Lockpick routes budget one per attempt, including failures. Equipped stock is used first. Bank stock requires manual replenishment, and missing stock is shown separately. Timing is conditional on supplying the required lockpicks and excludes obtaining or equipping them. A matching equipped reusable key retains its native bonuses and avoids lockpick usage. Estimates do not equip keys or replenish lockpicks.

## Heists

One completed heist earns one count credit. Failures retain the current stage and stopping resets it. Only the matching active heist contributes partial progress, and only to the first completion. The forecast uses the native effective stage count and holds it fixed, including when a new reduction could unlock during the plan.

A successful action advances one stage or two on a skip, capped at completion. Each success awards ordinary loot once, including the finishing action. Completion adds one weighted reward, assumed to follow ordinary Fortune flooring and item doubling. The estimate works out the expected successful actions needed to finish, divides by effective success chance, and adds expected failure stun time. The displayed attempt count rounds up. Duration uses the unrounded expectation.

Heist GP forecasts include ordinary and completion rewards and round to the first whole completion whose accumulated expected value meets the target. Actual progress can reach the target mid-heist. Completion-item plans show the weighted chance per completed heist and have no completion timer.

## Recursive item acquisition

Ordinary and heist loot can supply production shortages as incidental sources. Each estimate uses the requested item's weighted quantity, the full table's weight and the effective reward gates. A heist with a completion contribution is budgeted in complete runs starting from stage zero. Stage loot alone can meet a target before completion. Random yields are expected values. Conservative item estimates are unavailable.

Recursive branches share equipped and bank Lockpick balances. Each route budgets one pick per expected attempt, rounded up, including failed attempts. Banked picks require manual replenishment and actual usage can exceed the estimate. The planner keeps native access alternatives, including equipped reusable keys. It excludes time spent obtaining or equipping additional picks and leaves missing picks as external supplies.

Only excess of the requested item is credited for later branches. The planner does not plan acquiring Lockpicks as a route prerequisite, assembling or equipping keys, hypothetical equipment bonuses, projected byproduct reuse, new stage reductions or Ko secondary rewards. Standalone mastery item views still show odds without a timer.

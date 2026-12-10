# Estimation

Master Planner uses current character progress, inventory and effective game statistics to estimate requirements and completion times. Completion times are expected estimates; actual results vary with random outcomes, progression and changing bonuses. This guide covers MasterPlanner V0.4.8, which directly supports 1,617 of 3,253 assigned mastery objectives (49.71%). An additional 96 Astrology objectives are indirectly supported, for 1,713 combined (52.66%).

## Contents

- [Herblore and herb acquisition](#herblore-and-herb-acquisition)
- [General assumptions](#general-assumptions)
- [Production calculations](#production-calculations)
- [Fletching, Crafting and Runecrafting](#fletching-crafting-and-runecrafting)
- [Cooking](#cooking)
- [Smithing](#smithing)
- [Firemaking](#firemaking)
- [Woodcutting](#woodcutting)
- [Mining](#mining)
- [Fishing](#fishing)
- [Hunting](#hunting)
- [Beastcrafting](#beastcrafting)
- [Thieving](#thieving)
- [Agility](#agility)

## Herblore and herb acquisition

Level plans cover 10, 30, 60, 80, 92 and 99. They compare training routes with preparation, estimate bank-only progress and account for qualifying preparation XP and projected Herblore level or potion-produced unlocks. Research requirements use current native access. Gold Pieces and generic potion objectives recommend eligible recipes with complete preparation and brewing estimates when available. Specific potion groups retain manual selection. The search is bounded and complex forecasts can take longer to calculate.

Supported equipped potions retain their effect on the final dose. Depletion time is estimated, and material budgets use ordinary output. Estimates do not assume unverified Geode Dust benefits. Herblore preparation can include traps for supported Hunting ingredients. Missing timed dependencies or unavailable prerequisites can leave a partial estimate.

Existing Herblore plans can estimate acquisition of eight ordinary herbs using owned patches. They use frozen harvest amounts for ready crops, allow growing crops to finish, and account for manual watering and each patch's selected compost on future plantings. Passive growth can overlap other preparation when supplies and dependencies allow. Required Materials shows harvest, seed and compost needs. Known totals exclude untimed supply acquisition and training needed to unlock crops. Other Farming products and Ranching remain outside this forecast.

## Astrology

The selected constellation's Minor Nodes panel can estimate time to the next Knowledge threshold. The estimate uses effective Knowledge per study, native tick-rounded timing and the remaining time on the active study when applicable. It stays visible while a threshold remains, including when a slot is unspent. Players still unlock nodes manually.

Six Astrology level plans compare eligible constellations by effective XP rate and can switch when Astrology levels open another constellation. Secondary requirements and optional node bonuses use current values. The forecast can account for supported equipped Super Astrology Potion P2-B until its charges run out. Global node, event and pet objectives remain outside direct planner support.

## General assumptions

Plans use remaining mastery progress. Existing finished items do not reduce objectives requiring new production or activity completions. Inventory is shared across preparation branches to avoid allocating the same supplies twice. Production material budgeting uses the selected calculation model described below. Where supported, the budget jointly models the stopping point for doubled output and whole-set preservation. Confidence targets and the requirement to fund the final craft are unchanged. Large or unsupported cases use bounded fallbacks. Expected preparation XP affects the timing forecast separately from confidence-based material requirements. Standalone gathering and other skill-specific estimates retain their own calculation methods; their conservative scenarios do not imply the production confidence targets.

Quest-only activities are excluded; ordinary locked alternatives retain their prerequisites. Missing effective statistics can make an estimate unavailable. Untimed acquisition, including combat, manual shop transactions and unsupported passive acquisition, is excluded from known durations. Food, survival and AFK safety are not forecast. Temporary modifiers generally remain fixed unless a specific finite-supply model applies.

The mechanical references from [MI2 Calculator](https://mi2.ziboune.com/#home) inform parts of the model. Estimates use native effective statistics where available and retain assumptions where interactions cannot be verified.

## Production calculations

### Calculation models

| Model | Material completion confidence target | Preservation | Output doubling |
|---|---:|---|---|
| Expected (default) | 95% | Included | Included |
| Conservative | 99% | Included | Included |
| No Preservation | 99% | Assumed zero | Included |
| No Preservation or Doubling | 99% where randomness remains | Assumed zero | Assumed zero |

The targets describe supported material requirements under the modeled mechanics, current stats and required supplies. No Preservation uses the same output-risk allowance as Conservative and charges full ingredient costs for each budgeted attempt. No Preservation or Doubling also excludes output doubling from applicable budgets and recursive preparation. Deterministic routes under this model have exact material requirements. If supported randomness remains, such as a chance of failing to cook or of receiving no reward, the budget targets 99%. A stock-covered dependency does not loosen another recipe’s risk allowance.

### Ingredient requirements and output

Every craft requires a complete effective ingredient set before it begins. Ordinary preservation is rolled at completion and saves the entire set on success. Preservation and output doubling are independent rolls and can occur together. Effective quantities include applicable player bonuses; doubling is applied to the eligible output portion. Item-output objectives credit actual qualifying output, while exact craft-count objectives do not receive extra completions from doubling.

For a fixed run of `N` attempts with effective input cost `c` and whole-set preservation probability `p`, at least one full set must remain available for the final launch. Under fixed independent rolls, the minimum starting stock for a realized sequence is `c × (1 + X)`, where `X` follows a binomial distribution with `N − 1` trials and paid-attempt probability `1 − p`. A material budget uses an upper consumption quantile rather than average consumption alone. The last preservation roll affects leftover stock, not eligibility to start the last attempt. The whole set shares one preservation outcome. For variable output targets, the budget also allows for the number of attempts needed to reach the target when output doubling or other supported reward outcomes vary.

Ordinary multi-stage crafts consume ingredients and roll preservation at final completion; internal steps and skips affect duration, subject to the applicable mastery credit rules. Herblore uses bottling ticks as ingredient and preservation opportunities, with preparation, heating and stirring time handled separately. Cooking failures consume ingredients unless failure preservation succeeds. Successful and failed attempts use their respective preservation chances; output and consumption must therefore be considered together. Unverified currency preservation and special reward credit are not assumed.

For supported fixed-quantity rewards, expected production time accounts for how many whole reward lots are needed, how often a reward occurs, and the chance of receiving two lots through doubling. This matters when a single drop would finish a small remaining target. Herblore estimates setup time separately from bottling time and can use an approximation for large or very rare targets. Variable rewards with unverified interactions retain their existing estimates.

### Recursive preparation and limitations

Each recipe uses its own effective stats. The planner budgets supported output and consumption variance, rounds preparation to complete batches, and allocates stock through one shared inventory ledger. It credits only surplus dependable under the budget, rather than treating average future preserved ingredients or doubled products as certain stock. Risk is allocated across distinct production batches to protect the whole supported plan; individual batch confidence is not automatically whole-plan confidence. Fixed shop and upgrade costs do not receive preservation discounts.

Automatic material recommendations compare eligible Fishing spots and supported production, gathering and shop routes for the remaining shortage. Each comparison uses the same available stock, GP and finite supplies. A route can combine bank-funded production through multiple recipe steps with acquisition of the residual shortage. Eligible shop purchases can compete on known time even when current GP is short. The plan shows required GP and the shortfall. Time to earn the missing GP is excluded. Preparation for shop item costs can count toward the estimate. Time spent making manual shop purchases is excluded. When no accessible timed route qualifies, a known accessible untimed source can take precedence over a locked route. When only locked routes qualify, the planner compares acquisition for the full remaining shortage, using supported Fishing unlock estimates in the comparison where available. Native prerequisites stay visible and unknown unlock or acquisition time is excluded from known durations.

Preparation time reflects the selected material budget. Expected production time for the objective continues to use current effective bonuses. The combined duration can change with the selected budget and does not express a completion-time percentile.

The Required Materials tooltip explains the calculation models and indicates when gathering uses average yields. Where a material budget falls back, its estimate may fall short of the selected confidence target. Timing exclusions appear beside Total, Known total or the timing card the plan displays. Material symbols distinguish sufficient, short and unknown quantities. Preparation branches expand to show nested requirements and source choices. Firemaking, Cooking and Smithing level plans show actual owned quantities when banked materials are excluded, while the forecast leaves that stock unallocated.

## Fletching, Crafting and Runecrafting

Level plans cover 10, 30, 60, 80, 92 and 99. They project matching recipe unlocks, estimate expected preparation XP and can show progress from banked supplies. Other skill statistics use current values. Route search is bounded and can reuse training output in later stages. Supported equipped potions are forecast through depletion. Fletching and Crafting can use supported step-triggered effects, while Runecrafting models eligible completion-triggered effects. Unsupported combinations and some depletion interactions remain limited.

Tagged Runecrafting equipment credits eligible item quantity including doubling. Ordinary recipe-completion objectives credit one completion. Rune Pack estimates use native recipe definitions, with independent live pack credit unverified.

## Cooking

Level plans cover 10, 30, 60, 80, 92 and 99. Successful cooks award effective recipe XP once; failed attempts award none, and doubled output does not award extra XP. The planner uses native current XP, thresholds and cap, retains excess XP across levels and projects the observed one-point proficiency increase per Cooking level. Effective success is modeled as `min(1, (69 + proficiency) / (69 + difficulty))` for reconciled recipes. Other modifiers stay at their captured values unless supported finite supplies apply. New Cooking-level unlocks can become eligible; external requirements retain their current state.

Recommended Route compares eligible complete preparation and cooking times using shared supplies, retaining a complete baseline when available. Manual recipe choices and ordinary locked alternatives remain available. The six gold-value objectives compare complete estimated times for eligible recipes; existing finished stock does not count toward newly earned value. The search is bounded and does not guarantee the fastest possible route.

Recursive Cooking preparation can contribute projected XP before training steps. Credit a lower bound on successful cooks required to produce the assigned shortage, allowing for maximum eligible doubled output. Banked materials, reused surplus, failures and additional confidence-budgeted attempts do not earn projected XP. Preparation duration still uses captured effective stats. Ingredient budgets account for success and failure preservation, including a complete input set for the final attempt.

Supported equipped Rabbit Oven Mitts and Cooking Potion P1-A are modeled with one dose per eligible attempt using an expected-credit approximation. The last modeled dose applies to its full attempt. Slot preservation can extend actual coverage. The ingredient budget uses the unassisted success floor. Recommended Route retains an unassisted candidate and identifies it when chosen. Automatic procurement and optimization of consumables, and unverified depletion mechanics such as Dragonrune Skillet usage, are not included. A preparation run crossing a level boundary and equipment depletion within a projected level route have not been independently verified live.

The bank-only forecast estimates progress possible from current banked materials, including supported craftable intermediates. Excluding banked materials excludes them from the target calculation, while the actual owned quantities remain visible. The expandable route displays level ranges and successful cooks; the estimated time includes failed attempts. Consecutive identical activities and matching material branches are combined for display without altering calculations.

## Smithing

Level plans cover 10, 30, 60, 80, 92 and 99. They use native XP and thresholds, project Smithing recipe unlocks and estimate XP from preparing qualifying bars. Recipe-completion and gold-value plans compare estimated preparation and production time using shared stock. Level plans can also forecast progress from banked materials. The search is bounded, and unmet requirements outside Smithing still apply.

After Iridan Major 1, eligible gold-value and level plans can compare ordinary Smithing and Sacrificial Anvil. You can override the recommendation. Preparation still makes the bars and other products required by later recipes. Anvil mastery credit uses the credited item quantity and base sell value. Wallet bonuses can change the payout independently.

Estimated Smithing time accounts for eligible step skips. Supported equipped potions can affect timing until the supply runs out, after which the plan uses ordinary rates. Level plans model one equipped P1-A or P2-A. GP and recipe-completion plans share supported doses across preparation and production. Toolbelt preservation can extend dose coverage. The final dose can affect the step-skip roll and can expire before the finishing craft's preservation and reward rolls. Material budgets use post-depletion rates where temporary bonuses affect ingredient consumption or output. Larger or mixed-supply estimates are approximate, and unsupported combinations may limit the forecast.

## Firemaking

Eligible ordinary Firemaking can supply Fireflies and the three Sightings Logs after the relevant Ameria unlock. These are separate rewards per eligible completed burn. Their lots depend on the native burn interval and are unaffected by ordinary item doubling. Preparation includes known log acquisition and applicable preservation. The forecast does not credit uncertain event rewards as dependable surplus or add support for event-observation objectives.

Firemaking supports 62 of 63 assigned objectives. Exact-burn plans keep the named log and count ordinary and preserved burns once. Item-reward goals use current mastery progress and count actual rewards, including eligible doubling. Recommended Route compares eligible, currently unlocked burn recipes using total estimated time, including acquiring missing logs. Manual choices and locked alternatives remain available. Bonfires are outside supported planning.

Level plans cover 10, 30, 60, 80, 92 and 99. They use current XP, native level thresholds and cap, effective XP per completed action, and whole actions. Excess XP carries across thresholds. The planner can compare fixed recipes with a stock-aware route that switches at eligible unlocks or when stock runs out. It includes eligible ordinary log, lantern and Prayer recipes when effective stats are readable. Unrelated prerequisites retain their current state. The search is bounded and may leave faster routes unexplored.

The banked-material forecast estimates how high you can level using current supplies, including intermediates you can craft from them. Purchases and outside acquisition are excluded from that forecast. It respects the selected calculation model. Turning off Use banked materials hides this forecast and excludes banked items from the target plan, while eligible shop purchases can still use your wallet. The preference is remembered for the current character session. The route section starts collapsed and expands to show level ranges, recipes and action counts in order. Consecutive identical activities are combined for display. Owned quantities remain visible when banked materials are excluded.

Live Willow burns confirmed fractional XP and equal XP on preserved burns. An observed Mithril Lantern unlocked with unchanged effective stats. Lantern and Prayer XP forecasts use the native calculated award. XP on those actions and during doubled rewards was not independently measured in the diagnostic capture.

## Woodcutting

With Deedree Major 1, expected Overgrowth from Tree work already in a preparation route can shorten later eligible Bush acquisition. This adds no Tree detour and no dependable material credit.

Woodcutting estimates use the live wrapper's effective maximum tree health, hit interval, primary log yield and modifier chances. The model starts each tree at full health and credits one primary reward per completed cut. Primary log acquisition excludes incidental rewards and starts from full tree health. Gold-value objectives include applicable incidental rewards as described below.

### Hits per tree

The model treats an ordinary hit as one damage. For a standalone Double Damage or Weak Spot roll with chance `p` and total damage `d`, expected hits at remaining health `h` follow `E(h) = 1 + (1 − p) × E(h − 1) + p × E(max(0, h − d))`, with `E(0) = 0`.

- Double Damage uses `d = 2`.
- Weak Spot uses `d = floor(3 + 0.1 × effective max HP)`. The tooltip establishes the damage formula. Rounding down and treating it as total hit damage are modeling assumptions.
- Instant Cut uses `[1 − (1 − p)^H] / p` expected hits for a tree with `H` HP. At confirmed zero chance, it takes `H` hits.

When multiple hit modifiers are active, the expected scenario uses the lowest of their standalone hit estimates. This credits one speedup without assuming joint rolls or stacked damage. The conservative scenario uses one hit per HP. Missing hit modifier values leave expected timing unavailable when they could affect the result.

### Logs and duration

Let `Q` be the effective primary quantity including the flat extra quantity `F`, and `p` the output doubling chance. Expected yield per tree is `Q + (Q − F) × p`. Flat extras are granted after output doubling. Confirmed zero doubling requires only `Q`; missing doubling leaves expected yield unavailable. The conservative scenario uses `Q` and excludes random doubling.

The planner rounds the shortage divided by yield up to whole trees, then multiplies by the hits estimate and effective hit interval. The output estimate assumes the same primary reward rules regardless of how the tree reaches zero HP.

### Damage and gold-value objectives

Damage objectives credit applied damage up to remaining tree HP and stop at the target, including a partial final tree. Instant Cut is assumed to credit remaining HP. Forecasts start from a fresh tree and use the strongest standalone speedup.

Gold-value objectives include primary products, sticks, nests and seeds at native base sell values. Effective per-hit and per-cut reward chances and eligible doubling are applied once, including rewards on finishing hits and Instant Cut. Finite Overgrowth stacks are tracked independently per bush; the final stack boosts both finishing-hit and cut rewards. Every completed bush cut spends a stack while Overgrowth is active, regardless of incidental drops. Replenishment is not forecast. Whole-cut timing is approximate because the objective can finish mid-cut and rare rewards can cause substantial variance.

### Stick objectives

The four Stick objectives use native remaining items-gained progress. Existing banked Sticks do not reduce the target. The model uses effective per-hit reward chances, quantities, hit timing and applicable item doubling, including the finishing hit. Overgrowth adds one Stick to each successful Stick reward before applicable item doubling; the model uses effective boosted quantities without applying the same bonus again. A stack is spent on each completed bush cut, even when no Sticks are awarded. The last stack applies through the finishing hit, and ordinary reward rates resume afterward. Larger forecasts use bounded approximations. No replenishment or completion-time confidence percentile is forecast.

### Skill-level objectives

Level plans use current native Woodcutting XP, the character's native XP table and level cap, and effective XP per completed cut. XP is awarded only on completion, including Instant Cut. Whole cuts are required to meet the remaining XP target; excess XP carries across level thresholds. Exact live XP award quantities and all bonus interactions have not been independently verified.

Recommended Route compares eligible paths through future Woodcutting level unlocks where effective statistics are available. External prerequisites remain at their current state: for example, reaching Woodcutting level 80 does not fulfill Ashen Tree's Agility completion requirement. The bounded search (up to 4,096 states) retains the best viable fixed-activity forecast as a fallback; global optimality is not guaranteed. Within a forecast unrelated bonuses remain at their captured values rather than projecting future equipment changes, purchases or independent progression.

The expandable route display lists level ranges, the recommended tree or bush, and cut counts in execution order. Consecutive identical activities are combined for display.

### Recommendations and limitations

GP and Stick Recommended Route compares the full remaining objective duration across eligible unlocked nonquest activities, including finite Overgrowth and the change in reward rates when it runs out. Ranking uses unrounded durations, with native order for ties. It does not select solely by GP/hour or drop chance and does not change recursive acquisition source selection. Ordinary locked activities remain available for manual planning with prerequisites; unavailable effective statistics may prevent an estimate.

All three Recommended Route planners reevaluate on relevant changes to actual progression, equipment, bonuses, supplies or eligibility. Manual choices persist across refreshes and reopening during the session. Actual changes are read again; the fixed-bonus assumption within a forecast does not prevent live recalculation. Planner selections do not change gameplay.

GP and Stick estimates remain approximate: expected yields and bounded stopping-time models do not establish a completion-time confidence percentile. Joint hit-modifier behavior and the treatment of some incidental quantity bonuses under ordinary doubling remain unverified; the existing strongest-standalone hit model is retained. The dedicated seed and nest objectives remain unsupported, although their applicable incidental rewards contribute to GP estimates.

## Mining

The planner uses effective Mining stats from the live activity wrapper. The same break model supports rock-break mastery, primary product acquisition, GP-value mastery and level progression.

### Time per break

For each fresh rock, the model starts the break bar at effective minimum prospecting `s`. Each hit has an early break chance `p`. A failed roll advances the bar by `p`. The forced-break threshold is 0.9999.

For `p > 0`, the hit cap is `N = max(1, ceil((0.9999 − s) / p))`. Expected hits are `[1 − (1 − p)^N] / p`. Starting at or above the threshold, or having a guaranteed early break, takes one hit. Zero break chance below the threshold leaves the duration unavailable. Estimates use the effective hit interval and current prospecting when available. Subsequent rocks start at the effective minimum.

### Product per break

Let `Q` be the full effective on-break quantity, and `d`, `h` and `e` the effective doubling, Shatter and additional-ore chances. The expected yield is `(Q + e) × (1 + d) × (1 + 2h)`. The model treats these rolls as independent and applies additional ore before doubling and Shatter. The primary reward is awarded once per break.

### GP objectives and sightings logs

GP estimates apply native base sell prices to eligible rewards, including per-hit rewards on the breaking hit. Declared hit rewards, individual Stone and Essence rewards and bonus bars use separate rolls and applicable doubling. Bonus bar mastery credit remains an assumption. Incidental rewards receive no assumed Shatter benefit, and incomplete effective reward data can make a route unavailable. Smaller GP targets can finish on a non-breaking hit. Larger or mixed-supply estimates are approximate.

The six Mining Geode plans use eligible effective odds per hit and native remaining objective progress. Existing banked Geodes do not reduce the target. Other dedicated incidental-reward objectives remain deferred.

Sightings routes budget one log per hit, successful or otherwise. The last equipped log still grants the full hit rewards. Estimates use equipped logs first, then separately reserve bank stock across dependencies. Mining stops when equipped logs run out. The forecast assumes the player manually equips more and resumes with the same prospecting progress. If stock is short, the time is conditional on supplying the missing logs and excludes obtaining or equipping them. The stock requirement is estimated, and actual use varies. Funded routes can use sightings logs and then finish on a different rock. Supported equipped potions use estimated post-depletion rates, while some overlapping effects remain unavailable.

### Skill-level objectives

Mining level plans cover 10, 30, 60, 80, 92 and 99. They use XP from rock breaks, account for Shatter XP and compare routes through matching Mining unlocks while keeping external prerequisites in force. Manual rock choices remain available.

## Fishing

Catch counts, item yields and GP mastery use the same final catch distribution. An ordinary draw uses the effective fish chance multiplied by each fish's share of positive catch weights. Ordinary item and eligible catch-count timing uses the discrete payout distribution, including zero awards, applicable quantity ranges and ordinary doubling. For a single missing item, expected casts are the reciprocal of the probability of a positive qualifying award. Larger targets account for whole payouts and stop at the first award that meets the target; bounded approximations are used when exact evaluation is too costly. GP timing retains an approximate mean-value model because joint special payout interactions remain unverified. An expected cast uses the midpoint of the effective interval range. The conservative estimate uses the maximum interval and guaranteed rewards. It gives no credit for beneficial redraws, doubling or special duplication.

### Priority and junk

- The native Priority Fishing help says to keep the first draw if it matches the priority fish. Every other result gets one ordinary redraw, which replaces the first result. If the priority fish has ordinary probability `p`, multiply the ordinary expected target yield by `2 − p` for the priority fish or `1 − p` for another fish. This also applies to a single-species spot when the first draw can yield junk.
- With no priority fish, the model treats a successful junk reroll as one ordinary redraw with no further retries. Multiply ordinary expected target yield by `1 + effective junk chance × effective junk reroll chance`. Priority Fishing takes precedence, so the model credits no additional junk reroll when priority is active. Redraws use the same cast interval.
- The calculator treats a missing chance as unavailable when it could affect the estimate. Confirmed zero junk chance or zero reroll chance eliminates the extra redraw. Only the final ordinary draw can award Junk.

### GP mastery

All six objectives use native base sell value for each awarded fish, Junk and special item. The model uses one Junk item before doubling. When Junk converts to GP, currency replaces the item and credits mastery without extra doubling. Fractional conversion payouts remain unavailable because rounding has not been verified.

The model treats the special table as a separate roll from the final fish or Junk outcome on a completed cast. Use effective quantities and chances, order by increasing effective chance, retain native row order for ties, and award the first success. Ameria Major 1 is modeled as a repeat of the selected award. The expected special value multiplies by both the ordinary doubling factor and the effective duplication factor. Mixed doubled and ordinary special awards have been observed; statistical independence, independent selection, exact order and combined payout behavior remain unverified. Rare high-value items can make live completion times vary substantially. Quest-only spots are excluded and dedicated incidental-reward objectives remain deferred.

### Finite bait

The model budgets one bait per cast, including failed catches, with no extra cost for retries. The last bait applies to the full cast. After the guaranteed coverage runs out, forecasts continue using unbaited rates. Preservation can extend live coverage. It contributes no guaranteed casts to the model. Fishing branches share bait with other dependency inputs and release reservations when a route is rejected. Finite bait timing accounts for the remaining-target distribution when coverage ends, with bounded approximations for larger requests. Native bait depletion has not been independently verified.

Stocked-bait forecasts require reconciled effective baited and unbaited statistics. Selected bait with zero stock uses ordinary rates. The planner does not change the native selection.

Fishing mastery plans default to the native bait choice. The planner selector offers None and the native compatible bait list, with current stock beside each bait. A planner choice persists across refreshes and compatible Fishing spots while the window stays open. Zero-stock choices forecast unbaited casts until stock becomes available. Selecting None removes the native bait contribution for the estimate.

Alternative bait forecasts remove only attributable native modifiers and apply the planner bait's structured bonus against the same live totals. Chance changes must reconcile with the native fish, junk or special reward values. Ambiguous chance formulas or unsupported modifier definitions leave the affected forecast unavailable. The selector applies to catch-count, GP and level mastery. Fishing used in production dependencies continues to use native bait settings and existing shared stock reservations.

### Skill-level objectives and recommendations

Level plans cover 10, 30, 60, 80, 92 and 99. Each completed cast awards XP once, including Junk catches; doubled output and special rewards do not grant extra cast XP. Use current native XP, thresholds, cap and effective award, with whole casts and excess XP carried across levels. Recommended Route compares eligible paths through Fishing-level unlocks with readable statistics, retaining a complete baseline when available. Other prerequisites remain at their current state. The bounded search may leave faster routes unexplored.

Selected bait applies across compatible steps until modeled stock runs out; forecasts then continue unbaited. Recommendations do not automatically choose bait. The expandable route lists spots, level ranges and cast counts, combining consecutive identical activities. Manual spot choices persist for the objective during the character session; ordinary locked alternatives retain their requirements. GP plans compare eligible spots for the full remaining GP target under the selected bait and unbaited continuation. GP timing remains approximate.

## Beastcrafting

Level plans cover 10, 30, 60, 80, 92 and 99. They project eligible recipe unlocks, compare complete routes with preparation and estimate progress from banked supplies. Step and Gold Pieces recommendations compare eligible recipes using preparation and production time. Each completed recipe credits its base steps toward step mastery. Skips and effective step modifiers affect timing, while doubling affects item output. Supported equipped Beastcrafting Potion P1-A can affect timing through depletion. Other potion effects may limit an estimate. Routes use a bounded search and retain external prerequisites.

## Hunting

Hunting level plans cover 10, 30, 60, 80, 92 and 99, with separate journal progression by animal, eligible projected unlocks and a bank-only forecast. Timed Hunting plans include known trap and bait preparation. Enabled bait budgets every attempt, including failures, without preservation. Physical traps can be preserved. Location and Gold Pieces recommendations compare preparation and Hunting time, preferring fully timed routes. Supported equipped Hunting Potion P1-A can affect Gold Pieces estimates until its charges run out. Discovery plans show eligible sources and native progress without a completion estimate.

The planner starts a fresh hunt using current effective statistics. Each hunt has capped surveying, initial tracking and one or more trapping attempts. Tracking actions always succeed. A failed attempt retracks unless it triggers an immediate reattempt. A successful capture resets the consecutive-failure bonus.

### Timing and rewards

Expected timing uses midpoints for effective tracking and trapping intervals. Surveying uses the effective scalar interval and succeeds by the third attempt. Effective initial tracking steps are modeled as inclusive uniform once discovered. Undiscovered animals use four times the effective maximum, and retracking adds the effective minimum. Tracking step skipping affects the number of actions and each action awards journal XP once.

With fresh trapping success chance `p` and a verified flat bonus `b` per consecutive failure, attempt `k + 1` succeeds with probability `min(1, p + k × b)`. Expected attempts sum the probabilities of reaching each attempt. With zero bonus the model reduces to `1 / p` attempts. The conservative path uses upper endpoints and requires guaranteed trapping. Progression starts from effective stats, then applies future journal bonuses to subsequent actions. Already rolled targets and intervals are retained.

Item acquisition retains its existing effective primary quantity × reward chance and rounds up to whole captures. Ordinary capture objectives count one per success regardless of reward quantities or existing stock.

### Failure-free mastery

The exact-animal goals count only successful first trapping attempts. Finishing a hunt after a failed trap still uses time, traps and enabled bait, awards journal XP and can discover the animal. Clean Trapless captures qualify. Survey misses do not disqualify the hunt. An immediate retry after a failed trap remains ineligible.

At a fixed level, expected time and attempts per credit equal the full hunt averages divided by first-attempt success chance. Enabled bait covers qualifying and nonqualifying attempts throughout the plan. If the exact forecast reaches its work limit, the marked approximation advances journal XP and expected credit in whole-hunt batches. Larger forecasts retain their bounded approximation.

### Bait-required mastery

Only successful attempts using the animal's preferred bait earn credit. A successful attempt that spends the final bait qualifies. If the final bait is spent on a failed attempt, an ensuing unbaited capture earns no credit. The completion forecast assumes replenishment as needed and prices every attempt at its effective baited interval, including failures. The material estimate rounds up expected bait use without preservation credit. Eligible Trapless plans budget bait only. Physical trap requirements use effective trap preservation and the minimum starting supply. Known supply preparation is included. Untimed acquisition remains outside the known total.

The animal's designated trap family stays the same when switching between a compatible trap and Trapless. Family-scoped modifiers therefore stay in the effective totals used by bait and journal reconstruction. Item-scoped modifiers require separate attribution. A source tied to a different physical item blocks a substitution when its contribution cannot be reconciled.

### GP mastery

All six GP objectives use native base sell prices for every effective primary product and Survey Findings. At journal level `L`, the model uses the MI2 Calculator Mechanics Guide's two independent uniform size and weight rolls from `0.5 + L/100` to `1.3 + L/100`. Their mean is triangular. The forecast integrates the whole-number payout over that distribution, applying the minimum of one and flooring before multipliers.

Ordinary doubling and rare capture doubling stack independently. The rare roll is made at entry to trapping and retained through retries. Species eligibility is resolved from native conditions. Quest animals and species are excluded. Ordinary locked animals remain selectable with their prerequisites. Species collectable value is omitted pending credit verification. Survey Findings can roll on each survey, including the final survey, until the first finding. The model checks rewards in native order, assumes one successful finding per hunt, and applies ordinary doubling. It values the awarded container at base sell price. Primary and survey credit use the level at the award event. A capture's XP applies to subsequent actions.

The planner accumulates expected GP over whole hunts while forecasting time, trapping attempts, bait and future journal levels. Short forecasts can integrate reward changes within a hunt. Larger forecasts or requests exceeding the search budget average journal gains and batch hunts at each level. Plans can finish earlier in practice if a survey or rare payout reaches the goal before the forecast's final capture. Temporary modifiers such as tools, potions and Aurora stay fixed at snapshot values. Alternate trap doubling is reconciled against native modifier sources, including the Black Spirit Box's failure penalty. Unreconciled reward statistics leave the GP estimate unavailable.

### Traps, bait and unavailable estimates

Every trapping attempt can consume one trap, including failures. Expected trap stock is expected attempts multiplied by one minus effective trap preservation, rounded up. At least one trap is required to start. The planner reserves the rounded expected consumption across production branches. Guaranteed preservation still requires starting stock, which can be reused in a later branch. In the existing Hunting acquisition model, No Preservation and conservative calculations budget full trap consumption; this alone does not establish a whole-plan confidence target. Expected preservation is a planning estimate and stock can run out sooner. Hunting mastery estimates include known recursive trap preparation. Within production dependencies, Beastcrafting plans can recursively acquire additional Hunting traps. Timing can remain partial when additional traps require untimed acquisition.

Enabled bait budgets one bait per attempt, including failures, for the full timed objective. Shortages are included in preparation. Disabled optional bait remains unbaited. Bait cannot be preserved.

Animal choices follow the native Hunting configuration order. Trap choices come from the live compatible list, include zero-stock options, and default to the native choice when available or the first compatible choice with satisfied requirements. Supported animals also offer Trapless Hunting with any unmet native prerequisites shown. No trap selected is distinct from enabled Trapless Hunting. Planner choices never change the native trap or bait settings.

The native wrapper supplies effective values for its current setup only. Alternative traps and Trapless Hunting are forecast when their effective stats can be reconciled. A live failure streak is normalized using attributable native bonuses. Unconditional flat failure bonuses are supported when no increased trapping chance changes their contribution. Dedicated rare-capture and incidental objectives remain outside this model.

### Initial GP recommendation

The initial recommendation compares eligible unlocked animals, compatible traps or Trapless setups, and compatible bait choices using expected remaining completion time. Physical traps must be stocked or obtainable through currently accessible acquisition routes. Obtainable shortages do not add acquisition time to the estimate. Manual choices take precedence and persist during the session. Unreconciled configurations are excluded from ranking.

## Thieving

The planner covers 58 ordinary target-type objectives, 16 heist-count objectives, six GP objectives with ordinary and heist routes, ordinary rare-item objectives and 20 heist completion-item objectives in v0.11.8. Target-type goals apply both native location and target-type filters. Item goals use the exact reward ID and native progress. Quest-only routes are excluded. Locked routes retain native recipe, location and access requirements, including the lockpick-or-key alternatives.

Timed plans use effective success chance and attempt interval from the live wrapper. Failed attempts add effective stun time weighted by failure chance and stun avoidance. Each ordinary primary success earns one target-count credit. Native tick rounding applies to attempts and stun. Duration uses unrounded expected attempts. Supported equipped potion and Grappling Hook effects continue through the final charge, then estimates use ordinary rates.

### Rewards

Currency, common loot and rare loot use independent gates. Each item table selects one weighted row. The model averages the inclusive quantity range after flooring each quantity with Fortune, then applies ordinary item doubling once. Currency uses its effective payout range and does not double. GP mastery credits awarded currency and the base sell value of awarded items.

Ko Major 2 can add secondary NPC rewards after a successful primary pickpocket. One shared proc gates all other eligible NPCs in the same location and recipe type. Each uses its own success and reward rates. The planner includes these rewards in GP estimates, rare-item odds and recursive acquisition. Secondary-only sources can change recommendations. Secondary attempts add no target completions, XP, damage or stun.

Rare-item plans show source, location, remaining progress, the chance on a successful pickpocket and the chance per attempt. They have no completion timer.

### Skill levels and Thieving Session

Level routes at 10, 30, 60, 80, 92 and 99 reevaluate projected unlocks, Stealth and finite supplies. A bounded expected-food pass carries HP, selected food and equipped charges across stages, reranks after Sushi depletion and identifies supply transitions. Level timing assumes survival and flags conditional lethal hits. Heist XP uses complete-heist averages.

The clock beside Loot History opens Thieving Session for eligible NPCs, stalls and chests at the current location. It shows native opening success chance and estimates XP, Gold Pieces, failures, required supplies and separate preparation. Full-duration Lockpick budgets use manual refills and recognize matching reusable keys. Active time can be shorter than the requested duration when equipped Lockpicks run out or a lethal hit ends the forecast. Food shortages can use recursive preparation. The 95% and 99% food budgets estimate demand. They do not establish survival confidence. Heists, automatic food selection and automatic consumable acquisition are outside Session scope.

### Lockpicks

Lockpick routes budget one per attempt, including failures. Equipped stock is used first. Bank stock requires manual replenishment, and missing stock is shown separately. Timing is conditional on supplying the required lockpicks and excludes obtaining or equipping them. A matching equipped reusable key retains its native bonuses and avoids lockpick usage. Estimates do not equip keys or replenish lockpicks.

### Heists

One completed heist earns one count credit. Failures retain the current stage and stopping resets it. Only the matching active heist contributes partial progress, and only to the first completion. The forecast uses the native effective stage count and holds it fixed, including when a new reduction could unlock during the plan.

A successful action advances one stage or two on a skip, capped at completion. Each success awards ordinary loot once, including the finishing action. Completion adds one weighted reward, assumed to follow ordinary Fortune flooring and item doubling. The estimate works out the expected successful actions needed to finish, divides by effective success chance, and adds expected failure stun time. The displayed attempt count rounds up. Duration uses the unrounded expectation.

Heist GP forecasts include ordinary and completion rewards and round to the first whole completion whose accumulated expected value meets the target. Actual progress can reach the target mid-heist. Completion-item plans show the weighted chance per completed heist and have no completion timer.

### Recursive item acquisition

Ordinary and heist loot can supply production shortages as incidental sources. Each estimate uses the requested item's weighted quantity, the full table's weight and the effective reward gates. A heist with a completion contribution is budgeted in complete runs starting from stage zero. Stage loot alone can meet a target before completion. Random yields are expected values. For one missing item, the expected attempts are `1 / p`, where `p` is the probability of at least one qualifying item per attempt. Larger stacks and doubling do not shorten first-arrival time. Bulk requirements use expected yield. Conservative item estimates are unavailable.

Recursive branches share equipped and bank Lockpick balances. Each route budgets one pick per expected attempt, rounded up, including failed attempts. Banked picks require manual replenishment and actual usage can exceed the estimate. The planner keeps native access alternatives, including equipped reusable keys. It excludes time spent obtaining or equipping additional picks and leaves missing picks as external supplies.

Only excess of the requested item is credited for later branches. The planner does not plan acquiring Lockpicks as a route prerequisite, assembling or equipping keys, hypothetical equipment bonuses, projected byproduct reuse or new stage reductions. Standalone mastery item views still show odds without a timer.

## Agility

Master Planner supports the 24 v0.11.8 course-completion objectives for Arenas 1–4, Ashen Lands Trail, Dense Cave Trail and Torag Grounds Trail. The planner reads the exact course statistic and uses the native remaining completion count. It shows native unlock requirements, including map discoveries. Quest-only courses are excluded by structured requirements.

### Timing

Forecasts start at the first obstacle of a fresh course. The planner reads effective obstacle intervals, success, retry and skip chances from the live path. It holds current technique levels and other modifiers fixed. A failed obstacle restarts the course unless a retry keeps the same obstacle. On success a skip bypasses the next obstacle without spending its interval. A skip from the penultimate obstacle can finish the course. The solver accounts for repeat attempts and restarts without simulating gameplay.

Arena estimates have not been verified through live Arena gameplay. Paths with constructed shortcuts or unavailable effective inputs have no time estimate. Damaging failures are flagged where readable. Food, survival, interruptions and existing partial runs are outside this model.

### Entry costs

The model assumes a fresh run or restart requires an entry and an obstacle retry does not. Preservation rolls once per entry and covers the whole cost. The planner rounds expected paid entries up to a whole entry before multiplying by the cost, with a minimum budget of one full entry even at 100% preservation. Duration still uses the unrounded expectation. Actual consumption can be higher.

Entry rows show the nominal starting cost, current stock, and estimated requirements or shortages when available. Time spent obtaining entry supplies is excluded. The planner does not purchase tickets or model their acquisition.

### Arena Reward Tokens

Master Planner supports all five Arena Reward Token mastery objectives. The Arena selector uses native course definitions with a matching completion reward and retains locked Arenas with their prerequisites. Installed base token rewards for Arenas 1–4 are 22, 37, 108, and 206 per completion. The planner matches the effective completion row to the native token ID and uses its quantity. Missing or ambiguous effective rows remain untimed.

The estimate assumes mastery credits actual awarded tokens, including doubled rewards. The effective quantity includes applicable quantity modifiers. The forecast applies the separate doubling chance once, then divides native remaining mastery progress by expected tokens per completion and rounds up to whole completions before forecasting time and tickets. Banked tokens do not count toward the objective. Arena reward estimates remain unverified in live gameplay. Technique levels, timed rewards, and shortcut construction remain outside scope.

### Agility Marks

Master Planner supports all six Agility Mark mastery objectives. Eligible paths have a native Mark obstacle-reward definition. The planner reads the matching effective path reward row and effective doubling and retention stats. Missing or ambiguous values leave the estimate unavailable. On opening, the selector prefers the shortest available forecast among unlocked paths. Manual choices survive refresh. Locked paths remain visible with their prerequisites.

The forecast starts fresh, with no pending reward, and holds technique levels and modifiers fixed. A completion can place a reward on the next run. Placement is assumed uniform across the ordered path obstacles. Passing or skipping the assigned obstacle collects it, including on runs that fail later. An earlier failure loses the reward even when the obstacle is retried, unless Ko retention applies. A retained reward stays on its assigned obstacle across retries and restarts.

The estimate uses each placement's probability of collection before the next completion. It counts the initial run needed to seed a reward and stops at the final collection. Prefer native placement-specific quantities. If the native obstacle row is absent or repeats the path quantity, use the attributable Jumping bonus when Jumping level meets or exceeds effective obstacle difficulty, regardless of the obstacle's technique. Account for contributions already represented in the path row. Apply the flat bonus before the percentage quantity modifier and rounding, with doubling applied once after collection. If the modifier calculation cannot be reconciled with the effective path row, the estimate is unavailable.

The forecast rounds up the number of collections using the expected quantity weighted by placement and collection chance. It does not model the full distribution of mixed quantities and doubled awards. Entry supply budgeting follows the shared course model. Banked Marks do not reduce the objective.

### Technique progression

A selected-path forecast tracks technique progression. It reads overall Agility XP and all five technique XP tracks, including current XP, native thresholds, and caps. It uses the path's effective overall award and its native technique award map. Whole completions advance all unlocked tracks together. A level or unlock crossed by a completion affects subsequent runs. A track stops receiving projected XP once capped. Any overshoot on the crossing completion is retained in the snapshot.

The forecast evaluates the selected course's structured requirements and display conditions. It projects typed Agility and individual technique level gates and carries other conditions forward at their current truth values, including external prerequisites and OR alternatives. It does not simulate finding maps, paying entry costs, building shortcuts, spending supplies, or unlocking equipment. Paths with paid entry or built shortcuts are outside this selected-path technique model.

The reader subtracts only attributable, currently applied technique bonuses from the raw retry, skip, interval, and trap success inputs. The engine then applies qualifying bonuses once per obstacle, using effective difficulty and the projected technique levels. It reconstructs non-trap success using the MI2 Calculator Mechanics Guide's technique formula and compares all reconstructed values with native current obstacle values before forecasting. It models percentage interval changes from the base duration and clamps projected chance totals to their supported ranges. Unreconciled or unreadable data leaves a path unavailable. Equipment and unrelated modifiers remain fixed. Jumping's Mark quantity bonus is outside technique timing.

Exact threshold transitions and modifier attribution during gameplay remain incompletely verified.

#### Adaptive course selection

Recommended routes also forecast sequences of courses. It reevaluates eligible, reconciled paths after each whole-course batch reaches an XP threshold. Course awards credit overall and secondary XP simultaneously. Typed level gates can open a technique or path, and the search can take an overall-XP bridge before productive training. External unmet conditions remain in force. The model accepts explicit level-gated cap increases and can bridge to those gates. The installed definitions and public APIs expose current and defined technique caps, but no verified overall-Agility-to-cap rule. Native snapshots therefore retain current caps.

A bounded search compares alternative course sequences and retains a completed route when available. It may discard a faster alternative, so recommendations are not guaranteed globally optimal.

The planner uses this search for Recommended Route on the 25 individual technique objectives. The planner shows the first suggested course and path. A manually chosen path uses a selected-path forecast. Refresh reads the character's current progress and preserves that selection. The five combined technique objectives are excluded.

#### Overall Agility and Arena tickets

Overall Agility objectives may include Arenas when the player enables them. Recommended and manual routes estimate completion time independently of current ticket stock. Recommended Route compares free and paid courses by completion time. A route may continue using Arenas past the current bank balance.

The shared entry model includes restart charges and effective preservation. Expected paid entries round up per batch. The displayed stock comparison uses the total expected consumption and reserves full nominal entry stock at the start of each batch. At 100% preservation an entry still requires starting stock, even though its estimated consumption is zero. Actual consumption can vary. Completion time excludes obtaining additional tickets. Future ticket purchases and Night Sprint rewards do not contribute to stock. The success filter applies to free and paid paths, and paid routes with unreconciled stats or unknown preservation are unavailable.

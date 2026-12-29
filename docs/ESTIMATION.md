# Melvor Idle 2 mechanics and estimation

This reference covers native mechanics and Master Planner forecasts. The compatibility hotfix was inspected against Melvor Idle 2 v0.11.9-alpha.1 (executable file and product version 0.11.9.0), Godot 4.8 and Melvor Mod Loader 0.3.2. Continued compatibility with v0.11.9-alpha.6 was verified on December 17, 2026. Development live acceptance for V0.4.11 used v0.11.9-alpha.7. Mastery coverage figures retain the verified v0.11.8-alpha.1 baseline. Historical observations apply to the build and setup originally tested. Derived examples illustrate the stated inputs.

MasterPlanner V0.4.11 directly supports 1,617 of 3,253 assigned mastery objectives (49.71%). Another 96 Astrology objectives receive indirect support. Combined coverage is 1,713 (52.66%).

## Contents

- [General assumptions](#general-assumptions)
- [Production calculations](#production-calculations)
- [Agility](#agility)
- [Astrology](#astrology)
- [Beastcrafting](#beastcrafting)
- [Cooking](#cooking)
- [Crafting](#crafting)
- [Farming](#farming)
- [Firemaking](#firemaking)
- [Fishing](#fishing)
- [Fletching](#fletching)
- [Herblore](#herblore)
- [Hunting](#hunting)
- [Mining](#mining)
- [Runecrafting](#runecrafting)
- [Smithing](#smithing)
- [Thieving](#thieving)
- [Woodcutting](#woodcutting)

## General assumptions

Plans use remaining mastery progress. Existing finished items do not reduce objectives requiring new production or activity completions. Inventory is shared across preparation branches to avoid allocating the same supplies twice. Production material budgeting uses the selected calculation model described below. Where supported, the budget jointly models the stopping point for doubled output and whole-set preservation. Confidence targets and the requirement to fund the final craft are unchanged. Large or unsupported cases use bounded fallbacks. Expected preparation XP affects the timing forecast separately from confidence-based material requirements. Standalone gathering and other skill-specific estimates retain their own calculation methods; their conservative scenarios do not imply the production confidence targets.

Quest-only activities are excluded; ordinary locked alternatives retain their prerequisites. Missing effective statistics can make an estimate unavailable. Untimed acquisition, including combat, manual shop transactions and unsupported passive acquisition, is excluded from known durations. Thieving estimates food use and conditional lethal-hit exposure within its documented scope. Agility also estimates full-objective food requirements and lethal-hit risk where supported. Other gathering forecasts generally exclude survival. Temporary modifiers generally remain fixed unless a specific finite-supply model applies.

The mechanical references from [MI2 Calculator](https://mi2.ziboune.com/#home) inform parts of the model. Estimates use native effective statistics where available and retain assumptions where interactions cannot be verified.

Automatic consumable optimization compares a bounded set of eligible unassisted, owned and timed procurement alternatives, including compatible combinations and partial coverage. Preparation and final production share finite charges, materials and dependable surplus. Rejected alternatives release their allocations. Auroras are excluded from automatic comparisons, although their active effects can be reflected in the captured native statistics. Equipping and replenishing supplies are manual.

Supported level plans can reconsider activities at projected unlocks and when finite supplies deplete. They carry forward earned XP, remaining stock and relevant native action state. Only qualifying XP from timed preparation advances the target skill. Confidence-only reserves, reused stock and untimed acquisition grant no preparation XP. Other skills and acquisition unlocks are generally held at their captured state.

## Production calculations

### Shared mathematical foundations

Probabilities in formulas are fractions from 0 to 1. A bonus of five percentage points changes 6% to 11%. A 5% relative increase changes 6% to 6.3%. Use the specific native modifier order, scope and cap of each stat. Keep native effective values at full precision until the game or the model actually rounds. A displayed whole attempt count can coexist with a duration based on fractional expected attempts.

- **Weighted outcomes.** A positive weight $w_i$ in an eligible table with total weight $W$ gives conditional probability $w_i/W$. An independent gate with probability $g$ gives unconditional probability $gw_i/W$. Expected quantity is the probability-weighted sum of the resulting integer lots, including zero awards. Apply native rounding to each possible lot before averaging if the roll comes before rounding.
- **Independent doubling.** For eligible quantity $Q$ and independent doubling probability $d$, expected quantity is $Q(1+d)$. Any ineligible portion is added separately. The probability of any reward is unchanged when doubling only changes an already positive lot. Distinguish a mastery tally from item quantities, XP and the wallet even when they share an event.
- **Step timing.** If one tick performs one step and may clear one additional step with probability $s$ while two or more remain, expected performed ticks satisfy $E(0)=0$, $E(1)=1$ and $E(k)=1+(1-s)E(k-1)+sE(k-2)$ for $k\ge2$. For three steps at 10% skip, this gives 2.81 ticks. Multiply by the effective tick-rounded step interval for the fixed-setup expectation. Final-dose conditions and category eligibility are skill-specific.
- **Stopping at a target.** Let $N$ be the first attempt on which cumulative accepted output reaches the target. For a stock of $b$ complete input sets, the funded run needs at most $b-1$ paid sets before attempt $N$. The final attempt still needs a complete set. When output and whole-set preservation are independent, evaluate this event over the stopping distribution and the paid-set distribution. Cooking success can affect both quantities and preservation, so the joint model must account for that dependency. Expected duration and a material-confidence target answer different questions.

### Precision and stopping-time calculations

**Rounding rules.** Floor rounds toward negative infinity, ceiling toward positive infinity, and truncation toward zero. Thus $\lfloor-1.2\rfloor=-2$ while truncation gives $-1$. These operations can agree on positive quantities and still describe different native rules. A confidence reserve or a whole-action count may round up, while a duration can retain fractional expected actions until formatting. Avoid using displayed percentages or intervals as calculation inputs when full-precision stats are available. For example, rounding 0.000021 for display to five decimal places gives 0.00002. This illustrates display precision independently of any native display rule.

**Timer quantization.** Where a native timer uses nearest tick rounding, $k=\operatorname{round}(i/d)$ for configured interval $i$ and tick duration $d$ in the same units. Native midpoint ties are rounded to even. Quantize before multiplying by action count. A skill forecast that uses a scalar midpoint or models unquantized hit timing is an approximation even when the native timer itself is tick-based.

**Fixed reward lots.** For target $R>0$, lot $q>0$ and independent per-attempt success $p>0$, $m=\lceil R/q\rceil$ successful lots are required. Mean attempts are $m/p$. For independent doubling conditional on success with probability $d$, the payout is zero, $q$, or $2q$ with probabilities $1-p$, $p(1-d)$, and $pd$. Treat success and doubling in their proper roles when constructing this distribution.

**Discrete payout stopping.** Let $X$ be the nonnegative integer payout and $T_r$ the attempt count to reach remaining target $r$. Set $E[T_r]=0$ for $r\le0$. With fixed independent draws, solve $E[T_r]=(1+\sum_{x>0}\Pr(X=x) E[T_{r-x}])/(1-\Pr(X=0))$ for $r>0$. If all payouts are zero, there is no finite estimate. Completion by $n$ attempts is the event $X_1+\cdots+X_n\ge r$. Neither a mean payout nor a duration percentile substitutes for a separate material confidence calculation.

**Worked example — Magic Log and Cinder.** A base Magic Log burn lasts 18 s and yields 18 Cinder with probability 1%. For one missing Cinder, the first lot is enough. The mean is $1/0.01=100$ burns, or 30 minutes. The probability of at least one lot in $n$ burns is $1-0.99^n$. With no preservation, the minimum starting log budgets are 299 at 95% and 459 at 99%. Dividing one Cinder by the mean yield of 0.18 and rounding to six burns gives 1m 48s and is the wrong stopping-time estimate for this target.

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

Ordinary multi-stage crafts consume ingredients and roll preservation at final completion; internal steps and skips affect duration, subject to the applicable mastery credit rules. Herblore uses bottling ticks as ingredient and preservation opportunities, with preparation, heating and stirring time handled separately. Cooking failures consume ingredients unless failure preservation succeeds. Successful and failed attempts use their respective preservation chances; output and consumption must therefore be considered together. Verified Smithing preservation can cover the completion's entire cost transaction, including currency. Other currency preservation and special reward credit require evidence for the applicable action.

For supported fixed-quantity rewards, expected production time accounts for how many whole reward lots are needed, how often a reward occurs, and the chance of receiving two lots through doubling. This matters when a single drop would finish a small remaining target. Herblore estimates setup time separately from bottling time and can use an approximation for large or very rare targets. Variable rewards with unverified interactions retain their existing estimates.

### Recursive preparation and limitations

Each recipe uses its own effective stats. The planner budgets supported output and consumption variance, rounds preparation to complete batches, and allocates stock through one shared inventory ledger. It credits only surplus dependable under the budget, rather than treating average future preserved ingredients or doubled products as certain stock. Risk is allocated across distinct production batches to protect the whole supported plan; individual batch confidence is not automatically whole-plan confidence. Fixed shop and upgrade costs do not receive preservation discounts.

Automatic material recommendations compare eligible Fishing spots and supported production, gathering and shop routes for the remaining shortage. Each comparison uses the same available stock, GP and finite supplies. A route can combine bank-funded production through multiple recipe steps with acquisition of the residual shortage. Eligible shop purchases can compete on known time even when current GP is short. The plan shows required GP and the shortfall. Time to earn the missing GP is excluded. Preparation for shop item costs can count toward the estimate. Time spent making manual shop purchases is excluded. When no accessible timed route qualifies, a known accessible untimed source can take precedence over a locked route. When only locked routes qualify, the planner compares acquisition for the full remaining shortage, using supported Fishing unlock estimates in the comparison where available. Native prerequisites stay visible and unknown unlock or acquisition time is excluded from known durations.

Supported recursive output forecasts use the boosted reward distribution for the guaranteed charge prefix and the ordinary distribution after depletion. An acquisition can use more than one prefix when its slots deplete independently. Expected actions determine time and applicable preparation XP. To fund inputs, the planner separately bounds the number of attempts needed for the target output and reserves charges for those attempts. For partial coverage it divides the output risk across payout thresholds and phases, keeping the existing allowance for input risk. It leaves a complete input set for the last craft and does not count random excess as dependable stock. Step-triggered Smithing and Fletching potions need one charge beyond the covered steps. XP-triggered tools and completion-triggered rune bonuses retain their final applicable reward.

Supported single-product Smithing and Crafting routes use this confidence calculation, as do supported Fletching, Runecrafting, Herblore and Firemaking reward phases. It can also bound finite Fishing payouts and Mining output when one hit guarantees a break and the target is an ordinary rock product. Where keeping a modifier longer would lower the target payout, a guaranteed early-depletion prefix cannot prove the budget. The planner retains the existing fallback in those cases and for unsupported outcomes, including variable-hit Mining and stateful Hunting and Thieving loot. Woodcutting retains its per-cut floor where available. Cooking retains its success-phase budgets and Beastcrafting its supported preservation budgets. If the required charges cannot remain reserved after funding the ingredients, use the applicable fallback. These recursive budgets do not replace the primary objective's skill-specific budget. No Preservation or Doubling still excludes the bonus.

Preparation time reflects the selected material budget and supported finite phase timing. Expected production time uses the applicable effective bonuses and depletion phases for the objective. The combined duration can change with the selected budget and does not express a completion-time percentile.

Where a material budget falls back, its estimate may fall short of the selected confidence target. Timing exclusions appear beside Total, Known total or the timing card the plan displays. Material symbols distinguish sufficient, short and unknown quantities. Preparation branches expand to show nested requirements and source choices. Firemaking, Cooking and Smithing level plans show actual owned quantities when banked materials are excluded, while the forecast leaves that stock unallocated.

## Agility

### Native mechanics and mathematical examples

**Native code and definitions.** Native entry checks require the full ticket balance before preservation is rolled. A new run or restart requires a new entry. Preservation covers the whole debit, and a retry at the same obstacle does not charge another entry. Native completion awards the effective fixed token lot without a doubling roll. Overall Agility XP and technique XP are separate tracks.

**Arena definitions**

| Arena | Agility level | Obstacles | Tickets per entry | Base tokens | Base Agility XP |
|---|---:|---:|---:|---:|---:|
| 1 | 20 | 6 | 5 | 22 | 96 |
| 2 | 40 | 7 | 10 | 37 | 236 |
| 3 | 70 | 8 | 20 | 108 | 1,012 |
| 4 | 90 | 10 | 25 | 206 | 2,009 |

Each Arena has one Advanced Path and no technique XP. The native Agility shop sells tickets for 750 GP each from level 20. The Night Climb, Moonlight Dash and Midnight Escape reward boxes can drop 1–5, 5–15 and 25–50 tickets, respectively. These are acquisition sources from the definitions. The forecast excludes ticket acquisition time and future purchases or drops.

**Derived.** For obstacle success probability $p$, conditional retry probability $r$, destination obstacle skip probability $s$ and tick-rounded attempt interval $t$, let $e=1-(1-p)r$. The expected local time is $t/e$, and the probabilities of advancing one or two obstacles are $p(1-s)/e$ and $ps/e$. A skip uses the next obstacle's chance and bypasses its interval. A skip over the final obstacle completes the run. Quantize each effective interval to the nearest native 60 Hz tick with midpoint ties rounded to even before accumulation. Working backward from the finish gives mean entry time $A$ and completion probability $C$. For fresh entries, the mean time and entry count per completion are $A/C$ and $1/C$ when $C>0$. A 4 s obstacle at 80% success and 50% retry takes 5 s per completion on average.

### How Master Planner estimates it

Master Planner supports the 24 v0.11.8 course-completion objectives for Arenas 1–4, Ashen Lands Trail, Dense Cave Trail and Torag Grounds Trail. The planner reads the exact course statistic and uses the native remaining completion count. It shows native unlock requirements, including map discoveries. Quest-only courses are excluded by structured requirements.

#### Timing

The forecast starts fresh unless it can identify a funded active entry on the matching opening course. It credits that entry once and starts from its captured obstacle. For the first attempt it uses the remaining native ticks when readable. Any subsequent retry uses the full effective interval. Later entries use the usual admission and timing rules. Paths with constructed shortcuts or unreadable effective inputs can remain untimed. Interruptions are outside the model. Agility food and lethal risk are forecast separately from route timing.

#### Entry costs

The ticket budget targets 95% supply confidence across the entire forecast under the model. It carries the starting balance through restarts, whole-entry preservation and changes in entry cost. Every unfunded admission needs its full nominal cost before any possible debit, even at 100% preservation. Equivalent forecast batches share one distribution. When bounded evaluation cannot compute the minimum, the tooltip identifies a conservative upper bound or unavailable estimate. Expected duration is evaluated separately, so ticket shortages do not disqualify a timed route.

For v0.11.9-alpha.1, reconstruct obstacle intervals from native flat and percentage modifiers, floor to whole milliseconds, then round to native ticks. Keep Aurora in the captured effective stats. Native Agility attempts are sub-actions and course completion does not emit a qualifying Aurora charge event. The planner does not project Aurora depletion from these events.

#### Arena Reward Tokens

All five Arena Reward Token objectives use native remaining mastery progress and the matching effective fixed lot. Divide the remaining target by that lot and round up to whole completions. Banked tokens do not reduce the objective. Missing or ambiguous rows remain untimed. The default selects the fastest eligible unlocked Arena with an available estimate. Locked choices show prerequisites, and manual Arena and Mark choices persist within the character session.

#### Agility Marks

Master Planner supports all six Agility Mark mastery objectives. Eligible paths have a native Mark obstacle-reward definition. The planner reads the matching effective path reward row and effective doubling and retention stats. Missing or ambiguous values leave the estimate unavailable. On opening, the selector prefers the shortest available forecast among unlocked paths. Manual choices survive refresh. Locked paths remain visible with their prerequisites.

The forecast starts fresh, with no pending reward, and holds technique levels and modifiers fixed. A completion can place a reward on the next run. Placement is assumed uniform across the ordered path obstacles. Passing or skipping the assigned obstacle collects it, including on runs that fail later. An earlier failure loses the reward even when the obstacle is retried, unless Ko retention applies. A retained reward stays on its assigned obstacle across retries and restarts.

The estimate uses each placement's probability of collection before the next completion. It counts the initial run needed to seed a reward and stops at the final collection. Prefer native placement-specific quantities. If the native obstacle row is absent or repeats the path quantity, use the attributable Jumping bonus when Jumping level meets or exceeds effective obstacle difficulty, regardless of the obstacle's technique. Account for contributions already represented in the path row. Apply the flat bonus before the percentage quantity modifier and rounding, with doubling applied once after collection. If the modifier calculation cannot be reconciled with the effective path row, the estimate is unavailable.

The forecast rounds up the number of collections using the expected quantity weighted by placement and collection chance. It does not model the full distribution of mixed quantities and doubled awards. Entry supply budgeting follows the shared course model. Banked Marks do not reduce the objective.

#### Technique progression

A selected-path forecast tracks technique progression. It reads overall Agility XP and all five technique XP tracks, including current XP, native thresholds, and caps. It uses the path's effective overall award and its native technique award map. Whole completions advance all unlocked tracks together. A level or unlock crossed by a completion affects subsequent runs. A track stops receiving projected XP once capped. Any overshoot on the crossing completion is retained in the snapshot.

The forecast evaluates the selected course's structured requirements and display conditions. It projects typed Agility and individual technique level gates and carries other conditions forward at their current truth values, including external prerequisites and OR alternatives. It does not simulate finding maps, paying entry costs, building shortcuts, spending supplies, or unlocking equipment. Paths with paid entry or built shortcuts are outside this selected-path technique model.

The reader subtracts only attributable, currently applied technique bonuses from the raw retry, skip, interval, and trap success inputs. The engine then applies qualifying bonuses once per obstacle, using effective difficulty and the projected technique levels. It reconstructs non-trap success using the MI2 Calculator Mechanics Guide's technique formula and compares all reconstructed values with native current obstacle values before forecasting. It models percentage interval changes from the base duration and clamps projected chance totals to their supported ranges. Unreconciled or unreadable data leaves a path unavailable. Equipment and unrelated modifiers remain fixed. Jumping's Mark quantity bonus is outside technique timing.

For a non-trap with an associated technique, the reconstructed success is $0.95^{\max(0,D-L+1)/2}$, where $D$ is effective difficulty and $L$ is the applicable technique level. Without an associated technique the reconstruction uses 60%. At $D=20$, level 20 gives about 97.47% and level 21 gives 100%. Using the MI2 Calculator technique formula requires reconciliation against the current native wrapper. Eligible threshold bonuses apply when the contributing technique is unlocked and its level meets or exceeds $D$. Subtract its already-attributed contribution before projecting it again. For traps, clamp reconstructed base plus eligible flat success bonuses to the native trap cap. Clamp retry and skip to [0,1]; apply eligible interval percentages to base interval. Exact threshold transitions and modifier attribution during gameplay remain incompletely verified.

##### Adaptive course selection

Recommended routes also forecast sequences of courses. It reevaluates eligible, reconciled paths after each whole-course batch reaches an XP threshold. Course awards credit overall and secondary XP simultaneously. Typed level gates can open a technique or path, and the search can take an overall-XP bridge before productive training. External unmet conditions remain in force. The model accepts explicit level-gated cap increases and can bridge to those gates. The installed definitions and public APIs expose current and defined technique caps, but no verified overall-Agility-to-cap rule. Native snapshots therefore retain current caps.

A bounded search compares alternative course sequences and retains a completed route when available. It may discard a faster alternative, so recommendations are not guaranteed globally optimal.

The planner uses this search for the 25 individual technique objectives. A manual course uses the selected-path forecast. The five combined technique objectives are intentionally excluded.

##### Overall Agility and Arena tickets

Overall Agility objectives may include Arenas when the player enables them. Recommended and manual routes estimate completion time independently of current ticket stock. Recommended Route compares free and paid courses by completion time. A route may continue using Arenas past the current bank balance.

Both overall and individual technique plans use Suggested Route. Each expandable stage shows the course, level range, estimated completions and duration, with course-specific success requirements inside. Equivalent adjacent stages are combined. Manual selections persist across refresh and reopening within the character session. Forecasts keep their prior result visible and can deliver a valid captured result while training continues. Selection uses the displayed course identities. Changes to selection or planner lifecycle invalidate obsolete work. The search retains a complete viable fallback and may try a fixed course from the opening state if the greedy continuation stalls. A search limit can leave a forecast unavailable. Arena inclusion remains opt-in for each overall level objective, and the strict 100% success filter still applies.

Agility compares the current loadout and eligible equipped, banked and timed procured potions, utility items and modifier-bearing foods. Compatible slots spend independently on attempted obstacles. Skips do not spend charges. Food spends only when eaten. The planner carries effective damage, health and remaining food through the route and estimates full-objective healing separately from the interval of modifier coverage. Procurement is included in total time. When proposed food is obtained, the planner reforecasts healing and modifier coverage and requires the revised demand to be funded before recommending the candidate. The selected ordinary food remains a healing option.

Agility can compare training a technique first when it would make a later course more reliable. Training credits the Agility and technique XP earned along the route, along with qualifying completions and rewards. Mark credits during whole-course training use expected yields. The planner compares the complete route, including obtaining supplies, and carries food, consumable and Arena ticket requirements through the training and remaining objective.

Guaranteed paths account for depletion at obstacle boundaries. Stochastic courses and Marks use expected phase and damage estimates. The lethal-hit warning identifies modeled risk before auto-eat and does not predict retries after a lethal stop or equipment-loss costs. Arena entry budgets and existing acquisition limits remain in force. Auroras are excluded from automatic comparison.

## Astrology

### Native mechanics and mathematical examples

**Native.** Knowledge is fractional and cumulative per constellation. Native gain is $g=\max(0,(K_0+F_K)(1+P_K))$, with base gain $K_0$, flat Knowledge $F_K$ and percentage total $P_K$. For base interval $I_0$, flat interval $F_I$ and percentage total $P_I$, the configured interval is $\lfloor(I_0+F_I)(1+P_I)\rfloor$ milliseconds before tick quantization. Crossing a Knowledge threshold earns access to a minor slot. Actually unlocking a node advances the applicable mastery objective. A major slot is earned for each four minor nodes unlocked, subject to node requirements. Native primary, secondary and display requirements can gate access. Studying also awards effective Astrology XP. Effective snapshots include unlocked modifiers. The native definitions give Super Astrology Potion P2-B −3% study interval, +8 percentage points item doubling, and +25% relative event chance for Starfall and Golden Starfall. The finishing study retains the interval effect of the last charge. Independent live potion depletion evidence remains open.

**Derived.** For current Knowledge $K$, next unearned threshold $T$ and effective gain $g>0$, use $n=\lceil(T-K)/g\rceil$ whole studies if $K<T$. Let $i$ be effective interval in milliseconds and $d=1000/60$ ms per native tick. Round $i/d$ to the nearest integer using the native midpoint rule (ties to even). The ETA is $((n-1)\operatorname{round}(i/d)+r)d$, with $r$ the active timer remainder in ticks for the selected constellation or one full interval otherwise. At displayed 2.76 s the native interval is 166 ticks, or about 2.7667 s. Over approximately 5,479 studies this adds roughly 36.5 s compared with using 2.76 s directly. Use the underlying values, since display rounding can also change the calculated study count. An unspent slot does not remove the next unearned threshold.

### How Master Planner estimates it

The selected constellation's Minor Nodes panel can estimate time to the next Knowledge threshold. The estimate uses effective Knowledge per study, native tick-rounded timing and the remaining time on the active study when applicable. It stays visible while a threshold remains, including when a slot is unspent. Players still unlock nodes manually.

Six Astrology level plans start with the best effective XP rate and reevaluate eligible constellations at level unlocks and expected potion depletion. At each of those checkpoints, including the start, the planner also checks whether finishing with an eligible constellation takes less time once whole studies are counted. Secondary requirements and optional node bonuses use current values. The forecast compares unassisted studies with equipped, banked and timed procurement of Super Astrology Potion P2-B, including partial coverage. It applies slot preservation to expected coverage and uses the ordinary tick interval after depletion. The planner compares preparation plus study time and retains the faster complete route. Item doubling and event bonuses do not contribute to level timing. The Knowledge ETA continues using the native opening rate and timer remainder. Global node, event and pet objectives remain outside direct planner support.

## Beastcrafting

The shared step-artisan level search can change recipes at projected unlocks and at whole-craft checkpoints near expected depletion when a consumable changes timing, XP or ingredient preservation. Each route carries remaining supplies and earned XP forward and includes preparation time. These checkpoints are bounded estimates. Output-only bonuses do not add an XP or timing checkpoint on their own.

### Native mechanics and mathematical examples

**Native and live.** Subcategory step objectives credit the recipe's native base steps once per completed recipe. Effective steps, skippable steps and doubled output change execution or quantity. The completed goal stops accepting further progress. One recorded Shield completion credited four mastery steps despite a skip and doubled output. XP is awarded at completion. Ingredient preservation and output doubling follow the shared artisan path. P1-A adds five percentage points of skip chance, consumes on performed eligible steps subject to separate slot preservation and retains the effect on the final charged step. Other tiers do not have equivalent live depletion evidence.

**Derived.** With $b$ base steps and $N$ completed recipes, credit is $Nb$ before the objective cap. A four-base-step Shield needs $\lceil368/4\rceil=92$ crafts for 368 remaining steps. Use effective steps and the shared execution recurrence for production duration.

### How Master Planner estimates it

Level plans cover 10, 30, 60, 80, 92 and 99. They project eligible recipe unlocks, compare complete routes with preparation and estimate progress from banked supplies. Step and Gold Pieces recommendations compare eligible recipes using preparation and production time. Each completed recipe credits its base steps toward step mastery. Skips and effective step modifiers affect timing, while doubling affects item output. All six equipped Beastcrafting potions are modeled through depletion. In order from P1-A, P2-A and P2-B to their Super variants, step-skip bonuses are 5, 10, 5, 10, 20 and 10 percentage points. Ingredient preservation bonuses are 0, 0, 5, 5, 5 and 15 points. Regular P1-A and P2-A consume only on performed steps of recipes with at least two effective steps. The other four consume from one effective step. Slot preservation is separate from ingredient preservation. The final dose can affect its step-skip roll and expires before completion preservation under the shared artisan ordering. Material budgets reserve a full final input set and credit only preservation supported by the guaranteed charge prefix. Recursive preparation shares the charge balance and may reduce coverage. Automatic comparisons evaluate unassisted, equipped, banked, and timed acquisition routes for one potion at a time, including partial coverage. The comparison uses total preparation and production time and retains the completed route unless a faster supported plan is found. Herblore preparation can use recursively acquired ingredients. Level plans credit expected Beastcrafting XP from timed potion preparation before recalculating training and eligible unlocks. Extra confidence reserves add no XP. The bounded search retains external prerequisites and existing acquisition limits, including unavailable GlowSpore and untimed container or combat sources.

Eligible direct dungeon completion rewards can be used as untimed material sources. Their reward chances are separate from chest-opening odds. Locked production routes can retain conditional ingredient estimates when their requirements and rates are readable. Ordinary material acquisition still prefers accessible sources.

## Cooking

### Native mechanics and mathematical examples

**Native and live.** A successful cook awards the effective recipe XP once. Failed cooks award none, and doubling changes the output lot rather than XP. Success and failure use distinct whole-set preservation chances. Toolbelt charge preservation is separate. Supported Rabbit Oven Mitts and P1-A have recipe eligibility, including observed charges on both successful and failed eligible attempts. Rabbit Oven Mitts grant +30 proficiency to Basic, Intermediate and Advanced recipes; eligible consumption was observed on Cod Sushi and Sea Bass, including failures. Cooking Potion P1-A grants +15 proficiency on Basic recipes only. While both apply the flat contributions add, subject to their independent charge balances and preservation. Dragonrune Skillet grants +30 proficiency and −3% interval with no recipe-category filter. Its item-gain trigger is a native definition. Actual failure, multiple awards and depletion with the skillet remain unverified.

**Derived.** For effective proficiency $P$ and difficulty $D$, the reconciled success formula is $\min(1,(69+P)/(69+D))$. At $P=218$, $D=261$, it gives 86.97%; one proficiency point gives 87.27%. With success probability $s$ and preservation $p_s$ on success or $p_f$ on failure, the paid-set probability is $s(1-p_s)+(1-s)(1-p_f)$. When failure has greater preservation, a higher success rate can increase the proportion of paid attempts. Confidence budgets also depend on how many attempts are required. For an effective award of 122.96 XP, ordinary and doubled Cod Sushi lots still award 122.96 XP per successful cook.

### How Master Planner estimates it

Level plans cover 10, 30, 60, 80, 92 and 99. Successful cooks award effective recipe XP once; failed attempts award none, and doubled output does not award extra XP. The planner uses native current XP, thresholds and cap, retains excess XP across levels and projects the observed one-point proficiency increase per Cooking level. Effective success is modeled as `min(1, (69 + proficiency) / (69 + difficulty))` for reconciled recipes. Other modifiers stay at their captured values unless supported finite supplies apply. New Cooking-level unlocks can become eligible; external requirements retain their current state.

Recommended Route compares eligible complete preparation and cooking times using shared supplies, retaining a complete baseline when available. Manual recipe choices and ordinary locked alternatives remain available. The six gold-value objectives compare complete estimated times for eligible recipes; existing finished stock does not count toward newly earned value. The search is bounded and does not guarantee the fastest possible route.

Recursive Cooking preparation can contribute projected XP before training steps. Credit a lower bound on successful cooks required to produce the assigned shortage, allowing for maximum eligible doubled output. During initial consumable procurement, the planner instead uses expected successful cooks from the timed acquisition estimate. For expected attempts A, effective success probability p and effective XP per successful cook x, the preparation credit is A × p × x. The remaining training route starts at the resulting XP, accounts for projected Cooking unlocks and rechecks supply requirements against the updated inventory. Banked materials, reused surplus, failures and additional confidence-budgeted attempts do not earn projected XP. Preparation duration still uses captured effective stats. Ingredient budgets account for success and failure preservation, including a complete input set for the final attempt.

Cooking production and level plans compare unassisted routes with owned, acquired and partial coverage for Rabbit Oven Mitts and all six Cooking potion variants. Mitts and one compatible potion can be used together and deplete independently. The level route search can change recipes after the first whole successful cook that reaches an estimated depletion point. It carries the XP and remaining stock forward and compares total time including preparation. The planner retains a complete unassisted candidate when available and compares a bounded set of routes. Preparation, expected production time and confidence-based ingredient budgets reflect the eligible phases and separate preservation rates on successful and failed attempts. Slot preservation can extend actual charge coverage. Unreconciled modifiers can limit estimates, and Dragonrune Skillet depletion remains unverified. Live research has not independently established every natural unlock or final-dose interaction.

Eligible Hunting dependencies compare trap setups using both trap preparation and hunting time. Split acquisition rows show shared stock once.

The bank-only forecast estimates progress possible from current banked materials, including supported craftable intermediates. Excluding banked materials excludes them from the target calculation, while the actual owned quantities remain visible. The expandable route displays level ranges and successful cooks; the estimated time includes failed attempts. Consecutive identical activities and matching material branches are combined for display without altering calculations.

Recommended Route starts timed and bank-only forecasts from fresh allocations. The bank-only search compares supported assisted and unassisted routes and retains the higher reachable XP, using time to break ties.

## Crafting

### Native mechanics and mathematical examples

**Native and live.** Ordinary completion mastery credits one completed recipe. Item and GP objectives use accepted eligible output, with GP credit at native base sell value. Progress and XP are separate from the ingredient and output rolls. In the observed P1-A setup, step skip went from 6% to 11%. Single-step Leather and Sapphire spent no doses. Eligible multi-step actions used native slot preservation, separate from ingredient preservation. Astral Jewellery keeps its native unlock gates. It may depend on sources that cannot be fully timed.

**Derived.** Four completed crafts yielding one item each at base sell value $v$, with a single doubled craft, give four completion credits, five items and $5v$ item-based GP. Each completion earns its effective XP once. Use the shared step recurrence for effective execution. Crafting supports all six equipped potions and one equipped Antler Chisel. The P1-A/P2-A/P2-B variants add 5/10/5 percentage points of step skipping; the Super P1-A/P2-A/P2-B variants add 10/15/10 points. P2-B and all three Super variants add 10 points of ingredient preservation for Traps; Super P2-B also adds 20 points for Crafting Gems. The first five variants consume on performed steps of recipes with at least two effective steps, while Super P2-B requires one. Modifier eligibility is independent of charge consumption, so single-step trap preservation can persist while a dose remains equipped. Elk and Caribou Antler Chisels add 4 and 6 points of doubling and consume after positive Crafting XP. The shared artisan ordering retains the final potion dose for step skip, removes it before the completion preservation roll, and retains the final Chisel for output doubling. Charge preservation is independent for the two slots. Crafting P1-A is independently live observed; the other native-defined and shared artisan interactions are modeled and regression validated, with direct live verification of combined Chisel depletion pending.

### How Master Planner estimates it

Level and completion plans use shared artisan timing. Recipe and GP recommendations compare complete acquisition and crafting time. Bank-only routes can include dependable intermediate products.

For Crafting material reservations the model credits a guaranteed preservation prefix. With $N$ planned crafts, $s$ effective steps and $q$ potion doses, at most $\min(N-1,\lfloor(q-1)/s\rfloor)$ preceding crafts are certain to retain the potion on their reward roll if it consumes and can run out. All $N-1$ preceding crafts qualify when consumption is ineligible or slot preservation is guaranteed. Reserve one complete input set for the final craft. For confidence budgets the assisted and ordinary paid-input counts use separate risk shares; if recursive preparation consumes potion charges, the planner conservatively reprices the materials at ordinary rates. Output timing uses the shared bounded independent finite-supply model. Larger stochastic depletion remains approximate. Automatic Crafting recommendations compare current, ordinary, equipped and banked, timed acquired and partial supply configurations across the six potions and the two compatible alternative Chisels. Compare complete preparation and production durations, including intermediate bank-funded amounts and nearby lower recipe output-lot quantities. Retain the completed incumbent on losses or ties within the bounded search. Evaluate actual applicable modifiers and share ingredient and consumable allocations. Timed Crafting ingredient production during consumable preparation contributes expected Crafting XP before remaining level progression and projected unlocks; extra confidence reserves contribute no XP. Existing GlowSpore and untimed container acquisition limits apply.

## Farming

### Native mechanics and mathematical examples

**Native.** Purchased herb patches have independent growth timers. The eight ordinary herbs have base lot 100 and base cost two seeds. The native level and base growth pairs are Penril (5, 2 h), Sourweed (15, 3 h), Mantalyme (25, 4 h), Nomel (35, 5 h), Oxilyme (50, 6 h), Sporlyle (65, 7 h), Larx (75, 8 h) and Barrentoe (90, 9 h). Verify the individual native access gate when planting. Maturity freezes the harvest lot; growing crops use their actual applied compost. Disease and pests reduce yield, with a minimum of one retained on the inspected herb path. Harvest doubling and whole-set seed preservation are separate. No crop failure, seed return or regrowth was identified on that path. The harvest-action counter counts positive harvests. For example, three positive harvests add three to the counter regardless of their total item yield.

| Compost | Yield modifier | Other effects |
|---|---:|---|
| Compost | +40 percentage points | — |
| Super Compost | +45 percentage points | — |
| Ultra Compost | +60 percentage points | — |
| Coalmpost | +50 percentage points | +50% Farming XP, +50 percentage points growth interval |

Apply one compost per crop, with a separate compost preservation opportunity. Free manual watering adds 15 disease protection once per eligible crop. Compost itself has no disease or pest protection. Watering and applied compost persist during the crop and clear when empty. Temporary protection can alter live yield. Native offline growth is established, while exact offline reconciliation and Farmhand automation remain outside this model.

**Derived.** A 100-base-lot crop with +45 percentage points from Super Compost and no other modifiers or losses gives 145 before doubling. Three equivalent free patches can start three crops concurrently. A growing unrelated crop occupies its patch until it matures and is harvested.

### How Master Planner estimates it

Existing Herblore plans can estimate acquisition of eight ordinary herbs using owned patches. They use frozen harvest amounts for ready crops, allow growing crops to finish, and account for manual watering and each patch's selected compost on future plantings. Passive growth can overlap other preparation when supplies and dependencies allow. Required Materials shows harvest, seed and compost needs. Known totals exclude untimed supply acquisition and training needed to unlock crops. Forecast future plantings from persistent profiles with eligible manual watering and the selected compost per patch. Budget full seed and compost costs and dependable undoubled lots, without crediting temporary potion benefits or unfunded protection. Reserve owned patches, inputs and surplus once across dependencies. Preserve unrelated standing crops until mature and harvested, and preserve frozen ready lots. Other Farming products and Ranching remain outside this forecast.

## Firemaking

### Native mechanics and mathematical examples

**Native.** An eligible completed burn can spend or preserve its full input set, award ordinary products and credit effective Firemaking XP. Burn-count mastery uses the completed action. Item mastery credits accepted quantities. Live ordinary burns corroborate fractional XP and equal XP with preserved inputs. For base 33 and +4%, the effective Willow award is 34.32 XP. A Mithril Lantern unlock at 39→40 was observed. Independent lantern and Prayer XP awards, and XP on an observed doubled burn, remain unverified.

Ameria rewards use separate rolls on eligible completed burns, including preserved burns. They use the native timer wait, excluding ordinary item doubling.

| Unlock | Award | Chance per eligible burn | Base units per second |
|---|---|---:|---:|
| Ameria Major 3 | Meteorite Sightings Log | 0.01% | 30 |
| Ameria Major 3 | Starfall Sightings Log | 0.025% | 250 |
| Ameria Major 3 | Golden Starfall Sightings Log | 0.004% | 250 |
| Ameria Major 4 | Fireflies, Logs category only | 50% | 2 |

**Derived.** For base rate $q$ and tick-rounded native wait $t$ seconds, a successful event yields $\max(1,\lfloor qt\rfloor)$. At 8 s, a successful Firefly roll gives 16 and expected yield is 8 per eligible burn. The installed Bonfire shop entry has Firemaking 10 purchase and Firemaking 121 display requirements. Legitimate Bonfire access was not established in the inspected build.

### How Master Planner estimates it

Eligible ordinary Firemaking can supply Fireflies and the three Sightings Logs after the relevant Ameria unlock. These are separate rewards per eligible completed burn. Their lots depend on the native burn interval and are unaffected by ordinary item doubling. Preparation includes known log acquisition and applicable preservation. The forecast does not credit uncertain event rewards as dependable surplus or add support for event-observation objectives.

Firemaking supports 62 of 63 assigned objectives. Exact-burn plans keep the named log and count ordinary and preserved burns once. Item-reward goals use current mastery progress and count actual rewards, including eligible doubling. Recommended Route compares eligible, currently unlocked burn recipes using total estimated time, including acquiring missing logs. Manual choices and locked alternatives remain available. Bonfires are outside supported planning.

Level plans cover 10, 30, 60, 80, 92 and 99. They use current XP, native level thresholds and cap, effective XP per completed action, and whole actions. Excess XP carries across thresholds. The planner can compare fixed recipes with a stock-aware route that switches at eligible unlocks, when banked inputs run out, or after the whole burn that reaches expected consumable depletion. XP and shared balances carry into the next stage, and route comparisons include preparation. It includes eligible ordinary log, lantern and Prayer recipes when effective stats are readable. Unrelated prerequisites retain their current state. The search is bounded and may leave faster routes unexplored.

The banked-material forecast estimates how high you can level using current supplies, including intermediates you can craft from them. Purchases and outside acquisition are excluded from that forecast. It respects the selected calculation model. Turning off Use banked materials hides this forecast and excludes banked items from the target plan, while eligible shop purchases can still use your wallet. The preference is remembered for the current character session. Suggested Route shows level ranges, recipes and action counts in independently expandable stages. Total Materials consolidates preparation across the route. Consecutive identical activities are combined for display. Owned quantities remain visible when banked materials are excluded.

Live Willow burns confirmed fractional XP and equal XP on preserved burns. An observed Mithril Lantern unlocked with unchanged effective stats. Lantern and Prayer XP forecasts use the native calculated award. XP on those actions and during doubled rewards was not independently measured in the diagnostic capture.

Firemaking compares current, unassisted, equipped, banked and timed procured setups for all six Firemaking potions, Blackstone and Shadowflame Tinderbox. The compatible slots deplete independently. Preservation and ordinary rewards use the final charge. Firefly and Sightings payouts use the completed timer, and the next timer uses the updated stats. Material reserves retain the last input set and use guaranteed potion preservation for exact-burn and level plans. Level forecasts credit expected Firemaking XP from timed consumable preparation, excluding confidence-only reserves. Prayer-only jar effects and Bonfires remain outside automatic comparison.

For finite Firemaking item objectives, carry unfinished reward quantities across consumable expiry as a probability distribution. The remaining quantity stays in whole reward lots. An interval-only consumable changes the time spent in each phase while leaving the stationary expected burn count unchanged. Large mixed-reward comparisons outside the exact calculation allowance use a conservative reward envelope. Firefly and Sightings rewards still use the completed timer's payout and remain independent of ordinary product doubling.

## Fishing

### Native mechanics and mathematical examples

**Native and live.** Fish weighting uses the eligible table. A cast can have ordinary loot and special rewards. Catch-count credit counts a qualifying ordinary catch once, independent of lot doubling and extra specials. Completed Junk casts can award XP. GP mastery credits actual qualifying quantities at base sell value or applicable direct currency. Mixed special payouts of two and four units show that separate payouts can double differently. Native implementation establishes a separate second-special table roll.

**Derived and modeled.** A first positive award takes $1/p$ casts on average when its per-cast probability is $p>0$. The distribution below supplies that probability. GP forecasts use expected values for the joint payouts.

### How Master Planner estimates it

Catch counts, item yields and GP mastery use the same final catch distribution. An ordinary draw uses the effective fish chance multiplied by each fish's share of positive catch weights. Ordinary item and eligible catch-count timing uses the discrete payout distribution, including zero awards, applicable quantity ranges and ordinary doubling. For a single missing item, expected casts are the reciprocal of the probability of a positive qualifying award. Larger targets account for whole payouts and stop at the first award that meets the target; bounded approximations are used when exact evaluation is too costly. GP timing retains an approximate mean-value model because individual reward quantities vary. An expected cast uses the midpoint of the effective interval range. The conservative estimate uses the maximum interval and guaranteed rewards. It gives no credit for beneficial redraws, doubling or special duplication.

#### Priority and junk

For the v0.11.9-alpha.1 model, let $f$ be initial fish chance, $q$ Junk chance, $r$ Junk reroll chance, and $w_i$ a fish's normalized table weight. The ordinary fallback has fish mass $f+qr$ and Junk mass $q(1-r)$. A Junk reroll goes straight to the fish table. With Priority Fishing, keep an initial priority hit of probability $k=f w_p$. On other outcomes, run the ordinary fallback, so fish $i$ has probability $(1-k)(f+qr)w_i$ plus $k$ if it is the priority fish. Final Junk probability is $(1-k)q(1-r)$. Unavailable or unreconciled inputs can leave the estimate unavailable.

#### GP mastery

Converted Junk values the actual awarded lot, including quantity modifiers and applicable doubling. A one-unit lot at 5 GP base value and a 13.8× conversion contribution is 69 GP, or 138 GP with both matching contributions. These are definition-backed examples. They do not fix all casts to one unit. Special payouts have their own table rolls.

The native special table rolls separately from the final fish or Junk outcome. It orders effective chances ascending, retains native row order for ties and awards the first success. Ameria Major 1 permits a second independent table roll after the first success. The expected special value multiplies by the ordinary doubling factor and the effective second-special factor. Mixed doubled and ordinary special awards have been observed. Rare high-value items can make live completion times vary substantially. Quest-only spots are excluded and dedicated incidental-reward objectives remain deferred.

#### Finite bait

The final funded cast retains the bait effect. Readable preservation for the selected native bait extends expected coverage. Fractional preservation uses an approximate depletion boundary. Supply reservations and conservative forecasts still require full-dose funding. Reconciling native baited and unbaited statistics remains necessary. Shares of bait are allocated across dependencies, and rejected routes release their reservations.

Stocked-bait forecasts require reconciled effective baited and unbaited statistics. Selected bait with zero stock uses ordinary rates. The planner does not change the native selection.

Fishing mastery plans default to Recommended Bait. The selector offers None and the compatible native bait list, with current stock beside each bait. A manual choice persists across refreshes and compatible Fishing spots while the window stays open. With a manual bait choice, eligible procurement may extend coverage when it improves the complete forecast; None removes the bait contribution. The planner never changes the game setting.

Alternative bait forecasts remove only attributable native modifiers and apply the planner bait's structured bonus against the same live totals. Chance changes must reconcile with the native fish, junk or special reward values. Unreconciled effective values or unsupported modifier definitions leave the affected forecast unavailable. The selector applies to catch-count, GP and level mastery. Level plans require stocked native and planner-selected bait to reconcile as reward-only. Ordinary XP and stock changes during calculation are picked up by the next refresh after the captured result renders. Supported recursive Fishing routes can compare finite bait and potion coverage, including compatible combinations, while preserving explicit bait choices and native Priority Fishing behavior. The complete parent forecast must improve, and the chosen bait and potions share stock with the rest of the plan. Unsupported routes retain their existing baseline behavior.

#### Fishing consumables

Native implementation establishes the effective fish chance as `clamp((base + flat) × (1 + increased), 0, 1)` and each special chance as `clamp(base + flat + base × increased, 0, 1)`. Each interval endpoint is `floor((base + flat) × (1 + percent))`; sort the endpoints after applying their individual modifiers. The expected interval is their midpoint.

One Fishing potion and one bait can be active together. Potion contributions are additive with other effective modifiers.

| Potion | Doubling chance | Relative special chance | Minimum interval |
|---|---:|---:|---:|
| P1-A | +5 percentage points | — | — |
| P2-A | +10 percentage points | — | — |
| P2-B | +5 percentage points | +10% | — |
| Super P1-A | +10 percentage points | +10% | — |
| Super P2-A | +10 percentage points | — | −8% |
| Super P2-B | +10 percentage points | +25% | — |

Basic Bait adds 3 percentage points to the flat fish chance before relative modifiers. Mackerel Bait adds 13.8 to the Junk-to-GP conversion multiplier. Glowfin Bait adds 20% relative special chance. Giant Fish Bait adds 8 percentage points of doubling chance. Each supply has its own preservation check. Examples of native preservation modifiers are Qimican Major 2 (+8 percentage points for potions), Ameria B1–B4 (+4 points each for bait) and Astral Silver Sapphire Amulet (+2 points for bait).

Every completed cast, including Junk, triggers one potion dose and one selected bait unit when equipped or stocked respectively. Fish, special rewards and XP precede potion consumption; bait consumption follows the cast handler. The final dose or bait unit therefore benefits the completing cast. The next interval is rolled after potion depletion, so Super P2-A loses its minimum-interval reduction immediately for the following cast. Special rewards are checked independently of fish or Junk. After the first ordered special reward succeeds, the second-special chance can cause a fresh roll through the same table, potentially selecting a different item.

Master Planner uses the equipped potion quantity and selected bait stock, reconstructing the four possible active-supply profiles from attributable native modifiers. Expected coverage uses the floor of stock divided by one minus preservation, with unlimited coverage at 100% preservation while stock is positive. The two supplies deplete independently. Ordinary fish timing retains the residual-target distribution across finite phases where computationally practical. Larger three-phase stochastic targets use a bounded-work expected-residual approximation; GP continues to use approximate mean reward values. Conservative forecasts use full-dose funding. Bait material reservations are based on funded units. Equipped potion doses and bait reservations are shared across recursive preparation and level stages using whole-unit accounting. Auroras are excluded.

Automatic consumable comparisons for catch-count, GP and level mastery consider ordinary Fishing, the current equipment, equipped and banked potion quantities, selected or recommended bait, and compatible potion/bait combinations. Eligible timed acquisition competes with owned and partial coverage using complete preparation and Fishing durations. For Cooking, Fishing, Woodcutting, Hunting, Thieving, Smithing and Mining, the bounded consumable comparison also evaluates intermediate quantities between owned stock and the amount that current bank ingredients can fund, including nearby lower recipe output-lot quantities. It prioritizes extensions of the fastest completed owned configuration, since producing every affordable dose can cost more time than useful partial coverage saves. Actual acquisition forecasts account for production outcomes and confidence reserves when pricing these candidates. Preparations share the available ingredients, stock and acquisition allocations; the proposed consumables are reserved until Fishing begins. Manual bait and spot choices take priority. The bounded search retains a completed incumbent when no faster supported estimate is found. For level objectives, expected XP from timed Fishing acquisition is credited once before remaining progression, including XP from Junk casts, and newly eligible spots and supply needs are recalculated from that checkpoint. Confidence-only material reserves, stock already owned, and untimed acquisition provide no preparation XP. Reward-only bait cannot improve the timing of an owned-supply level forecast.

Eligible Brewing, Cooking and existing timed production or Thieving acquisition routes may be considered where their inputs are accessible and their total time is supported. Seaweed and GlowSpore retain existing incidental-resource acquisition limitations, and untimed container contents are excluded from procurement comparisons. Bank potion refills and bait selection are manual. GP remains a mean-reward estimate and ordinary stochastic depletion retains the finite-phase approximations described above.

#### Skill-level objectives and recommendations

Level plans cover 10, 30, 60, 80, 92 and 99. Each completed cast awards XP once, including Junk catches; doubled output and special rewards do not grant extra cast XP. Use current native XP, thresholds, cap and effective award, with whole casts and excess XP carried across levels. Recommended Route compares eligible paths through Fishing-level unlocks with readable statistics and at consumable depletion points that change cast timing. It retains a complete baseline when available. Other prerequisites remain at their current state. The bounded search may leave faster routes unexplored.

Selected bait and equipped potion supplies apply across compatible steps until their respective modeled stock runs out. Recommended Bait compares eligible supplies and keeps an explicit manual choice. The expandable route lists spots, level ranges and cast counts, combining consecutive identical activities. Manual spot choices persist for the objective during the character session; ordinary locked alternatives retain their requirements. GP plans compare eligible spots and consumable configurations for the complete remaining GP target, including preparation and depletion phases. GP timing remains approximate.

## Fletching

### Native mechanics and mathematical examples

**Native and live.** Eligible multi-step Fletching recipes can skip an extra step. In observed Mithril Arrow production, P1-A added five percentage points of step skip and consumed on eligible performed steps. Single-step Arrow Shaft and Headless Arrow recipes did not consume it. Ingredient preservation covers the full set, separate from output doubling and toolbelt preservation. Item-output mastery depends on accepted quantity. A completion earns effective XP once.

**Derived.** For 4,094 Mithril Arrows with base output six, doubling 11%, whole-set preservation 4%, and four units of each ingredient per craft, the joint model needs 2,448 units of each ingredient at a 99.5% stage target. The estimated coverage is 99.64%, compared with 99.47% one set lower. No Preservation requires 2,532 at the same allocated target and No Preservation or Doubling requires 2,732. These inputs illustrate the model. Stage confidence is distinct from whole-plan confidence.

### Finite Fletching supplies

All six equipped Fletching potions consume on performed steps of recipes with at least two effective steps. The regular P1-A, P2-A and P2-B variants add 5, 10 and 5 percentage points of step skip. Super variants add 10 points. Regular P2-B and all Super variants add one base Arrow. Super P2-A also adds one base Bolt, and Super P2-B adds one base Javelin on the applicable recipes. Modifier eligibility is separate from consumption. The last potion charge can benefit its step, then expire before the product quantity is read. Elk and Caribou Antler Carvers add 4 and 6 percentage points of doubling, respectively. The reward is awarded before positive Fletching XP spends the Carver charge, so the final Carver charge can double the reward.

For supported activity, gold and level objectives, Fletching compares routes with no consumables, owned supplies and timed procurement, including partial coverage and compatible potion and Carver combinations. The comparison uses preparation and production time together. It checks how much useful coverage the character can make from banked ingredients before exploring more quantities and gives the fastest starting recipe the first consumable comparison. Stock is shared across the route. Expected Fletching XP earned preparing consumables advances level forecasts. Extra ingredients reserved for material confidence grant no XP.

One Carver can accompany an equipped potion. Separate preservation chances and the shared charge ledger apply through preparation and production. Output timing uses a guaranteed assisted prefix and a bounded stopping-time estimate. Primary material reserves and dependable training surplus can use ordinary output. Supported recursive preparation can credit finite reward phases under its separate confidence budget. Projected recipe gates use the existing unlock model.

### How Master Planner estimates it

Level plans cover 10, 30, 60, 80, 92 and 99. They project matching recipe unlocks, estimate expected preparation XP and can show progress from banked supplies. Other skill statistics use current values. Route search is bounded and can reuse training output in later stages. Supported equipped potions are forecast through depletion. Fletching and Crafting can use supported step-triggered effects, while Runecrafting models eligible completion-triggered effects. Finite modifiers depend on the recipe and trigger. Fletching and Crafting step effects do not imply independent verification of all derived potion variants, XP-triggered Antler Chisels or simultaneous consumables. Ingredient and output budgets can use post-depletion effective values while execution timing models the equipped phase.

## Herblore

### Native mechanics and mathematical examples

**Native.** Preparing, Heating and Stirring precede ten bottling ticks. Each successful bottling tick requires a full ingredient set, checks whole-set preservation and eligible doubling separately, awards the accepted potion quantity and grants effective XP once. Restarting repeats setup and leaves previously bottled output intact. Group and category credit uses accepted quantities. GP uses native base sell value. Positive item credit can satisfy produced-statistic gates before the brewing callback and XP. Level gates follow the XP transition, and research purchases are separate requirements.

| Potion | Doubling | Relative quantity bonus | Other |
|---|---:|---:|---|
| P1-A | +5 percentage points | — | — |
| P2-A | +10 percentage points | — | — |
| P2-B | +5 percentage points | +25% | — |
| Super P1-A | +10 percentage points | +20% | — |
| Super P2-A | +10 percentage points | +50% | — |
| Super P2-B | +10 percentage points | +20% | −15% Preparing interval |

Positive Herblore XP triggers charge consumption, subject to slot preservation. P2-A and P2-B have live observations, including final-dose reward effects. Spikemoss Leaf adds 2 percentage points of ingredient preservation, Geode Dust adds 4 points of doubling to noncombat potions, Seaweed reduces Stirring interval by 3%, and Soot reduces Heating interval by 4%. Catalysts each roll a 10% consumption chance per positive inventory addition, subject to separate slot preservation. Doubling increases the credited quantity in that addition. Geode Dust can spend on combat brews without boosting their output.

**Derived.** A nine-unit ordinary lot with +25% quantity becomes $\lfloor9\times1.25\rfloor=11$ before doubling, consistent with the observed P2-B lot. Effective XP is still per tick. For $N$ bottling ticks from a fresh setup, a simple fixed-rate time estimate adds $\lceil N/10\rceil$ setup periods to $N$ bottling intervals. Use separate intervals when the setup or supply changes. Natural recipe-unlock ordering and individual depletion for other variants retain verification gaps.

### How Master Planner estimates it

Level plans cover 10, 30, 60, 80, 92 and 99. They compare training routes with preparation, estimate bank-only progress and account for qualifying preparation XP and projected Herblore level or potion-produced unlocks. Research requirements use current native access. Gold Pieces and generic potion objectives recommend eligible recipes with complete preparation and brewing estimates when available. Specific potion groups retain manual selection. The search is bounded and complex forecasts can take longer to calculate.

Equipped potions and catalysts retain their effects on the bottling tick that spends their final charges. Forecasts estimate independent depletion and carry the remaining supplies across preparation and training. Setup intervals apply per batch. A charge that expires during bottling does not change earlier setup time. The level route search can switch after the batch that reaches an estimated depletion point. For recipe gates that require earlier potion production, the stage size uses the same dependable output credited to the progression ledger. Primary material budgets can use ordinary output and may credit Spikemoss preservation over guaranteed coverage. Supported recursive brewing can credit finite reward phases under its separate confidence budget. Supported activity, gold and level forecasts compare unassisted, owned and timed procurement routes, including partial coverage and compatible combinations. A potion may be brewed without the proposed setup and then equipped for later batches. Expected XP and potion production from timed preparation advance the appropriate objectives and unlocks. Material confidence reserves grant neither XP nor progress. Optional level comparisons reuse the existing progression route and check a small set of eligible alternative recipes. Herblore preparation can include traps for supported Hunting ingredients. Missing timed dependencies or unavailable prerequisites can leave a partial estimate.

## Hunting

### Native mechanics and mathematical examples

**Native and live.** Hunts progress through survey, tracking and trapping. Escapes can add tracking or trigger an immediate retry. Failures can raise effective trapping chance and disqualify first-attempt mastery despite later success. Journal XP advances per animal independently of Hunting XP. Successful capture XP uses the effective award and hunt size/weight scaling. Physical trap preservation covers the trap; bait consumes on eligible attempts even with Trapless, where no physical trap is required.

P1-A contributes six percentage points to the applicable product quantity modifier. Start with native base quantity plus flat quantity, apply the percentage total, truncate and keep at least one. Apply hunt size and weight and eligible doubling at their respective stages. Native XP gain triggers potion consumption with separate slot preservation. The final dose can still boost the award.

**Derived.** If $p$ is fresh success and $b$ is the per-failure increment, the chance of reaching attempt $k+1$ is the product of $1-\min(1,p+jb)$ for $j=0,\ldots,k-1$. Sum reach probabilities for expected attempts. For 1,131.066 expected attempts and 3% trap preservation, the expected debit is 1,097.134, so the planner budgets 1,098 traps. The result is an expectation, with at least one trap still needed to start.

### How Master Planner estimates it

Hunting level plans cover 10, 30, 60, 80, 92 and 99, with separate journal progression by animal, eligible projected unlocks and a bank-only forecast. Timed Hunting plans include known trap and bait preparation. Enabled bait budgets every attempt, including failures, without preservation. Physical traps can be preserved. Location and Gold Pieces recommendations compare preparation and Hunting time, preferring fully timed routes. Hunting plans compare eligible equipped, banked and procurable Hunting potions, Wolf Fang Knife and Moonscale Net in compatible configurations. Discovery plans show eligible sources and native progress without a completion estimate.

The planner starts a fresh hunt using current effective statistics. Each hunt has capped surveying, initial tracking and one or more trapping attempts. Tracking actions always succeed. A failed attempt retracks unless it triggers an immediate reattempt. A successful capture resets the consecutive-failure bonus.

#### Timing and rewards

Expected timing uses midpoints for effective tracking and trapping intervals. Surveying uses the effective scalar interval and succeeds by the third attempt. Effective initial tracking steps are modeled as inclusive uniform once discovered. Undiscovered animals use four times the effective maximum, and retracking adds the effective minimum. Tracking step skipping affects the number of actions and each action awards journal XP once.

With fresh trapping success chance `p` and a verified flat bonus `b` per consecutive failure, attempt `k + 1` succeeds with probability `min(1, p + k × b)`. Expected attempts sum the probabilities of reaching each attempt. With zero bonus the model reduces to `1 / p` attempts. The conservative path uses upper endpoints and requires guaranteed trapping. Progression starts from effective stats, then applies future journal bonuses to subsequent actions. Already rolled targets and intervals are retained.

Item acquisition retains its existing effective primary quantity × reward chance and rounds up to whole captures. Ordinary capture objectives count one per success regardless of reward quantities or existing stock.

#### Failure-free mastery

The exact-animal goals count only successful first trapping attempts. Finishing a hunt after a failed trap still uses time, traps and enabled bait, awards journal XP and can discover the animal. Clean Trapless captures qualify. Survey misses do not disqualify the hunt. An immediate retry after a failed trap remains ineligible.

At a fixed level, expected time and attempts per credit equal the full hunt averages divided by first-attempt success chance. Enabled bait covers qualifying and nonqualifying attempts throughout the plan. If the exact forecast reaches its work limit, the marked approximation advances journal XP and expected credit in whole-hunt batches. Larger forecasts retain their bounded approximation.

#### Bait-required mastery

Only successful attempts using the animal's preferred bait earn credit. A successful attempt that spends the final bait qualifies. If the final bait is spent on a failed attempt, an ensuing unbaited capture earns no credit. The completion forecast assumes replenishment as needed and prices every attempt at its effective baited interval, including failures. The material estimate rounds up expected bait use without preservation credit. Eligible Trapless plans budget bait only. Physical trap requirements use effective trap preservation and the minimum starting supply. Known supply preparation is included. Untimed acquisition remains outside the known total.

The animal's designated trap family stays the same when switching between a compatible trap and Trapless. Family-scoped modifiers therefore stay in the effective totals used by bait and journal reconstruction. Item-scoped modifiers require separate attribution. A source tied to a different physical item blocks a substitution when its contribution cannot be reconciled.

#### GP mastery

All six GP objectives use native base sell prices for every effective primary product and Survey Findings. At journal level `L`, the model uses the MI2 Calculator Mechanics Guide's two independent uniform size and weight rolls from `0.5 + L/100` to `1.3 + L/100`. Their mean is triangular. The forecast integrates the whole-number payout over that distribution, applying the minimum of one and flooring before multipliers.

Ordinary doubling and rare capture doubling stack independently. The rare roll is made at entry to trapping and retained through retries. Species eligibility is resolved from native conditions. Quest animals and species are excluded. Ordinary locked animals remain selectable with their prerequisites. Species collectable value is omitted pending credit verification. Survey Findings can roll on each survey, including the final survey, until the first finding. The model checks rewards in native order, assumes one successful finding per hunt, and applies ordinary doubling. It values the awarded container at base sell price. Primary and survey credit use the level at the award event. Native capture journal XP is awarded before primary and rare rewards, and Hunting skill XP is awarded afterward.

The planner accumulates expected GP over whole hunts while forecasting time, trapping attempts, bait and future journal levels. Short forecasts can integrate reward changes within a hunt. Larger forecasts or requests exceeding the search budget average journal gains and batch hunts at each level. Plans can finish earlier in practice if a survey or rare payout reaches the goal before the forecast's final capture. Equipped supported consumables are modeled independently. Aurora effects are excluded from explicit consumable optimization. Alternate trap doubling is reconciled against native modifier sources, including the Black Spirit Box's failure penalty. Unreconciled reward statistics leave the GP estimate unavailable.

#### Finite Hunting equipment

Native Hunting Potion P1-A, P2-A and P2-B add respectively 6%, 15% and 6% product quantity. P2-B also adds 5 percentage points of trapping success. Super P1-A, P2-A and P2-B add respectively 15%, 30% and 15% quantity and 5, 5 and 10 percentage points of success. Wolf Fang Knife adds 4 percentage points of ordinary doubling. Moonscale Net adds 2 percentage points of immediate reattempt chance and 10% increased rare species chance. These items occupy separate potion, Hunting tool and utility equipment positions as permitted by the native toolbelt.

Effective quantity is max(1, truncate((base quantity + flat quantity) × (1 + percent quantity))). Primary capture size and weight rounding follows this calculation. Rare chance uses clamp(base + flat + base × increased, 0, 1). All eight items consume on successful Hunting skill XP awards, after capture rewards. Failed attempts and survey or tracking actions do not consume them. The last charge therefore affects the full hunt, including its retries and rewards. Each equipped stack has its own preservation probability.

Finite forecasts batch successful physical captures at journal and equipment depletion boundaries. An equipped stack of q charges and preservation p covers floor(q / (1 − p)) captures in the expected model, with unlimited expected coverage at p = 1 while stock is positive. No Preservation uses q. This approximation rounds expected coverage down to whole hunts and does not integrate the full stochastic distribution of depletion. Failure-free mastery still spends supplies on successful nonqualifying captures. Expected journal gains and the opening hunt's chance and interval are used within batches, with the ending journal level applied to the final capture award. Primary item preparation uses expected rounded quantity and eligible doubling. Shared equipped supply reservations prevent reuse in dependency preparation or later level stages. For Hunting mastery and level objectives, automatic recommendations compare unassisted, equipped, banked and timed-acquisition configurations, including partial coverage and one compatible item per potion, tool and utility position. Native equipment unlocks and permanent bonuses constrain eligibility. Complete preparation and Hunting time determine the recommendation. Consumable preparation uses shared stock and recursive acquisition without relying on the proposed consumables to produce themselves. Equipping and refilling remain manual. Untimed or inaccessible routes cannot win a timed consumable comparison.

Expected Hunting skill XP from timed procurement reduces the remaining level target. Each animal retains its own projected discovery and journal experience, and the resulting journal levels update the remaining timing and rewards for that animal. Expected preparation XP excludes additional confidence reserves. Hunting level trap and bait preparation can also earn XP and progress the corresponding journal. If preparation changes the remaining supply requirements, the forecast prices the already-funded preparation and credits unused funded traps or bait for later stages. This is a bounded comparison and may retain a prepared surplus. Incidental mastery-task progress and generalized dynamic acquisition unlocks are outside the model. The current finite-depletion and journal batching approximations remain in effect. Aurora effects remain excluded from explicit optimization.

#### Traps, bait and unavailable estimates

Every trapping attempt can consume one trap, including failures. Expected trap stock is expected attempts multiplied by one minus effective trap preservation, rounded up. At least one trap is required to start. The planner reserves the rounded expected consumption across production branches. Guaranteed preservation still requires starting stock, which can be reused in a later branch. In the existing Hunting acquisition model, No Preservation and conservative calculations budget full trap consumption; this alone does not establish a whole-plan confidence target. Expected preservation is a planning estimate and stock can run out sooner. Hunting mastery estimates include known recursive trap preparation. Within production dependencies, Beastcrafting plans can recursively acquire additional Hunting traps. Timing can remain partial when additional traps require untimed acquisition.

Enabled bait budgets one bait per attempt, including failures, for the full timed objective. Shortages are included in preparation. Disabled optional bait remains unbaited. Bait cannot be preserved.

Animal choices follow the native Hunting configuration order. Trap choices come from the live compatible list, include zero-stock options, and default to the native choice when available or the first compatible choice with satisfied requirements. Supported animals also offer Trapless Hunting with any unmet native prerequisites shown. No trap selected is distinct from enabled Trapless Hunting. Planner choices never change the native trap or bait settings.

The native wrapper supplies effective values for its current setup only. Alternative traps and Trapless Hunting are forecast when their effective stats can be reconciled. A live failure streak is normalized using attributable native bonuses. Unconditional flat failure bonuses remain additive alongside readable increased trapping chance: clamp(base + flat + base × increased, 0, 1). Remove the current failure streak from the raw flat total before clamping. Dedicated rare-capture and incidental objectives remain outside this model.

#### Initial GP recommendation

The initial recommendation compares eligible unlocked animals, compatible traps or Trapless setups, and compatible bait choices using expected remaining completion time. Ranking admits currently available, visible, non-incidental animals with live wrappers and reconciled effective inputs. GP also needs reconciled reward data. Physical traps require sufficient stock or an eligible recursive supply route; Trapless retains native requirements. Locked or blocked supplies exclude a candidate from automatic ranking. Accessible untimed supply routes can yield a partial estimate. Compare known Hunting plus preparation time within each tier, preferring fully timed routes and retaining the first exact tie in native order. Manual choices take precedence and persist during the session. Unreconciled configurations are excluded from ranking.

## Mining

### Native mechanics and mathematical examples

**Native.** A hit can award incidental products independently of the primary break. A failed early-break roll advances prospecting until a forced break. On break, native code starts from the full effective primary quantity, adds any rolled extra unit, doubles the subtotal on a doubling roll, and triples it for Shatter. Normal breaks award effective Mining XP once; Shatter awards twice that XP. Nonbreaking hits do not earn XP through that break path. Stone, Essence, Geodes and bonus bars have their applicable reward gates, quantities and doubling. Weighted Essence selection uses each eligible positive weight divided by the eligible total, conditional on its pool being selected.

**Derived.** An effective lot of five becomes six when the extra unit rolls. If both doubling and Shatter then roll, it yields 36 primary items and twice the break XP. For a one-item Geode target with a verified 0.36% per-hit chance and no other source, the mean first arrival is about 278 hits. That observed chance is setup-specific. Bonus-bar GP mastery credit, Scorched Geode access and some overlapping potion/log effects remain only partly verified.

### How Master Planner estimates it

The planner uses effective Mining stats from the live activity wrapper. The same break model supports rock-break mastery, primary product acquisition, GP-value mastery and level progression.

#### Time per break

For each fresh rock, the model starts the break bar at effective minimum prospecting `s`. Each hit has an early break chance `p`. A failed roll advances the bar by `p`. The forced-break threshold is 0.9999.

For `p > 0`, the hit cap is `N = max(1, ceil((0.9999 − s) / p))`. Expected hits are `[1 − (1 − p)^N] / p`. Starting at or above the threshold, or having a guaranteed early break, takes one hit. Zero break chance below the threshold leaves the duration unavailable. Estimates use the effective hit interval and current prospecting when available. Subsequent rocks start at the effective minimum.

#### Product per break

Let `Q` be the full effective on-break quantity, and `d`, `h` and `e` the effective doubling, Shatter and additional-ore chances. The expected yield is `(Q + e) × (1 + d) × (1 + 2h)`. The model treats these rolls as independent and applies additional ore before doubling and Shatter. The primary reward is awarded once per break.

#### GP objectives and sightings logs

GP estimates apply native base sell prices to eligible rewards, including per-hit rewards on the breaking hit. Declared hit rewards, individual Stone and Essence rewards and bonus bars use separate rolls and applicable doubling. Bonus bar mastery credit remains an assumption. Incidental rewards receive no assumed Shatter benefit, and incomplete effective reward data can make a route unavailable. Smaller GP targets can finish on a non-breaking hit. Larger or mixed-supply estimates are approximate.

The six Mining Geode plans use eligible effective odds per hit and native remaining objective progress. Existing banked Geodes do not reduce the target. Other dedicated incidental-reward objectives remain deferred.

Sightings routes budget one log per hit, successful or otherwise. The last equipped log still grants the full hit rewards. Estimates use equipped logs first, then separately reserve bank stock across dependencies. Mining stops when equipped logs run out. The forecast assumes the player manually equips more and resumes with the same prospecting progress. If stock is short, the time is conditional on supplying the missing logs and excludes obtaining or equipping them. The stock requirement is estimated, and actual use varies. Funded routes can use sightings logs and then finish on a different rock. Supported equipped potions use eligible native triggers, separate slot preservation and the final dose’s effects before continuing with reconciled depleted rates. P2-B defines +25% relative Ore break chance and +1 primary Essence quantity, scoped to their respective sources. Runite P2-A provides a representative live transition from 30.4% to 25.4% break chance with a constant 1.5 s interval. Overlapping effects or unreconciled triggers can make a post-depletion forecast unavailable. The Mining timing model does not quantize every interval to a native tick.

#### Mining consumables

**Native definitions.** The six Mining potions use these effective modifier contributions. Break chance bonuses are relative to the base chance.

| Potion | Ore break chance | Essence quantity | Additional effect | Eligible hits |
|---|---:|---:|---|---|
| P1-A | +25% | — | — | Ore |
| P2-A | +50% | — | — | Ore |
| P2-B | +25% | +1 | — | Ore and Essence |
| Super P1-A | +50% | +1 | — | Ore and Essence |
| Super P2-A | +50% | +1 | +50% Gem break chance | All |
| Super P2-B | +50% | +1 | +0.5 percentage points ordinary Geode chance per hit | All |

Thornback Spiked Nails adds three percentage points minimum prospecting and consumes on a positive Mining XP award. Ancient Stone Splint subtracts 100 ms from the flat interval and consumes on every hit. One potion and up to two distinct utility items can coexist, subject to unlocked slots. The Sightings Log slot is independent. Qimican Major 2 adds eight percentage points potion preservation. Each eligible slot rolls its own preservation.

**Native and live.** The break resets prospecting before the XP award consumes a Nail, so the final Nail retains its assisted reset. Potion and Splint consumption occurs after hit rewards and XP. Native timer interval is `floor((base + flat) × (1 + percentage))` milliseconds, rounded to the nearest native tick, with midpoint ties to even. The timer restarts before the hit callback, so the last Splint retains acceleration for the following already-started hit. A manual restart uses the current interval. The observed Iron Ore capture retained 3% prospecting on the final Nail, then lost the potion bonus after the next hit. Splint timer ordering is supported by native inspection; independent live Splint and Super potion observations remain unavailable.

**Planner model.** V0.4.11 forecasts equipped supplies through independently estimated depletion phases, preserving the final reward, prospecting and timer ordering. A balance `q` with preservation `p < 1` covers `q/(1 − p)` eligible events on average. The phases use these expected boundaries and finite shared allocations across preparation and progression. Large or combined stochastic phases are approximate. Unsupported effective statistics can limit the forecast. Automatic optimization compares eligible owned, timed procurement and partial-coverage configurations, including compatible supplies. Supported brewing, Thieving and Beastcrafting routes can compete. Owned Splints and Sightings Logs retain their existing acquisition limits. Auroras are permanently excluded from explicit consumable optimization; current native effective statistics supply the opening modifiers.

#### Skill-level objectives

Mining level plans cover 10, 30, 60, 80, 92 and 99. They use XP from rock breaks, account for Shatter XP and compare routes through matching Mining unlocks while keeping external prerequisites in force. The bounded search can switch rocks when a finite supply depletes, carrying expected break XP, supply debits and prospecting. A continuing rock keeps its pending hit interval. Manual rock choices remain available. If consumable procurement involves timed Mining, expected preparation XP is the forecast break count multiplied by effective XP per break and by (1 + Shatter chance). The forecast advances XP before choosing the remaining training route, including newly eligible rocks. Material confidence reserves, banked items and reused surplus do not award preparation XP. If procurement itself reaches the target, no additional training is required. Both skill models use captured effective acquisition stats; unlocks during acquisition itself are excluded.

## Runecrafting

### Native mechanics and mathematical examples

**Native and live.** Tagged equipment goals credit eligible accepted quantity, whereas ordinary completion goals credit a qualifying completion. A doubled Air Battlewand can add two tagged progress and doubled Basic Wizard Boots one ordinary completion. P1-A adds one base Elemental Rune to an eligible completion before doubling. It does not apply to Chaos Runes or Wizard equipment. Its final eligible charge retains the bonus. The other five potions add recipe-specific Elemental or Secondary rune quantities. The Meteorite Runegrafter adds one base rune to either category and three percentage points of Runecrafting doubling. It spends charges only on Elemental and Secondary Rune completions. The potion and Runegrafter use separate slot preservation rolls after the reward, so both bonuses apply when both final charges are spent on the same completion. Toolbelt preservation and ingredient preservation are distinct.

**Derived.** Set the ordinary Fire Rune lot to five. The verified +1 gives six until the supply runs out. Doubled lots are ten and twelve respectively. XP remains tied to completion, independent of this output distinction. Rune Packs can contain multiple native products. Seven inspected native pack definitions inform the supported estimates, with independent live pack-credit verification still open.

### How Master Planner estimates it

Level plans use shared artisan progression and projected Runecrafting unlocks. They can credit expected XP from preparing inputs and credit dependable intermediate production across stages. Projected routes hold unrelated skill prerequisites at their current state. Tagged Runecrafting equipment credits eligible item quantity including doubling. Ordinary recipe-completion objectives credit one completion. Eligible Rune Packs compare against ordinary rune production for individual rune objectives. Smoke Rune Pack live evidence confirmed Air Rune credit and both individual objectives appearing under Recent Progress. An exact Fire Rune mastery counter delta was not independently recorded. Equipped potion and Runegrafter charges are shared across preparation and training. Combined output timing uses separate expected coverage windows for the two supplies. Primary material budgets and dependable surplus use ordinary output where the existing conservative rule applies. Supported recursive rune production can credit finite reward phases under its separate confidence budget. Supported activity, gold and level forecasts compare unassisted, owned and timed procurement routes, including partial coverage and compatible combinations. The comparison counts preparation and production time. Expected Runecrafting XP earned preparing supplies advances level forecasts. Extra quantities reserved for material confidence grant no XP.

## Smithing

When preparation and the final Smithing level stage compete for the same step-skipping potion, the planner can compare holding the doses or dividing them among up to two preparation recipes and final production. Each alternative starts from the same stock and confidence budget. Preparation and earned XP are recalculated before timing the final stage. The planner keeps the fastest completed route among the bounded alternatives.


### Native mechanics and mathematical examples

**Native.** Smithing checks effective inputs during artisan execution, and whole-completion preservation applies to the effective cost transaction, including currency where present. The preservation callback can report base item quantities, which differ from effective debits. Native skip opportunities affect the number of performed ticks. XP is awarded once per finished recipe; ordinary eligible product doubling does not double completion credit or XP.

Sacrificial Anvil uses distinct native XP, sale and collectible branches. It rolls eligible output for sale and truncates the payout to whole currency. Its synthetic item credit uses the first configured product. A charged step may receive the skip effect before the finishing craft's preservation and rewards see the depleted stats. Equipment tier and recipe eligibility determine the effect. The following are attributable native inputs used by the supported reader. The doubling column applies to Smelting only. The table does not establish independent live depletion for each variant.

| Equipped potion | Minimum effective recipe steps | Step skip | Smelting doubling | Ingredient preservation |
|---|---:|---:|---:|---:|
| P1-A | 2 | +5 percentage points | — | — |
| P2-A | 2 | +10 percentage points | — | — |
| P2-B | 1 | +5 percentage points | +10 percentage points | — |
| Super P1-A | 1 | +10 percentage points | +10 percentage points | — |
| Super P2-A | 1 | +15 percentage points | +10 percentage points | — |
| Super P2-B | 1 | +10 percentage points | +10 percentage points | +10 percentage points |

Resonating Scarstone occupies a utility slot and can be used alongside one Smithing potion, provided a utility slot is available. Its native modifiers are +5% Smithing XP, −3% Smithing interval and +3 percentage points of Smelting doubling. A duplicate Scarstone cannot be equipped in a second slot. Smithing potion eligibility uses effective recipe steps; eligible performed steps trigger potion consumption, while each positive Smithing XP award triggers Scarstone consumption. Each slot rolls its own charge preservation.

The final potion charge can benefit the skip roll, but expiry on the finishing step precedes preservation and product rewards. Scarstone's final charge retains its reward and XP effects, including applicable Anvil XP, because XP-triggered consumption follows reward calculation. Native timer restart precedes the completion handler's interval update, so the immediately following step retains the previous interval before subsequent steps adopt the depleted interval. Neither consumable automatically replenishes from the bank. These ordering details follow the native implementation; independent live Scarstone and Super potion depletion verification is incomplete.

**Live example.** Ordinary doubled Adamant Daggers credited 356 GP mastery. Anvil payouts of 195, 356 and 391 GP each credited 178 mastery GP from a synthetic quantity of one at base sell value 178. Sacrificed items do not become stock. Verify other recipes and collectible credit separately when generalizing.

### How Master Planner estimates it

Level plans cover 10, 30, 60, 80, 92 and 99. They use native XP and thresholds, project Smithing recipe unlocks and estimate XP from preparing qualifying bars. Recipe-completion and gold-value plans compare estimated preparation and production time using shared stock. Level plans can also forecast progress from banked materials. The search is bounded, and unmet requirements outside Smithing still apply.

After Iridan Major 1, eligible gold-value and level plans can compare ordinary Smithing and Sacrificial Anvil. You can override the recommendation. Preparation still makes the bars and other products required by later recipes. Anvil mastery credit uses the credited item quantity and base sell value. Wallet bonuses can change the payout independently.

In the published V0.4.10 planner, estimated Smithing time accounts for eligible step skips. Supported equipped potions can affect timing until the supply runs out, after which the plan uses ordinary rates. Level plans model one equipped P1-A or P2-A. GP and recipe-completion plans share supported doses across preparation and production. Toolbelt preservation can extend dose coverage. The final dose can affect the step-skip roll and can expire before the finishing craft's preservation and reward rolls. Material budgets use post-depletion rates where temporary bonuses affect ingredient consumption or output. Larger or mixed-supply estimates are approximate, and unsupported combinations may limit the forecast.

**V0.4.11.** Automatic comparisons include all six eligible potion variants, owned Scarstones and compatible combinations, accounting for complete preparation and production time. Equipped and banked supplies, supported timed potion acquisition and partial coverage compete with ordinary production. Scarstone acquisition through combat is not timed. The forecast tracks performed-step potion charges and XP-triggered Scarstone charges separately across recursive preparation and level progression. It applies final-dose ordering and interval carryover. Primary material reserves retain the applicable post-depletion confidence rules. Supported recursive output uses the finite reward budget described above. Large stochastic depletion and progression comparisons use bounded approximations; they do not guarantee a globally fastest route.

## Thieving

### Native mechanics and mathematical examples

**Native.** For Thieving level $L$, applicable flat Stealth $F$, and effective percentage Stealth total $P_S$, native effective Stealth is $S=\max(0,\lfloor(L+F)(1+P_S)\rfloor)$. Flat Sushi and equipped tool bonuses contribute to $F$ only while applicable. If $S$ is effective Stealth and $P$ effective Perception, success is $\min(1,(100+S)/(100+P))$. For chance $p$, tick-rounded attempt interval $t$, stun duration $u$ and stun avoidance $a$, expected attempt time is $t+(1-p)(1-a)u$. Damage avoidance is separate. An unavoided failed attempt rolls integer damage uniformly from one through the maximum hit. Ko secondary rewards neither deal damage nor award additional primary XP or completion credit.

**Native definitions.** Grappling Hook adds 30 flat Stealth, reduces the interval modifier by one percentage point and adds five percentage points of stun avoidance. Thieving Potion P1-A adds 20 flat Stealth, P2-A adds 60, and P2-B adds 20 plus 15 percentage points of stun avoidance. The Super versions add 60, 125 and 60 flat Stealth, respectively, and all three add 15 percentage points of stun avoidance. Super P2-B also adds 75 flat Fortune. Trout, Salmon, Cod, Glowing, Tuna Shark and Vegetable Sushi grant 10, 20, 30, 50, 70 and 90 flat Stealth, respectively, while selected with stock available. Combination Pizza has 184 base healing and grants 100 flat Stealth, 20 percentage points of damage avoidance and 20 flat Fortune. Snakeskin Coinbag adds 10 percentage points to the currency reward modifier. For base currency endpoints $b$, flat bonus $f$ and percentage total $p$, each effective endpoint is $\max(0,\lfloor(b+f)(1+p)\rfloor)$. Item sell values and item doubling are unaffected by this currency bonus.

Let $M$ be maximum HP, $x$ positive HP after damage, $\theta$ the effective auto-eat threshold fraction, $\ell$ the effective healing-target fraction, and $h$ effective integer healing per serving. Apply native auto-eat efficiency to the effective manual healing value, truncate and keep at least one HP per serving. Auto-eat checks $x\le\operatorname{round}(M\theta)$ and consumes at most the selected stock. The requested batch is $\max(1,\lfloor(M\ell-x)/h\rfloor)$. Healing is capped at maximum HP. One preservation roll applies to the entire batch, so a food event can occur without a bank debit. A hit that reaches zero HP can kill before auto-eat. Modifier-bearing selected food retains its bonuses while its shared bank balance is positive. The final serving heals before stock is debited and all attributable modifiers expire. On a damaging failure, food consumption precedes attempt-triggered toolbelt consumption. Grappling Hook and all six potions use separate slot charges on performed attempts, including failures. Snakeskin Coinbag uses its own preservation roll only on positive Thieving XP awards. Heist intermediate successes, failures, secondary pickpockets and stun recovery spend no Coinbag charge. The finishing heist rewards are awarded before XP and Coinbag consumption, followed by attempt-triggered depletion and scheduling of the next interval. An access-required Lockpick can be spent on successful or failed eligible chest attempts. A matching reusable key avoids that spend.

**Derived.** At 540 maximum HP and a 30% threshold, auto-eat triggers at 162 HP or below if alive. At 150 HP, a full-heal target and 188 effective healing request two servings. A 156 maximum hit cannot kill from 162 opening HP in one hit, though sustained survival still depends on healing and available supplies. Food demand budgets are not survival probabilities.

### How Master Planner estimates it

The planner covers 58 ordinary target-type objectives, 16 heist-count objectives, six GP objectives with ordinary and heist routes, ordinary rare-item objectives and 20 heist completion-item objectives in the inspected game build. Target-type goals apply both native location and target-type filters. Item goals use the exact reward ID and native progress. Quest-only routes are excluded. Locked routes retain native recipe, location and access requirements, including the lockpick-or-key alternatives.

Timed plans use effective success chance and attempt interval from the live wrapper. Failed attempts add effective stun time weighted by failure chance and stun avoidance. Each ordinary primary success earns one target-count credit. Native tick rounding applies to attempts and stun. Duration uses unrounded expected attempts. Equipped potions, Grappling Hook, Lockpick, Coinbag and modifier-bearing food use independent finite forecasts. Potion and tool final charges retain their triggering attempt benefits. Coinbag retains its currency bonus through the final covered completion. Food-dependent profiles recalculate Stealth, damage avoidance, Fortune and rewards at expected stock depletion. Timed mastery and recursive acquisition assume survival, and carry selected food stock across recursive requirements. For a selected timed count or GP target, and for skill-level progression, the planner compares the current configuration, unassisted production, compatible owned, bank-funded and recursively procured supplies, including partial coverage. The food alternatives are Trout, Salmon, Cod, Glowing, Tuna Shark and Vegetable Sushi plus Combination Pizza. Ordinary selected food remains available for healing and existing food budgeting. Candidate supplies use accessible native slots, current prerequisites and shared inventory. Equipping, selecting food and any refills require player action. The planner does not explicitly optimize Auroras.

Timed objectives budget food through completion. The forecast carries forward HP from the last allocated serving and estimates later healing demand from expected damage at depleted rates. It applies the auto-eat threshold, batch size and expected food preservation. Additional demand is assigned to the selected food or the captured ordinary fallback and included in the item requirements. Supported preparation uses shared inventory and includes timed acquisition. When more of the selected modifier food is funded, the forecast recalculates modifier coverage and trims excess supply when the smaller plan still covers the objective. Quantities distinguish the bank shortage from stock supplied by preparation. An unresolved shortage leaves completion conditional. Expected food demand does not establish survival confidence or override a lethal-hit warning.

#### Rewards

Currency, common loot and rare loot use independent gates. Each item table selects one weighted row. The model averages the inclusive quantity range after flooring each quantity with Fortune, then applies ordinary item doubling once. Currency uses its effective payout range and does not double. GP mastery credits awarded currency and the base sell value of awarded items.

Ko Major 2 can add secondary NPC rewards after a successful primary pickpocket. One shared proc gates all other eligible NPCs in the same location and recipe type; each must meet native requirements. Let $g$ be that proc chance, $s_0$ primary success, $s_i$ each secondary success, and $v_i$ mean reward conditional on that target's success. Expected reward per primary attempt is $s_0(v_0+g\sum_i s_i v_i)$. For an item, let $r_i$ be positive receipt probability conditional on target success. The planner models the chance of receipt per attempt as $s_0[r_0+(1-r_0)g(1-\prod_i(1-s_i r_i))]$. The proc multiplies the combined secondary term once. For example, with $s_0=0.5$, $r_0=0.2$, $g=0.1$ and secondary hit probabilities $s_i r_i$ of 0.25 and 0.25, receipt per attempt is 11.75%. Each uses its own success and reward rates. The planner includes these rewards in GP estimates, rare-item odds and recursive acquisition. Secondary-only sources can change recommendations. Secondary attempts add no target completions, XP, damage or stun.

Rare-item plans show source, location, remaining progress, the chance on a successful pickpocket and the chance per attempt. They have no completion timer.

#### Skill levels and Thieving Session

Level routes at 10, 30, 60, 80, 92 and 99 reevaluate projected unlocks, Stealth and finite supplies. A bounded expected-food pass carries HP, selected food and equipped charges across stages, reranks after modifier-bearing food depletion and identifies supply transitions. Level timing assumes survival and flags conditional lethal hits. Heist XP uses complete-heist averages. Finite heist count and GP estimates retain expected remaining stage work and complete-heist credit. Expected phase boundaries approximate stochastic preservation and damage. Finite heist first-arrival estimates approximate completion receipts using the mean heist completion frequency. Separate dependency forecasts share food stock but start from captured HP. Expected positive Thieving XP from timed consumable acquisition contributes to the level forecast before the remaining route is evaluated. Additional confidence reserves do not earn XP. Preparation can advance a projected unlock or complete the target. Existing equipped and bank Lockpick use is shared with preparation. The comparison is bounded and uses expected finite coverage, including partial supplies; general dynamic acquisition unlocks and cross-skill XP propagation are outside this model. A fractional expected food balance is treated as a possible integer serving to avoid an indefinitely retained modifier at the depleted tail.

The clock beside Loot History opens Thieving Session for eligible NPCs, stalls and chests at the current location. It shows native opening success chance and estimates XP, Gold Pieces, failures, required supplies and separate preparation. Full-duration Lockpick budgets use manual refills and recognize matching reusable keys. Active time can be shorter than the requested duration when equipped Lockpicks run out or a lethal hit ends the forecast. Food shortages can use recursive preparation. The 95% and 99% food budgets estimate demand. They do not establish survival confidence. The session estimates actual use with sampled attempts and starting supplies; the separate budget uses a conservative damage bound. For $n$ attempts at the fastest modeled cadence, let $q$ be the worst reachable probability of an unavoided damaging failure and $D$ maximum hit. A damaging hit is uniform on integers 1 through $D$. Let $w=\max(0,h-(M-\operatorname{round}(M\theta)))$ bound healing waste per damaging hit, and $a=(D+1)/2+w$. Define mean per attempt $\mu=qa$, variance $v=q(D^2-1)/12+q(1-q)a^2$, and upper hit cost $B=D+w$. For risk $\alpha$, use $z=B\ln(1/\alpha)/3$ and $U=\min(nB,n\mu+z+\sqrt{2nv\ln(1/\alpha)+z^2})$. The serving budget is bounded by $\lfloor(U+M-H_0)/h\rfloor$ for opening HP $H_0$ and by $n$ times the largest auto-eat batch. This budget takes no credit for stun downtime, food preservation or passive regeneration. The Level planner instead uses expected damage and carries food and HP between stages; it does not calculate a long-duration food confidence target. Heists, automatic food selection and automatic consumable acquisition are outside Session scope.

#### Lockpicks

Each eligible chest attempt can spend a Lockpick, including failures, subject to effective slot preservation. For positive rounded attempt count $A$ and preservation fraction $p$, the ordinary and recursive budget is $\max(1,\lceil A(1-p)\rceil)$; zero attempts need zero. Thus 100 attempts at 20% preservation budget 80 picks, and 100% preservation still requires one starting pick. Session uses unrounded expected attempts by supply phase over the requested duration, then rounds total expected debits and applies that same one-pick access floor. These estimates do not guarantee coverage. Equipped stock is used first. Bank stock requires manual replenishment, and missing stock is shown separately. Timing is conditional on supplying the required lockpicks and excludes obtaining or equipping them. A matching equipped reusable key retains its native bonuses and avoids lockpick usage. Estimates do not equip keys or replenish lockpicks.

#### Heists

One completed heist earns one count credit. Failures retain the current stage and stopping resets it. Only the matching active heist contributes partial progress, and only to the first completion. The forecast uses the native effective stage count and holds it fixed, including when a new reduction could unlock during the plan.

A successful action advances one stage or two on a skip, capped at completion. Each success awards ordinary loot once, including the finishing action. Completion adds one weighted reward, assumed to follow ordinary Fortune flooring and item doubling. The estimate works out the expected successful actions needed to finish, divides by effective success chance, and adds expected failure stun time. The displayed attempt count rounds up. Duration uses the unrounded expectation.

Heist GP forecasts include ordinary and completion rewards and round to the first whole completion whose accumulated expected value meets the target. Actual progress can reach the target mid-heist. Completion-item plans show the weighted chance per completed heist and have no completion timer.

#### Recursive item acquisition

Ordinary and heist loot can supply production shortages as incidental sources. Each estimate uses the requested item's weighted quantity, the full table's weight and the effective reward gates. A heist with a completion contribution is budgeted in complete runs starting from stage zero. Stage loot alone can meet a target before completion. Random yields are expected values. For one missing item, the expected attempts are `1 / p`, where `p` is the probability of at least one qualifying item per attempt. Larger stacks and doubling do not shorten first-arrival time. Bulk requirements use expected yield. Conservative item estimates are unavailable.

Recursive branches share equipped and bank Lockpick balances. Each route applies effective slot preservation to expected attempts, including failures, and rounds the pick requirement up. Banked picks require manual replenishment and actual usage can exceed the estimate. The planner keeps native access alternatives, including equipped reusable keys. It excludes time spent obtaining or equipping additional picks and leaves missing picks as external supplies.

Only excess of the requested item is credited for later branches. The planner does not plan acquiring Lockpicks as a route prerequisite, assembling or equipping keys, hypothetical equipment bonuses, projected byproduct reuse or new stage reductions. Standalone mastery item views still show odds without a timer.

## Woodcutting

### Native mechanics and mathematical examples

**Native.** A cut's primary lot and incidental hit or cut awards have different triggers. Sources expose effective health, hit rolls, and output modifiers. Deedree Major 1 adds eight percentage points of Bush Overgrowth application per eligible Tree hit, including finishing hits. One application grants a stack to every eligible Bush. Native Bush Overgrowth grants +1 to applicable primary, on-hit and on-cut quantity modifiers. On-hit and on-cut lots still require their respective reward rolls. Each hit or cut uses its own eligible doubling rules. Buffed reward values are evaluated before spending the stack; the finishing cut still benefits. Each recipient uses its own stacks and spends one on a completed cut after rewards.

**Derived.** If the effective application chance is $p$ and the schedule expects $H$ eligible hits, expected new stacks per eligible recipient are $Hp$. For 100 hits at 8%, that is eight expected stacks on each eligible Bush. This is an expected number, not guaranteed stock or independent per-Bush generation. The hit recurrence below uses the native ordered damage rolls.

### How Master Planner estimates it

With Deedree Major 1, expected Overgrowth from Tree work already in a preparation route can shorten later eligible Bush acquisition. This adds no Tree detour and no dependable material credit.

Woodcutting estimates use the live wrapper's effective maximum tree health, hit interval, primary log yield and modifier chances. The model starts each tree at full health and credits one primary reward per completed cut. Primary log acquisition forecasts the requested primary lot. Gold-value objectives include applicable incidental rewards as described below.

#### Hits per tree

**Native implementation.** For effective maximum health H, Instant Cut has probability i and immediately removes all remaining HP. Otherwise Weak Spot has probability w and deals W = 3 + floor(H/10) damage. Double Damage then rolls independently with probability d and doubles the ordinary or Weak Spot damage.

| Damage | Probability |
|---|---|
| Remaining health | i |
| 1 | (1 − i)(1 − w)(1 − d) |
| 2 | (1 − i)(1 − w)d |
| W | (1 − i)w(1 − d) |
| 2W | (1 − i)wd |

For remaining HP h, expected hits satisfy E(0) = 0 and E(h) = 1 + Σ pₖ E(max(0, h − damageₖ)). A finishing hit caps damage at the remaining HP. For H = 3 and i = w = d = 0.5, the expected hit count is 1.265625. The conservative model uses one damage per hit. Missing effective chances leave the expected estimate unavailable.

#### Finite equipped consumables

The six Woodcutting potions and Wildebeast Stake have these native modifier contributions.

| Supply | Double Damage | Bird Nest on-hit chance | On-cut item chances |
|---|---:|---:|---:|
| P1-A | +4 pp | | |
| P2-A | +8 pp | | |
| P2-B | +4 pp | +0.125 pp | |
| Super P1-A | +8 pp | +0.125 pp | |
| Super P2-A | +15 pp | +0.125 pp | |
| Super P2-B | +8 pp | +0.125 pp | +0.05 pp |
| Wildebeast Stake | +4 pp | | |

The flat reward chance contributions are applied before the effective percentage modifier. One potion and one Stake can coexist in eligible slots, and each rolls its own preservation on every tree-damage event, including Instant Cut and finishing hits. Qimican Major 2 adds eight percentage points potion-slot preservation. On-hit rewards and the damage roll precede dose consumption. On-cut rewards follow consumption, so the last Super P2-B dose can expire before increasing the on-cut chance. Overgrowth remains active through both rewards on its final cut.

Master Planner reconstructs supported equipped and depleted profiles from native modifier sources. Finite forecasts carry the remaining-tree HP distribution between phases and share expected dose usage across recursive preparation and level stages. Expected coverage uses approximate depletion boundaries under preservation, and large mixed reward/Overgrowth forecasts use expected yields. Conservative material calculations omit beneficial random rolls and preservation. The model continues at ordinary rates after supply depletion.

Woodcutting mastery plans compare unassisted, equipped, banked, acquired and partial supply configurations, including one eligible potion with Wildebeast Stake. Compare total expected preparation and cutting time and retain the fastest completed route. Timed procurement may use supported Herblore, Thieving and Beastcrafting recipes and their existing recursive dependencies. Supplies unavailable through a timed route cannot win when additional quantities are required. Container opening and unavailable incidental reward acquisition remain excluded. Owned charges require manual equipping and refills.

For a level objective, expected Woodcutting XP earned during timed consumable preparation contributes to the opening XP of the remaining training route. For expected completed cuts C and effective XP per cut x, the preparation credit is C × x. Banked materials, surplus reuse and confidence-only reserve cuts contribute no XP. The planner evaluates preparation without the proposed consumables, retains the funded allocation, and projects eligible training unlocks. Existing and expected generated Overgrowth from scheduled preparation carries into the subsequent eligible Bush forecast. Search and mixed finite phases use bounded approximations.

#### Logs and duration

Let `Q` be the effective primary quantity including the flat extra quantity `F`, and `p` the output doubling chance. Expected yield per tree is `Q + (Q − F) × p`. Flat extras are granted after output doubling. Confirmed zero doubling requires only `Q`; missing doubling leaves expected yield unavailable. The conservative scenario uses `Q` and excludes random doubling.

The planner rounds the shortage divided by yield up to whole trees, then multiplies by the hits estimate and effective hit interval. The output estimate assumes the same primary reward rules regardless of how the tree reaches zero HP.

#### Damage and gold-value objectives

Damage objectives credit applied damage up to remaining tree HP and stop at the target, including a partial final tree. Instant Cut is assumed to credit remaining HP. Forecasts start from a fresh tree, use the ordered damage distribution and carry remaining HP across finite-supply transitions.

Gold-value objectives include primary products, sticks, nests and seeds at native base sell values. Effective per-hit and per-cut reward chances and eligible doubling are applied once, including rewards on finishing hits and Instant Cut. Finite Overgrowth stacks are tracked independently per bush; the final stack boosts both finishing-hit and cut rewards. Every completed bush cut spends a stack while Overgrowth is active, regardless of incidental drops. Replenishment is not forecast. Whole-cut timing is approximate because the objective can finish mid-cut and rare rewards can cause substantial variance.

#### Stick objectives

The four Stick objectives use native remaining items-gained progress. Existing banked Sticks do not reduce the target. The model uses effective per-hit reward chances, quantities, hit timing and applicable item doubling, including the finishing hit. Overgrowth adds one Stick to each successful Stick reward before applicable item doubling; the model uses effective boosted quantities without applying the same bonus again. A stack is spent on each completed bush cut, even when no Sticks are awarded. The last stack applies through the finishing hit, and ordinary reward rates resume afterward. Larger forecasts use bounded approximations. No replenishment or completion-time confidence percentile is forecast.

#### Skill-level objectives

Level plans use current native Woodcutting XP, the character's native XP table and level cap, and effective XP per completed cut. XP is awarded only on completion, including Instant Cut. Whole cuts are required to meet the remaining XP target; excess XP carries across level thresholds. Exact live XP award quantities and all bonus interactions have not been independently verified.

Recommended Route compares eligible paths through future Woodcutting level unlocks where effective statistics are available. It also compares switching after the first whole cut that reaches an expected consumable depletion point. That cut earns its XP and debits the shared supplies before the next activity begins. External prerequisites remain at their current state: for example, reaching Woodcutting level 80 does not fulfill Ashen Tree's Agility completion requirement. The bounded search (up to 4,096 states) retains the best viable fixed-activity forecast as a fallback; global optimality is not guaranteed. Within a forecast unrelated bonuses remain at their captured values rather than projecting future equipment changes, purchases or independent progression.

The expandable route display lists level ranges, the recommended tree or bush, and cut counts in execution order. Consecutive identical activities are combined for display.

#### Recommendations and limitations

GP and Stick Recommended Route compares the full remaining objective duration across eligible unlocked nonquest activities, including finite Overgrowth and the change in reward rates when it runs out. Ranking uses unrounded durations, with native order for ties. It does not select solely by GP/hour or drop chance and does not change recursive acquisition source selection. Ordinary locked activities remain available for manual planning with prerequisites; unavailable effective statistics may prevent an estimate.

All three Recommended Route planners reevaluate on relevant changes to actual progression, equipment, bonuses, supplies or eligibility. Manual choices persist across refreshes and reopening during the session. Actual changes are read again; the fixed-bonus assumption within a forecast does not prevent live recalculation. Planner selections do not change gameplay.

GP and Stick estimates remain approximate: expected yields and bounded stopping-time models do not establish a completion-time confidence percentile. The hit model applies Instant Cut first, then Weak Spot and independent Double Damage as described above. Some incidental quantity bonuses under ordinary doubling remain unverified. The dedicated seed and nest objectives remain unsupported, although their applicable incidental rewards contribute to GP estimates.

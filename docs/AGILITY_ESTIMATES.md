# Master Planner Agility estimates

Stage 1 supports the 24 v0.11.8 course-completion objectives for Arenas 1–4, Ashen Lands Trail, Dense Cave Trail and Torag Grounds Trail. The planner reads the exact course statistic and uses the native remaining completion count. It shows native unlock requirements, including map discoveries. Quest-only courses are excluded by structured requirements.

## Timing

Forecasts start at the first obstacle of a fresh course. The planner reads effective obstacle intervals, success, retry and skip chances from the live path. It holds current technique levels and other modifiers fixed. A failed obstacle restarts the course unless a retry keeps the same obstacle. On success a skip bypasses the next obstacle without spending its interval. A skip from the penultimate obstacle can finish the course. The solver accounts for repeat attempts and restarts without simulating gameplay.

Arena behavior is covered by automated tests of the model. Live Arena verification is deferred. Paths with constructed shortcuts or unavailable effective inputs have no time estimate. Damaging failures are flagged where readable. Food, survival, interruptions and existing partial runs are outside this model.

## Entry costs

The model assumes a fresh run or restart requires an entry and an obstacle retry does not. Preservation rolls once per entry and covers the whole cost. The planner rounds expected paid entries up to a whole entry before multiplying by the cost, with a minimum budget of one full entry even at 100% preservation. Duration still uses the unrounded expectation. Actual consumption can be higher.

Entry rows show the nominal starting cost, current stock, and estimated requirements or shortages when available. Time spent obtaining entry supplies is excluded. The planner does not purchase tickets or model their acquisition.

## Arena Reward Tokens

Stage 2A supports all five Arena Reward Token mastery objectives. The Arena selector uses native course definitions with a matching completion reward and retains locked Arenas with their prerequisites. Installed base token rewards for Arenas 1–4 are 22, 37, 108, and 206 per completion. The planner matches the effective completion row to the native token ID and uses its quantity. Missing or ambiguous effective rows remain untimed.

The estimate assumes mastery credits actual awarded tokens, including doubled rewards. The effective quantity includes applicable quantity modifiers. The forecast applies the separate doubling chance once, then divides native remaining mastery progress by expected tokens per completion and rounds up to whole completions before forecasting time and tickets. Banked tokens do not count toward the objective. Live Arena reward verification remains deferred. Technique levels, timed rewards, and shortcut construction remain outside scope.

## Agility Marks

Stage 2B supports all six Agility Mark mastery objectives. Eligible paths have a native Mark obstacle-reward definition. The planner reads the matching effective path reward row and effective doubling and retention stats. Missing or ambiguous values leave the estimate unavailable. On opening, the selector prefers the shortest available forecast among unlocked paths. Manual choices survive refresh. Locked paths remain visible with their prerequisites.

The forecast starts fresh, with no pending reward, and holds technique levels and modifiers fixed. A completion can place a reward on the next run. Placement is assumed uniform across the ordered path obstacles. Passing or skipping the assigned obstacle collects it, including on runs that fail later. An earlier failure loses the reward even when the obstacle is retried, unless Ko retention applies. A retained reward stays on its assigned obstacle across retries and restarts.

The estimate uses each placement's probability of collection before the next completion. It counts the initial run needed to seed a reward and stops at the final collection. Prefer native placement-specific quantities. If the native obstacle row is absent or repeats the path quantity, use the attributable Jumping bonus when Jumping level meets or exceeds effective obstacle difficulty, regardless of the obstacle's technique. Account for contributions already represented in the path row. Apply the flat bonus before the percentage quantity modifier and rounding, with doubling applied once after collection. If the modifier calculation cannot be reconciled with the effective path row, the estimate is unavailable.

The forecast rounds up the number of collections using the expected quantity weighted by placement and collection chance. It does not model the full distribution of mixed quantities and doubled awards. Entry supply budgeting follows the shared course model. Banked Marks do not reduce the objective.

## Technique progression foundation

Stage 3A provides an internal forecast for one selected path. It reads overall Agility XP and all five technique XP tracks, including current XP, native thresholds, and caps. It uses the path's effective overall award and its native technique award map. Whole completions advance all unlocked tracks together. A level or unlock crossed by a completion affects subsequent runs. A track stops receiving projected XP once capped. Any overshoot on the crossing completion is retained in the snapshot.

The forecast evaluates the selected course's structured requirements and display conditions. It projects typed Agility and individual technique level gates and carries other conditions forward at their current truth values, including external prerequisites and OR alternatives. It does not simulate finding maps, paying entry costs, building shortcuts, spending supplies, or unlocking equipment. Paths with paid entry or built shortcuts are outside this foundation.

The reader subtracts only attributable, currently applied technique bonuses from the raw retry, skip, interval, and trap success inputs. The engine then applies qualifying bonuses once per obstacle, using effective difficulty and the projected technique levels. It reconstructs non-trap success using the guide's technique formula and compares all reconstructed values with native current obstacle values before forecasting. It models percentage interval changes from the base duration and clamps projected chance totals to their supported ranges. Unreconciled or unreadable data leaves a path unavailable. Equipment and unrelated modifiers remain fixed. Jumping's Mark quantity bonus is outside technique timing.

Jump 2 Advanced and Jump 3 Advanced are automated reference fixtures based on the supplied native UI observations. Actual threshold transitions and source attribution during gameplay remain to be verified.

### Adaptive course selection

Stage 3B also forecasts sequences of courses. It reevaluates eligible, reconciled paths after each whole-course batch reaches an XP threshold. Course awards credit overall and secondary XP simultaneously. Typed level gates can open a technique or path, and the search can take an overall-XP bridge before productive training. External unmet conditions remain in force. The model accepts explicit level-gated cap increases and can bridge to those gates. The installed definitions and public APIs expose current and defined technique caps, but no verified overall-Agility-to-cap rule. Native snapshots therefore retain current caps.

A deterministic first pass proposes a complete route. A beam search then evaluates alternative threshold sequences, merging identical XP states and keeping faster arrivals. It ranks partial paths using time spent and a normalized XP deficit. The default width is eight states per threshold layer, with at most 8,192 candidate transitions including the first pass. Earlier thresholds can open better training, but a discarded route may still be faster. The forecast reports search truncation internally and returns the best completed route found, or an unavailable estimate if none completed.

Stage 3C uses this search for Recommended Route on the 25 individual technique objectives. The planner shows the first suggested course and path. A manually chosen path uses a selected-path forecast. Refresh reads the character's current progress and preserves that selection. The five all-technique objectives remain deferred.

### Overall Agility and Arena tickets

Overall Agility objectives may include Arenas when the player enables them. Recommended and manual routes estimate completion time independently of current ticket stock. Recommended Route compares free and paid courses by completion time. A route may continue using Arenas past the current bank balance.

The shared entry model includes restart charges and effective preservation. Expected paid entries round up per batch. The displayed stock comparison uses the total expected consumption and reserves full nominal entry stock at the start of each batch. At 100% preservation an entry still requires starting stock, even though its estimated consumption is zero. Actual consumption can vary. Completion time excludes obtaining additional tickets. Future ticket purchases and Night Sprint rewards do not contribute to stock. The success filter applies to free and paid paths, and paid routes with unreconciled stats or unknown preservation are unavailable.

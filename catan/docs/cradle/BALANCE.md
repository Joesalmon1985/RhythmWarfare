# Cradle – balance notes (M4, 2026-12-11)

Source: `catan cradle-validate --games 10000 --policies random,balanced,industrial,scientific,militaristic,civilian,monument`
(every seat drawn from the seven players, 2–7 players evenly, sides A/B/random), full output in
`docs/results/cradle_m4/validate_ai_10000.txt`. These are measurements with simple one-step heuristic players, not
with strong or human players: they show what the rules reward for these players, and where something stands out.

## What the numbers say

| Observation | Evidence (10,000 AI games) | Reading |
|---|---|---|
| Seat order is neutral | win ratio by seat 0.97–1.05 | simultaneous choice works as intended |
| Every style is viable; none dominates | ratios: industrial 1.43, militaristic 1.28, balanced 1.26, monument 1.18, civilian 0.92, scientific 0.91, random 0.02 | spread 0.91–1.43 between styles; the weakest style still wins about 9 times in 10 against its fair share |
| Strategy matters | random players: ratio 0.02, mean 22.7 points vs 47–49 for the heuristics | a game where choices decide the result |
| Scores are well spread over categories | mean per heuristic seat: civic 12–22, military 4–11, science 1–25, guilds 4–7, treasury 6–13, monument 3–7, commerce 1–6 | no category is irrelevant |
| Science is all-or-nothing | the scientific player scores 24.6 from science but wins below its share | sets of three distinct symbols reward specialisation; the one-step heuristic does not yet judge when to commit |
| Economy-first play is strongest here | industrial (production, commerce, rarely pays neighbours) 1.43 | coins and cheap trading are worth more than the simple players assume; a natural target for the network |
| Two players need the neutral seat | 2-player ratios: militaristic 1.40, scientific 0.82 | conflicts with the neutral seat make shields more valuable at 2 |
| Monuments: one clear outlier | win ratio by monument side 0.86–1.38; Ember Forge A 1.30 / B 1.38 | the shield-giving monument gives conflict points at little cost |
| Low completion | Cedar Ark B completes 9% of the time, Kiln Terraces A 22% | third stages needing three of one raw good plus a crafted good are hard without that production |

## Changes made from these measurements

The first 10,000-game run (before tuning) showed Ember Forge B at ratio 1.86 and Star Archive B at 0.73.
Changed (catalogue data only):
- Ember Forge B: stage 1 coins 3 → 2; stage 2 shields 2 → 1 plus 2 points; stage 3 shield 1 + 5 points → 5 points.
- Star Archive B: +1 point on stages 1 and 2, stage 3 5 → 6 points.

After: Ember Forge B 1.86 → 1.38, Star Archive B 0.73 → 0.89 (completion 21% → 42%); everything else within
noise of the first run. No other tuning was done; Ember Forge stays the strongest monument for these players and
is listed as an open balance point.

## Open points (not tuned)

- Ember Forge (both sides) is above average for these players; one more shield-reduction or a cost increase is the obvious lever.
- Scientific play is below average with the one-step heuristic, but the network (NETWORK.md) or human players may value sets differently; tuning science on heuristic evidence alone would be premature.
- Cedar Ark B's last stage is rarely completed; its cost (three timber + ink) could be relaxed.
- These conclusions come from AI play only; no human playtesting has been done.

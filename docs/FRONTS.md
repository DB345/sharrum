# Fronts

**Status: built.** Milestone 4. Code: `Fronts.cs`, `MilitaryAiSystem.WarOrders`. Numbers: `defines.json` (`ai_military.front_*`).

## The AI

1. Each army first looks for a province it can win alone, as before.
2. Armies left with nothing look for the cheapest enemy stack they can beat **together**.
3. They **gather** in the province in front of it, **attack** at the same time, then spread out to **exploit**.
4. The attack is called off if the enemy leaves, grows too strong, or 120 days pass.

## The player

Army panel (G), Fronts tab. A front has an enemy, a stance, an objective and armies.

| Stance | Behaviour |
|---|---|
| Hold | Lines the border, strongest armies where the threat is greatest |
| Advance | Attacks only with good odds |
| Push | Accepts slightly bad odds |

The objective is the province selected on the map: armies favour the road to it. Moving an army by hand takes it off its front.

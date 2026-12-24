# War aims

**Status: built.** Milestone 4. Code: `Settlements.cs`, `WarAnalysis.cs`. Numbers: `defines.json` (`war_aims`), causes and terms: `military.json`.

## Causes

A nation can go to war over a claim, rivalry or a Council mandate, as before, and now also for:

| Cause | Needs | Goal |
|---|---|---|
| Support independence | Poor relations and a restless region (two or more provinces) on our border | Free the region |
| Secure resources | A shortage of a mined good they have to spare, and no trade agreement | A resource concession |
| Humanitarian intervention | Their state has collapsed, or driven 2% of its people abroad | Replace the government |

The AI prefers a justified cause with something to win over plain rivalry.

## Lasting terms

| Term | Lasts | Effect |
|---|---|---|
| Puppet state | 25 years | Pays 1% of GDP, cannot start wars, and each defends the other. Ends early if the puppet grows past 70% of its overlord |
| Demilitarized border | 20 years | No troops in the border provinces while at peace |
| Resource concession | 20 years | 40% of mine output counts as the winner's, plus a royalty |
| Forced trade access | 15 years | A trade agreement that cannot be cancelled |
| Free the region | For good | A new nation, proclaimed at the next monthly update |

The loser can repudiate a term at any time. That ends the truce, enrages the winner and costs legitimacy.

**Full annexation** needs every province held, a nation of 15 provinces or fewer, and an economy under a quarter of ours. Every nation then thinks worse of us for ten years, and the land starts out rebellious.

## Ceasefires

A losing AI in a border conflict asks the player for a ceasefire. The offer stands for 30 days.

## After-action report

Each battle records how far numbers, supply, air control, terrain, generals and technology favoured each side. The report (Army panel, World tab, and a notice when our war ends) names the two that did most to win the war.

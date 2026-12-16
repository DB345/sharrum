# National ideas · design proposal

No bonuses from this proposal are active. The aim is to give every country a reason to make different decisions in its first decade and a choice about its long-term identity.

## Progression

- **Heritage** gives each starting country a distinctive, named benefit from day one.
- **Three reforms** unlock at 5, 12 and 24 technologies researched during the campaign. Each offers a permanent choice of two policies. Existing technology at the start gives no head start.
- **National project** unlocks when all three reforms are adopted. Completing a country-specific objective grants a final benefit.
- **Formation** preserves the founder's heritage. Offer a one-time choice to keep the current reforms or exchange them for the new nation's set at the same unlock level. Preview lost effects before confirmation. Replace the project on exchange and retire its old effect. A formation must never double the number of active bonuses.

## Illustrative designs

The numbers below are starting points for balance tests. Each row shows heritage, the first decision and a national project.

| Nation | Heritage | First reform | Project |
|---|---|---|---|
| Italy | Industrial districts give 3% more manufacturing output | Energy-efficient industry or cheaper grid expansion | Close the regional infrastructure gap |
| Roman Empire | Retain Italian heritage | Provincial administration improves tax collection or roads reduce infrastructure costs | Connect the five founding regions |
| Russia | Long-distance grids lose 5% less power | Resource recovery or lower winter electricity demand | Modernize remote provinces |
| USSR | Retain the founder’s heritage | Shared institutes accelerate research or integrated grids increase transmission capacity | Raise the weakest founding region’s human capital |
| Japan | Efficient production reduces industrial power demand by 3% | Grid storage or imported resource efficiency | Maintain power reserves through a supply shock |
| Kenya | Geothermal plants cost 5% less | Regional transmission or investment in human capital | Export clean electricity to a neighbour |
| Panama | Services generate 3% more output | Trade resilience or public revenue collection | Diversify trading partners |
| United Korea | Retain the founder’s heritage | Infrastructure catch-up or joint research | Bring both founding regions within 10% of each other in development |

## Coverage and testing

Author a distinct named set for each of the 194 starting states and 26 formations. Generated nations should draw a reproducible set from their founding region, economic mix and institutions. Freeze the set at independence to avoid bonuses changing whenever borders move.

Keep effects in the simulation. Use the existing technology modifier calculations where possible and show each source in figure tooltips. Make the AI choose according to measurable needs such as persistent power shortages. Save chosen policy IDs and validate every decision on the multiplayer host.

Before enabling bonuses, compare matched seeds with and without ideas. Check small-country survival, GDP concentration, research pace, emissions, formation rates and repeated save/load. Test that an idea never applies twice after a government change or formation.

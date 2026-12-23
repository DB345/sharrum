# Decline of nations

Milestone 2, step 6. Code: `src/Meridian.Sim/Economy/Decline.cs`. Numbers: `decline` in `content/defines.json`. Screen: Budget (F), Strain line.

Before this, development only slowed; it never fell except through war or disaster, so a leader could be overtaken but could not decline.

## How it works

Four pressures add points of **strain**. Strain moves slowly toward their sum, over about seven years.

| Pressure | Starts at | Most points |
|---|---|---|
| Older population than the world's | the world average of retired per working-age person | 20 |
| Military overreach | armed forces, strategic arms and mobilization above 2.5% of GDP | 40 |
| Public debt | 60% of GDP | 40 |
| Lost industries | manufacturing below 15.3% of output; factories moved abroad count as lost | 20 |

- At **55** a nation goes into decline. Infrastructure, industry and skills lose up to 1.5% a year.
- Decline ends when strain falls below **35**.
- No single pressure is enough. The loss grows with the square of development, so poor nations barely notice it.
- **Player:** a warning at 40, an alert and a log entry when decline starts, and the causes in the Strain tooltip.
- **AI:** in decline it holds peacetime military spending at 2.5% of GDP and aims for 15 points less debt.

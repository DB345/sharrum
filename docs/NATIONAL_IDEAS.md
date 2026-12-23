# National ideas

Every nation has a named set of national ideas in `content/national_ideas.json` (schema `content/schemas/national_ideas.schema.json`). Effects use the technology effect format, so they flow through `TechModel.Recompute` and appear in the same tooltips as technologies. Code: `src/Meridian.Sim/Ideas/NationalIdeas.cs`. UI: Politics (I) → Ideas.

![Ideas tab](screenshots/national-ideas.jpg)

## Progression

- **Heritage** applies from day one.
- **Three reforms** unlock at 3, 7 and 14 technologies *gained this campaign* (`ideas.reform_techs`). Each tier is a permanent choice between two options and must be taken in order.
- **National project** starts once all three reforms are adopted. Goals: GDP, GDP per capita, development, research, years of stability, regime transition, debt reduction or military power. Completing it grants a permanent reward.

## Automated paths

At the Automated tier a nation also chooses one of four [paths](AUTOMATED_PATHS.md). Code: `src/Meridian.Sim/Ideas/AutomatedPaths.cs`. UI: Politics (I) → Path.

## Formation and secession

- **Formation** replaces the set with the formation's own. The founder's heritage stays as a **legacy** at half strength (`ideas.legacy_scale`). The number of reforms already adopted carries over as unlocked slots in the new set. The AI fills them at once; a human player chooses.
- **Secession** gives the new state the template for its region and economic profile, with no reforms.

## Authoring

| Tier | Count | Id |
|---|---|---|
| Hand-written majors | 40 | ISO code |
| Formations | 26 (all) | `f_<formation>` |
| Regional templates | 44 (11 regions × resources / agrarian / industry / services) | `t_<region>_<profile>` |

Template names use `{adj}`, which is filled with the country's adjective. The profile follows the economy's largest sector. The content loader rejects a country that resolves to no set.

## AI

The AI picks the option that best meets its needs: stability when unstable, military when at war or faced with stronger rivals, power when short, and health when mortality is high (`ideas.ai_need_weight`). Ties are broken deterministically.

## Pacing (seed 3, before the tier change from 5/12/24)

By 2011 the median nation had gained 6 technologies. That was too slow for a third reform before 2020, so the tiers were lowered to 3/7/14.

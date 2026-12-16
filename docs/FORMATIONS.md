# Formable nations

Open your nation name in the Godot top bar and select **Formation**. Any one listed founder can form the nation. Own and control the starting capital and at least 75% of the starting provinces of **each** country in both columns, rounded up separately. Occupation alone does not count. The screen shows current progress.

Confirm to change the name, adjective, flag and political colour. Local orders resolve on the next tick. The original seat, territory, capital, government, economy and agreements continue. Each country can form once. AI founders check monthly. Newly independent nations retain generated identities.

| Formation | Eligible founders (all required territories) | Additional territories |
|---|---|---|
| USSR | Russia, Ukraine, Belarus | Kazakhstan |
| Roman Empire | Italy | Spain, Greece, Turkey, Egypt |
| Iberian Union | Spain, Portugal | — |
| Kalmar Union | Denmark, Norway, Sweden | — |
| United Netherlands | Netherlands, Belgium, Luxembourg | — |
| Baltic Federation | Estonia, Latvia, Lithuania | — |
| Polish-Lithuanian Commonwealth | Poland | Lithuania, Belarus |
| Austria-Hungary | Austria, Hungary | Czech Republic, Slovakia, Croatia |
| German Empire | Germany | Austria |
| Frankish Empire | France | Germany, Belgium, Netherlands |
| Byzantine Empire | Greece | Turkey, Bulgaria |
| Ottoman Empire | Turkey | Greece, Syria, Iraq |
| Arabian Federation | Saudi Arabia, United Arab Emirates, Oman, Yemen | Kuwait, Qatar, Bahrain |
| Maghreb Union | Morocco, Algeria, Tunisia | — |
| East African Federation | Kenya, Tanzania, Uganda | Rwanda, Burundi |
| Mali Empire | Mali | Senegal, Guinea |
| Persian Empire | Iran | Iraq, Afghanistan |
| Maurya Empire | India | Pakistan, Bangladesh |
| United Korea | South Korea, North Korea | — |
| Mongol Empire | Mongolia | China, Kazakhstan |
| Nusantara | Indonesia, Malaysia | Brunei, Singapore |
| Australasian Federation | Australia, New Zealand | — |
| Gran Colombia | Colombia, Venezuela, Ecuador | Panama |
| Peru-Bolivian Confederation | Peru, Bolivia | — |
| Federal Republic of Central America | Guatemala, Honduras, El Salvador, Nicaragua, Costa Rica | — |
| North American Union | United States, Canada, Mexico | — |

[Roman Empire requirements in Godot](screenshots/formation-rome.jpg)

## Flags

The client bundles a 14-column atlas of 194 starting flags derived from [flag-icons 7.3.2](https://github.com/lipis/flag-icons) under the [MIT license](../client/flags/LICENSE.txt). The index maps each cell to the starting country. These are small national icons with approximate period variants, including Yugoslavia and Libya. The collection is not a historically exact 1999 reference. Successor nations use fictional patterns in the save. Formation rules are in `content/formations.json`.

## Verification

The client built cleanly and 31 targeted release tests passed. Coverage includes every formation, the territorial boundary, AI and human control, save round trips and multiplayer orders. Godot checks used software rendering.

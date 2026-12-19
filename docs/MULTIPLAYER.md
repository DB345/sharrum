# Private campaigns · prototype

From the repository root with the .NET 8 SDK, start a two-player campaign.

```sh
dotnet run --project src/Meridian.Headless -c Release --no-launch-profile -- --host 183,1
```

Open http://127.0.0.1:5080 in two tabs. Enter a different seat code from the terminal in each tab. For eight players use `183,1,2,3,4,5,6,7`. Each ID must identify a distinct active nation.

For separate devices, append the host computer's private LAN IP after the nation list and open the printed address on each device. Use only a trusted network. HTTP sends seat codes in clear text. Anyone holding a code can control its nation, including from multiple tabs. Keep codes private and never forward port 5080 to the internet.

Each player can inspect their accounts, adjust taxes, offer another player a non-aggression pact and respond to offers. Ready can be withdrawn until all active seats agree. The host then advances to the first day of the next month. A new pact request clears readiness for both participants.

Closing a tab preserves the seat and its last readiness vote. Rejoin with the same code while the host runs. A missing unready player blocks the next month. Ctrl+C ends the session. New campaigns start with seed 1. Use a named host slot for persistent private games.

The default cap in `content/defines.json` is eight. The schema permits settings through 32 for future testing. Capacity above eight is unverified.

## Godot map client

Run matching builds of the host and Godot project. Press F9 or choose Join game, enter the printed address and your private seat code. Your local game pauses. The regular map, panels and order controls now use the shared campaign. Hover the readiness count for the roster. Click Ready or press Space to toggle. F9 leaves the session and returns to the paused local campaign. The browser dashboard can participate alongside Godot.

For local testing, MERIDIAN_SEAT and optionally MERIDIAN_HOST in the client environment join on startup. Keep them private. The host sends compressed viewer snapshots when the campaign revision changes. This is designed for trusted players with matching content. The snapshots include world data for local map and ledger rendering. They exclude the AI debug view and never include host credentials.

## Alpha 6.6 checkpoints and wartime turns

Run **Host.cmd** on Windows. Enter a slot name, the country IDs and the LAN address. Keep the window open while playing. The slot accepts up to 48 ASCII letters, digits, underscores or hyphens. A blank slot is temporary. From source, set the environment variable MERIDIAN_SLOT before launching the host.

A named game saves on startup and after accepted orders at %LOCALAPPDATA%\Meridian\Host\campaign-SLOT.json on Windows. The file contains compressed campaign data. Stop the host before copying a backup. Resume by entering the same slot, the same IDs in the same order and matching content. Ready votes reset and the host issues new seat codes. Keep that window visible for any save warnings.

In **F2 → Forces**, a player can enable short turns. With this setting on, a new land battle involving that player or an international bulletin can stop the calendar before the next month. While that player is at war, the turn is also capped at seven days. Every active player still has to mark Ready. Review human offers in **F2 → Talks**. A new offer clears both seats' votes. Named saves retain the offer.

## Cabinet

Use the same Alpha 6.6 build on the host and each client. Open **F4 → Settings** in the Godot client to require an answer before you can mark Ready. Otherwise time advances by the usual vote and unanswered decisions resolve at the displayed deadline. Local popup preferences do not pause other seats. Review an investment proposal in **F4 → Investments**. A host country can accept or refuse it. The Godot client requests order previews from the host. Hovering never casts a vote or issues the order. The browser dashboard still offers the limited controls described above.

### Industrial and financial decisions

Each seated player sees their own Factories, Readiness and Treasury in F4 → Briefing. The host validates construction, mobilization, central bank decisions and loans. A loan offer to a human waits in their Treasury for acceptance or refusal. A resumed host keeps the simulation accounts. The client starts a new chart series when reconnecting.

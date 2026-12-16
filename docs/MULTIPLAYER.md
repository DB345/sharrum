# Private campaigns · prototype

From the repository root with the .NET 8 SDK, start a two-player campaign.

```sh
dotnet run --project src/Meridian.Headless -c Release --no-launch-profile -- --host 183,1
```

Open http://127.0.0.1:5080 in two tabs. Enter a different seat code from the terminal in each tab. For eight players use `183,1,2,3,4,5,6,7`. Each ID must identify a distinct active nation.

For separate devices, append the host computer's private LAN IP after the nation list and open the printed address on each device. Use only a trusted network. HTTP sends seat codes in clear text. Anyone holding a code can control its nation, including from multiple tabs. Keep codes private and never forward port 5080 to the internet.

Each player can inspect their accounts, adjust taxes, offer another player a non-aggression pact and respond to offers. Ready can be withdrawn until all active seats agree. The host then advances to the first day of the next month. A new pact request clears readiness for both participants.

Closing a tab preserves the seat and its last readiness vote. Rejoin with the same code while the host runs. A missing unready player blocks the next month. Ctrl+C ends the session. The prototype starts a fresh campaign with seed 1 each time. Host save and resume, the Godot map interface, full orders and public internet play remain future work.

The default cap in `content/defines.json` is eight. The schema permits settings through 32 for future testing. Capacity above eight is unverified.

# Epic Online Services setup for Drift Circuit

Do these steps once. Menu names in Epic's portal change; if one does not match, use the nearest one.

**Never paste an ID, secret or encryption key into a chat, issue or commit.** The Unity files that hold them are excluded from Git.

## 1. Portal (dev.epicgames.com/portal)

1. Open the existing Epic product for **Wardline: Circuit 2157**.
2. Under **Product Settings**, note that a sandbox and deployment already exist for development. Use the **Dev** one.
3. Under **Product Settings > Clients**, create a **client policy** of the game-client type, then a **client** that uses it.
4. Under **Epic Account Services**, create the **application**. Enable the **Basic Profile** permission only, fill in the brand settings it asks for, and **link the client** from step 3 to the application.
5. Epic account sign-in is built in. For later activation of an external provider for Wardline: Circuit 2157, see the [external EOS provider guide](EOS_EXTERNAL_PROVIDERS.md).

## 2. Unity

1. Open `DriftCircuit/` and choose the **EOS Plugin > EOS Configuration** menu.
2. Product tab: product name, product ID, a product version (`1.0`), the client ID and client secret, and the Dev sandbox and deployment IDs.
3. Windows tab: pick that deployment and client. For the encryption key use the window's generate button, or any 64 hexadecimal characters.
4. Set **Auth Scope Flags** to **Basic Profile**, then click **Save All Changes** at the bottom. For Editor and unsigned local dev builds, leave Easy Anti-Cheat and code signing off (`EosPlatformServices` wires `AntiCheatClientMode.PeerToPeer` and falls back cleanly when the bootstrapper is absent); for release builds, enable Easy Anti-Cheat, configure code signing, and launch via `start_protected_game.exe`. The window sizes itself to its content and does not scroll, so on a scaled laptop screen the button can be off the bottom edge: hide the taskbar automatically or lower the Windows display scale, then reopen the window.

Until this is saved, **Windows player builds of Drift Circuit fail** with an "EOS configuration" error. That is the plugin's build check.

## 3. Developer Authentication Tool (Editor sign-in)

1. In the portal, download the **C# SDK** again. The tool is a zip inside its `SDK/Tools/` folder.
2. Extract it somewhere outside this repository and run it.
3. Choose a port (for example `8888`), sign in with your Epic account and give the credential a name (for example `dev`). Leave it running while testing.

Add your Epic account to the portal's organization if sign-in is refused.

### Trying sign-in in the Editor

1. For guest sign-in nothing else is needed: press Play on Race Setup, open **Account** and choose **Play As Guest**.
2. Start the Developer Authentication Tool on port `8888` with a credential named `dev`.
3. For an Epic account, tick **Drift Circuit > Epic Dev Sign-In**, press Play on Race Setup, open **Account** and choose **Sign In With Epic**. The racing API is not needed.
4. Untick the menu item afterwards.

### EOS trial (before the move off Django)

1. In the portal, add a stat named `probe` with aggregation `SUM` (Game Services > Stats).
2. With the Developer Authentication Tool running, press Play in Unity.
3. Choose **Drift Circuit > EOS Trial (Play mode)** and read the "EOS trial" message in the Console.

**EOS Trial as guest** does the same without the sign-in tool or an Epic account, and also unlocks `first_lap`. Use it while Epic sign-in waits for a verified domain.

Each line says `ok` or `FAILED` with Epic's reason, for cloud files, the stat and a lobby. It does not need the racing API.

## 4. Achievements (portal > Game Services > Achievements)

Create these in the Dev sandbox. The **ID must match exactly**. Names and descriptions can be changed. Each needs an icon; Epic also sets limits on XP totals, shown on that page. Creating art is not covered here.

| ID | Name | Description |
|---|---|---|
| `first_lap` | Out of the Gate | Complete a lap. |
| `first_finish` | Chequered Flag | Finish a race. |
| `first_win` | Top Step | Win a Quick Race. |
| `first_drift_boost` | Sideways | Earn a drift boost. |
| `first_item` | Tools of the Trade | Use a power-up. |
| `new_record` | Faster Than Yesterday | Beat one of your own Time Trial records. |
| `world_tour` | Passport Stamped | Finish a World Tour circuit. |
| `shortcut` | Local Knowledge | Drive a shortcut from end to end. |
| `online_race` | Wheel to Wheel | Finish an online race. |
| `cup_complete` | Full Card | Set a Time Trial record on every circuit of a cup. |
| `cup_win_city` | City Champion | Win a Quick Race on every City Cup circuit. |
| `cup_win_skyline` | Skyline Champion | Win a Quick Race on every Skyline Cup circuit. |
| `cup_win_europe` | Europe Champion | Win a Quick Race on every Europe circuit. |
| `cup_win_north_america` | North America Champion | Win a Quick Race on every North America circuit. |
| `cup_win_south_america` | South America Champion | Win a Quick Race on every South America circuit. |
| `cup_win_africa` | Africa Champion | Win a Quick Race on every Africa circuit. |
| `cup_win_middle_east` | Middle East Champion | Win a Quick Race on every Middle East circuit. |
| `cup_win_south_asia` | South Asia Champion | Win a Quick Race on every South Asia circuit. |
| `cup_win_east_asia` | East Asia Champion | Win a Quick Race on every East Asia circuit. |
| `cup_win_oceania` | Oceania Champion | Win a Quick Race on every Oceania circuit. |

The achievements can be created later; sign-in work does not wait for them.

## When you are done

Say that steps 1 to 3 are done. The check is that `DriftCircuit/Assets/StreamingAssets/EOS/` contains `eos_product_config.json` and `eos_windows_config.json`; only the file names are checked.

## Client policy

The built-in game client policy cannot unlock achievements. Use a **Custom** policy with "user required" on, and tick these without any "any user" actions: Player Data Storage (including **access** and **delete**), Achievements (unlock for the local user), Lobbies, Stats and Leaderboards. Leave Trusted Server off.

## Online rooms

Nothing needs creating in the portal: lobbies are made by the game, with the code, circuit, layout revision and started flag as public lobby attributes. The policy above needs **Lobbies**. Kart movement uses EOS peer-to-peer with relays forced; whether the policy needs anything more for that is unknown until two players have raced.

## Leaderboards

Each circuit layout needs a stat and a leaderboard in the deployment the game's settings name (currently the portal's **Live Deployment**; move testing to a separate one before release). Turn on **Never expire this Leaderboard**. For the first circuit:

1. **Stats > Create stat**: name `trial_little_tokyo_skyport_r2`, aggregation **MIN**.
2. **Leaderboards > Create leaderboard**: ID `trial_little_tokyo_skyport_r2`, that stat, never expiring.

The game sends the three-lap total in whole milliseconds. The names of all layouts are in `Runtime/Core/Rules/LeaderboardFloors.cs`. A layout without a leaderboard shows no entries.

## Reading what is stored

In Play mode, sign in on Race Setup, then choose **Drift Circuit > Download My EOS Files**. The console prints the folder.

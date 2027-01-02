# pokemulator

An emulator for Pokemon games on Android, with built-in Nuzlocke tracking.

It tracks the English versions of these, including copies randomised with the Universal Pokemon Randomizer:

- **Red, Blue and Yellow**
- **Gold, Silver and Crystal**
- **Ruby, Sapphire, Emerald, FireRed and LeafGreen**, and the ROM hack **Pokemon Unbound**
- **Diamond, Pearl and Platinum**, and the ROM hack **Pokemon Renegade Platinum**
- **HeartGold and SoulSilver**
- **Black, White, Black 2 and White 2**

Other Game Boy, Game Boy Color, Game Boy Advance and Nintendo DS games play, but without tracking. DS games need a phone with
a 64-bit ARM processor. No games are included: use your own.

All of them have been checked against the real games: Emerald and its randomised copies most, the others through their
openings, up to the first route. Later parts of those games follow the published memory layouts.

See the [roadmap](ROADMAP.md) for what is planned next, and [what each version added](CHANGELOG.md), which the app shows too under
"What's new". A new version needs its entry there, or the tests fail.

## What it tracks

The app reads the game's memory while you play, so there is nothing to type in.

- **Encounters:** the first wild Pokemon in each area, and whether you caught it. They count once you have Poke Balls.
- **Deaths:** where it happened and what your Pokemon died of, such as an attack, poison or recoil, taken from what the game
  says in the battle. Reviving a Pokemon in the game does not undo it.
- **Rule breaks:** a second catch in one area, or a dead Pokemon in your party when a battle starts.
- **Pokemon you no longer have:** ones that are in neither your party nor the PC are marked and moved down the list.
- **Badges, gifts, evolutions, shinies** and whether the run has ended.

If the tracker gets something wrong, tap the Pokemon or
encounter in the Tracker panel to correct it. Battle Frontier, Battle Tower, Trainer Tower and link battles are ignored, and so is losing to
your rival in Professor Oak's lab.

The encounter list can show every area, reveal areas as you visit them, or stay hidden. It can also keep which Pokemon gifts,
eggs and trades are secret until you get them. Everything in it, gifts and trades
included, is read from your ROM.

## Choosing rules

You pick the rules before a run starts, and can change them later from Menu > Nuzlocke rules. On the first screen, the cog
beside a game does the same without opening it, and the cog at the top sets the rules new runs start with.

| Rule | What the app does |
|---|---|
| When you white out | Starts a new run and backs up the old one, only counts it, or does nothing. See [Runs and whiteouts](#runs-and-whiteouts) |
| Fainted Pokemon stay fainted | Healing one puts it back to 0 HP, unless it is the only Pokemon you have. This covers Revives during a battle too |
| Limit catches in each area | Poke Balls are refused once an area's encounters are used up. You choose how many count, and whether duplicates and shinies do |
| Level cap | No experience or Rare Candies at the level of the next gym leader's strongest Pokemon, read from your ROM. You can move it up or down, or set your own level for each boss |
| No items in battle | Everything except Poke Balls is refused, or only healing, or only X items, in every battle or just against trainers |
| Set mode | The game's battle style option is kept on Set |
| Nickname everything, no gifts | Recorded as rule breaks, not blocked |
| No two party Pokemon with the same first type | Recorded when a battle starts, not blocked. Dead Pokemon, eggs and the PC do not count. Types are read from your ROM, so Pidgey is Normal and randomised types work |

Fainting, catches and the level cap can also just warn you: the app then records a break instead of preventing it. You can save a set of rules as a
preset to use again, and write down rules of your own that the app cannot check. They are shown in the tracker's history.

After the eighth badge the cap is the last Elite Four member's strongest Pokemon, then the Champion's once the League has
begun. The rules work by changing a few instructions in the running game. The ROM file is never changed. If a copy of a
game has unfamiliar code there, the rules screen says which rules it cannot enforce.

### Gold, Silver and Crystal

- After the League come Kanto's eight gym leaders and then Red. The level cap never goes down, so it stays at the Champion's
  level until you have beaten all eight.
- The encounter list separates morning, day and night, and includes trees, rocks, swarms and the Bug-Catching Contest.

### Diamond, Pearl, Platinum, HeartGold and SoulSilver

- The encounter list separates morning, night, swarms, the Poke Radar and honey trees. "Walking" is what the day has.
  Pokemon that need a Game Boy Advance game in the DS are left out.
- Items your rules refuse are missing from the bag during a battle. Poke Dolls and the like count as X items.
- When a Safari Ball is refused, the menu comes straight back. The Bug-Catching Contest's Sport Balls are not refused, but a
  second catch there is recorded as a rule break.
- When a Poke Ball is refused, the game says there is no room left in the PC.
- In HeartGold and SoulSilver, Kanto's gym leaders and Red follow the League. The level cap never goes down.

### Black, White, Black 2 and White 2

- A Revive on a dead Pokemon does nothing in battle and is not used up, but it costs you the turn.
- The League counts as one boss, because you fight it in one go. The level cap is the highest level in it.
- In Black 2 and White 2, the level cap follows Easy, Normal and Challenge Mode.
- The encounter list says when a Pokemon is only there in some seasons. In Black 2 and White 2 it has the hidden grottoes
  and the trades with Yancy and Curtis.
- Items your rules refuse are missing from the bag during a battle. Poke Dolls and the like count as X items.
- When a Poke Ball is refused, the game says there is no room left in the PC.

### Pokemon Unbound

- The level cap follows the difficulty you chose in the game. The Elite Four and the Champion share the Champion's cap.
- The encounter list has day and night Pokemon, swarms, raids, trades, gifts and one-off battles. It leaves out the prizes for
  Battle Points. If you have a different version of Unbound from the one this was made with, it may only have the first two.

### Pokemon Renegade Platinum

- Made with version 1.3.0, patched onto the English Platinum. Its optional patches (classic, speed-up and shiny rates) work too.
- Level caps, wild Pokemon and trainers are read from your copy, so they are the hack's own. The encounter list has its gifts,
  eggs, trades, honey trees and legendaries.
- Everything under Diamond, Pearl and Platinum above is the same.

## Playing

- **Your games:** sort them by name, last played, game or generation.
- **Look:** the palette button on the first screen, or Menu > Look. Theme is one list: match the game you are playing, or pick one
  game's colours for everything. Brightness is light, dark or the same as your device, and the menus can follow the game's
  console or always be in the style of the Game Boy, Game Boy Advance or DS.
- **Pictures of Pokemon** come from the game file you added, so ROM hacks show their own. None are part of the app. A PC shows
  the large ones, and a phone the party icons where the game has them.
- **Speed:** tap it to pick 0.5x, 1x, 2x, 3x or 4x. A controller button or key for speed goes between 1x and the one you picked
  last.
- **Save states:** six slots, plus one that undoes your last load. Loading a state normally takes the Nuzlocke record back
  with it. Turn that off in Nuzlocke rules to keep every death.
- **Party:** each Pokemon has its HP and, under it in blue, how far it is to its next level. A label such as PSN shows its
  condition. Tap one for its stats, hidden values and moves. Drag it onto another to swap them, while you are free to walk.
- **Touch menus:** in Emerald, original or randomised, tap what you want on the game's picture, or click it on a PC. That covers
  battle menus and questions, the naming keyboard, the start menu, bag, party, shops and yes or no, and a tap anywhere moves a
  message on. Amounts, the rest of a list that scrolls, PC storage and the options screen still need the buttons. Pressing a
  button calls off a tap.
- **Boxes:** tap a party Pokemon and choose Move to send it to the first box with room, or tap an empty place in the party to
  pick one from a box. Menu > Boxes shows both together, to choose the box or swap two Pokemon. All of it works while you are
  free to walk. A Pokemon keeps the HP it had.
  Save in the game to keep the change in its save file. In generations 1 and 2, using a box other than the game's current one
  saves the game, just as changing box at a PC does, so you need to have saved once before. In generation 1 the other boxes
  appear after you change box at a PC for the first time.
- **Renaming:** open a Pokemon's details and choose Rename, in the party or the PC. This also works on traded Pokemon. Save
  in the game to keep the name in its save file.

### Opening a game from another app

On a phone, a file manager can open a game in Pokemulator, and so can
[UPR ZX for Android](https://github.com/JoshuaMootoo/universal-pokemon-randomizer-zx-APK) once it has randomised one. The game
is copied in like one you add yourself, and starts. The one you were playing is kept where you left it.

### Backups

- **Back up this game** (in the menu) puts a game's save, save states, Nuzlocke records and rules in one file, wherever you
  choose. **Back up everything** (on the first screen) does that for every game, along with your settings and button layouts.
- **Restore a backup** is on the first screen, and tells you what it will replace before it does. ROMs are never in a backup:
  on a new phone, add the same game again and its progress reconnects to it.
- A backup is a zip. Each game's `battery.sav` inside is an ordinary save that other emulators can open. Export save in the
  menu still gives you just that.

### On a PC

- The tracker stays open beside the game. **F2** hides it, and **F11** fills the screen.
- Keys to begin with: arrows to move, **X** and **Z** for A and B, **D** and **C** for X and Y, **A** and **S** for L and R, Enter for
  Start, Backspace for Select, Tab for speed, Escape for the menu and F5 for save states. Menu > Controls changes any of them.
- Controllers work as they do on a phone. The mouse is the pen for DS games.
- **To move a run between your phone and PC:** back it up on one, restore it on the other, and add the same game there.
- Games and saves are kept in `%LocalAppData%\Pokemulator`. Set `POKEMULATOR_DATA` to a folder to use that instead. If the window
  stays blank, set `POKEMULATOR_SOFTWARE_RENDERING` to 1.

### DS games

- One screen is large and the other small. Tap the small one, press **Q** on a PC or press the right stick of a controller to swap
  them. Touch the touch screen to use the pen while it is the large one.
- Menu > Show both DS screens large puts one above the other upright, and side by side sideways and unfolded.
- X and Y appear with the other buttons, and DS games have their own button layouts.
- Wi-Fi, the microphone and DSi features are not supported.

### Controls

- **Screen layout:** Menu > Screen layout lets you drag and resize the game's picture and each button, and fade the buttons.
  Upright, sideways and unfolded have their own layouts. A DS game's two screens move separately.
- **Foldables and tablets:** on a screen at least 600 dp wide, your party, where you are and how the run is going stay beside
  the game, with the buttons under both. The tracker opens over the game and pauses it.
- **Controllers:** Bluetooth and USB controllers work straight away, with the D-pad or left stick to move, the right trigger to
  change speed and the left trigger to open the menu. Menu > Controller changes any of it. Keyboards work too.

Each in-game trainer has its own record, so starting a new game starts a new run.

### Runs and whiteouts

Each attempt at a game is a numbered run. The **When you white out** rule decides what a whiteout does:

- **New run:** the run is over. The app asks first, then puts it away with its save, save states and record, and starts
  the game from the beginning with the same rules. You can also choose to keep playing.
- **Only count it:** the number of whiteouts goes up and the game carries on.
- **Off:** whiteouts are ignored.

Losing to your rival in a battle you are meant to lose does not count, but the last one standing falling to poison does.
Beating the Champion completes a run, and nothing after that can end it.

**Menu > Run log** lists every run of that game and names the best. Beating the Champion comes first, then badges. Finished runs are
then compared by whiteouts and deaths, and the others by how many places they reached and then by deaths. From there you can
start a new run at any time, or go back to an old one. The run you leave is put away first, so nothing is lost. Runs are kept
for each game file, so a newly randomised copy starts again at run 1. They are part of the game's backup.

## Project layout

| Folder | What it is |
|---|---|
| `src/Pokemulator.Core` | The emulator wrapper, memory readers for each generation and Nuzlocke tracker. Plain .NET, shared by both apps. |
| `src/Pokemulator.Android` | The phone app. `libs/` holds the prebuilt native cores. |
| `src/Pokemulator.Desktop` | The PC app, made with [Avalonia](https://avaloniaui.net). `libs/` holds the prebuilt native cores. |
| `native` | A small C API over [mGBA](https://mgba.io), the same API over [melonDS](https://melonds.kuribo64.net) in `native/ds`, and scripts to rebuild them. |
| `tests` | Tests, a homemade GBA program that imitates each game's memory, and a small DS program. |

Each game's addresses are in `Gen4/Gen4Layout.cs`, `Gen3/GameLayouts.cs`, `GameBoy/Gen1/Gen1Layout.cs` or `GameBoy/Gen2/Gen2Layout.cs`. For the third
generation, what sister games share is in `Gen3/GameFamily.cs`, and Unbound has its own file, `Gen3/UnboundLayout.cs`. What Renegade Platinum
changes from Platinum is in `Gen4/RenegadePlatinum.cs`. A game
from another generation needs its own `IGameReader`, which produces a `GameSnapshot`, and `IRuleEnforcer`.

## Building

### PC

Needs only the .NET 10 SDK, on any system. This makes one file, `Pokemulator.exe`, that runs on 64-bit Windows 10 and 11 with nothing
to install:

```
dotnet publish src/Pokemulator.Desktop -c Release -r win-x64 -o publish
```

To run it while working on it, use `dotnet run --project src/Pokemulator.Desktop`. On Linux, build the cores first, as under Tests.

### Android

Needs the .NET 10 SDK, a JDK (17 or 21) and the Android SDK. Visual Studio's .NET mobile workload installs all of them.

```
dotnet workload install android
dotnet build src/Pokemulator.Android -c Release
```

The APK is `src/Pokemulator.Android/bin/Release/net10.0-android/com.joshuamootoo.pokemulator-Signed.apk`. Without the
settings below it is signed with your computer's debug key.

### Release signing

Keep the keystore and its password outside this repository. Set these environment variables, run
`dotnet clean src/Pokemulator.Android -c Release` so an old APK is not reused, then build as above:

| Variable | Value |
|---|---|
| `POKEMULATOR_KEYSTORE` | Full path to your keystore |
| `POKEMULATOR_KEY_ALIAS` | Name of the key inside it |
| `POKEMULATOR_KEYSTORE_PASSWORD` | Its password, used for both the keystore and the key |

Android only installs an update signed with the same key as the installed app. Moving from a debug-signed build to a
release one means uninstalling first, which deletes your progress, so back up everything beforehand.

### Tests

```
dotnet test tests/Pokemulator.Tests
```

Tests that run the real emulator are skipped unless the core has been built for your computer. That needs Linux, CMake,
Ninja and a C compiler:

```
cmake -S native -B native/build/host -G Ninja && cmake --build native/build/host --target nuzcore
cmake -S native/ds -B native/build/ds-host -G Ninja && cmake --build native/build/ds-host --target nuzds
```

Set `POKEMULATOR_DEMO_ROM` to a folder when running the tests to also get the imitation game as a file to open in the app.

## Licence

Pokemulator is free software under the [GNU General Public License, version 3](LICENSE) or, at your option, any later version. It
comes with no warranty. The emulators and other work it builds on are listed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

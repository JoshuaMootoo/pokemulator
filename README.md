# pokemulator

An emulator for Pokemon games on Android, with built-in Nuzlocke tracking.

The first version supports **Pokemon Emerald (USA)**, including copies randomised with the Universal Pokemon
Randomizer. Other GBA games play, but without tracking. No games are included: use your own.

## What it tracks

The app reads the game's memory while you play, so there is nothing to type in.

- **Encounters:** the first wild Pokemon in each area, and whether you caught it. They count once you have Poke Balls.
- **Deaths:** where it happened and what your Pokemon was facing. Reviving a Pokemon in the game does not undo it.
- **Rule breaks:** a second catch in one area, or a dead Pokemon in your party when a battle starts.
- **Badges, gifts, evolutions, shinies** and whether the run has ended.

The duplicates and shiny clauses can be turned off in Settings. If the tracker gets something wrong, tap the Pokemon or
encounter in the Tracker panel to correct it. Battle Frontier and link battles are ignored.

The encounter list can show every area, reveal areas as you visit them, or stay hidden. Everything in it, gifts and trades
included, is read from your ROM.

## Playing

- **Save states:** six slots, plus one that undoes your last load. Loading a state normally takes the Nuzlocke record back
  with it. Turn that off in Settings to keep every death.
- **Party:** tap a Pokemon for its stats, IVs, EVs and moves. Drag it onto another to swap them, while you are free to walk.

Each in-game trainer has its own record, so starting a new game starts a new run.

## Project layout

| Folder | What it is |
|---|---|
| `src/Pokemulator.Core` | The emulator wrapper, Emerald memory reader and Nuzlocke tracker. Plain .NET, no Android. |
| `src/Pokemulator.Android` | The app. `libs/` holds the prebuilt native core. |
| `native` | A small C API over [mGBA](https://mgba.io), and scripts to rebuild it. |
| `tests` | Tests, and a homemade GBA program that imitates Emerald's memory. |

To support another game, add a reader like `EmeraldReader` that produces a `GameSnapshot`. The tracker needs no changes
beyond that, apart from taking its names and evolutions from an `EmeraldData` equivalent.

## Building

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
release one means uninstalling first, which deletes saves, so export them from the menu beforehand.

### Tests

```
dotnet test tests/Pokemulator.Tests
```

Tests that run the real emulator are skipped unless the core has been built for your computer. That needs Linux, CMake,
Ninja and a C compiler:

```
cmake -S native -B native/build/host -G Ninja && cmake --build native/build/host --target nuzcore
```

Set `POKEMULATOR_DEMO_ROM` to a folder when running the tests to also get the imitation game as a file to open in the app.

## Licences

See [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

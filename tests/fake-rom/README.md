# Fake game

A tiny homemade GBA program for testing without a real game. It has no Nintendo code or data.

It plays back a script of timed memory writes, so tests can make it look, to the tracker, exactly like Emerald or one of the other games
moving through a playthrough. `FakeRom.cs` in the test project builds the full ROM around `player.bin`,
adding the header, name tables and script. It also draws a pattern that reacts to the buttons, plays a tone,
and writes to the save chip while A is held.

Rebuild `player.bin` with `build.sh` after changing `player.c` (needs `gcc-arm-none-eabi`).

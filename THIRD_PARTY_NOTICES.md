# Third-party notices

## mGBA 0.10.5

Pokemulator's emulator core (`libnuzcore.so`) contains mGBA, copyright (c) 2013-2025 Jeffrey Pfau, used under the
Mozilla Public License 2.0. The mGBA source is unmodified and available at
https://github.com/mgba-emu/mgba/tree/0.10.5 (commit 26b7884bc25a5933960f3cdcd98bac1ae14d42e2).
The licence text is at https://www.mozilla.org/MPL/2.0/.

mGBA itself includes:

- **blip_buf 1.1.0**, copyright (c) 2003-2009 Shay Green, GNU Lesser General Public License 2.1.
- **inih**, copyright (c) 2009 Ben Hoyt, BSD 3-Clause licence.

Because blip_buf is LGPL, the core stays a separate shared library that anyone can rebuild and replace, using the
source and scripts in `native/`.

## Pokemon memory layouts

Memory addresses and data layouts were looked up in the pokeemerald, pokefirered and pokeruby projects by
pret, and cross-checked against the Universal Pokemon Randomizer ZX. No code or data from either is included.

Pokemon is a trademark of Nintendo, Creatures Inc. and GAME FREAK inc. This project is not affiliated with them
and includes no games.

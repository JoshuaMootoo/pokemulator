# Third-party notices

Pokemulator is free software under the GNU General Public License, version 3 or later, and comes with no warranty. Its source
code is at https://github.com/JoshuaMootoo/pokemulator. It contains the following work by others.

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

## melonDS 1.1

The DS emulator core (`libnuzds.so`) contains melonDS, copyright (c) 2016-2025 the melonDS team, used under the GNU General
Public License, version 3 or later. The melonDS source is unmodified and available at
https://github.com/melonDS-emu/melonDS/tree/1.1 (commit b86390e4428bf38ce4c1ce0e9ca446d6d25955e8). The wrapper around it is in
`native/ds`. The licence text is at https://www.gnu.org/licenses/gpl-3.0.html.

melonDS itself includes the DraStic replacement DS BIOS, teakra, FatFs, tiny-AES-c, xxHash, blip_buf and parts of Dolphin, under
the licences given in its source.

## Pokemon memory layouts

Memory addresses and data layouts were looked up in the pokeemerald, pokefirered and pokeruby projects by
pret, and cross-checked against the Universal Pokemon Randomizer ZX. No code or data from either is included.

Pokemon is a trademark of Nintendo, Creatures Inc. and GAME FREAK inc. This project is not affiliated with them
and includes no games.

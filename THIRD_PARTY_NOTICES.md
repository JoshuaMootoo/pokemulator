# Third-party notices

Pokemulator is free software under the GNU General Public License, version 3 or later, and comes with no warranty. Its source
code is at https://github.com/JoshuaMootoo/pokemulator. It contains the following work by others.

## mGBA 0.10.5

Pokemulator's emulator core (`libnuzcore.so`, or `nuzcore.dll` on Windows) contains mGBA, copyright (c) 2013-2025 Jeffrey Pfau, used under the
Mozilla Public License 2.0. The mGBA source is unmodified and available at
https://github.com/mgba-emu/mgba/tree/0.10.5 (commit 26b7884bc25a5933960f3cdcd98bac1ae14d42e2).
The licence text is at https://www.mozilla.org/MPL/2.0/.

mGBA itself includes:

- **blip_buf 1.1.0**, copyright (c) 2003-2009 Shay Green, GNU Lesser General Public License 2.1.
- **inih**, copyright (c) 2009 Ben Hoyt, BSD 3-Clause licence.

Because blip_buf is LGPL, the core stays a separate shared library that anyone can rebuild and replace, using the
source and scripts in `native/`.

## melonDS 1.1

The DS emulator core (`libnuzds.so`, or `nuzds.dll` on Windows) contains melonDS, copyright (c) 2016-2025 the melonDS team, used under the GNU General
Public License, version 3 or later. The melonDS source is unmodified and available at
https://github.com/melonDS-emu/melonDS/tree/1.1 (commit b86390e4428bf38ce4c1ce0e9ca446d6d25955e8). The wrapper around it is in
`native/ds`. The licence text is at https://www.gnu.org/licenses/gpl-3.0.html.

melonDS itself includes the DraStic replacement DS BIOS, teakra, FatFs, tiny-AES-c, xxHash, blip_buf and parts of Dolphin, under
the licences given in its source.

## In the PC version only

- **Avalonia 12.2.2**, copyright (c) AvaloniaUI OU, MIT licence. https://github.com/AvaloniaUI/Avalonia
- **SkiaSharp** and **HarfBuzzSharp**, copyright (c) Microsoft Corporation and Xamarin Inc., MIT licence, with **Skia**, copyright
  (c) Google Inc., BSD 3-Clause licence, and **HarfBuzz**, "Old MIT" licence. https://github.com/mono/SkiaSharp
- **ANGLE**, copyright (c) The ANGLE Project Authors, BSD 3-Clause licence. https://github.com/google/angle
- **Inter**, copyright (c) The Inter Project Authors, SIL Open Font License 1.1. https://github.com/rsms/inter
- **SDL 3**, copyright (c) Sam Lantinga, zlib licence, https://github.com/libsdl-org/SDL, through **SDL3-CS**, copyright (c)
  ppy Pty Ltd, MIT licence, https://github.com/ppy/SDL3-CS
- **.NET 10**, copyright (c) .NET Foundation and Contributors, MIT licence. https://github.com/dotnet/runtime
- The **MinGW-w64** and **GCC** runtime libraries inside the two cores, the latter under the GPL with the GCC Runtime Library
  Exception.

## Fonts

Used under the SIL Open Font License 1.1, whose text is at the end of this file:

- **Press Start 2P**, copyright 2012 The Press Start 2P Project Authors (cody@zone38.net), with Reserved Font Name "Press Start 2P"
- **VT323**, copyright 2011 The VT323 Project Authors (peter.hull@oikoi.com)
- **Jersey 15**, copyright 2023 The Soft Type Project Authors (https://github.com/scfried/soft-type-jersey)
- **M PLUS Rounded 1c**, copyright 2016 The Rounded M+ Project Authors

The apps have versions of these fonts with Latin letters only, under other names.

## Pokemon memory layouts and pictures

Memory addresses and data layouts were looked up in the pokeemerald, pokefirered and pokeruby projects by
pret, and cross-checked against the Universal Pokemon Randomizer ZX. How the games
pack their pictures was looked up in the same places.
Pictures of Pokemon are read from the game file you add, and are not part of the apps.

Pokemon is a trademark of Nintendo, Creatures Inc. and GAME FREAK inc. This project is not affiliated with them
and includes no games.

## SIL Open Font License 1.1

```
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION & CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

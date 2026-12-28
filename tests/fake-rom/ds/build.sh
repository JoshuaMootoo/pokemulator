#!/usr/bin/env bash
# Rebuilds test.nds. Needs arm-none-eabi-gcc and Python.
set -euo pipefail
cd "$(dirname "$0")"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

compile() { # name, architecture, address
	arm-none-eabi-gcc -march="$2" -marm -O1 -ffreestanding -nostdlib -Wl,--build-id=none -Wl,-e,_start \
		-Wl,--section-start=.start="$3" -Wl,-Ttext="$(printf '0x%x' $(($3 + 0x100)))" "$1.c" -o "$work/$1.elf"
	arm-none-eabi-objcopy -O binary "$work/$1.elf" "$work/$1.bin"
}
compile arm9 armv5te 0x02000000
compile arm7 armv4t 0x02380000

python3 -I - "$work/arm9.bin" "$work/arm7.bin" test.nds <<'PYTHON'
import struct, sys
arm9, arm7 = (open(p, "rb").read() for p in sys.argv[1:3])
ARM9_AT, ARM7_AT = 0x8000, 0x8000 + (len(arm9) + 511) // 512 * 512
rom = bytearray(ARM7_AT + (len(arm7) + 511) // 512 * 512)
rom[0:16] = b"POKEMON PL\0\0CPUE"  # Platinum's name and code, so the emulator gives it the same kind of save memory.
rom[0x10:0x12] = b"01"
struct.pack_into("<4I", rom, 0x20, ARM9_AT, 0x02000000, 0x02000000, len(arm9))
struct.pack_into("<4I", rom, 0x30, ARM7_AT, 0x02380000, 0x02380000, len(arm7))
struct.pack_into("<2I", rom, 0x80, len(rom), 0x4000)
rom[ARM9_AT:ARM9_AT + len(arm9)] = arm9
rom[ARM7_AT:ARM7_AT + len(arm7)] = arm7
crc = 0xFFFF
for byte in rom[:0x15E]:
    crc ^= byte
    for _ in range(8):
        crc = crc >> 1 ^ (0xA001 if crc & 1 else 0)
struct.pack_into("<H", rom, 0x15E, crc)
open(sys.argv[3], "wb").write(rom)
PYTHON

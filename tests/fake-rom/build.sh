#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
elf="$(mktemp)"
arm-none-eabi-gcc -mthumb-interwork -marm -mcpu=arm7tdmi -O2 -ffreestanding -fno-tree-loop-distribute-patterns \
	-nostdlib -Wl,-Ttext=0x080000C0 -Wl,-e,main -o "$elf" player.c
arm-none-eabi-objcopy -O binary "$elf" player.bin
rm "$elf"

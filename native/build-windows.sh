#!/usr/bin/env bash
# Rebuilds nuzcore.dll and nuzds.dll for 64-bit Windows. Only needed after changing native/ or an emulator's version.
# Runs on Linux or WSL, and needs CMake, Ninja and MinGW-w64 (on Ubuntu: g++-mingw-w64-x86-64-posix). Extra arguments go
# to CMake.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
out="$here/../src/Pokemulator.Desktop/libs/win-x64"
mkdir -p "$out"

build_library() { # source folder, build folder, name, then arguments for CMake
	local source="$1" build="$2" name="$3"
	shift 3
	cmake -S "$source" -B "$build" -G Ninja -DCMAKE_TOOLCHAIN_FILE="$here/windows-x64.cmake" \
		-DCMAKE_BUILD_TYPE=Release -Wno-dev "$@"
	cmake --build "$build" --target "$name"
	x86_64-w64-mingw32-strip -o "$out/$name.dll" "$build/lib$name.dll"
}

build_library "$here" "$here/build/win-x64" nuzcore "$@"
build_library "$here/ds" "$here/build/ds-win-x64" nuzds "$@"

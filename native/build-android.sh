#!/usr/bin/env bash
# Rebuilds libnuzcore.so and libnuzds.so for Android. Only needed after changing native/ or an emulator's version.
# Needs CMake, Ninja and the Android NDK (set ANDROID_NDK_HOME). Extra arguments go to CMake.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
: "${ANDROID_NDK_HOME:?Set ANDROID_NDK_HOME to your Android NDK folder}"

build_library() { # source folder, build folder, name, ABI, then arguments for CMake
	local source="$1" build="$2" name="$3" abi="$4"
	shift 4
	cmake -S "$source" -B "$build" -G Ninja \
		-DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
		-DANDROID_ABI="$abi" -DANDROID_PLATFORM=android-26 -DCMAKE_BUILD_TYPE=Release -Wno-dev "$@"
	cmake --build "$build" --target "$name"
	local out="$here/../src/Pokemulator.Android/libs/$abi"
	mkdir -p "$out"
	"$ANDROID_NDK_HOME"/toolchains/llvm/prebuilt/*/bin/llvm-strip -o "$out/lib$name.so" "$build/lib$name.so"
}

for abi in arm64-v8a armeabi-v7a x86_64; do
	build_library "$here" "$here/build/$abi" nuzcore "$abi" "$@"
done
# DS games are only fast enough where melonDS can translate their code, which leaves out 32-bit phones. Its x86-64 code,
# only used by virtual phones, needs Android 10.
build_library "$here/ds" "$here/build/ds-arm64-v8a" nuzds arm64-v8a "$@"
build_library "$here/ds" "$here/build/ds-x86_64" nuzds x86_64 -DANDROID_PLATFORM=android-29 "$@"

#!/usr/bin/env bash
# Rebuilds libnuzcore.so for Android. Only needed after changing native/ or the mGBA version.
# Needs CMake, Ninja and the Android NDK (set ANDROID_NDK_HOME). Extra arguments go to CMake.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
: "${ANDROID_NDK_HOME:?Set ANDROID_NDK_HOME to your Android NDK folder}"

for abi in arm64-v8a armeabi-v7a x86_64; do
	build="$here/build/$abi"
	cmake -S "$here" -B "$build" -G Ninja \
		-DCMAKE_TOOLCHAIN_FILE="$ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" \
		-DANDROID_ABI="$abi" -DANDROID_PLATFORM=android-24 -DCMAKE_BUILD_TYPE=Release -Wno-dev "$@"
	cmake --build "$build" --target nuzcore
	out="$here/../src/Pokemulator.Android/libs/$abi"
	mkdir -p "$out"
	"$ANDROID_NDK_HOME"/toolchains/llvm/prebuilt/*/bin/llvm-strip -o "$out/libnuzcore.so" "$build/libnuzcore.so"
done

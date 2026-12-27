# Rebuilds libnuzcore.so for Android. Only needed after changing native/ or the mGBA version.
# Needs CMake, Ninja and the Android NDK (set ANDROID_NDK_HOME).
$ErrorActionPreference = 'Stop'
if (-not $env:ANDROID_NDK_HOME) { throw 'Set ANDROID_NDK_HOME to your Android NDK folder' }

foreach ($abi in 'arm64-v8a', 'armeabi-v7a', 'x86_64') {
    $build = Join-Path $PSScriptRoot "build/$abi"
    cmake -S $PSScriptRoot -B $build -G Ninja `
        "-DCMAKE_TOOLCHAIN_FILE=$env:ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" `
        "-DANDROID_ABI=$abi" -DANDROID_PLATFORM=android-24 -DCMAKE_BUILD_TYPE=Release -Wno-dev
    if ($LASTEXITCODE) { throw "CMake configure failed for $abi" }
    cmake --build $build --target nuzcore
    if ($LASTEXITCODE) { throw "Build failed for $abi" }

    $out = Join-Path $PSScriptRoot "../src/Pokemulator.Android/libs/$abi"
    New-Item -ItemType Directory -Force $out | Out-Null
    $strip = Get-Item "$env:ANDROID_NDK_HOME/toolchains/llvm/prebuilt/*/bin/llvm-strip*" | Select-Object -First 1
    & $strip.FullName -o (Join-Path $out 'libnuzcore.so') (Join-Path $build 'libnuzcore.so')
    if ($LASTEXITCODE) { throw "Strip failed for $abi" }
}

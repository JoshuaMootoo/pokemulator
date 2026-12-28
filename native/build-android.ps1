# Rebuilds libnuzcore.so and libnuzds.so for Android. Only needed after changing native/ or an emulator's version.
# Needs CMake, Ninja and the Android NDK (set ANDROID_NDK_HOME).
$ErrorActionPreference = 'Stop'
if (-not $env:ANDROID_NDK_HOME) { throw 'Set ANDROID_NDK_HOME to your Android NDK folder' }

function Build-Library($source, $build, $name, $abi, $platform) {
    cmake -S $source -B $build -G Ninja `
        "-DCMAKE_TOOLCHAIN_FILE=$env:ANDROID_NDK_HOME/build/cmake/android.toolchain.cmake" `
        "-DANDROID_ABI=$abi" "-DANDROID_PLATFORM=$platform" -DCMAKE_BUILD_TYPE=Release -Wno-dev
    if ($LASTEXITCODE) { throw "CMake configure failed for $name on $abi" }
    cmake --build $build --target $name
    if ($LASTEXITCODE) { throw "Build failed for $name on $abi" }

    $out = Join-Path $PSScriptRoot "../src/Pokemulator.Android/libs/$abi"
    New-Item -ItemType Directory -Force $out | Out-Null
    $strip = Get-Item "$env:ANDROID_NDK_HOME/toolchains/llvm/prebuilt/*/bin/llvm-strip*" | Select-Object -First 1
    & $strip.FullName -o (Join-Path $out "lib$name.so") (Join-Path $build "lib$name.so")
    if ($LASTEXITCODE) { throw "Strip failed for $name on $abi" }
}

foreach ($abi in 'arm64-v8a', 'armeabi-v7a', 'x86_64') {
    Build-Library $PSScriptRoot (Join-Path $PSScriptRoot "build/$abi") 'nuzcore' $abi 'android-26'
}
# DS games are only fast enough where melonDS can translate their code, which leaves out 32-bit phones. Its x86-64 code,
# only used by virtual phones, needs Android 10.
$ds = Join-Path $PSScriptRoot 'ds'
Build-Library $ds (Join-Path $PSScriptRoot 'build/ds-arm64-v8a') 'nuzds' 'arm64-v8a' 'android-26'
Build-Library $ds (Join-Path $PSScriptRoot 'build/ds-x86_64') 'nuzds' 'x86_64' 'android-29'

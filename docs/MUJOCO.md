# MuJoCo smoke scene

`Assets/Scenes/MujocoSmoke.unity` starts a MuJoCo plane and a free-joint box with its center 0.5 m above the plane. Unity draws the meshes but uses no Rigidbody or Collider for them. The upstream `MjScene` builds the native model, calls `mj_step` each Unity fixed update, and synchronizes the transforms. The smoke component samples native body position and joint velocity after those steps. MuJoCo Z-up maps to Unity Y-up; `box_z` in the log is the native vertical coordinate, in meters. The box half-size is 0.1 m.

The manifest pins the [official Unity plug-in](https://mujoco.readthedocs.io/en/4.1.0/unity.html) to [MuJoCo 4.1.0](https://github.com/google-deepmind/mujoco/releases/tag/4.1.0). Unity resolves the Git tag to `86d5b4407bb22242dfed458c1be8d7e0997ed492`. The plug-in's heightfield code requires Unity's built-in Terrain and Image Conversion modules, even though this scene uses a plane. The renderer is still Built-in. The macOS universal dylib is enabled for the macOS Editor and standalone player only; the Android `.so` is enabled for ARM64 only. Both libraries are tracked by Git LFS.

## Native binaries

The [official macOS universal2 DMG](https://github.com/google-deepmind/mujoco/releases/download/4.1.0/mujoco-4.1.0-macos-universal2.dmg) has SHA-256 `d32ee72dbb63a9a3e40947fabe89d8f16f19c8709c8a7e18ad43797b0ce4e699`. Verify that hash before mounting the DMG read-only. Copy `mujoco.framework/Versions/A/libmujoco.4.1.0.dylib` to `Assets/Plugins/macOS/mujoco.dylib`. If `com.apple.quarantine` is present, remove it with `xattr -d com.apple.quarantine Assets/Plugins/macOS/mujoco.dylib` on the copy only. `lipo -archs` reports `x86_64 arm64`; `mj_version()` returns `4001000`.

| LFS binary | SHA-256 |
| --- | --- |
| `Assets/Plugins/macOS/mujoco.dylib` | `8854fc8d4881bed85a0c844bad8f078d628690ba608198ef833ce1c402dba809` |
| `Assets/Plugins/Android/arm64-v8a/libmujoco.so` | `067765e0422e3b0aa75694a29ae445180f897f94cbdbd52d064f6fefb1b5e310` |

`Assets/StreamingAssets/MuJoCo/` carries the upstream Apache 2.0 license and third-party notices copied from the DMG, plus `NOTICE` and `NOTICE.toolchain` from Android NDK r27c for the Android build. Keep those files with redistributions, including the APK. The Android binary builds upstream source without changes and statically links its C++ runtime.

From a checkout with Git LFS objects present, use CMake 4.2.3 and Ninja 1.13.0. This creates an isolated tool environment and a new native build directory:

```sh
UNITY_ROOT=/Applications/Unity/Hub/Editor/6000.3.30f1
NDK="$UNITY_ROOT/PlaybackEngines/AndroidPlayer/NDK"
NDK_TOOLS="$NDK/toolchains/llvm/prebuilt/darwin-x86_64/bin"
WORK=$(mktemp -d)
python3 -m venv "$WORK/venv"
"$WORK/venv/bin/pip" install cmake==4.2.3 ninja==1.13.0
PATH="$WORK/venv/bin:$PATH" scripts/build_mujoco_android.sh "$NDK" "$WORK/src" "$WORK/build"
python3 -B scripts/check_mujoco_android.py \
  --tools "$NDK_TOOLS" --bindings "$WORK/src/unity/Runtime/Bindings/MjBindings.cs" \
  "$WORK/build/lib/libmujoco.so" Assets/Plugins/Android/arm64-v8a/libmujoco.so
```

The script requires NDK 27.2.12479018, checks the source revision, and builds and strips a Release ARM64 shared library for native Android API 29. It enables flexible page sizes and turns off simulate, examples, tests, Python utilities, and USD. The Ubuntu job downloads the [official Linux r27c archive](https://dl.google.com/android/repository/android-ndk-r27c-linux.zip) and checks its published SHA-1 before running the same script. The job checks the rebuilt and committed `.so` independently against the P/Invokes in upstream `MjBindings.cs`, the Android NDK/API note, and every ELF `PT_LOAD` segment. It checks the ABI and exports, not byte-for-byte parity between Mac and Linux builds.

## Unity and Quest APK

Use an activated Unity 6000.3.30f1 with Android Build Support and its SDK, NDK, and OpenJDK. The build keeps the existing IL2CPP, ARM64-only, Android OpenXR and Meta Quest Support settings. Player minimum Android API is 32, which covers the [Meta OpenXR 2.7 camera requirement](https://docs.unity3d.com/Packages/com.unity.xr.meta-openxr@2.7/manual/features/camera/image-capture.html); the native library can target API 29 independently. The build includes only `MujocoSmoke`. The Android application ID is `com.episodeworks.mujocoquest`, different from episode-weld's `com.episodeworks.episodeweld`, so installing it on a Quest does not replace the episode-weld app.

```sh
UNITY_ROOT=/Applications/Unity/Hub/Editor/6000.3.30f1
UNITY="$UNITY_ROOT/Unity.app/Contents/MacOS/Unity"
"$UNITY" -batchmode -nographics -projectPath "$PWD" -quit \
  -executeMethod MujocoQuest.EditorTools.BuildAndroid.CreateSmokeScene -logFile /tmp/mujoco-unity-quest-scene.log
python3 -B scripts/run_unity_checks.py --unity "$UNITY" --output /tmp/mujoco-unity-quest-checks
"$UNITY" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -quit \
  -executeMethod MujocoQuest.EditorTools.BuildAndroid.BuildSmokeApk -logFile /tmp/mujoco-unity-quest-apk.log
```

To inspect the APK without installing it:

```sh
APK=Builds/mujoco-unity-quest-smoke.apk
unzip -p "$APK" lib/arm64-v8a/libmujoco.so | shasum -a 256
"$UNITY_ROOT/PlaybackEngines/AndroidPlayer/SDK/build-tools/36.0.0/zipalign" -c -P 16 -v 4 "$APK"
```

Compare the unpacked library's SHA-256 to the table. Unity's APK stores `libmujoco.so` compressed and sets `android:extractNativeLibs="true"`. `zipalign` verifies the APK's uncompressed entries; the compressed library is extracted during install and does not need a page-aligned ZIP offset. The native checker separately checks the extracted ELF's `PT_LOAD` alignment.

### Headset check (not run)

With a Quest connected, Developer Mode enabled, and USB debugging authorized, run the following and launch the installed smoke app. The APK is a local build artifact, not committed.

```sh
ADB=/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb
"$ADB" install -r Builds/mujoco-unity-quest-smoke.apk
"$ADB" logcat -s Unity | grep '\[MuJoCo\]'
```

Expect a startup line with `version=4.1.0`, `abi=64-bit`, and `platform=Android`, followed by `box_z` near `0.1` after about one simulated second. The Mac PlayMode test checks the fall and settling around two simulated seconds. Mac results and APK inspection do not establish that the player loads MuJoCo or starts OpenXR on a headset.

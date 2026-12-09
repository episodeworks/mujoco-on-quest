# mujoco-unity-quest

## What this repo is for

MuJoCo's official release ships a Unity plug-in, but no Android library. As-is, MuJoCo can't run on Meta Quest.

This repo is a starter Unity project that fills that gap. It contains:

- MuJoCo 4.1.0 native libraries: `libmujoco.so` for Quest (Android arm64, built with NDK r27c, 16 KB page aligned, all 351 exports the plug-in needs present) and `mujoco.dylib` for the macOS Editor
- The official MuJoCo Unity plug-in `org.mujoco`, pinned to tag 4.1.0
- A falling-box sample scene and EditMode/PlayMode tests
- Quest build settings (IL2CPP, ARM64 only), the APK build command, and the Android library build script

Its Android application ID is `com.episodeworks.mujocoquest`, so installing it on a Quest does not replace the welding app (`com.episodeworks.episodeweld`).

The goal is a starting point for a standalone Quest VR app, with no PC connected, that runs MuJoCo physics in the headset. It is not limited to welding; it can be reused for other VR simulations, such as robot manipulation.

### Status: what has actually been verified

Verified:

- This repo: the Android library build, and the export and 16 KB alignment checks on both the rebuilt and committed `libmujoco.so` (GitHub CI).
- This repo: both GitHub CI jobs pass on `main`.
- Source project episode-weld (PR #8): the Unity Editor EditMode and PlayMode tests passed, and a Quest APK was built.

Not yet verified:

- This repo: the Unity tests and the APK build have not been run here.
- A real Meta Quest: nobody has run it on a headset yet, so loading `libmujoco.so` on the device is unconfirmed.

A minimal Unity 6 + [MuJoCo](https://mujoco.readthedocs.io/en/4.1.0/unity.html) project that runs MuJoCo natively on Meta Quest (Android arm64), with no PC in the loop. It ships one sample scene, `Assets/Scenes/MujocoSmoke.unity`: a MuJoCo ground plane and a free-joint box dropped from 0.5 m. Use it as the starting point for Quest projects that need MuJoCo physics inside Unity.

The MuJoCo pieces come from episode-weld `main` at `a75bbaffb07413ef95b31c74496d67cae19abff7` (PR #8). No welding code is included.

## What's inside

| Path | Contents |
| --- | --- |
| `Packages/manifest.json` | Official MuJoCo Unity plug-in `org.mujoco`, pinned to git tag `4.1.0`; OpenXR 1.19.0, Meta OpenXR 2.7.0, XR Interaction Toolkit 3.7.0, Input System 1.20.2 |
| `Assets/Plugins/macOS/mujoco.dylib` | MuJoCo 4.1.0 native library for the macOS Editor and standalone player (Git LFS) |
| `Assets/Plugins/Android/arm64-v8a/libmujoco.so` | MuJoCo 4.1.0 native library for Quest, arm64-v8a, 16 KB page aligned (Git LFS) |
| `Assets/StreamingAssets/MuJoCo/` | MuJoCo Apache-2.0 license, MuJoCo third-party notices, Android NDK r27c notices |
| `Assets/Scenes/MujocoSmoke.unity` | Falling-box sample scene (the only scene in Build Settings) |
| `Assets/MujocoQuest/Runtime/MujocoSmoke.cs` | Logs `[MuJoCo] version=... abi=... platform=...` at start and `[MuJoCo] box_z=... steps=...` after about 1 s of sim |
| `Assets/MujocoQuest/Editor/BuildAndroid.cs` | Menu and batchmode methods to recreate the sample scene and build the Quest APK |
| `Assets/MujocoQuest/Editor/QuestProjectSettings.cs` | Applies Quest player settings: IL2CPP, ARM64 only, Vulkan, min API 32, OpenXR + Meta Quest feature group |
| `Assets/MujocoQuest/Tests/` | EditMode test (native `mj_version` is 4.1.0) and PlayMode test (box falls and settles on the ground) |
| `scripts/build_mujoco_android.sh` | Builds `libmujoco.so` from MuJoCo 4.1.0 source with NDK r27c |
| `scripts/check_mujoco_android.py` | Checks a `.so` for the plug-in's P/Invoke symbols and 16 KB LOAD alignment |
| `scripts/check_repository.py` | Static checks: Git LFS objects, Unity `.meta` files, package pins |
| `scripts/run_unity_checks.py` | Runs the EditMode and PlayMode tests in batchmode |
| `docs/MUJOCO.md` | Details on the plug-in wiring, native binaries, checksums and APK inspection |

Unity version: 6000.3.30f1. Render pipeline: Built-in. Android application ID: `com.episodeworks.mujocoquest`.

## Open in the Editor

```sh
git clone https://github.com/episodeworks/mujoco-unity-quest.git
cd mujoco-unity-quest
git lfs install
git lfs pull
```

Then in Unity Hub choose **Add > Add project from disk**, pick the folder, and open it with Unity 6000.3.30f1. Open `Assets/Scenes/MujocoSmoke.unity` and press Play. The Console should show:

```text
[MuJoCo] version=4.1.0 abi=64-bit platform=OSXEditor
[MuJoCo] box_z=0.1... steps=...
```

If the macOS library is blocked by Gatekeeper, clear the quarantine flag on the copy only: `xattr -d com.apple.quarantine Assets/Plugins/macOS/mujoco.dylib`.

## Run the tests

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity
python3 -B scripts/run_unity_checks.py --unity "$UNITY" --output /tmp/mujoco-unity-quest-checks
```

Or use **Window > General > Test Runner** in the Editor.

## Rebuild libmujoco.so (Android arm64)

Needs the NDK that comes with Unity's Android Build Support (NDK r27c, 27.2.12479018). CMake and Ninja are installed into a temporary venv.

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

To replace the committed library, copy `$WORK/build/lib/libmujoco.so` to `Assets/Plugins/Android/arm64-v8a/libmujoco.so`. Keep the plug-in tag and the library version the same (both 4.1.0).

## Build the Quest APK

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -quit \
  -executeMethod MujocoQuest.EditorTools.BuildAndroid.BuildSmokeApk -logFile /tmp/mujoco-unity-quest-apk.log
```

Output: `Builds/mujoco-unity-quest.apk` (gitignored). In the Editor the same thing is under **MuJoCo Quest > Build MuJoCo Smoke APK**.

## Install on the Quest and check logs

`adb` is not on PATH; use the one inside Unity's Android SDK folder. On the Quest, turn on Developer Mode, connect it by USB, and accept the USB debugging prompt in the headset.

```sh
ADB=/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb
"$ADB" devices
"$ADB" install -r Builds/mujoco-unity-quest.apk
"$ADB" logcat -s Unity | grep '\[MuJoCo\]'
```

Launch the app in the headset. Expect a startup line with `version=4.1.0`, `abi=64-bit` and `platform=Android`, then `box_z` near `0.1` after about one simulated second. This headset check has not been run yet.

## CI

On GitHub, two jobs run on pull requests and pushes to `main`:

- **LFS, Unity metadata and package pins** (`scripts/check_repository.py`)
- **MuJoCo 4.1.0 Android native ABI**: rebuilds `libmujoco.so` with NDK r27c and checks the rebuilt and committed libraries for the plug-in's symbols and 16 KB alignment

Unity tests are not run on GitHub because they need a licensed Unity Editor. Run them on a Mac with the command above.

## Licenses

- MuJoCo and its Unity plug-in are licensed under the Apache License 2.0.
- The bundled `mujoco.dylib` and `libmujoco.so` are MuJoCo 4.1.0 binaries. Their Apache-2.0 license and third-party notices are in `Assets/StreamingAssets/MuJoCo/LICENSE.txt` and `Assets/StreamingAssets/MuJoCo/THIRD_PARTY_NOTICES.txt`. The Android NDK r27c notices for the Android build are in `ANDROID_NDK_NOTICE.txt` and `ANDROID_NDK_NOTICE.toolchain.txt` in the same folder. Keep these files with any redistribution, including APKs.
- This repository has no separate license file for its own template code.

# mujoco-unity-quest

## What this repo is for

MuJoCo's official release ships a Unity plug-in but no Android library. This starter supplies an Android ARM64 library, a macOS Editor library, and Quest APK build settings for MuJoCo 4.1.0. It also includes an opt-in [Quest input API](docs/QUEST_INPUT_API.md) for exercising HMD and controller inputs in the Editor without a headset.

### Status: what has actually been verified

Verified:

- Unity 6000.3.30f1 batchmode on macOS: EditMode **2 passed, 0 failed**; PlayMode **4 passed, 0 failed**. The Python sample also ran all four operations against a separate headless Editor.
- The Quest ARM64 IL2CPP build succeeded: `Builds/mujoco-unity-quest.apk`, **42,146,698 bytes**. `unzip -l` listed `lib/arm64-v8a/libmujoco.so`. `MujocoQuest.QuestInput.Editor` was absent from player compilation and the APK's IL2CPP metadata.
- Both GitHub PR jobs passed: **LFS, Unity metadata and package pins** and **MuJoCo 4.1.0 Android native ABI**.

Not verified:

- Nobody has installed or run the app on a real Meta Quest. Loading `libmujoco.so` and receiving real controller input on the device are unconfirmed.
- Physical keyboard input and the Editor GUI were not checked. The input API is Editor-only and does not run on the headset.

The Unity 6 project pairs the official [MuJoCo Unity plug-in](https://mujoco.readthedocs.io/en/4.1.0/unity.html) with the bundled native libraries. Its only scene, `Assets/Scenes/MujocoSmoke.unity`, drops a free-joint box 0.5 m onto a MuJoCo ground plane. The Android library is packaged for Quest; on-device execution is unconfirmed.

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
| `Assets/MujocoQuest/Editor/QuestInput/` | Opt-in Editor API and virtual input rig for the HMD and both controllers |
| `Assets/MujocoQuest/Tests/` | MuJoCo version and falling-box checks, socket input and XRI tests, and player assembly exclusion |
| `scripts/build_mujoco_android.sh` | Builds `libmujoco.so` from MuJoCo 4.1.0 source with NDK r27c |
| `scripts/check_mujoco_android.py` | Checks a `.so` for the plug-in's P/Invoke symbols and 16 KB LOAD alignment |
| `scripts/check_repository.py` | Static checks: Git LFS objects, Unity `.meta` files, package pins |
| `scripts/run_unity_checks.py` | Runs the EditMode and PlayMode tests in batchmode |
| `scripts/quest_input_client.py` | Sends one local input API request |
| `docs/QUEST_INPUT_API.md` | Input fields, supported controls, and sample requests |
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

## Run the Quest input API in batchmode

From the project root, with no other Editor using this checkout:

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -projectPath "$PWD" \
  -executeMethod MujocoQuest.QuestInput.LocalQuestInput.StartBatch \
  -logFile /tmp/mujoco-quest-input.log
```

Do not pass `-quit`. Read the discovery path from the log and use the [sample client](docs/QUEST_INPUT_API.md#sample-client) to send input or shut down the Editor.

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

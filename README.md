# MuJoCo on Meta Quest

Unity draws a box falling onto a plane. MuJoCo 4.1.0 runs the physics and reports the height of the box's center in meters.

**Status:** We built the Android ARM64 APK with Unity 6000.3.30f1 and ran the scene in Play Mode on macOS. We haven't tested the APK on a Quest headset yet.

## Why this repo exists

We didn't know how to run MuJoCo on Quest. Then we found [RoboJackVR: Turning Robot Tasks into VR Games for Scalable Demonstration Collection](https://arxiv.org/abs/2611.33731) by Ben Ma (CosmicFlow Technology) and Jixuan Cai, [arXiv:2611.33731v1, 25 Nov 2026](https://arxiv.org/html/2611.33731v1).

RoboJackVR connects Unity to native Android ARM64 libraries. We built MuJoCo 4.1.0 for Android ARM64 [from source](scripts/build_mujoco_android.sh) and connected it to Unity with the official `org.mujoco` 4.1.0 plug-in.

## Why it matters

The [Unity plug-in instructions](https://mujoco.readthedocs.io/en/stable/unity.html) cover native libraries for macOS, Linux and Windows. They don't list Android. In a [2024 discussion about Android support](https://github.com/google-deepmind/mujoco/discussions/1638), one participant reported compiling MuJoCo for Android and running it natively in a Unity app on Quest 2.

In [RoboJackVR](https://arxiv.org/abs/2611.33731), the Quest runs MuJoCo and records robot demonstrations locally. Collection needs no external PC or simulation server.

## Run on a Mac

Install Git LFS. In Unity Hub, install Unity **6000.3.30f1** with Android Build Support, including the SDK, NDK and OpenJDK. The bundled Editor library supports macOS only.

```sh
git lfs install
git clone https://github.com/episodeworks/mujoco-unity-quest.git
cd mujoco-unity-quest
git lfs pull
```

In Unity Hub, add the cloned folder and open it. Let Unity fetch the packages. Open `Assets/Scenes/MujocoSmoke.unity` and press **Play**. Look in the Console for lines like these:

```text
[MuJoCo] version=4.1.0 abi=64-bit platform=OSXEditor
[MuJoCo] box_z=0.099633 steps=51
```

The box starts at 0.5 m. After one simulated second, `box_z` should be close to 0.1 m. MuJoCo's Z axis corresponds to Unity's Y axis.

## Build and install

In **File > Build Profiles**, switch to Android. Choose **MuJoCo Quest > Build MuJoCo Smoke APK**. The scene is already in the project. **Create MuJoCo Smoke Scene** overwrites it.

Alternatively, close the project in Unity and run this from the repo root. Adjust `ROOT` for a custom macOS installation.

```sh
ROOT=/Applications/Unity/Hub/Editor/6000.3.30f1
UNITY="$ROOT/Unity.app/Contents/MacOS/Unity"
"$UNITY" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -quit \
  -executeMethod MujocoQuest.EditorTools.BuildAndroid.BuildSmokeApk \
  -logFile /tmp/mujoco-unity-quest-apk.log
```

Enable Developer Mode on the Quest, connect it over USB and accept the USB debugging prompt. Use `adb` from Unity's Android SDK:

```sh
ROOT=/Applications/Unity/Hub/Editor/6000.3.30f1
ADB="$ROOT/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb"
"$ADB" devices
"$ADB" install -r Builds/mujoco-unity-quest.apk
"$ADB" logcat -T 1 -s Unity | grep -F '[MuJoCo]'
```

Launch the app in the headset while logcat runs. Expect `version=4.1.0 abi=64-bit platform=Android`, then `box_z` near 0.1.

## Make it yours

In **Edit > Project Settings > Player**, change **Company Name** and **Product Name**. Under **Android > Other Settings > Identification**, override **Package Name** and replace `com.episodeworks.mujocoquest` with your own ID. Neither `QuestProjectSettings.cs` nor `BuildAndroid.cs` overrides these values. The APK filename stays the same.

### Use your own MJCF

The APK uses the saved scene, not a runtime XML file. `MujocoSmoke.cs` activates `Geometry` and `MjScene` compiles the Unity components into a native model.

1. Put your XML in `Models/` at the repo root. Keep meshes and other files at the relative paths your XML uses.
2. Open `MujocoSmoke.unity` outside Play mode. Choose **Assets > Import MuJoCo Scene** and select the XML. The importer writes generated assets under `Assets/Local/MjImports/`.
3. For a model with a free joint, replace the children of the inactive `MuJoCo Smoke > Geometry` with the imported hierarchy. On **MuJoCo Smoke**, assign **Box** to the imported `MjBody` and **Free Joint** to its `MjFreeJoint`. Save and press Play. `box_z` now reports that body's height.

For a model without a free joint, leave the imported hierarchy active and remove the original **MuJoCo Smoke** object and its children. The plug-in runs the model without the box-specific logger or its two messages. Save at the same scene path before rebuilding. The included Play Mode test expects the original box.

## Rebuild the Android library (optional)

The APK uses the bundled ARM64 library. To build a separate copy with CMake, Ninja and NDK r27c on macOS or Linux x86-64, set `NDK` to the NDK directory and run:

```sh
WORK=$(mktemp -d)
scripts/build_mujoco_android.sh "$NDK" "$WORK/src" "$WORK/build"
```

The script checks out MuJoCo 4.1.0 and writes `$WORK/build/lib/libmujoco.so`.

## Licenses

The repository's own code uses the [MIT License](LICENSE). The bundled MuJoCo binaries (`mujoco.dylib` and `libmujoco.so`) and the MuJoCo Unity plug-in remain under Apache-2.0. Keep the license, third-party notices and Android NDK notices in [Assets/StreamingAssets/MuJoCo/](Assets/StreamingAssets/MuJoCo/) with redistributions.

# MuJoCo on Meta Quest

A minimal Unity project that runs MuJoCo 4.1.0 physics on a Meta Quest headset. The scene drops a box onto a plane, and MuJoCo logs the height of the box's center.

**Status:** Verified on a real Meta Quest 3 on 2026-12-16. The app logged `version=4.1.0 abi=64-bit platform=Android` and `box_z=0.099633`.

## Why this repo exists

We didn't know how to run MuJoCo on Quest. Then we found [RoboJackVR: Turning Robot Tasks into VR Games for Scalable Demonstration Collection](https://arxiv.org/abs/2611.33731) by Ben Ma and Jixuan Cai, which runs MuJoCo simulation on Quest headsets. So we built MuJoCo 4.1.0 for Android ARM64 from source and connected it to Unity with the official `org.mujoco` 4.1.0 plug-in.

## Why it matters

The [Unity plug-in instructions](https://mujoco.readthedocs.io/en/stable/unity.html) cover native libraries for macOS, Linux and Windows, but not Android. In [RoboJackVR](https://arxiv.org/abs/2611.33731), the Quest runs MuJoCo and records robot demonstrations locally, with no external PC or simulation server.

## Prerequisites

- macOS with Unity **6000.3.30f1** and Android Build Support (SDK, NDK, OpenJDK)
- Git LFS
- A Meta Quest with Developer Mode on

The bundled Editor library supports macOS only.

## Quick start

```sh
git lfs install
git clone https://github.com/episodeworks/mujoco-on-quest.git
cd mujoco-on-quest
git lfs pull
```

Add the folder in Unity Hub and open it with Unity 6000.3.30f1. Open `Assets/Scenes/MujocoSmoke.unity` and press **Play**. The Console shows:

```text
[MuJoCo] version=4.1.0 abi=64-bit platform=OSXEditor
[MuJoCo] box_z=0.099633 steps=51
```

## Build the APK

Choose **MuJoCo Quest > Build MuJoCo Smoke APK**, or run from the repo root:

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -projectPath "$PWD" -buildTarget Android -quit \
  -executeMethod MujocoQuest.EditorTools.BuildAndroid.BuildSmokeApk -logFile /tmp/mujoco-on-quest-apk.log
```

The APK is written to `Builds/mujoco-unity-quest.apk`.

## Install on the Quest

Connect the Quest over USB and accept the USB debugging prompt.

```sh
ADB=/Applications/Unity/Hub/Editor/6000.3.30f1/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb
"$ADB" install -r Builds/mujoco-unity-quest.apk
"$ADB" shell monkey -p com.episodeworks.mujocoonquest -c android.intent.category.LAUNCHER 1
"$ADB" logcat -d -s Unity | grep -F '[MuJoCo]'
```

Expect `version=4.1.0 abi=64-bit platform=Android`, then `box_z` near 0.1. The headset must be awake; while it sleeps, the app pauses before the scene runs. To use your own app ID or product name, change them in **Project Settings > Player**.

## Use your own MJCF

Open `MujocoSmoke.unity`, choose **Assets > Import MuJoCo Scene** and select your XML. Replace the children of the inactive `MuJoCo Smoke > Geometry` with the imported hierarchy, assign its `MjBody` and `MjFreeJoint` on **MuJoCo Smoke**, save, and rebuild.

## Rebuild the Android library

Optional: see [`scripts/build_mujoco_android.sh`](scripts/build_mujoco_android.sh).

## Licenses

This repository's own code is under the [MIT License](LICENSE). The bundled MuJoCo binaries and the MuJoCo Unity plug-in are under Apache-2.0; keep the notices in [Assets/StreamingAssets/MuJoCo/](Assets/StreamingAssets/MuJoCo/).

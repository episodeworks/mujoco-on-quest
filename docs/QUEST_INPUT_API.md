# Local Quest input API, version 1

Use the Unity Editor to send input to the smoke scene and step MuJoCo without a headset. The API is off by default. Enabling it adds a temporary XRI rig with tracked targets for the HMD and both hands. It pauses automatic MuJoCo stepping without changing the scene camera.

## Start and stop

Open `Assets/Scenes/MujocoSmoke.unity`, enter Play mode, and choose **MuJoCo Quest > Local Quest Input > Enable in Playing Smoke Scene**. The Console prints `[Quest Input] Discovery:` and the path to a new `agent.json`.

To start a separate headless Editor on the same machine, close any Editor using this checkout and run:

```sh
UNITY=/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity
"$UNITY" -batchmode -nographics -projectPath "$PWD" \
  -executeMethod MujocoQuest.QuestInput.LocalQuestInput.StartBatch \
  -logFile /tmp/mujoco-quest-input.log
```

Omit `-quit`. Read the discovery path from the log after the scene enters Play mode. Use **MuJoCo Quest > Local Quest Input > Disable** or send `disable`. A socket `disable` also exits a headless Editor started with `StartBatch`. Disabling the API, leaving Play mode, unloading the scene, reloading assemblies, or quitting removes the listener, discovery directory, and virtual devices and releases the clock. Automatic stepping resumes if the scene is still running. A forced process kill can leave a stale discovery file.

The listener binds only to `127.0.0.1` on an OS-assigned port. Do not forward it. Each enable publishes `version`, `port`, and a new random `token` in the OS temp directory. The directory uses mode `0700` on Unix and the account's temp directory permissions on Windows. Do not log or share the token. This does not isolate mutually untrusted processes running as the same OS user.

The rig, virtual devices, and listener are in `MujocoQuest.QuestInput.Editor`. The build check rejects that assembly in player compilation. The API does not run on the headset.

## Requests and responses

Open one TCP connection per request. Send one UTF-8 JSON object followed by LF. The server handles one request at a time, returns a newline-terminated reply, and closes the connection. Each line is limited to 8,192 bytes before LF. The server bounds inbound I/O to 2.5 seconds and waits up to 5 seconds for the Editor. If a mutation times out, observe before retrying. A paused Editor cannot process requests.

Every request needs `version: 1`, the discovery `token`, and `op`. Extra and missing fields are rejected. Replies have `version: 1`, `source: "program_api"`, `ok`, and either `result` or `error`.

| `op` | Extra request fields | Success `result` |
| --- | --- | --- |
| `describe` | None | `maxSteps`, `maxLineBytes`, `positionLimitMeters`, `trackingBits`, `leftButtons`, `rightButtons` |
| `set_input` | `input` | The same observation as `observe` after the next PlayerLoop update. `input` must be a full snapshot. |
| `observe` | None | `hmd`, `left`, `right`, `native` |
| `advance` | `steps`: integer 1–64 | The same observation as `observe`, after exactly that many native steps. |
| `disable` | None | `{"disabled":true}` before cleanup |

An `error` has `code` and `message`. Codes: `invalid_json`, `request_too_large`, `version`, `unauthorized`, `unknown_operation`, `invalid_request`, `unsupported_control`, `deadline`, `canceled`, `internal_error`, and `response_too_large`. Errors do not echo the request or token. A malformed line gets `invalid_json` when the server can write a reply. An interrupted connection may close without one.

Missing, extra, or invalid `advance` fields return `invalid_request` without stepping. An internal failure during `advance` can leave partial progress. Use `observe` to check before retrying.

## Input and readback

The `input` object has `hmd`, `left`, and `right`. The HMD is a pose. Each hand has `pose`, `trigger`, `grip`, `thumbstick`, and `buttons`.

| Field | Value |
| --- | --- |
| `position` | `[x,y,z]` in Unity tracking-local meters, with +X right, +Y up, and +Z forward. Each component is in `[-100,100]`. |
| `rotation` | Quaternion `[x,y,z,w]` in the same space. Components are in `[-1,1]`; squared magnitude must be within `0.01` of 1. The server normalizes it. |
| `tracked` | Boolean `isTracked`, independent of `trackingMask`. |
| `trackingMask` | Integer `0` through `3`. Bit `1` marks position valid; bit `2` marks rotation valid. The pose driver holds its last applied value for an invalid component. |
| `trigger`, `grip` | Analog values in `[0,1]`. XRI uses them for Activate and Select. |
| `thumbstick` | `[x,y]` with each component in `[-1,1]`, +X right and +Y up. The virtual control applies no radial deadzone. |
| `buttons` | Array of distinct names for controls that are pressed or touched. Omitted names are false. A name unsupported on that hand returns `unsupported_control`. |

Every observation includes each endpoint's `pose` from its Input Actions and `applied` position and rotation from its tracked target. Each hand also returns `thumbstick`, `buttons`, `trigger`, `grip`, `activate`, and `select`. The last four come from XRI input readers; `activate` and `select` use the normal action thresholds. Before the first snapshot the devices are untracked and uninitialized pose actions can return a zero quaternion.

### Capability table

These bindings come from the pinned Input System 1.20.2, XRI 3.7.0, and OpenXR 1.19.0 sources. The controller mappings are in `MetaQuestTouchPlusControllerProfile.cs` and `OculusTouchControllerProfile.cs`. Meta OpenXR 2.7.0 adds no bindings to these profiles. This is a description of the package mappings, not a hardware test.

| Input | API | Package mapping |
| --- | --- | --- |
| HMD pose and tracking | `hmd` | `XRHMD` center-eye pose and tracking state |
| Controller pose and tracking | Hand `pose` | `/input/grip/pose` via `devicePosition`, `deviceRotation`, `isTracked`, `trackingState` |
| Trigger and grip | `trigger`, `grip` | `/input/trigger/value`, `/input/squeeze/value` |
| Trigger touch | `triggerTouch`, both hands | `/input/trigger/touch` |
| Thumbstick | `thumbstick`, `thumbstickClick`, `thumbstickTouch`, both hands | `/input/thumbstick`, `/input/thumbstick/click`, `/input/thumbstick/touch` |
| Thumb rest | `thumbrestTouch`, both hands | `/input/thumbrest/touch` |
| Face buttons | Left `x`, `y`, `xTouch`, `yTouch`; right `a`, `b`, `aTouch`, `bTouch` | Handed `/input/{x,y,a,b}/{click,touch}` |
| Menu | `menu`, left only | `/input/menu/click`; the right system button is not exposed |

The API does not expose grip touch, aim pose, menu touch, eye offsets, headset presence, haptics, hand joints, or pressure and proximity extensions. It does not inject keyboard input or emulate the Quest runtime.

## Native clock and Box pose

Enabling the API takes over the smoke scene's MuJoCo clock at its current time. While the API is enabled, only `advance` steps MuJoCo. It returns the observation immediately after the requested steps without waiting for another frame. Neither `set_input` nor `observe` steps MuJoCo. Unity time, other physics, and XR input still update independently.

`native.seconds` is `mjData.time`, `native.stepSeconds` is the model timestep, and `native.steps` counts completed steps since the scene loaded. To advance by a duration, compute a step count from `native.stepSeconds`.

`native.bodies.Box` reports the most recently evaluated native Box pose. `position` uses Unity world axes and meters. `rotation` is a Unity world quaternion `[x,y,z,w]`. These are not tracking-local XR values. The smoke scene has no marker site.

## Sample client

Set `DISCOVERY` to the path the Editor printed, then run:

```sh
python3 scripts/quest_input_client.py "$DISCOVERY" describe
python3 scripts/quest_input_client.py "$DISCOVERY" set_input <<'JSON'
{"hmd":{"position":[0,1.65,0],"rotation":[0,0,0,1],"trackingMask":3,"tracked":true},
 "left":{"pose":{"position":[-0.25,1.25,0.45],"rotation":[0,0,0,1],"trackingMask":3,"tracked":true},
         "trigger":0.25,"grip":0.75,"thumbstick":[-0.25,0.5],"buttons":["triggerTouch","xTouch"]},
 "right":{"pose":{"position":[0.25,1.25,0.45],"rotation":[0,0,0,1],"trackingMask":3,"tracked":true},
          "trigger":0.75,"grip":0,"thumbstick":[0,0],"buttons":["a","aTouch"]}}
JSON
python3 scripts/quest_input_client.py "$DISCOVERY" observe
python3 scripts/quest_input_client.py "$DISCOVERY" advance 17
python3 scripts/quest_input_client.py "$DISCOVERY" disable
```

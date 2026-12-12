using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Endpoint = MujocoQuest.QuestInput.QuestSmokeRig.Endpoint;
using Button = MujocoQuest.QuestInput.QuestSmokeRig.Endpoint.Button;

namespace MujocoQuest.QuestInput
{
    internal static class QuestInputProtocol
    {
        const int PositionLimit = 100;
        const int TrackingBits = (int)(UnityEngine.XR.InputTrackingState.Position | UnityEngine.XR.InputTrackingState.Rotation);
        static readonly Button[] Buttons = (Button[])Enum.GetValues(typeof(Button));

        static string Name(Button button, bool left) => button switch
        {
            Button.Primary => left ? "x" : "a",
            Button.Secondary => left ? "y" : "b",
            Button.PrimaryTouch => left ? "xTouch" : "aTouch",
            Button.SecondaryTouch => left ? "yTouch" : "bTouch",
            Button.ThumbstickClick => "thumbstickClick",
            Button.ThumbstickTouch => "thumbstickTouch",
            Button.TriggerTouch => "triggerTouch",
            Button.ThumbrestTouch => "thumbrestTouch",
            Button.Menu => "menu",
            _ => throw new ArgumentOutOfRangeException(nameof(button)),
        };

        static IEnumerable<Button> SupportedButtons(bool left) => Buttons.Where(button => left || button != Button.Menu);

        public static string Operation(JObject request)
        {
            if (request["op"]?.Type != JTokenType.String)
                throw Invalid("op must be a string.");
            string op = (string)request["op"];
            switch (op)
            {
                case "set_input": Object(request, "version", "op", "input"); break;
                case "advance": Object(request, "version", "op", "steps"); break;
                case "observe":
                case "describe":
                case "disable": Object(request, "version", "op"); break;
                default: throw new ApiError("unknown_operation", "Unknown operation.");
            }
            return op;
        }

        public static void SetInput(JObject request, VirtualQuest quest)
        {
            var input = Object(request["input"], "hmd", "left", "right");
            quest.Queue(ParsePose(input["hmd"]), ParseHand(input["left"], true), ParseHand(input["right"], false));
        }

        public static int AdvanceSteps(JObject request) => Integer(request["steps"], 1, MujocoSmoke.MaxManualSteps);

        public static JObject Describe() => new()
        {
            ["maxSteps"] = MujocoSmoke.MaxManualSteps,
            ["maxLineBytes"] = LocalInputTransport.MaxLineBytes,
            ["positionLimitMeters"] = PositionLimit,
            ["trackingBits"] = new JObject { ["position"] = 1, ["rotation"] = 2 },
            ["leftButtons"] = new JArray(SupportedButtons(true).Select(button => Name(button, true))),
            ["rightButtons"] = new JArray(SupportedButtons(false).Select(button => Name(button, false))),
        };

        public static JObject Observe(MujocoSmoke smoke, QuestSmokeRig rig)
        {
            var native = smoke.ObserveNative();
            return new JObject
            {
                ["hmd"] = ObserveEndpoint(rig.Head),
                ["left"] = ObserveHand(rig.Left, true),
                ["right"] = ObserveHand(rig.Right, false),
                ["native"] = new JObject
                {
                    ["seconds"] = native.seconds,
                    ["stepSeconds"] = native.stepSeconds,
                    ["steps"] = smoke.Steps,
                    ["bodies"] = new JObject { ["Box"] = PoseJson(native.box.position, native.box.rotation) },
                },
            };
        }

        static JObject ObserveEndpoint(Endpoint endpoint)
        {
            var pose = PoseJson(endpoint.Position.ReadValue<Vector3>(), endpoint.Rotation.ReadValue<Quaternion>());
            pose["trackingMask"] = endpoint.TrackingState.ReadValue<int>();
            pose["tracked"] = endpoint.IsTracked.IsPressed();
            return new JObject
            {
                ["pose"] = pose,
                ["applied"] = PoseJson(endpoint.Target.localPosition, endpoint.Target.localRotation),
            };
        }

        static JObject ObserveHand(Endpoint endpoint, bool left)
        {
            var state = ObserveEndpoint(endpoint);
            Vector2 stick = endpoint.Stick.ReadValue<Vector2>();
            state["thumbstick"] = new JArray(stick.x, stick.y);
            state["trigger"] = endpoint.Interactor.activateInput.ReadValue();
            state["grip"] = endpoint.Interactor.selectInput.ReadValue();
            state["activate"] = endpoint.Interactor.activateInput.ReadIsPerformed();
            state["select"] = endpoint.Interactor.selectInput.ReadIsPerformed();
            state["buttons"] = new JArray(SupportedButtons(left)
                .Where(button => endpoint.GetButton(button).IsPressed()).Select(button => Name(button, left)));
            return state;
        }

        static JObject PoseJson(Vector3 position, Quaternion rotation) => new()
        {
            ["position"] = new JArray(position.x, position.y, position.z),
            ["rotation"] = new JArray(rotation.x, rotation.y, rotation.z, rotation.w),
        };

        static QuestPose ParsePose(JToken value)
        {
            var pose = Object(value, "position", "rotation", "trackingMask", "tracked");
            var position = Array(pose["position"], 3);
            var rotation = Array(pose["rotation"], 4);
            var quaternion = new Quaternion(Number(rotation[0], -1, 1), Number(rotation[1], -1, 1),
                Number(rotation[2], -1, 1), Number(rotation[3], -1, 1));
            if (Mathf.Abs(Quaternion.Dot(quaternion, quaternion) - 1) > 0.01f)
                throw Invalid("Rotation must be a near-unit quaternion.");
            if (pose["tracked"]?.Type != JTokenType.Boolean)
                throw Invalid("tracked must be a boolean.");
            return new QuestPose(new Vector3(Number(position[0], -PositionLimit, PositionLimit),
                    Number(position[1], -PositionLimit, PositionLimit), Number(position[2], -PositionLimit, PositionLimit)),
                quaternion.normalized, Integer(pose["trackingMask"], 0, TrackingBits), (bool)pose["tracked"]);
        }

        static QuestHand ParseHand(JToken value, bool left)
        {
            var hand = Object(value, "pose", "thumbstick", "trigger", "grip", "buttons");
            var stick = Array(hand["thumbstick"], 2);
            if (hand["buttons"] is not JArray names || names.Count > Buttons.Length)
                throw Invalid("buttons must be an array of distinct supported names.");
            uint mask = 0;
            foreach (var token in names)
            {
                if (token.Type != JTokenType.String)
                    throw Invalid("Button names must be strings.");
                var match = SupportedButtons(left).Where(button => Name(button, left) == (string)token).ToArray();
                if (match.Length == 0)
                    throw new ApiError("unsupported_control", "Button is not supported on this hand.");
                uint bit = 1u << (int)match[0];
                if ((mask & bit) != 0)
                    throw Invalid("Button names must be distinct.");
                mask |= bit;
            }
            return new QuestHand(ParsePose(hand["pose"]), new Vector2(Number(stick[0], -1, 1), Number(stick[1], -1, 1)),
                Number(hand["trigger"], 0, 1), Number(hand["grip"], 0, 1), mask);
        }

        static JObject Object(JToken value, params string[] names)
        {
            if (value is not JObject obj || obj.Count != names.Length ||
                obj.Properties().Any(property => !names.Contains(property.Name)))
                throw Invalid("Unexpected or missing object fields.");
            return obj;
        }

        static JArray Array(JToken value, int length)
        {
            if (value is not JArray array || array.Count != length)
                throw Invalid($"Expected an array of length {length}.");
            return array;
        }

        static int Integer(JToken value, int min, int max)
        {
            if (value?.Type != JTokenType.Integer || !int.TryParse(value.ToString(), out int integer) ||
                integer < min || integer > max)
                throw Invalid($"Expected an integer in [{min}, {max}].");
            return integer;
        }

        static float Number(JToken value, float min, float max)
        {
            if ((value?.Type != JTokenType.Integer && value?.Type != JTokenType.Float) ||
                !double.TryParse(value.ToString(Newtonsoft.Json.Formatting.None), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double number) ||
                !double.IsFinite(number) || number < min || number > max)
                throw Invalid($"Expected a finite number in [{min}, {max}].");
            return (float)number;
        }

        static ApiError Invalid(string message) => new("invalid_request", message);
    }
}

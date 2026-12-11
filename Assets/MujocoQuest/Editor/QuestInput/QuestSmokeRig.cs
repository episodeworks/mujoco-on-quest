using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace MujocoQuest.QuestInput
{
    internal sealed class QuestSmokeRig : IDisposable
    {
        readonly GameObject root;
        public XRInteractionManager Manager { get; }
        public Endpoint Head { get; }
        public Endpoint Left { get; }
        public Endpoint Right { get; }

        public QuestSmokeRig(Scene scene)
        {
            root = new GameObject("Quest Input Rig") { hideFlags = HideFlags.DontSave };
            root.SetActive(false);
            try
            {
                SceneManager.MoveGameObjectToScene(root, scene);
                Manager = root.AddComponent<XRInteractionManager>();
                Head = new Endpoint(CreateTarget(root.transform, "HMD", false), null, Manager);
                Left = new Endpoint(CreateTarget(root.transform, "Left Hand", true), "LeftHand", Manager);
                Right = new Endpoint(CreateTarget(root.transform, "Right Hand", true), "RightHand", Manager);
                root.SetActive(true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static Transform CreateTarget(Transform root, string name, bool hand)
        {
            var target = new GameObject(name);
            target.transform.SetParent(root, false);
            if (hand)
            {
                var sphere = target.AddComponent<SphereCollider>();
                sphere.isTrigger = true;
                sphere.radius = 0.065f;
                target.AddComponent<Rigidbody>().isKinematic = true;
            }
            return target.transform;
        }

        public void Dispose()
        {
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            Head?.Dispose();
            Left?.Dispose();
            Right?.Dispose();
        }

        public sealed class Endpoint : IDisposable
        {
            readonly InputActionMap actions;

            public Transform Target { get; }
            public XRDirectInteractor Interactor { get; }
            public InputAction Position { get; }
            public InputAction Rotation { get; }
            public InputAction TrackingState { get; }
            public InputAction IsTracked { get; }
            public InputAction Stick { get; }
            public const string StickControl = "thumbstick";
            public const string TriggerControl = "trigger";
            public const string GripControl = "grip";

            public enum Button
            {
                ThumbstickClick, ThumbstickTouch, TriggerTouch, ThumbrestTouch, Primary, PrimaryTouch,
                Secondary, SecondaryTouch, Menu
            }

            static readonly string[] buttonControls =
            {
                "thumbstickClicked", "thumbstickTouched", "triggerTouched", "thumbrestTouched",
                "primaryButton", "primaryTouched", "secondaryButton", "secondaryTouched", "menu"
            };
            readonly InputAction[] buttons = new InputAction[buttonControls.Length];

            public InputAction GetButton(Button button) => buttons[(int)button];

            internal Endpoint(Transform target, string handUsage, XRInteractionManager manager)
            {
                Target = target;
                bool hmd = handUsage == null;
                string device = hmd ? "<XRHMD>" : $"<XRController>{{{handUsage}}}";
                actions = new InputActionMap(target.name);

                InputAction Bind(string name, string control, string type, InputActionType actionType = InputActionType.Value)
                    => actions.AddAction(name, actionType, $"{device}/{control}", expectedControlLayout: type);

                Position = Bind("Position", hmd ? "centerEyePosition" : "devicePosition", "Vector3");
                Rotation = Bind("Rotation", hmd ? "centerEyeRotation" : "deviceRotation", "Quaternion");
                TrackingState = Bind("Tracking State", "trackingState", "Integer");
                IsTracked = Bind("Is Tracked", "isTracked", "Button", InputActionType.Button);

                if (!hmd)
                {
                    Stick = Bind("Thumbstick", StickControl, "Vector2");
                    for (int i = 0; i < buttonControls.Length; i++)
                        buttons[i] = Bind(buttonControls[i], buttonControls[i], "Button", InputActionType.Button);

                    XRInputButtonReader Reader(string name, string control) =>
                        new(name, inputSourceMode: XRInputButtonReader.InputSourceMode.InputAction)
                        {
                            inputActionPerformed = Bind(name, control, "Axis", InputActionType.Button),
                            inputActionValue = Bind(name + " Value", control, "Axis"),
                        };

                    var select = Reader("Select", GripControl);
                    var activate = Reader("Activate", TriggerControl);
                    Interactor = target.gameObject.AddComponent<XRDirectInteractor>();
                    Interactor.interactionManager = manager;
                    Interactor.selectInput = select;
                    Interactor.activateInput = activate;
                }

                var driver = target.gameObject.AddComponent<TrackedPoseDriver>();
                driver.positionInput = new InputActionProperty(Position);
                driver.rotationInput = new InputActionProperty(Rotation);
                driver.trackingStateInput = new InputActionProperty(TrackingState);
                actions.Enable();
            }

            public void RestrictTo(InputDevice device)
            {
                actions.devices = device == null ? null : new UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>(
                    new[] { device });
            }

            public void Dispose() => actions.Dispose();
        }
    }
}

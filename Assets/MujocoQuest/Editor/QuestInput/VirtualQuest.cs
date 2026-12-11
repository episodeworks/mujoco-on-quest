using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

namespace MujocoQuest.QuestInput
{
    internal readonly struct QuestPose
    {
        public readonly Vector3 Position;
        public readonly Quaternion Rotation;
        public readonly int TrackingState;
        public readonly bool IsTracked;

        public QuestPose(Vector3 position, Quaternion rotation, int trackingState, bool isTracked)
        {
            Position = position;
            Rotation = rotation;
            TrackingState = trackingState;
            IsTracked = isTracked;
        }
    }

    internal readonly struct QuestHand
    {
        public readonly QuestPose Pose;
        public readonly Vector2 Stick;
        public readonly float Trigger;
        public readonly float Grip;
        public readonly uint Buttons;

        public QuestHand(QuestPose pose, Vector2 stick, float trigger, float grip, uint buttons)
        {
            Pose = pose;
            Stick = stick;
            Trigger = trigger;
            Grip = grip;
            Buttons = buttons;
        }
    }

    [StructLayout(LayoutKind.Explicit, Size = 56)]
    internal struct VirtualHandState : IInputStateTypeInfo
    {
        public FourCC format => new('M', 'Q', 'H', 'N');

        [FieldOffset(0), InputControl(name = "devicePosition")]
        public Vector3 position;
        [FieldOffset(12), InputControl(name = "deviceRotation")]
        public Quaternion rotation;
        [FieldOffset(28), InputControl(name = "trackingState", layout = "Integer")]
        public int trackingState;
        [FieldOffset(32), InputControl(name = "isTracked", layout = "Button", bit = 0)]
        public uint tracked;
        [FieldOffset(36), InputControl(name = QuestSmokeRig.Endpoint.StickControl, layout = "Vector2")]
        public Vector2 stick;
        [FieldOffset(44), InputControl(name = QuestSmokeRig.Endpoint.TriggerControl, layout = "Axis")]
        public float trigger;
        [FieldOffset(48), InputControl(name = QuestSmokeRig.Endpoint.GripControl, layout = "Axis")]
        public float grip;
        [FieldOffset(52)]
        [InputControl(name = "thumbstickClicked", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.ThumbstickClick)]
        [InputControl(name = "thumbstickTouched", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.ThumbstickTouch)]
        [InputControl(name = "triggerTouched", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.TriggerTouch)]
        [InputControl(name = "thumbrestTouched", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.ThumbrestTouch)]
        [InputControl(name = "primaryButton", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.Primary)]
        [InputControl(name = "primaryTouched", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.PrimaryTouch)]
        [InputControl(name = "secondaryButton", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.Secondary)]
        [InputControl(name = "secondaryTouched", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.SecondaryTouch)]
        [InputControl(name = "menu", layout = "Button", bit = (uint)QuestSmokeRig.Endpoint.Button.Menu)]
        public uint buttons;
    }

    [InputControlLayout(stateType = typeof(XRSimulatedHMDState), canRunInBackground = true)]
    sealed class MujocoQuestVirtualHmd : XRSimulatedHMD {}

    [InputControlLayout(stateType = typeof(VirtualHandState), canRunInBackground = true)]
    sealed class MujocoQuestVirtualHand : XRController {}

    internal sealed class VirtualQuest : IDisposable
    {
        readonly QuestSmokeRig rig;
        public InputDevice Head { get; }
        public InputDevice Left { get; }
        public InputDevice Right { get; }

        public VirtualQuest(QuestSmokeRig rig)
        {
            this.rig = rig;
            try
            {
                InputSystem.RegisterLayout<MujocoQuestVirtualHmd>();
                InputSystem.RegisterLayout<MujocoQuestVirtualHand>();
                Head = InputSystem.AddDevice<MujocoQuestVirtualHmd>();
                Left = InputSystem.AddDevice<MujocoQuestVirtualHand>();
                Right = InputSystem.AddDevice<MujocoQuestVirtualHand>();
                if (!Head.added || !Left.added || !Right.added)
                    throw new InvalidOperationException("The Input System removed a virtual Quest device during setup.");
                InputSystem.SetDeviceUsage(Left, CommonUsages.LeftHand);
                InputSystem.SetDeviceUsage(Right, CommonUsages.RightHand);
                rig.Head.RestrictTo(Head);
                rig.Left.RestrictTo(Left);
                rig.Right.RestrictTo(Right);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal void Queue(QuestPose head, QuestHand left, QuestHand right)
        {
            InputSystem.QueueStateEvent(Head, new XRSimulatedHMDState
            {
                centerEyePosition = head.Position,
                centerEyeRotation = head.Rotation,
                devicePosition = head.Position,
                deviceRotation = head.Rotation,
                trackingState = head.TrackingState,
                isTracked = head.IsTracked,
            });
            QueueHand(Left, left);
            QueueHand(Right, right);
        }
        static void QueueHand(InputDevice device, QuestHand hand) => InputSystem.QueueStateEvent(device, new VirtualHandState
        {
            position = hand.Pose.Position,
            rotation = hand.Pose.Rotation,
            trackingState = hand.Pose.TrackingState,
            tracked = hand.Pose.IsTracked ? 1u : 0u,
            stick = hand.Stick,
            trigger = hand.Trigger,
            grip = hand.Grip,
            buttons = hand.Buttons,
        });

        public void Dispose()
        {
            if (rig != null)
            {
                rig.Head.RestrictTo(null);
                rig.Left.RestrictTo(null);
                rig.Right.RestrictTo(null);
            }
            InputSystem.RemoveLayout(nameof(MujocoQuestVirtualHmd));
            InputSystem.RemoveLayout(nameof(MujocoQuestVirtualHand));
        }

    }
}

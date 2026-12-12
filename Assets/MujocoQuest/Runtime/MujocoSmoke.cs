using System;
using System.Runtime.InteropServices;
using Mujoco;
using UnityEngine;
#if UNITY_EDITOR
using SmokeScene = MujocoQuest.MujocoSmokeClock;
#else
using SmokeScene = Mujoco.MjScene;
#endif

namespace MujocoQuest
{
    public sealed class MujocoSmoke : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/MujocoSmoke.unity";
        public const float BoxHalfSize = 0.1f;

        [SerializeField] GameObject geometry;
        [SerializeField] MjBody box;
        [SerializeField] MjFreeJoint freeJoint;
        SmokeScene simulation;

        public int Steps { get; private set; }
        public double SimulatedSeconds { get; private set; }
        public double BoxZ { get; private set; }
        public double VerticalVelocity { get; private set; }
        public static int NativeVersion => MujocoLib.mj_version();

        public void Configure(GameObject geometryRoot, MjBody body, MjFreeJoint joint)
        {
            geometry = geometryRoot;
            box = body;
            freeJoint = joint;
        }

        void Awake()
        {
            simulation = gameObject.AddComponent<SmokeScene>();
            geometry.SetActive(true);
        }

        void OnEnable()
        {
            simulation.postInitEvent += ReadInitialState;
            simulation.postUpdateEvent += ReadStep;
        }

        void OnDisable()
        {
            simulation.postInitEvent -= ReadInitialState;
            simulation.postUpdateEvent -= ReadStep;
        }

        void Start()
        {
            var version = Marshal.PtrToStringAnsi(MujocoLib.mj_versionString());
            Debug.Log($"[MuJoCo] version={version} abi={IntPtr.Size * 8}-bit platform={Application.platform}");
        }

        void ReadInitialState(object sender, MjStepArgs state)
        {
#if UNITY_EDITOR
            PrepareInitialPose();
#endif
            ReadState(state);
        }

        unsafe void ReadState(MjStepArgs state)
        {
            SimulatedSeconds = state.data->time;
            BoxZ = state.data->xpos[3 * box.MujocoId + 2];
            VerticalVelocity = state.data->qvel[state.model->jnt_dofadr[freeJoint.MujocoId] + 2];
        }

        void ReadStep(object sender, MjStepArgs state)
        {
            bool beforeLogTime = SimulatedSeconds < 1;
            Steps++;
            ReadState(state);
            if (beforeLogTime && SimulatedSeconds >= 1)
                Debug.Log(FormattableString.Invariant($"[MuJoCo] box_z={BoxZ:F6} steps={Steps}"));
        }

#if UNITY_EDITOR
        public const int MaxManualSteps = 64;
        public unsafe bool NativeReady => isActiveAndEnabled && simulation != null && simulation.Data != null;

        public void SetManualClock(bool manual)
        {
            simulation.IsManual = manual;
            PrepareInitialPose();
        }

        unsafe void PrepareInitialPose()
        {
            if (simulation.IsManual && Steps == 0 && NativeReady)
                MujocoLib.mj_kinematics(simulation.Model, simulation.Data);
        }

        public void AdvanceNative(int count) => simulation.Advance(count);

        public unsafe (double seconds, double stepSeconds, Pose box) ObserveNative()
        {
            var data = simulation.Data;
            int body = box.MujocoId;
            return (data->time, simulation.Model->opt.timestep,
                new Pose(MjEngineTool.UnityVector3(MjEngineTool.MjVector3AtEntry(data->xpos, body)),
                    MjEngineTool.UnityQuaternion(MjEngineTool.MjQuaternionAtEntry(data->xquat, body))));
        }
#endif
    }
}

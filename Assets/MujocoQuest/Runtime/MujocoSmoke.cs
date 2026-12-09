using System;
using System.Runtime.InteropServices;
using Mujoco;
using UnityEngine;

namespace MujocoQuest
{
    public sealed class MujocoSmoke : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/MujocoSmoke.unity";
        public const float BoxHalfSize = 0.1f;

        [SerializeField] GameObject geometry;
        [SerializeField] MjBody box;
        [SerializeField] MjFreeJoint freeJoint;
        MjScene simulation;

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
            simulation = gameObject.AddComponent<MjScene>();
            geometry.SetActive(true);
        }

        void OnEnable()
        {
            simulation.postInitEvent += ReadState;
            simulation.postUpdateEvent += ReadStep;
        }

        void OnDisable()
        {
            simulation.postInitEvent -= ReadState;
            simulation.postUpdateEvent -= ReadStep;
        }

        void Start()
        {
            var version = Marshal.PtrToStringAnsi(MujocoLib.mj_versionString());
            Debug.Log($"[MuJoCo] version={version} abi={IntPtr.Size * 8}-bit platform={Application.platform}");
        }

        unsafe void ReadState(object sender, MjStepArgs state)
        {
            SimulatedSeconds = state.data->time;
            BoxZ = state.data->xpos[3 * box.MujocoId + 2];
            VerticalVelocity = state.data->qvel[state.model->jnt_dofadr[freeJoint.MujocoId] + 2];
        }

        void ReadStep(object sender, MjStepArgs state)
        {
            bool beforeLogTime = SimulatedSeconds < 1;
            Steps++;
            ReadState(sender, state);
            if (beforeLogTime && SimulatedSeconds >= 1)
                Debug.Log(FormattableString.Invariant($"[MuJoCo] box_z={BoxZ:F6} steps={Steps}"));
        }
    }
}

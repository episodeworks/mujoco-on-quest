#if UNITY_EDITOR
using System;
using Mujoco;

namespace MujocoQuest
{
    sealed class MujocoSmokeClock : MjScene
    {
        public bool IsManual { get; set; }

        public void Advance(int count)
        {
            if (!IsManual)
                throw new InvalidOperationException("The smoke clock is automatic.");
            if (count < 1 || count > MujocoSmoke.MaxManualSteps)
                throw new ArgumentOutOfRangeException(nameof(count));
            for (int i = 0; i < count; i++)
                base.FixedUpdate();
        }

        new void FixedUpdate()
        {
            if (!IsManual)
                base.FixedUpdate();
        }
    }
}
#endif

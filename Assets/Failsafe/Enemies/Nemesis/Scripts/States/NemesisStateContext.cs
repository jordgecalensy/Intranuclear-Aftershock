using System;
using UnityEngine;

namespace Failsafe.Enemies.Nemesis.States
{
    /// <summary>
    /// Lightweight per-agent shared references for Nemesis FSM states.
    /// </summary>
    public sealed class NemesisStateContext
    {
        public NemesisAgent Agent { get; }
        public NemesisConfig Config { get; }
        public Transform Transform { get; }
        public EnemyMovement Movement { get; }
        public NemesisAnimator Animator { get; }
        public NemesisCloakController Cloak { get; }
        public PlayerGazeSensor Gaze { get; }
        public NemesisHeadLookController HeadLook { get; }
        public MeleeHitbox[] Hitboxes { get; }

        public float DeltaTime { get; internal set; }

        public NemesisStateContext(
            NemesisAgent agent,
            NemesisConfig config,
            Transform transform,
            EnemyMovement movement,
            NemesisAnimator animator,
            NemesisCloakController cloak,
            PlayerGazeSensor gaze,
            NemesisHeadLookController headLook,
            MeleeHitbox[] hitboxes)
        {
            Agent = agent ?? throw new ArgumentNullException(nameof(agent));
            Config = config ?? throw new ArgumentNullException(nameof(config));
            Transform = transform != null ? transform : agent.transform;
            Movement = movement;
            Animator = animator;
            Cloak = cloak;
            Gaze = gaze;
            HeadLook = headLook;
            Hitboxes = hitboxes ?? Array.Empty<MeleeHitbox>();
        }

        public void EndAllMeleeSwings()
        {
            for (int i = 0; i < Hitboxes.Length; i++)
            {
                if (Hitboxes[i] != null)
                    Hitboxes[i].EndSwing();
            }
        }
    }
}

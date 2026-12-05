using System;
using UnityEngine;

namespace ZombieSurvivalRun
{
    // Keep input/spawns at -90 in Game.Update, then finish the same frame
    // after world contacts and character poses (0), before carried effects (40).
    [DefaultExecutionOrder(30)]
    sealed class ZSRRunFrame : MonoBehaviour
    {
        ZSRGame game;

        internal void Bind(ZSRGame owner) => game = owner;

        void LateUpdate()
        {
            if (game != null && game.isActiveAndEnabled) game.LateRunFrame();
        }
    }

    // Actors, contacts, and authored poses share a single step per render frame.
    // Repay a short stall over later frames within their existing step limit.
    internal struct ZSRFrameClock
    {
        const float MaximumStep = .05f;
        const float MaximumRecoveryFraction = .25f;
        const float MaximumDebt = .25f;

        float debt;
        internal float Step { get; private set; }

        internal float Advance(float delta)
        {
            if (!(delta > 0f)) return Step = 0f;
            float available = Math.Min(debt + delta, MaximumStep + MaximumDebt);
            // Use a fraction of the live frame duration. A fixed recovery
            // slice can more than double the gait and road speed on a short
            // recovery frame, even though the physics step remains bounded.
            Step = Math.Min(available, Math.Min(MaximumStep, delta * (1f + MaximumRecoveryFraction)));
            debt = available - Step;
            return Step;
        }
    }
}

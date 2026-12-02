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
}

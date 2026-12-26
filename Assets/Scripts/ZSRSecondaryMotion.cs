using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Small bounded springs for the ponytail and strapped field pack.</summary>
    [DefaultExecutionOrder(20)]
    sealed class ZSRSecondaryMotion : MonoBehaviour
    {
        Transform neck, tie, tail;
        Quaternion tieRest, tailRest;
        AnchorMotion hairAnchor, packAnchor;

        // Velocities describe frame intervals. Their midpoints are not one
        // current frame apart when the frame duration varies.
        struct AnchorMotion
        {
            Vector3 previous, velocity;
            float previousStep;
            bool sampled;

            internal Vector3 Acceleration(Vector3 position, float dt)
            {
                Vector3 next = sampled ? (position - previous) / dt : Vector3.zero;
                Vector3 acceleration = previousStep > 0f
                    ? (next - velocity) * (2f / (dt + previousStep)) : Vector3.zero;
                previous = position;
                velocity = next;
                previousStep = sampled ? dt : 0f;
                sampled = true;
                return acceleration;
            }
        }
        Vector2 angle, angularVelocity, tipAngle, tipVelocity;
        Transform pack;
        Quaternion packRest;
        Vector2 packAngle, packVelocity;

        internal static void Attach(Transform root, Transform head, Transform first, Transform second, Transform gear = null)
        {
            if (head == null || (gear == null && (first == null || second == null))) return;
            var motion = root.gameObject.AddComponent<ZSRSecondaryMotion>();
            motion.neck = head;
            motion.tie = first;
            motion.tail = second;
            if (first != null) motion.tieRest = first.localRotation;
            if (second != null) motion.tailRest = second.localRotation;
            motion.pack = gear;
            if (gear != null) motion.packRest = gear.localRotation;
        }

        void LateUpdate()
        {
            if (neck == null) return;
            var game = ZSRGame.Instance;
            if (game != null && !game.IsRunning)
            {
                // Preserve the pose but discard the velocity history across a pause.
                hairAnchor = packAnchor = default;
                return;
            }
            float dt = game != null ? game.FrameStep : Mathf.Min(Time.deltaTime, .05f);
            if (dt <= 0f) return;
            if (tie != null && tail != null)
            {
                var acceleration = hairAnchor.Acceleration(neck.position, dt);
                var target = new Vector2(Mathf.Clamp(-acceleration.y * .19f, -7f, 7f),
                    Mathf.Clamp(acceleration.x * .17f, -9f, 9f));
                angle = Vector2.SmoothDamp(angle, target, ref angularVelocity, .10f, 110f, dt);
                // The lower lock follows the tie, trailing it on a reversal.
                tipAngle = Vector2.SmoothDamp(tipAngle, angle, ref tipVelocity, .087f, 130f, dt);
                tie.localRotation = tieRest * Quaternion.Euler(angle.x*.42f, 0f, angle.y*.42f);
                tail.localRotation = tailRest * Quaternion.Euler(tipAngle.x, 0f, tipAngle.y);
            }
            if (pack != null)
            {
                // The pack is strapped to the chest, independent of gaze and recoil compensation.
                var acceleration = packAnchor.Acceleration(pack.position, dt);
                Vector2 packTarget = new Vector2(Mathf.Clamp(-acceleration.y*.045f,-2.2f,2.2f),
                    Mathf.Clamp(acceleration.x*.035f,-2.5f,2.5f));
                packAngle = Vector2.SmoothDamp(packAngle,packTarget,ref packVelocity,.22f,24f,dt);
                pack.localRotation = packRest * Quaternion.Euler(packAngle.x,0f,packAngle.y);
            }
        }
    }
}

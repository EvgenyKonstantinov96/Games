using UnityEngine;

namespace ZombieSurvivalRun
{
    /// <summary>Transfers weight into a cut. A bent support knee leaves reach for the
    /// planted boot; the other boot is picked up and placed toward the next push.</summary>
    internal sealed class ZSRStrideContacts
    {
        readonly Transform pelvis, actor;
        readonly float hipWidth, sideSign, centredPelvisX;
        readonly ZSRFootPlant left, right;
        float sideSpeed, sideMotion, drop, previousSideSpeed;
        float leftCorrectionShare = .5f;
        bool pelvisAdjusted;
        Vector3 sampledPelvis;
        internal bool LeftSupported { get; private set; }
        internal bool RightSupported { get; private set; }

        internal ZSRStrideContacts(Transform leftAnkle, Transform rightAnkle, Transform pelvis, Transform actor)
        {
            this.pelvis = pelvis;
            this.actor = actor;
            centredPelvisX = pelvis.localPosition.x;
            float span = Vector3.Dot(rightAnkle.parent.parent.position - leftAnkle.parent.parent.position,
                actor.rotation * Vector3.right);
            sideSign = Mathf.Sign(span);
            hipWidth = Mathf.Abs(span);
            left = new ZSRFootPlant(leftAnkle, actor);
            right = new ZSRFootPlant(rightAnkle, actor);
        }

        internal void Restore()
        {
            left.Restore();
            right.Restore();
            if (pelvisAdjusted) pelvis.localPosition = sampledPelvis;
            pelvisAdjusted = false;
        }

        internal void Reset()
        {
            Restore();
            left.Reset();
            right.Reset();
            sideSpeed = sideMotion = drop = previousSideSpeed = 0f;
            leftCorrectionShare = .5f;
            LeftSupported = RightSupported = false;
        }

        // Recenter the pelvis dip on mid-support as contact shortens at
        // speed. Amplitudes are fitted to the aligned run FBXs in metres.
        internal static float Cushion(int hero, float phase, float support, float sprint)
        {
            if (sprint <= 0f) return 0f;
            float amplitude = hero == 1 ? .01270f : .01369f;
            const float cycles = 4f * Mathf.PI;
            float original = Mathf.Sin(cycles * phase + .2513f);
            float distributed = Mathf.Cos(cycles * (phase - .5f * support));
            return amplitude * sprint * (original - .65f * distributed);
        }

        internal void Apply(int hero, float phase, float authoredStance, float pavement, float lateralTravel,
            float phaseTravel, float dt, float inputStep)
        {
            if (dt <= 0f) return;
            float sideways = lateralTravel / dt;
            // Aim the landing boot into a reversal before the hips finish
            // transferring their weight. Limit its lead to the front of the shoe.
            const float maxLead = .04f;
            sideSpeed = Mathf.Lerp(sideSpeed, sideways, 1f - Mathf.Exp(-dt * 42f));
            // Taper into the limit instead of abruptly pinning and unpinning
            // the swinging ankle at ±4.44 m/s.
            float lead = sideSpeed * (.009f / maxLead);
            float landingLead = maxLead * lead / Mathf.Sqrt(1f + lead * lead);
            // A reversal changes the landing direction, but is still a quick
            // side step even while its filtered signed speed crosses zero.
            sideMotion = Mathf.Lerp(sideMotion, Mathf.Abs(sideways), 1f - Mathf.Exp(-dt * 14f));
            float sprint = ZSRHeroGait.SprintBlend(pavement);
            // End support once the hip has passed the foot by a usable
            // fraction of this rig's stance. Eva has a narrower pelvis.
            float sideReach = hipWidth * .78f;
            // Eva moves 6% faster sideways. Match reach and grip to her
            // speed but keep the same braking limit when input ends.
            float sideStepReach = (sideReach + maxLead) * ZSRHeroGait.SideScale(hero);
            // Use this frame's actual travel when a cut starts. The filtered
            // travel only keeps the next heel placement stable as it lets up.
            float lateralStep = Mathf.Max(Mathf.Abs(lateralTravel), sideMotion * dt);
            float stance = Mathf.Min(authoredStance, sideStepReach * phaseTravel / Mathf.Max(.001f, lateralStep));
            float rightPhase = Mathf.Repeat(phase + .5f, 1f);
            LeftSupported = left.BeginStep(phase, stance);
            RightSupported = right.BeginStep(rightPhase, stance);
            Vector3 side = actor.rotation * Vector3.right;
            side.y = 0f;
            side = side.normalized * sideSign;
            sampledPelvis = pelvis.localPosition;
            pelvisAdjusted = true;
            // A long sprint stride needs less side-to-side hip sway than
            // the original run take, particularly through a rapid cut.
            var pelvisPosition = sampledPelvis;
            pelvisPosition.x = Mathf.Lerp(sampledPelvis.x, centredPelvisX, .30f * sprint);
            // Do this before support IK so it can still reach both sole anchors.
            float cushion = Cushion(hero, phase, authoredStance, sprint);
            pelvis.localPosition = pelvisPosition + pelvis.parent.InverseTransformVector(Vector3.up * cushion);
            float travel = pavement * dt;
            // A planted foot can match full lateral travel. Only yield on
            // braking, when a rigid anchor whips the ankle across the hips.
            // Use the live input interval, excluding any repaid road time.
            float currentSpeed = inputStep > 0f ? Mathf.Abs(lateralTravel) / inputStep : 0f;
            const float hardBraking = 20f; // m/s²
            float braking = Mathf.Clamp01((previousSideSpeed - currentSpeed) / Mathf.Max(.001f, hardBraking * inputStep));
            previousSideSpeed = currentSpeed;
            float maxLateralTransfer = Mathf.Lerp(ZSRHeroGait.RunLateralSpeed * ZSRHeroGait.SideScale(hero), 7.2f, braking);
            float pivot = Mathf.MoveTowards(lateralTravel, 0f, maxLateralTransfer * inputStep);
            // On reversal, a boot may have landed with its lead pointing
            // against the new cut. Allow that margin on the anchor only,
            // keeping the same toe-off phase and two-bone reach.
            float anchorRange = sideStepReach + maxLead;
            float requiredDrop = Mathf.Max(LeftSupported ? left.PrepareSupport(travel, anchorRange, pivot) : 0f,
                RightSupported ? right.PrepareSupport(travel, anchorRange, pivot) : 0f);
            drop = Mathf.MoveTowards(drop, requiredDrop, inputStep * (requiredDrop < drop ? .32f : 1.15f));
            pelvis.localPosition -= pelvis.parent.InverseTransformVector(Vector3.up * drop);
            bool leftSupport = LeftSupported, rightSupport = RightSupported;
            float leftLift = SwingLift(phase, authoredStance, left.StepStance, sprint);
            float rightLift = SwingLift(rightPhase, authoredStance, right.StepStance, sprint);
            Vector3 a = left.Target(phase, left.StepStance, leftLift, landingLead);
            Vector3 b = right.Target(rightPhase, right.StepStance, rightLift, landingLead);
            // Land closer to the midline in a straight sprint. Widen before
            // a cut, and never move a supporting sole to correct track width.
            float narrow = .09f * hipWidth * sprint * (1f - Mathf.SmoothStep(0f, 1f, sideMotion * .5f));
            if (!leftSupport) a += side * (narrow * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .9f, phase)));
            if (!rightSupport) b -= side * (narrow * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.4f, .9f, rightPhase)));
            // The input can reverse before the airborne ankle lands. Blend in
            // actor space so this never damps the dodge or slides a support.
            if (!leftSupport) a = left.SettleSwing(a, dt);
            if (!rightSupport) b = right.SettleSwing(b, dt);
            // Keep the planted foot fixed. Ease the correction back to equal
            // shares in flight so neither ankle snaps sideways on toe-off.
            float width = Vector3.Dot(b-a, side);
            float margin = hipWidth * .08f;
            Vector3 correction = side * (LimitTrack(.65f * hipWidth - width, margin) -
                LimitTrack(width - 1.6f * hipWidth, margin));
            if (leftSupport || rightSupport) leftCorrectionShare = leftSupport ? 0f : 1f;
            else leftCorrectionShare = Mathf.MoveTowards(leftCorrectionShare, .5f, 8f * dt);
            if (!leftSupport) a -= correction * leftCorrectionShare;
            if (!rightSupport) b += correction * (1f - leftCorrectionShare);
            left.Place(a, leftSupport, leftLift);
            right.Place(b, rightSupport, rightLift);
        }

        // Blend over the last few millimetres of free movement, matching
        // both slope and position at the bounds. Keep the original hard reach.
        static float LimitTrack(float excess, float margin)
        {
            if (excess >= margin) return excess;
            if (excess <= -margin) return 0f;
            float q = excess + margin;
            return q * q / (4f * margin);
        }

        float SwingLift(float phase, float authoredStance, float stepStance, float sprint)
        {
            if (phase <= stepStance) return drop;
            float clearance = drop;
            // Fold the trailing leg after push-off. Peak before mid-flight so
            // the shin has time to unfold before the next heel strike.
            if (sprint > 0f && phase > authoredStance)
            {
                float flight = (phase - authoredStance) / (1f - authoredStance);
                // The FBX already lifts the heel early. Spread the extra sprint
                // clearance over the swing instead of stacking both peaks.
                const float apex = .48f;
                float arch = flight < apex ? flight / apex : (.94f - flight) / (.94f - apex);
                clearance += .10f * sprint * Mathf.SmoothStep(0f, 1f, arch);
            }
            if (stepStance >= authoredStance) return clearance;
            float cut = Mathf.Clamp01((authoredStance - stepStance) / .20f);
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(stepStance, authoredStance, phase));
            float settle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(authoredStance, authoredStance + .16f, phase));
            return clearance + .045f * cut * lift * settle;
        }
    }

    /// <summary>Tracks the supporting patch of one boot on the moving pavement.
    /// Rotates the two original leg segments around their joints without scaling them.</summary>
    internal sealed class ZSRFootPlant
    {
        readonly Transform thigh, shin, ankle, actor;
        readonly Vector3 heelLocal, ballLocal;
        readonly float maxOffset, soleClearance, legReach;
        Vector3 previousHeel, previousBall, releaseOffset, appliedOffset, supportTarget;
        Quaternion sampledThigh, sampledShin, sampledAnkle;
        bool restorePose, planted;
        float previousPhase, lastSide, lastTarget;
        bool hasSide, phaseKnown;
        internal float StepStance { get; private set; }

        internal Vector3 SettleSwing(Vector3 target, float dt)
        {
            float side = target.x - actor.position.x;
            if (hasSide)
            {
                // Integrate a moving target across the frame. Treating it as
                // stationary injects a speed pulse on short/long frame pairs.
                float u = 64f * dt;
                float decay = Mathf.Exp(-u);
                float from = planted ? lastSide : lastTarget;
                float lag = (side - from) * (1f - decay) / Mathf.Max(.0001f, u);
                target.x += Mathf.Clamp((lastSide - from) * decay - lag, -.09f, .09f);
            }
            lastTarget = side;
            return target;
        }

        internal ZSRFootPlant(Transform foot, Transform actor)
        {
            this.actor = actor;
            ankle = foot;
            shin = foot.parent;
            thigh = shin.parent;
            float footScale = Mathf.Max(.001f, (foot.position - actor.position).y / .095f);
            soleClearance = .006f * footScale;
            heelLocal = foot.InverseTransformPoint(foot.position -
                (actor.forward * .073f + actor.up * .085f) * footScale);
            ballLocal = foot.InverseTransformPoint(foot.position +
                (actor.forward * .163f - actor.up * .085f) * footScale);
            float upper = (shin.position - thigh.position).magnitude, lower = (foot.position - shin.position).magnitude;
            legReach = upper + lower - Mathf.Min(upper, lower) * .02f;
            maxOffset = (upper + lower) * .42f;
        }

        internal void Restore()
        {
            if (!restorePose) return;
            thigh.localRotation = sampledThigh;
            shin.localRotation = sampledShin;
            ankle.localRotation = sampledAnkle;
            restorePose = false;
        }

        internal void Reset()
        {
            Restore();
            planted = false;
            phaseKnown = hasSide = false;
            releaseOffset = appliedOffset = Vector3.zero;
        }

        internal bool BeginStep(float phase, float desiredStance)
        {
            // A longer next stance must not replant a foot already recovering
            // through the air when steering is released or Walk fades in.
            if (!phaseKnown || phase < previousPhase) StepStance = desiredStance;
            // A cut can end contact now. It cannot move toe-off back through
            // frames already displayed, skipping the start of swing and
            // releasing the boot offset in one frame.
            else StepStance = Mathf.Min(StepStance, Mathf.Max(previousPhase, desiredStance));
            previousPhase = phase;
            phaseKnown = true;
            return phase < StepStance;
        }

        internal float PrepareSupport(float roadTravel, float lateralReach, float pivot)
        {
            // Track the same sole patch across both ends of a heel-to-toe roll.
            Vector3 heel = ankle.TransformPoint(heelLocal), ball = ankle.TransformPoint(ballLocal);
            bool onHeel = heel.y + previousHeel.y <= ball.y + previousBall.y;
            Vector3 offset = planted ? (onHeel ? previousHeel - heel : previousBall - ball) +
                new Vector3(pivot, 0f, -roadTravel) : appliedOffset;
            offset.y = 0f;
            offset.x = Mathf.Clamp(offset.x, -lateralReach, lateralReach);
            // Once support is established the patch is a road-space anchor.
            // Capping its offset relative to the *changing authored pose*
            // dragged an otherwise reachable foot during Run/Walk blends.
            // Reach is constrained below by the original two bone lengths.
            if (!planted) offset = Vector3.ClampMagnitude(offset, maxOffset);
            // The run and walk takes lift off at different times in a blended pose.
            offset.y = actor.position.y + soleClearance - Mathf.Min(heel.y, ball.y);
            supportTarget = ankle.position + offset;
            Vector3 toTarget = supportTarget - thigh.position;
            float verticalReach = Mathf.Sqrt(Mathf.Max(0f, legReach * legReach -
                toTarget.x * toTarget.x - toTarget.z * toTarget.z));
            return Mathf.Clamp(-toTarget.y - verticalReach, 0f, legReach * .28f);
        }

        internal Vector3 Target(float legPhase, float stance, float lift, float lead)
        {
            if (legPhase < stance) return supportTarget;
            if (planted) releaseOffset = appliedOffset;
            float swing = Mathf.Clamp01((legPhase - stance) / (1f - stance));
            // Recover sideways over 51% of the swing, keeping the faster
            // vertical and roadwise recovery for toe clearance after push-off.
            Vector3 offset = releaseOffset * (1f - Mathf.SmoothStep(0f, 1f, swing * 2.5f));
            offset.x = releaseOffset.x * (1f - Mathf.SmoothStep(0f, 1f, swing / .51f));
            Vector3 target = ankle.position + offset + Vector3.up * lift +
                Vector3.right * (lead * Mathf.SmoothStep(0f, 1f, swing));
            // Quaternion interpolation between Run and Walk can dip a free
            // sole beneath either authored contact plane. Preserve its sampled
            // roll while keeping that recovering boot above the pavement too.
            float sole = Mathf.Min(ankle.TransformPoint(heelLocal).y, ankle.TransformPoint(ballLocal).y);
            target.y = Mathf.Max(target.y, ankle.position.y + actor.position.y + soleClearance - sole);
            return target;
        }

        internal void Place(Vector3 target, bool support, float lift)
        {
            Vector3 before = ankle.position;
            Vector3 offset = target - before;
            if (offset.sqrMagnitude > .00000001f &&
                ZSRArmReach.Solve(thigh.position, shin.position, before, target, out var knee, out var end, preserveHinge: true))
            {
                sampledThigh = thigh.localRotation;
                sampledShin = shin.localRotation;
                sampledAnkle = ankle.localRotation;
                restorePose = true;
                Quaternion footOrientation = ankle.rotation;
                thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, knee - thigh.position) * thigh.rotation;
                shin.rotation = Quaternion.FromToRotation(ankle.position - shin.position, end - shin.position) * shin.rotation;
                ankle.rotation = footOrientation;
            }
            Vector3 placed = ankle.position;
            lastSide = placed.x - actor.position.x;
            hasSide = true;
            appliedOffset = placed - before;
            appliedOffset.y -= lift;
            // The next support frame only needs the old road anchor when
            // this foot was already grounded. Skip both transforms in flight.
            if (support)
            {
                previousHeel = ankle.TransformPoint(heelLocal);
                previousBall = ankle.TransformPoint(ballLocal);
            }
            planted = support;
        }
    }
}

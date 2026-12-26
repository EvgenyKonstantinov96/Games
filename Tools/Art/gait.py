"""Author foot, pelvis and timing targets for the baked FBX motion takes."""

import math
from mathutils import Vector,Quaternion

# Forward reach, rear reach, stance share, swing clearance, right foot phase.
PROFILES = {
    # A shorter ground phase and a longer rear push/recovery describe an
    # athletic run. Retiming the former short jog alone at the new road speed
    # required implausibly fast shuffling. The walk take is authored below.
    "Max": (.36, .46, .26, .285, .50),
    "Eva": (.34, .43, .25, .270, .50),
    "Walker": (.29, .27, .65, .095, .53),
    "Runner": (.40, .44, .42, .22, .48),
    "Armored": (.29, .28, .64, .095, .52),
    "Brute": (.32, .32, .67, .11, .54),
    "Toxic": (.29, .29, .62, .10, .56),
    "Crawler": (.19, .24, .70, .07, .53),
    "Boss": (.33, .34, .66, .12, .51),
}


def eased_keys(keys, phase):
    for (a, v), (b, w) in zip(keys, keys[1:]):
        if phase <= b:
            t = (phase-a)/(b-a)
            return v+(w-v)*t*t*(3-2*t)
    return keys[-1][1]


def carry_pose(phase,walking=False,shooting=False,running=False):
    """One rigid carry frame for both wrists and the weapon, driven by the stride."""
    phase%=1
    if running:
        # The wrists trail the shoulder reversal, then yield under the load.
        # Blend the fundamental with a second harmonic for a softer
        # trough and a quicker crest, without a pause at heel contact.
        side=math.sin(math.tau*(phase-.028))
        beat=math.tau*(phase*2-.235)
        step=-.94*math.cos(beat)+.06*math.cos(2*beat)
    else:
        side=eased_keys(((0,-.15),(.25,1),(.5,.15),(.75,-1),(1,-.15)),phase)
        step=eased_keys(((0,-.35),(.20,-1),(.58,1),(1,-.35)),(phase*2)%1)
    weight=(.65 if walking else 1.)*(.65 if shooting else 1.)
    rotation=(Quaternion((0,0,1),math.radians(side*1.6*weight)) @
              Quaternion((1,0,0),math.radians(step*1.8*weight)) @
              Quaternion((0,1,0),math.radians(-side*1.4*weight)))
    return Vector((side*.008*weight,step*.004*weight,step*.010*weight)),rotation


def stance_share(name, side, walking=False):
    if walking:
        return .65
    front, back, stance, _, _ = PROFILES[name]
    if name in ("Walker", "Toxic") and side == "R":
        # The injured leg bears weight for less time. Keeping the same stance
        # duration for its shorter reach made the planted boot drag over the pavement.
        stance *= (front * .71 + back * .86) / (front + back)
    return stance


def stride_load(name, phase, walking):
    """Side load, pelvis rotation and heave. Negative X is the left foot.

    A running body loads early and is highest during flight. A walking
    body vaults over the supporting leg, highest near mid-stance instead.
    The two harmonics are periodic in position, velocity and acceleration.
    """
    if walking:
        amplitude, low, center, travel = .009, .055, .27, .025
    else:
        amplitude, low, center, travel = {
            'Max': (.014, .105, .135, .016),
            'Eva': (.013, .105, .130, .015),
            'Runner': (.021, .125, .17, .024),
            'Walker': (.015, .062, .27, .034),
            'Armored': (.011, .064, .28, .024),
            'Toxic': (.013, .056, .25, .029),
            'Brute': (.018, .080, .27, .032),
            'Boss': (.014, .084, .27, .030),
            'Crawler': (.008, .076, .28, .016),
        }[name]
    weight = math.cos(math.tau * (phase-center))
    heave = -amplitude * math.cos(2 * math.tau * (phase-low))
    if name in ('Walker','Toxic'):
        heave += .008 * weight  # yield further onto the shorter right stance
    # Forward hip on landing, trailing hip on release. The support leg
    # changes long before the opposite ankle has reached full extension.
    twist = -.079 * math.cos(math.tau * (phase + .035))
    return -weight * travel, weight, heave, twist


def crawl_hand(phase):
    # The arm opposite the stepping leg supports the trunk. Use exactly
    # the sole's ground speed and match its tangent on *both* ends of swing.
    front, back, stance, _, _ = PROFILES['Crawler']
    speed = (front + back) / stance
    u = (phase + .5) % 1
    planted = .58
    reach = .680 - speed * u
    if u <= planted:
        return reach, 0.
    t = (u-planted) / (1-planted)
    return reach + speed*t*t*(3-2*t), .105*math.sin(math.pi*t)**2


def foot_target(name, side, phase, ankle, walking=False):
    """Round off foot reversal before IK so the knee never snaps at toe-off."""
    foot, toe, u, bend = _roll_step(name, side, phase, ankle, walking)
    # The long double-support poses leave few samples for heel recovery.
    # A symmetric, cyclic five-tap filter preserves linear stance velocity,
    # avoids a time lag and doesn't low-pass the intentional ankle rotation.
    # Use the authored 24-frame cycle, independent of the runtime frame rate.
    survivor = name in ("Max", "Eva")
    if not survivor or not walking:
        center = foot.copy()
        near, far = (.288, .102) if survivor else (.24, .085)
        for dt, weight in ((1/24, near), (2/24, far)):
            before = _roll_step(name, side, phase-dt, ankle, walking)[0]
            after = _roll_step(name, side, phase+dt, ankle, walking)[0]
            foot += weight * (before + after - 2*center)
    return foot, toe, u, bend


def _roll_step(name, side, phase, ankle, walking):
    """Roll over the heel and forefoot before an eased airborne recovery."""
    front, back, stance, lift, right_phase = PROFILES[name]
    if walking:
        front, back, stance, lift = .30, .30, .65, .105
    stance = stance_share(name, side, walking)
    sign = -1 if side == "L" else 1
    phase = (phase+(right_phase if sign == 1 else 0)) % 1
    human = name in ("Max", "Eva")
    running = human and not walking
    if name in ("Walker", "Toxic") and side == "R":
        front *= .71
        back *= .86
        lift *= .40

    slope = -(front+back)/stance
    if phase <= stance:
        contact = phase/stance
        travel = front+slope*phase
        pitch = eased_keys(((0, 11), (.24, 0), (.68, -5), (1, -31 if running else -22)), contact)
        clearance = 0
    else:
        recover = (phase-stance)/(1-stance)
        t2, t3 = recover**2, recover**3
        tangent = slope*(1-stance)
        travel = (-back*(2*t3-3*t2+1) + front*(-2*t3+3*t2)
                  + tangent*(2*t3-3*t2+recover))
        pitch = eased_keys(((0, -31 if running else -22), (.23, -42 if running else -25),
                            (.57, -3), (.82, 15), (1, 11)), recover)
        # A continuous lift with a single apex. A higher-order tail on the
        # run folds the heel early without a pause halfway back to the road.
        u = recover
        if running:
            clearance = lift * (u/.32)**1.55 * ((1-u)/.68)**3.29
            # Brake the trailing boot earlier and delay extension. Keep
            # the position and tangent at landing and release unchanged.
            travel += .78 * u*u*(1-u)**2 * math.sin(math.tau*u)
            clearance += (.023 if name == "Max" else .041) * math.sin(math.pi*u)**2
        else:
            clearance = lift * (u/.43)**1.9 * ((1-u)/.57)**2.52

    if name == "Crawler":
        travel -= .31
        pitch *= .72

    # The ball of the foot stays grounded at push-off. Use the modeled sole
    # offsets so that a rotating ankle doesn't slide the boot through the floor.
    angle = math.radians(pitch)
    pivot_y = -.073 if pitch >= 0 else .163
    sole = -.085
    rotated_y = math.cos(angle)*pivot_y - math.sin(angle)*sole
    rotated_z = math.sin(angle)*pivot_y + math.cos(angle)*sole
    lateral = sign*(.018 if human else .033)
    foot = Vector((ankle.x+lateral, ankle.y+travel+pivot_y-rotated_y, .006-rotated_z+clearance))
    toe = Vector((0, .16*math.cos(angle)+.06*math.sin(angle),
                  .16*math.sin(angle)-.06*math.cos(angle)))
    if human:
        # A small, consistent toe-out follows the knee instead of parallel skis.
        toe.x = sign*.009
    bend = eased_keys(((0, .95), (stance*.60, .85), (stance, .10),
                       (stance+(1-stance)*.30, .90), (1, .95)), phase)
    return foot, toe, phase, pitch*bend

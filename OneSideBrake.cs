using UnityEngine;

/// <summary>
/// Agent 1 - independent LEFT / RIGHT rear brake pedals.
///  - Sharp turns: brake the inside rear wheel, tractor pivots around it
///    (plus an optional yaw assist so it also works on grippy ground).
///  - Wheelie: hold BOTH pedals, give full throttle (engine revs up), then release
///    both pedals -> short torque burst lifts the front wheels.
/// TractorController reads Left01 / Right01 / TorqueBoost and applies the actual brakeTorque.
/// </summary>
[DisallowMultipleComponent]
public class OneSideBrake : MonoBehaviour
{
    public TractorController tractor;

    [Header("Pedals")]
    public float pedalApplySpeed = 6f;     // 1/s
    public float pedalReleaseSpeed = 8f;   // 1/s
    [Tooltip("Real tractors have a latch that links both pedals. ON = both pedals always act together.")]
    public bool latchPedals = false;
    public KeyCode leftKey = KeyCode.Q;
    public KeyCode rightKey = KeyCode.E;

    [Header("Sharp turn assist")]
    [Tooltip("Extra yaw torque (N*m) while one pedal is held and the tractor is moving. 0 = off.")]
    public float pivotAssistTorque = 2500f;

    [Header("Wheelie launch")]
    public float launchBoost = 2.0f;       // torque multiplier right after release
    public float minHoldSeconds = 0.5f;    // both pedals must be held this long
    public float minThrottle = 0.7f;       // throttle needed at release
    public float boostDuration = 0.8f;

    public float Left01 { get; private set; }
    public float Right01 { get; private set; }
    public bool BothHeld => Left01 > 0.8f && Right01 > 0.8f;
    /// <summary>True while a wheelie launch is "charged" (good moment to show a HUD hint).</summary>
    public bool WheelieReady => BothHeld && bothHeldTime >= minHoldSeconds &&
                                tractor != null && tractor.Throttle >= minThrottle;
    /// <summary>1 normally; briefly up to launchBoost after a charged release.</summary>
    public float TorqueBoost => 1f + (launchBoost - 1f) * Mathf.Clamp01(boostTimer / Mathf.Max(0.01f, boostDuration));

    float leftTarget, rightTarget;
    float bothHeldTime, boostTimer;

    void Awake()
    {
        if (tractor == null) tractor = GetComponent<TractorController>();
    }

    // ---------- UI API (EventTrigger PointerDown / PointerUp, or analog sliders) ----------
    public void SetLeftPedal(float v)  { leftTarget = Mathf.Clamp01(v); }
    public void SetRightPedal(float v) { rightTarget = Mathf.Clamp01(v); }
    public void LeftPedalDown()  { leftTarget = 1f; }
    public void LeftPedalUp()    { leftTarget = 0f; }
    public void RightPedalDown() { rightTarget = 1f; }
    public void RightPedalUp()   { rightTarget = 0f; }

    void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (tractor != null && tractor.useKeyboard)
        {
            leftTarget = Input.GetKey(leftKey) ? 1f : 0f;
            rightTarget = Input.GetKey(rightKey) ? 1f : 0f;
        }
#endif
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        float lt = leftTarget, rt = rightTarget;
        if (latchPedals) lt = rt = Mathf.Max(leftTarget, rightTarget);

        Left01 = Move(Left01, lt, dt);
        Right01 = Move(Right01, rt, dt);

        // ---- wheelie launch charge / release
        if (BothHeld)
        {
            bothHeldTime += dt;
        }
        else
        {
            if (bothHeldTime >= minHoldSeconds && tractor != null && tractor.Throttle >= minThrottle)
                boostTimer = boostDuration;
            bothHeldTime = 0f;
        }
        if (boostTimer > 0f) boostTimer -= dt;

        // ---- pivot assist: right pedal -> turn right, left pedal -> turn left
        if (pivotAssistTorque > 0f && tractor != null && tractor.Body != null)
        {
            float moving = Mathf.Clamp01(Mathf.Abs(tractor.SpeedKmh) / 4f);
            float yaw = (Right01 - Left01) * pivotAssistTorque * moving;
            tractor.Body.AddTorque(tractor.transform.up * yaw, ForceMode.Force);
        }
    }

    float Move(float current, float target, float dt)
    {
        float speed = target > current ? pedalApplySpeed : pedalReleaseSpeed;
        return Mathf.MoveTowards(current, target, speed * dt);
    }
}

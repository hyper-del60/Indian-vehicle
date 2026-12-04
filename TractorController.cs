using System;
using UnityEngine;

public enum TractorModel
{
    Farmtrac60PowerMax = 0,
    NewHolland3630 = 1
}

/// <summary>
/// Everything that differs between tractors. Values are gameplay-tuned approximations,
/// not factory data - tune them in the Inspector.
/// </summary>
[Serializable]
public class TractorSpec
{
    public string displayName = "Tractor";

    [Header("Body")]
    public float massKg = 2300f;
    [Tooltip("Relative to the tractor pivot. +Z is forward, so negative Z moves weight to the rear.")]
    public Vector3 centerOfMass = new Vector3(0f, 0.7f, -0.2f);
    [Tooltip("Only used for the pull-strain HUD value.")]
    public float maxTowKg = 6000f;

    [Header("Engine (curve: x = rpm, y = Nm)")]
    public AnimationCurve torqueCurve;
    public float idleRpm = 800f;
    public float maxRpm = 2400f;
    [Tooltip("Engine rpm when you stand still with full throttle (clutch slipping).")]
    public float launchRpm = 1500f;
    [Tooltip("Below this wheel-side rpm the clutch slips and torque is reduced.")]
    public float lugRpm = 900f;
    [Range(0.2f, 1f)] public float clutchSlipTorque = 0.6f;

    [Header("Transmission")]
    public float[] forwardGears;
    public float reverseGear = 6f;
    public float finalDrive = 17f;
    [Range(0.5f, 1f)] public float drivelineEfficiency = 0.85f;
    [Tooltip("Cap per wheel (clutch / traction limit).")]
    public float maxWheelTorque = 6500f;
    [Range(0f, 1f)] public float frontDriveShare = 0.35f;

    [Header("Steering and brakes")]
    public float maxSteerAngle = 32f;
    public float brakeTorque = 3500f;
    public float engineBrakeTorque = 600f;

    [Header("Axles")]
    public AxlePreset front;
    public AxlePreset rear;

    static AnimationCurve Curve(params Vector2[] pts)
    {
        var c = new AnimationCurve();
        foreach (var p in pts) c.AddKey(p.x, p.y);
        for (int i = 0; i < c.length; i++) c.SmoothTangents(i, 0f);
        return c;
    }

    public static TractorSpec Farmtrac()
    {
        return new TractorSpec
        {
            displayName = "Farmtrac 60 PowerMax",
            massKg = 2350f,
            centerOfMass = new Vector3(0f, 0.75f, -0.30f),
            maxTowKg = 6500f,
            torqueCurve = Curve(new Vector2(800f, 150f), new Vector2(1100f, 195f), new Vector2(1500f, 232f),
                                new Vector2(1800f, 220f), new Vector2(2100f, 185f), new Vector2(2300f, 90f),
                                new Vector2(2400f, 0f)),
            idleRpm = 800f, maxRpm = 2400f, launchRpm = 1500f, lugRpm = 900f, clutchSlipTorque = 0.6f,
            forwardGears = new[] { 7.2f, 5.0f, 3.5f, 2.5f, 1.75f, 1.2f },
            reverseGear = 6.0f, finalDrive = 17f, drivelineEfficiency = 0.85f,
            maxWheelTorque = 6800f, frontDriveShare = 0.35f,
            maxSteerAngle = 32f, brakeTorque = 3600f, engineBrakeTorque = 650f,
            // stiffer, heavier rear end
            front = AxlePreset.Make(0.15f, 38000f, 3400f, 35f, 1.2f, 1.4f),
            rear = AxlePreset.Make(0.22f, 56000f, 5200f, 90f, 1.6f, 1.5f)
        };
    }

    public static TractorSpec NewHolland()
    {
        return new TractorSpec
        {
            displayName = "New Holland 3630",
            massKg = 2200f,
            centerOfMass = new Vector3(0f, 0.72f, -0.25f),
            maxTowKg = 6000f,
            torqueCurve = Curve(new Vector2(800f, 140f), new Vector2(1100f, 182f), new Vector2(1600f, 212f),
                                new Vector2(2000f, 205f), new Vector2(2300f, 160f), new Vector2(2450f, 70f),
                                new Vector2(2500f, 0f)),
            idleRpm = 800f, maxRpm = 2500f, launchRpm = 1500f, lugRpm = 900f, clutchSlipTorque = 0.6f,
            forwardGears = new[] { 6.6f, 4.6f, 3.3f, 2.4f, 1.7f, 1.15f },
            reverseGear = 5.5f, finalDrive = 17.5f, drivelineEfficiency = 0.86f,
            maxWheelTorque = 6200f, frontDriveShare = 0.35f,
            maxSteerAngle = 34f, brakeTorque = 3300f, engineBrakeTorque = 550f,
            // softer, livelier suspension
            front = AxlePreset.Make(0.17f, 30000f, 2800f, 32f, 1.2f, 1.4f),
            rear = AxlePreset.Make(0.25f, 46000f, 4400f, 85f, 1.5f, 1.45f)
        };
    }
}

[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
public class TractorController : MonoBehaviour
{
    [Header("Model")]
    public TractorModel model = TractorModel.Farmtrac60PowerMax;
    public TractorSpec farmtrac = TractorSpec.Farmtrac();
    public TractorSpec newHolland = TractorSpec.NewHolland();

    [Header("References")]
    public WheelPhysicsUpdater wheels;
    public OneSideBrake sideBrake;

    [Header("Drive options")]
    public bool fourWheelDrive = false;
    public bool autoShift = false;
    public bool autoHold = true;
    public bool ackermann = true;
    [Tooltip("WASD/arrows + Space, X/Z gear up/down, R reverse. Turned off on mobile.")]
    public bool useKeyboard = true;

    [Header("Feel")]
    public float throttleRamp = 2.5f;
    public float steerRate = 3f;
    [Range(0.2f, 1f)] public float steerAtSpeedFactor = 0.45f;
    public float rpmResponse = 6f;
    public float shiftCutTime = 0.25f;
    [Range(0f, 1f)] public float frontBrakeShare = 0.25f;
    public float antiRollFront = 2500f;
    public float antiRollRear = 5000f;

    // ---- telemetry for HUD / sound ----
    public Rigidbody Body { get; private set; }
    public TractorSpec Spec { get; private set; }
    public float EngineRpm => engineRpm;
    public float Throttle => throttle;
    public bool IsReverse => reverse;
    public string GearLabel => reverse ? "R" : (gearIndex + 1).ToString();
    public float SpeedKmh =>
        Vector3.Dot(Body.GetPointVelocity(Body.worldCenterOfMass), transform.forward) * 3.6f;
    public float TrailerLoadKg { get; private set; }
    /// <summary>0..1, how hard the tractor is working relative to its rated tow load.</summary>
    public float PullStrain01 => Mathf.Clamp01(TrailerLoadKg / Mathf.Max(1f, Spec != null ? Spec.maxTowKg : 1f));

    WheelCollider fl, fr, rl, rr;
    float wheelBase = 2f, trackFront = 1.4f;
    float throttleInput, steerInput, brakeInput;
    float throttle, steerSmoothed, engineRpm;
    int gearIndex;
    bool reverse;
    float shiftTimer, shiftLock;

    float TotalRatio
    {
        get
        {
            float g = reverse ? Spec.reverseGear : Spec.forwardGears[Mathf.Clamp(gearIndex, 0, Spec.forwardGears.Length - 1)];
            return g * Spec.finalDrive;
        }
    }

    // ------------------------------------------------------------ setup
    void Awake()
    {
        Body = GetComponent<Rigidbody>();
        if (wheels == null) wheels = GetComponent<WheelPhysicsUpdater>();
        if (sideBrake == null) sideBrake = GetComponent<OneSideBrake>();
        if (sideBrake != null && sideBrake.tractor == null) sideBrake.tractor = this;
        if (Application.isMobilePlatform) useKeyboard = false;

        if (wheels == null)
        {
            Debug.LogError("TractorController: WheelPhysicsUpdater reference missing.", this);
            enabled = false;
            return;
        }

        wheels.Init();
        fl = wheels.frontLeft.wheel;
        fr = wheels.frontRight.wheel;
        rl = wheels.rearLeft.wheel;
        rr = wheels.rearRight.wheel;
        if (fl == null || fr == null || rl == null || rr == null)
        {
            Debug.LogError("TractorController: assign all 4 WheelColliders on WheelPhysicsUpdater.", this);
            enabled = false;
            return;
        }

        CacheGeometry();
        ApplyModel(model);
    }

    void CacheGeometry()
    {
        Vector3 pfl = transform.InverseTransformPoint(fl.transform.position);
        Vector3 pfr = transform.InverseTransformPoint(fr.transform.position);
        Vector3 prl = transform.InverseTransformPoint(rl.transform.position);
        Vector3 prr = transform.InverseTransformPoint(rr.transform.position);
        wheelBase = Mathf.Max(0.5f, Mathf.Abs((pfl.z + pfr.z) * 0.5f - (prl.z + prr.z) * 0.5f));
        trackFront = Mathf.Max(0.5f, Mathf.Abs(pfl.x - pfr.x));
    }

    /// <summary>Call this from the vehicle-select menu to swap tractors at runtime.</summary>
    public void ApplyModel(TractorModel m)
    {
        model = m;
        TractorSpec s = (m == TractorModel.Farmtrac60PowerMax) ? farmtrac : newHolland;

        if (s == null || s.torqueCurve == null || s.torqueCurve.length == 0 ||
            s.forwardGears == null || s.forwardGears.Length == 0)
        {
            s = (m == TractorModel.Farmtrac60PowerMax) ? TractorSpec.Farmtrac() : TractorSpec.NewHolland();
            if (m == TractorModel.Farmtrac60PowerMax) farmtrac = s; else newHolland = s;
        }

        Spec = s;
        Body.mass = s.massKg;
        Body.centerOfMass = s.centerOfMass;
        wheels.ApplyPresets(s.front, s.rear);

        gearIndex = 0;
        reverse = false;
        engineRpm = s.idleRpm;
        shiftTimer = 0f;
    }

    // ------------------------------------------------------------ control API (mobile UI)
    public void SetThrottle(float v) { throttleInput = Mathf.Clamp01(v); }
    public void SetSteer(float v) { steerInput = Mathf.Clamp(v, -1f, 1f); }
    public void SetBrake(float v) { brakeInput = Mathf.Clamp01(v); }
    public void SetFourWheelDrive(bool on) { fourWheelDrive = on; }

    public void ShiftUp()
    {
        if (reverse || gearIndex >= Spec.forwardGears.Length - 1) return;
        gearIndex++;
        shiftTimer = shiftCutTime;
        shiftLock = 0.8f;
    }

    public void ShiftDown()
    {
        if (reverse || gearIndex <= 0) return;
        gearIndex--;
        shiftTimer = shiftCutTime;
        shiftLock = 0.8f;
    }

    /// <summary>Like a real tractor: only change direction at (almost) standstill.</summary>
    public void SetReverse(bool on)
    {
        if (on == reverse || Mathf.Abs(SpeedKmh) > 2f) return;
        reverse = on;
        shiftTimer = shiftCutTime;
    }

    /// <summary>Called by TrolleyLoadPhysics with the trolley's total mass.</summary>
    public void SetTrailerLoad(float totalTrailerKg) { TrailerLoadKg = Mathf.Max(0f, totalTrailerKg); }

    // ------------------------------------------------------------ loop
    void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (!useKeyboard) return;
        float v = Input.GetAxisRaw("Vertical");
        throttleInput = Mathf.Clamp01(v);
        brakeInput = (v < -0.1f || Input.GetKey(KeyCode.Space)) ? 1f : 0f;
        steerInput = Input.GetAxisRaw("Horizontal");
        if (Input.GetKeyDown(KeyCode.X)) ShiftUp();
        if (Input.GetKeyDown(KeyCode.Z)) ShiftDown();
        if (Input.GetKeyDown(KeyCode.R)) SetReverse(!reverse);
#endif
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        TractorSpec s = Spec;

        throttle = Mathf.MoveTowards(throttle, throttleInput, throttleRamp * dt);
        steerSmoothed = Mathf.MoveTowards(steerSmoothed, steerInput, steerRate * dt);
        shiftTimer = Mathf.Max(0f, shiftTimer - dt);
        shiftLock = Mathf.Max(0f, shiftLock - dt);

        float ratio = TotalRatio;
        float drivenRpm = Mathf.Abs((rl.rpm + rr.rpm) * 0.5f) * ratio;

        // ---- engine rpm: follows the wheels, but revs freely when the clutch slips
        float freeRev = Mathf.Lerp(s.idleRpm, s.launchRpm, throttle);
        float targetRpm = Mathf.Max(drivenRpm, freeRev);
        engineRpm = Mathf.Lerp(engineRpm, targetRpm, 1f - Mathf.Exp(-rpmResponse * dt));
        engineRpm = Mathf.Clamp(engineRpm, s.idleRpm, s.maxRpm + 100f);

        // ---- optional auto gearbox
        if (autoShift && !reverse && shiftTimer <= 0f && shiftLock <= 0f && throttle > 0.3f)
        {
            if (engineRpm > s.maxRpm * 0.88f) ShiftUp();
            else if (drivenRpm < s.idleRpm * 1.25f && gearIndex > 0) ShiftDown();
        }

        // ---- engine torque -> wheels
        // Heavy trailer + high gear = low rpm + weak torque, so pulling speed drops by itself.
        float clutch = Mathf.Lerp(s.clutchSlipTorque, 1f, Mathf.InverseLerp(0f, s.lugRpm, drivenRpm));
        float boost = sideBrake != null ? sideBrake.TorqueBoost : 1f;
        float engineNm = s.torqueCurve.Evaluate(engineRpm) * throttle * clutch * boost;
        if (shiftTimer > 0f) engineNm = 0f;

        float wheelNm = engineNm * ratio * s.drivelineEfficiency;
        float fShare = fourWheelDrive ? s.frontDriveShare : 0f;
        float cap = s.maxWheelTorque * Mathf.Max(1f, boost);
        float dir = reverse ? -1f : 1f;
        float rearEach = Mathf.Min(wheelNm * (1f - fShare) * 0.5f, cap);
        float frontEach = Mathf.Min(wheelNm * fShare * 0.5f, cap * 0.8f);
        rl.motorTorque = dir * rearEach;
        rr.motorTorque = dir * rearEach;
        fl.motorTorque = dir * frontEach;
        fr.motorTorque = dir * frontEach;

        // ---- brakes (rear wheels can be braked separately via OneSideBrake)
        float mainBrake = brakeInput * s.brakeTorque;
        float engineBrake = throttle < 0.05f
            ? s.engineBrakeTorque * Mathf.InverseLerp(s.idleRpm, s.maxRpm, drivenRpm)
            : 0f;
        float hold = (autoHold && Mathf.Abs(SpeedKmh) < 0.8f && throttle < 0.05f && brakeInput < 0.05f)
            ? s.brakeTorque * 0.6f : 0f;

        float leftPedal = sideBrake != null ? sideBrake.Left01 * s.brakeTorque : 0f;
        float rightPedal = sideBrake != null ? sideBrake.Right01 * s.brakeTorque : 0f;

        rl.brakeTorque = Mathf.Max(Mathf.Max(mainBrake, leftPedal), hold) + engineBrake;
        rr.brakeTorque = Mathf.Max(Mathf.Max(mainBrake, rightPedal), hold) + engineBrake;
        fl.brakeTorque = mainBrake * frontBrakeShare;
        fr.brakeTorque = mainBrake * frontBrakeShare;

        // ---- steering (less angle at speed, Ackermann geometry)
        float speedT = Mathf.InverseLerp(5f, 30f, Mathf.Abs(SpeedKmh));
        float steerAngle = steerSmoothed * s.maxSteerAngle * Mathf.Lerp(1f, steerAtSpeedFactor, speedT);
        ApplySteer(steerAngle);

        // ---- stability
        AntiRoll(fl, fr, antiRollFront);
        AntiRoll(rl, rr, antiRollRear);
    }

    void ApplySteer(float angle)
    {
        if (!ackermann || Mathf.Abs(angle) < 0.01f)
        {
            fl.steerAngle = angle;
            fr.steerAngle = angle;
            return;
        }

        float rad = Mathf.Abs(angle) * Mathf.Deg2Rad;
        float radius = wheelBase / Mathf.Tan(rad);
        float inner = Mathf.Atan(wheelBase / Mathf.Max(0.05f, radius - trackFront * 0.5f)) * Mathf.Rad2Deg;
        float outer = Mathf.Atan(wheelBase / (radius + trackFront * 0.5f)) * Mathf.Rad2Deg;

        if (angle > 0f) { fr.steerAngle = inner; fl.steerAngle = outer; }   // right turn
        else            { fl.steerAngle = -inner; fr.steerAngle = -outer; } // left turn
    }

    void AntiRoll(WheelCollider left, WheelCollider right, float force)
    {
        if (force <= 0f) return;

        float travelL = 1f, travelR = 1f;
        bool groundedL = left.GetGroundHit(out WheelHit hitL);
        bool groundedR = right.GetGroundHit(out WheelHit hitR);

        if (groundedL)
            travelL = (-left.transform.InverseTransformPoint(hitL.point).y - left.radius) / left.suspensionDistance;
        if (groundedR)
            travelR = (-right.transform.InverseTransformPoint(hitR.point).y - right.radius) / right.suspensionDistance;

        float af = (travelL - travelR) * force;
        if (groundedL) Body.AddForceAtPosition(left.transform.up * -af, left.transform.position);
        if (groundedR) Body.AddForceAtPosition(right.transform.up * af, right.transform.position);
    }
}

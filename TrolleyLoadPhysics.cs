using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Agent 1 - what a stone load does to the blue trolley (and, through the hitch, to the tractor).
///
/// Agent 3's TrolleyController.cs only has to call ONE of these whenever the load changes:
///     SetStoneCount(int)   SetLoadKg(float)   SetFill01(float)   AddLoadKg(float)
///
/// Effects: heavier rigidbody, higher centre of mass (heaped stones), more rolling resistance,
/// suspension that scales with load (so it sags a bit but does not bottom out), and the total
/// mass is reported to TractorController. The tractor then slows down naturally because its
/// engine torque is limited (see TractorController: gear ratio + torque curve).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
public class TrolleyLoadPhysics : MonoBehaviour
{
    [Header("References")]
    public TractorController tractor;            // optional
    public WheelCollider[] trolleyWheels;        // optional, but needed for suspension scaling / ground check

    [Header("Mass")]
    public float emptyMassKg = 900f;
    public float maxLoadKg = 4500f;
    [Tooltip("How fast the mass follows the target load (kg per second) - avoids a sudden jerk.")]
    public float loadChangeRateKgPerSec = 600f;
    [Tooltip("Used by SetStoneCount().")]
    public float kgPerStone = 25f;

    [Header("Centre of mass")]
    public Vector3 emptyCenterOfMass = new Vector3(0f, 0.55f, 0f);
    [Tooltip("How many metres the centre of mass rises when the bed is full.")]
    public float loadedCenterOfMassRise = 0.45f;

    [Header("Resistance")]
    public float rollingResistance = 0.035f;
    public float loadedRollingResistanceBonus = 0.02f;
    [Tooltip("1 = normal. Terrain scripts can raise this for soft soil / mud.")]
    public float surfaceMultiplier = 1f;
    [Tooltip("0.5 * air density * Cd * frontal area (rough).")]
    public float airDragCoeff = 1.2f;

    [Header("Suspension")]
    [Tooltip("Spring/damper grow with (totalMass / emptyMass) ^ this. 1 = no sag, lower = more sag.")]
    public float loadedSpringExponent = 0.85f;

    [Header("Events (for HUD)")]
    public UnityEvent<float> onFillChanged;       // 0..1
    public UnityEvent<float> onTotalMassChanged;  // kg

    public float CurrentLoadKg { get; private set; }
    public float TargetLoadKg { get; private set; }
    public float TotalMassKg => emptyMassKg + CurrentLoadKg;
    public float Fill01 => maxLoadKg > 0f ? Mathf.Clamp01(CurrentLoadKg / maxLoadKg) : 0f;

    Rigidbody rb;
    JointSpring[] baseSprings;
    float lastAppliedLoad = -1f;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (trolleyWheels != null)
        {
            baseSprings = new JointSpring[trolleyWheels.Length];
            for (int i = 0; i < trolleyWheels.Length; i++)
                if (trolleyWheels[i] != null) baseSprings[i] = trolleyWheels[i].suspensionSpring;
        }

        Apply();
    }

    // ------------------------------------------------------------ API for TrolleyController (Agent 3)
    public void SetLoadKg(float kg)       { TargetLoadKg = Mathf.Clamp(kg, 0f, maxLoadKg); }
    public void AddLoadKg(float kg)       { SetLoadKg(TargetLoadKg + kg); }
    public void SetFill01(float fill)     { SetLoadKg(Mathf.Clamp01(fill) * maxLoadKg); }
    public void SetStoneCount(int count)  { SetLoadKg(Mathf.Max(0, count) * kgPerStone); }
    public void ClearLoad()               { SetLoadKg(0f); }

    // ------------------------------------------------------------ physics
    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        CurrentLoadKg = Mathf.MoveTowards(CurrentLoadKg, TargetLoadKg, loadChangeRateKgPerSec * dt);
        if (!Mathf.Approximately(CurrentLoadKg, lastAppliedLoad)) Apply();

        ApplyResistance();
    }

    void Apply()
    {
        lastAppliedLoad = CurrentLoadKg;
        float fill = Fill01;

        rb.mass = TotalMassKg;
        rb.centerOfMass = emptyCenterOfMass + Vector3.up * (loadedCenterOfMassRise * fill);

        // suspension follows the load
        if (trolleyWheels != null && baseSprings != null)
        {
            float ratio = Mathf.Max(1f, TotalMassKg / Mathf.Max(1f, emptyMassKg));
            float k = Mathf.Pow(ratio, loadedSpringExponent);
            for (int i = 0; i < trolleyWheels.Length; i++)
            {
                if (trolleyWheels[i] == null) continue;
                JointSpring js = baseSprings[i];
                js.spring = baseSprings[i].spring * k;
                js.damper = baseSprings[i].damper * k;
                trolleyWheels[i].suspensionSpring = js;
            }
        }

        if (tractor != null) tractor.SetTrailerLoad(TotalMassKg);
        if (onFillChanged != null) onFillChanged.Invoke(fill);
        if (onTotalMassChanged != null) onTotalMassChanged.Invoke(TotalMassKg);
    }

    void ApplyResistance()
    {
        // WheelColliders only resist slip, they have almost no rolling resistance, so add it here.
        bool grounded = trolleyWheels == null || trolleyWheels.Length == 0;
        if (!grounded)
        {
            for (int i = 0; i < trolleyWheels.Length; i++)
            {
                if (trolleyWheels[i] != null && trolleyWheels[i].isGrounded) { grounded = true; break; }
            }
        }
        if (!grounded) return;

        Vector3 v = rb.GetPointVelocity(rb.worldCenterOfMass);
        float fwdSpeed = Vector3.Dot(v, transform.forward);
        if (Mathf.Abs(fwdSpeed) < 0.01f) return;

        float crr = (rollingResistance + loadedRollingResistanceBonus * Fill01) * surfaceMultiplier;
        float rolling = crr * rb.mass * Physics.gravity.magnitude * Mathf.Clamp01(Mathf.Abs(fwdSpeed) / 0.5f);
        float air = airDragCoeff * fwdSpeed * fwdSpeed;

        rb.AddForce(-transform.forward * Mathf.Sign(fwdSpeed) * (rolling + air), ForceMode.Force);
    }

    void OnValidate()
    {
        emptyMassKg = Mathf.Max(1f, emptyMassKg);
        maxLoadKg = Mathf.Max(0f, maxLoadKg);
        loadedSpringExponent = Mathf.Clamp(loadedSpringExponent, 0.3f, 1f);
    }
}

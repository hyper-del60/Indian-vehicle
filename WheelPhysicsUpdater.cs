using System;
using UnityEngine;

/// <summary>
/// Per-axle tuning values. The Wheels Menu sliders (Agent 4) change these live
/// through the setters on WheelPhysicsUpdater.
/// </summary>
[Serializable]
public struct AxlePreset
{
    [Tooltip("Degrees. Positive = top of the wheel leans outward, negative = inward.")]
    public float camber;
    [Tooltip("Suspension travel in metres.")]
    public float suspensionDistance;
    [Tooltip("Spring force (N/m).")]
    public float springForce;
    [Tooltip("Damper (N*s/m).")]
    public float springDamp;
    [Range(0f, 1f)] public float targetPosition;
    [Tooltip("1 = original tyre size.")]
    public float tyreScale;
    [Tooltip("Mass of one wheel in kg at tyreScale 1.")]
    public float wheelMass;
    public float forwardStiffness;
    public float sidewaysStiffness;

    public static AxlePreset Make(float suspDistance, float spring, float damp,
                                  float wheelMass, float fwdStiffness, float sideStiffness)
    {
        return new AxlePreset
        {
            camber = 0f,
            suspensionDistance = suspDistance,
            springForce = spring,
            springDamp = damp,
            targetPosition = 0.5f,
            tyreScale = 1f,
            wheelMass = wheelMass,
            forwardStiffness = fwdStiffness,
            sidewaysStiffness = sideStiffness
        };
    }
}

[Serializable]
public class WheelSlot
{
    public WheelCollider wheel;
    [Tooltip("Visual wheel mesh. Pivot at wheel centre, axle along local X.")]
    public Transform mesh;

    [NonSerialized] public float baseRadius = 0.5f;
    [NonSerialized] public Vector3 baseMeshScale = Vector3.one;
    [NonSerialized] public float camber;
    [NonSerialized] public float sideSign = 1f; // +1 left, -1 right
}

/// <summary>
/// Agent 1 - live wheel tuning.
/// WheelCollider has no native camber, so camber is applied as a visual tilt of the
/// wheel mesh plus a small sideways-grip penalty (contact patch shrinks as camber grows).
/// Tyre size changes WheelCollider.radius and scales the mesh by the same ratio, so
/// speed, pulling force and ride height all react realistically.
/// </summary>
[DisallowMultipleComponent]
public class WheelPhysicsUpdater : MonoBehaviour
{
    // Slider ranges for the Wheels Menu (Agent 4 can read these directly)
    public static readonly Vector2 CamberRange = new Vector2(-15f, 15f);
    public static readonly Vector2 SuspensionDistanceRange = new Vector2(0.10f, 0.50f);
    public static readonly Vector2 SpringForceRange = new Vector2(15000f, 120000f);
    public static readonly Vector2 SpringDampRange = new Vector2(1000f, 12000f);
    public static readonly Vector2 TyreScaleRange = new Vector2(0.7f, 1.4f);

    [Header("Wheels")]
    public WheelSlot frontLeft = new WheelSlot();
    public WheelSlot frontRight = new WheelSlot();
    public WheelSlot rearLeft = new WheelSlot();
    public WheelSlot rearRight = new WheelSlot();

    [Header("Options")]
    public bool syncMeshes = true;
    [Range(0f, 1f)] public float camberGripLoss = 0.35f;
    public bool scaleWheelMass = true;

    [Header("Start values (TractorController overrides these per model)")]
    [SerializeField] AxlePreset frontStart = AxlePreset.Make(0.15f, 36000f, 3200f, 35f, 1.2f, 1.4f);
    [SerializeField] AxlePreset rearStart = AxlePreset.Make(0.22f, 56000f, 5200f, 90f, 1.6f, 1.5f);

    AxlePreset front;
    AxlePreset rear;
    WheelSlot[] slots;
    bool ready;

    /// <summary>Fired after any value changes (UI can refresh its sliders).</summary>
    public event Action OnChanged;

    // ---------- Getters (for slider initial values) ----------
    public float FrontCamber => front.camber;
    public float RearCamber => rear.camber;
    public float FrontSuspensionDistance => front.suspensionDistance;
    public float RearSuspensionDistance => rear.suspensionDistance;
    public float FrontSpringForce => front.springForce;
    public float RearSpringForce => rear.springForce;
    public float FrontSpringDamp => front.springDamp;
    public float RearSpringDamp => rear.springDamp;
    public float FrontTyreSize => front.tyreScale;
    public float RearTyreSize => rear.tyreScale;

    void Reset()
    {
        frontStart = AxlePreset.Make(0.15f, 36000f, 3200f, 35f, 1.2f, 1.4f);
        rearStart = AxlePreset.Make(0.22f, 56000f, 5200f, 90f, 1.6f, 1.5f);
    }

    void Awake() { Init(); }

    /// <summary>Safe to call many times (TractorController calls it too).</summary>
    public void Init()
    {
        if (ready) return;

        if (frontLeft == null) frontLeft = new WheelSlot();
        if (frontRight == null) frontRight = new WheelSlot();
        if (rearLeft == null) rearLeft = new WheelSlot();
        if (rearRight == null) rearRight = new WheelSlot();

        frontLeft.sideSign = 1f;  frontRight.sideSign = -1f;
        rearLeft.sideSign = 1f;   rearRight.sideSign = -1f;

        slots = new[] { frontLeft, frontRight, rearLeft, rearRight };
        foreach (var s in slots)
        {
            if (s.wheel == null) continue;
            s.baseRadius = s.wheel.radius;
            if (s.mesh != null) s.baseMeshScale = s.mesh.localScale;
        }

        if (frontStart.springForce <= 0f) frontStart = AxlePreset.Make(0.15f, 36000f, 3200f, 35f, 1.2f, 1.4f);
        if (rearStart.springForce <= 0f) rearStart = AxlePreset.Make(0.22f, 56000f, 5200f, 90f, 1.6f, 1.5f);

        front = frontStart;
        rear = rearStart;
        ready = true;

        ApplyFront();
        ApplyRear();
    }

    // ---------- Presets ----------
    public void ApplyPresets(AxlePreset frontPreset, AxlePreset rearPreset)
    {
        Init();
        front = Sanitize(frontPreset, frontStart);
        rear = Sanitize(rearPreset, rearStart);
        ApplyFront();
        ApplyRear();
    }

    public void ResetToStart()
    {
        Init();
        front = frontStart;
        rear = rearStart;
        ApplyFront();
        ApplyRear();
    }

    // ---------- Wheels Menu setters (hook sliders' OnValueChanged here) ----------
    public void SetFrontCamber(float v)             { front.camber = Mathf.Clamp(v, CamberRange.x, CamberRange.y); ApplyFront(); }
    public void SetRearCamber(float v)              { rear.camber = Mathf.Clamp(v, CamberRange.x, CamberRange.y); ApplyRear(); }

    public void SetFrontSuspensionDistance(float v) { front.suspensionDistance = Mathf.Clamp(v, SuspensionDistanceRange.x, SuspensionDistanceRange.y); ApplyFront(); }
    public void SetRearSuspensionDistance(float v)  { rear.suspensionDistance = Mathf.Clamp(v, SuspensionDistanceRange.x, SuspensionDistanceRange.y); ApplyRear(); }

    public void SetFrontSpringForce(float v)        { front.springForce = Mathf.Clamp(v, SpringForceRange.x, SpringForceRange.y); ApplyFront(); }
    public void SetRearSpringForce(float v)         { rear.springForce = Mathf.Clamp(v, SpringForceRange.x, SpringForceRange.y); ApplyRear(); }

    public void SetFrontSpringDamp(float v)         { front.springDamp = Mathf.Clamp(v, SpringDampRange.x, SpringDampRange.y); ApplyFront(); }
    public void SetRearSpringDamp(float v)          { rear.springDamp = Mathf.Clamp(v, SpringDampRange.x, SpringDampRange.y); ApplyRear(); }

    public void SetFrontTyreSize(float v)           { front.tyreScale = Mathf.Clamp(v, TyreScaleRange.x, TyreScaleRange.y); ApplyFront(); }
    public void SetRearTyreSize(float v)            { rear.tyreScale = Mathf.Clamp(v, TyreScaleRange.x, TyreScaleRange.y); ApplyRear(); }

    /// <summary>One slider for every tyre.</summary>
    public void SetAllTyreSize(float v)
    {
        v = Mathf.Clamp(v, TyreScaleRange.x, TyreScaleRange.y);
        front.tyreScale = v;
        rear.tyreScale = v;
        ApplyFront();
        ApplyRear();
    }

    // ---------- Internals ----------
    void ApplyFront()
    {
        if (!ready) return;
        ApplySlot(frontLeft, front);
        ApplySlot(frontRight, front);
        OnChanged?.Invoke();
    }

    void ApplyRear()
    {
        if (!ready) return;
        ApplySlot(rearLeft, rear);
        ApplySlot(rearRight, rear);
        OnChanged?.Invoke();
    }

    void ApplySlot(WheelSlot s, AxlePreset p)
    {
        if (s == null || s.wheel == null) return;
        WheelCollider w = s.wheel;

        w.suspensionDistance = p.suspensionDistance;

        JointSpring js = w.suspensionSpring;
        js.spring = p.springForce;
        js.damper = p.springDamp;
        js.targetPosition = p.targetPosition;
        w.suspensionSpring = js;

        // Tyre size: collider radius and mesh scale stay in sync
        float scale = Mathf.Clamp(p.tyreScale, TyreScaleRange.x, TyreScaleRange.y);
        w.radius = s.baseRadius * scale;
        w.mass = scaleWheelMass ? p.wheelMass * scale * scale : p.wheelMass;
        if (s.mesh != null) s.mesh.localScale = s.baseMeshScale * scale;

        // Camber costs some sideways grip
        float grip = 1f - camberGripLoss * Mathf.Clamp01(Mathf.Abs(p.camber) / Mathf.Max(0.01f, CamberRange.y));

        WheelFrictionCurve ff = w.forwardFriction;
        ff.stiffness = p.forwardStiffness;
        w.forwardFriction = ff;

        WheelFrictionCurve sf = w.sidewaysFriction;
        sf.stiffness = p.sidewaysStiffness * grip;
        w.sidewaysFriction = sf;

        s.camber = p.camber;
    }

    static AxlePreset Sanitize(AxlePreset p, AxlePreset fallback)
    {
        if (p.springForce <= 0f) p.springForce = fallback.springForce;
        if (p.springDamp <= 0f) p.springDamp = fallback.springDamp;
        if (p.suspensionDistance <= 0f) p.suspensionDistance = fallback.suspensionDistance;
        if (p.tyreScale <= 0f) p.tyreScale = 1f;
        if (p.wheelMass <= 0f) p.wheelMass = fallback.wheelMass;
        if (p.forwardStiffness <= 0f) p.forwardStiffness = fallback.forwardStiffness;
        if (p.sidewaysStiffness <= 0f) p.sidewaysStiffness = fallback.sidewaysStiffness;
        return p;
    }

    // ---------- Mesh sync (spin + steer from the collider, camber added on top) ----------
    void LateUpdate()
    {
        if (!ready || !syncMeshes) return;
        for (int i = 0; i < slots.Length; i++) SyncMesh(slots[i]);
    }

    static void SyncMesh(WheelSlot s)
    {
        if (s == null || s.wheel == null || s.mesh == null) return;

        s.wheel.GetWorldPose(out Vector3 pos, out Quaternion rot);

        // Tilt around the wheel's heading axis (steer applied, spin not), so camber
        // stays correct while the wheel rolls and steers.
        Quaternion heading = s.wheel.transform.rotation * Quaternion.Euler(0f, s.wheel.steerAngle, 0f);
        Quaternion tilt = heading * Quaternion.Euler(0f, 0f, s.camber * s.sideSign) * Quaternion.Inverse(heading);

        s.mesh.SetPositionAndRotation(pos, tilt * rot);
    }
}

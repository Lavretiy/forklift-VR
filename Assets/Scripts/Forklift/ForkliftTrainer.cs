using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DefaultExecutionOrder(-200)]
[DisallowMultipleComponent]
public sealed class ForkliftTrainer : MonoBehaviour
{
    [Header("Кабина")]
    [SerializeField] private Camera playerCamera;
    [SerializeField] private CharacterController playerBody;
    [SerializeField] private Behaviour teleport;
    [SerializeField] private XRSimpleInteractable accelerator;
    [SerializeField] private XRSimpleInteractable selector;
    [SerializeField] private XRSimpleInteractable steeringHandle;
    [SerializeField] private XRSimpleInteractable liftButton;
    [SerializeField] private XRSimpleInteractable lowerButton;
    [SerializeField] private HingeJoint steeringHinge;
    [SerializeField] private Transform rearLeft;
    [SerializeField] private Transform rearRight;

    [Header("Маршрут")]
    [SerializeField] private MeshFilter[] vehicleMeshes;
    [SerializeField] private Transform fork;
    [SerializeField] private BoxCollider forkBack;
    [SerializeField] private BoxCollider[] tines;
    [SerializeField] private Transform cargo;
    [SerializeField] private BoxCollider cargoCrate;
    [SerializeField] private BoxCollider targetShelf;
    [SerializeField] private Vector3 slotCenter = new(-7.02f, 2.15f, 1.64f);
    [SerializeField] private Vector3 slotSize = new(1.42f, 1.25f, 1.65f);
    [SerializeField] private Transform[] racksAndBoxes;
    [SerializeField] private Font resultFont;

    private const float GasTravel = 35f;
    private const float SelectorTravel = 28f;
    private const float SteeringTravel = 105f;
    private const float WheelTravel = 48f;
    private const float Wheelbase = 1.135f;
    private const float FrontAxleLocalX = -0.617f;
    private const float LowestTine = 0.015f;
    private const float HighestTine = 2.12f;
    private const float LiftSpeed = 0.65f;
    private const float Clearance = 0.004f;
    private const float FloorHeight = 0f;

    private readonly HashSet<BoxCollider> obstacles = new();
    private ForkliftCollisionMesh[] vehicleCollision;
    private Collider[] overlaps = new Collider[32];
    private ForkliftControl gasControl, selectorControl, steeringControl, upControl, downControl;
    private BoxCollider[] cargoColliders;
    private BoxCollider deliveryZone;
    private Quaternion leftRest, rightRest;
    private Vector3 forkRest;
    private Vector3 cargoOffset;
    private Quaternion cargoRotation;
    private float minLift, maxLift, lift, speed, gasSign, selectorSign, steerSign;
    private int gear;
    private bool carrying, finished;

    private Vector3 Forward => -transform.right;

    private void Awake()
    {
        playerBody.enabled = false;
        teleport.enabled = false;

        // All authored cab rigidbodies follow the vehicle, including the tracked right hand.
        foreach (Rigidbody body in GetComponentsInChildren<Rigidbody>(true))
        {
            body.useGravity = false;
            body.isKinematic = true;
        }

        HingeJoint gasHinge = accelerator.GetComponent<HingeJoint>();
        gasSign = AngleSign(accelerator, accelerator.transform, gasHinge.axis, Forward);
        selectorSign = AngleSign(selector, selector.transform, Vector3.up, Forward);
        steerSign = AngleSign(steeringHandle, steeringHinge.transform, steeringHinge.axis, transform.forward);
        gasControl = new ForkliftControl(accelerator, accelerator.transform, gasHinge.axis,
            gasHinge.anchor, gasSign < 0f ? -GasTravel : 0f, gasSign > 0f ? GasTravel : 0f);
        selectorControl = new ForkliftControl(selector, selector.transform, Vector3.up,
            Vector3.zero, -SelectorTravel, SelectorTravel);
        steeringControl = new ForkliftControl(steeringHandle, steeringHinge.transform, steeringHinge.axis,
            steeringHinge.anchor, -SteeringTravel, SteeringTravel);
        upControl = ButtonControl(liftButton);
        downControl = ButtonControl(lowerButton);
        leftRest = rearLeft.localRotation;
        rightRest = rearRight.localRotation;

        vehicleCollision = new ForkliftCollisionMesh[vehicleMeshes.Length];
        for (int i = 0; i < vehicleMeshes.Length; i++)
            vehicleCollision[i] = new ForkliftCollisionMesh(vehicleMeshes[i]);

        forkRest = fork.localPosition;
        float tineTop = tines[0].bounds.max.y;
        minLift = LowestTine - tines[0].bounds.min.y;
        maxLift = HighestTine - tineTop;
        cargoColliders = cargo.GetComponents<BoxCollider>();
        foreach (Transform group in racksAndBoxes)
            obstacles.UnionWith(group.GetComponentsInChildren<BoxCollider>());

        var zone = new GameObject("Ячейка доставки");
        zone.transform.SetParent(targetShelf.transform, true);
        zone.transform.position = slotCenter;
        deliveryZone = zone.AddComponent<BoxCollider>();
        deliveryZone.isTrigger = true;
        // The shelf mesh is uniformly scaled and imported with its local Z pointing up.
        deliveryZone.transform.SetPositionAndRotation(slotCenter, Quaternion.identity);
        Vector3 scale = deliveryZone.transform.lossyScale;
        deliveryZone.size = new Vector3(slotSize.x / scale.x, slotSize.y / scale.y, slotSize.z / scale.z);
    }

    private static float AngleSign(XRSimpleInteractable grab, Transform part, Vector3 axis, Vector3 direction)
    {
        Bounds gripBounds = grab.GetComponent<Renderer>().bounds;
        Vector3 radial = gripBounds.center - part.position;
        return Vector3.Dot(Vector3.Cross(part.TransformDirection(axis), radial), direction) < 0f ? -1f : 1f;
    }

    private static ForkliftControl ButtonControl(XRSimpleInteractable grab)
    {
        Transform part = grab.transform;
        return new ForkliftControl(grab, part, Vector3.up, Vector3.zero, 0f, 0f,
            part.parent.InverseTransformVector(Vector3.down * 0.013f));
    }

    private void Update()
    {
        if (finished)
            return;

        float dt = Time.deltaTime;
        gasControl.UpdateAngle(gasControl.Angle, 0f, dt);
        selectorControl.UpdateAngle(gear * SelectorTravel * selectorSign, 240f, dt);
        if (selectorControl.Pressed)
            gear = Mathf.RoundToInt(selectorControl.Angle * selectorSign / SelectorTravel);

        steeringControl.UpdateAngle(0f, 75f, dt);
        float steer = steeringControl.Angle * steerSign / SteeringTravel * WheelTravel;
        Quaternion rearTurn = Quaternion.AngleAxis(-steer, Vector3.up);
        rearLeft.localRotation = rearTurn * leftRest;
        rearRight.localRotation = rearTurn * rightRest;
        upControl.UpdateButton(dt);
        downControl.UpdateButton(dt);

        float throttle = gasControl.Angle * gasSign / GasTravel;
        float targetSpeed = gear * throttle * (gear < 0 ? 1.15f : 1.8f);
        int liftDirection = (upControl.Pressed ? 1 : 0) - (downControl.Pressed ? 1 : 0);

        // Small motion steps keep thin shelf edges detectable even during a slow frame.
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.012f));
        for (int i = 0; i < steps && !finished; i++)
            Move(targetSpeed, steer, liftDirection, dt / steps);
    }

    private void Move(float targetSpeed, float steer, int liftDirection, float dt)
    {
        if (Mathf.Approximately(speed, 0f) && Mathf.Approximately(targetSpeed, 0f) && liftDirection == 0)
            return;

        float acceleration = gear == 0 ? 9f : speed * targetSpeed <= 0f ? 5f : 2f;
        speed = Mathf.MoveTowards(speed, targetSpeed, acceleration * dt);
        Vector3 previousPosition = transform.position;
        Quaternion previousRotation = transform.rotation;
        float previousLift = lift;
        Vector3 previousCargoPosition = cargo.position;
        Quaternion previousCargoRotation = cargo.rotation;
        bool wasCarrying = carrying;

        Drive(steer, speed * dt);
        lift = Mathf.Clamp(lift + liftDirection * LiftSpeed * dt, minLift, maxLift);
        SetForkHeight();
        if (carrying)
            FollowFork();

        Physics.SyncTransforms();

        bool onTarget = carrying && liftDirection < 0 && InDeliverySlot();
        float supportY = onTarget ? targetShelf.bounds.max.y : FloorHeight;
        bool placed = carrying && liftDirection < 0 && CargoBottom() <= supportY + Clearance;
        if (placed)
        {
            cargo.position += Vector3.up * (supportY - CargoBottom());
            carrying = false;
            Physics.SyncTransforms();
        }

        if (!wasCarrying && liftDirection > 0 && CanLift())
        {
            carrying = true;
            cargoOffset = transform.InverseTransformPoint(cargo.position - Vector3.up * lift);
            cargoRotation = Quaternion.Inverse(transform.rotation) * cargo.rotation;
        }

        bool hitWithCargo = wasCarrying && CargoHitsRack(onTarget);
        bool hitWithForklift = ForkliftHitsRack();
        bool hitLooseCargo = !wasCarrying && VehicleHitsLooseCargo();
        if (hitWithCargo || hitWithForklift || hitLooseCargo)
        {
            transform.SetPositionAndRotation(previousPosition, previousRotation);
            lift = previousLift;
            SetForkHeight();
            cargo.SetPositionAndRotation(previousCargoPosition, previousCargoRotation);
            carrying = wasCarrying;
            speed = 0f;
            Physics.SyncTransforms();

            if (hitWithCargo || hitWithForklift)
                Finish(hitWithCargo ? "Вы задели стеллаж грузом" : "Вы задели стеллаж погрузчиком", false);

            return;
        }

        if (placed && onTarget)
            Finish("Коробка на месте. Задание выполнено!", true);
    }

    private void Drive(float steer, float distance)
    {
        float yaw = distance * Mathf.Tan(steer * Mathf.Deg2Rad) / Wheelbase * Mathf.Rad2Deg;
        Vector3 axle = transform.TransformPoint(FrontAxleLocalX, 0f, 0f);
        axle += Quaternion.AngleAxis(yaw * 0.5f, Vector3.up) * Forward * distance;
        transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * transform.rotation;
        transform.position += axle - transform.TransformPoint(FrontAxleLocalX, 0f, 0f);
    }

    private void SetForkHeight()
    {
        fork.localPosition = forkRest + transform.InverseTransformVector(Vector3.up * lift);
    }

    private void FollowFork()
    {
        cargo.SetPositionAndRotation(transform.TransformPoint(cargoOffset) + Vector3.up * lift,
            transform.rotation * cargoRotation);
    }

    private bool CanLift()
    {
        float tineTop = tines[0].bounds.max.y;
        if (tineTop < cargoCrate.bounds.min.y - 0.008f || tineTop > cargoCrate.bounds.min.y + 0.025f)
            return false;

        foreach (BoxCollider tine in tines)
        {
            Vector3 point = tine.bounds.center + Forward * 0.21f;
            Vector3 local = cargoCrate.transform.InverseTransformPoint(point) - cargoCrate.center;
            // The box model's local X/Y plane is horizontal.
            if (Mathf.Abs(local.x) >= cargoCrate.size.x * 0.49f ||
                Mathf.Abs(local.y) >= cargoCrate.size.y * 0.49f)
                return false;
        }

        return true;
    }

    private float CargoBottom()
    {
        float bottom = float.PositiveInfinity;
        foreach (BoxCollider part in cargoColliders)
            bottom = Mathf.Min(bottom, part.bounds.min.y);

        return bottom;
    }

    private bool InDeliverySlot()
    {
        Bounds zone = deliveryZone.bounds;
        Bounds load = cargoCrate.bounds;
        if (load.center.x < zone.min.x + 0.10f || load.center.x > zone.max.x - 0.22f ||
            load.min.z < zone.min.z - 0.03f || load.max.z > zone.max.z + 0.03f ||
            CargoBottom() > zone.max.y || CargoBottom() < targetShelf.bounds.max.y - 0.03f)
            return false;

        // Each foot must sit on the shelf. The crate can overhang the front edge.
        Bounds shelf = targetShelf.bounds;
        foreach (BoxCollider part in cargoColliders)
        {
            if (part == cargoCrate)
                continue;

            Vector3 foot = part.bounds.center;
            if (foot.x < shelf.min.x || foot.x > shelf.max.x || foot.z < shelf.min.z || foot.z > shelf.max.z)
                return false;
        }

        return true;
    }

    private bool CargoHitsRack(bool landing)
    {
        foreach (BoxCollider part in cargoColliders)
        {
            if (HitsRack(part, landing ? targetShelf : null))
                return true;
        }

        return false;
    }

    private bool ForkliftHitsRack()
    {
        foreach (ForkliftCollisionMesh part in vehicleCollision)
        {
            int count = FindOverlaps(part.Center, part.HalfExtents, part.Rotation);
            for (int i = 0; i < count; i++)
            {
                if (overlaps[i] is BoxCollider box && obstacles.Contains(box) && part.Intersects(box, Clearance))
                    return true;
            }
        }

        return false;
    }

    private bool VehicleHitsLooseCargo()
    {
        return HasOverlap(transform.TransformPoint(-0.86f, 0.30f, 0f),
            new Vector3(0.14f, 0.51f, 0.63f), transform.rotation, cargo) ||
            HasOverlap(forkBack.transform.TransformPoint(forkBack.center), HalfSize(forkBack),
                forkBack.transform.rotation, cargo);
    }

    private bool HitsRack(BoxCollider box, Collider ignore = null)
    {
        return HasOverlap(box.transform.TransformPoint(box.center), HalfSize(box),
            box.transform.rotation, ignore: ignore);
    }

    private static Vector3 HalfSize(BoxCollider box)
    {
        Vector3 scale = box.transform.lossyScale;
        return Vector3.Scale(box.size * 0.5f,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
    }

    private bool HasOverlap(Vector3 center, Vector3 halfSize, Quaternion rotation,
        Transform cargoOnly = null, Collider ignore = null)
    {
        halfSize = Vector3.Max(halfSize - Vector3.one * Clearance, Vector3.one * 0.001f);
        int count = FindOverlaps(center, halfSize, rotation);
        for (int i = 0; i < count; i++)
        {
            Collider other = overlaps[i];
            if (other != ignore && (cargoOnly != null
                    ? other.transform == cargoOnly
                    : other is BoxCollider box && obstacles.Contains(box)))
                return true;
        }

        return false;
    }

    private int FindOverlaps(Vector3 center, Vector3 halfSize, Quaternion rotation)
    {
        while (true)
        {
            int count = Physics.OverlapBoxNonAlloc(center, halfSize, overlaps, rotation,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            if (count < overlaps.Length)
                return count;

            overlaps = new Collider[overlaps.Length * 2];
        }
    }

    private void Finish(string message, bool success)
    {
        finished = true;
        speed = 0f;
        ForkliftResultPanel.Show(playerCamera, resultFont, message, success);
    }

    private sealed class ForkliftCollisionMesh
    {
        private readonly Transform model;
        private readonly Vector3[] vertices;
        private readonly Vector3[] boxVertices;
        private readonly int[] triangles;
        private readonly Bounds localBounds;

        public ForkliftCollisionMesh(MeshFilter meshFilter)
        {
            model = meshFilter.transform;
            Mesh mesh = meshFilter.sharedMesh;
            vertices = mesh.vertices;
            boxVertices = new Vector3[vertices.Length];
            triangles = mesh.triangles;
            localBounds = mesh.bounds;
        }

        public Vector3 Center => model.TransformPoint(localBounds.center);
        public Vector3 HalfExtents => Vector3.Scale(localBounds.extents, AbsoluteScale(model));
        public Quaternion Rotation => model.rotation;

        public bool Intersects(BoxCollider box, float clearance)
        {
            Vector3 scale = AbsoluteScale(box.transform);
            Vector3 localClearance = new(clearance / scale.x, clearance / scale.y, clearance / scale.z);
            Vector3 half = Vector3.Max(box.size * 0.5f - localClearance, Vector3.zero);
            Matrix4x4 toBox = box.transform.worldToLocalMatrix * model.localToWorldMatrix;
            for (int i = 0; i < vertices.Length; i++)
                boxVertices[i] = toBox.MultiplyPoint3x4(vertices[i]) - box.center;

            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (TriangleIntersects(boxVertices[triangles[i]], boxVertices[triangles[i + 1]],
                        boxVertices[triangles[i + 2]], half))
                    return true;
            }

            return false;
        }

        private static Vector3 AbsoluteScale(Transform item)
        {
            Vector3 scale = item.lossyScale;
            return new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        }

        private static bool TriangleIntersects(Vector3 a, Vector3 b, Vector3 c, Vector3 half)
        {
            // Separating axes for a triangle against an axis-aligned box in its local space.
            if (Separates(Vector3.right, a, b, c, half) ||
                Separates(Vector3.up, a, b, c, half) ||
                Separates(Vector3.forward, a, b, c, half))
                return false;

            Vector3 ab = b - a;
            Vector3 bc = c - b;
            Vector3 ca = a - c;
            return !Separates(Vector3.Cross(ab, bc), a, b, c, half) &&
                   !EdgeSeparates(ab, a, b, c, half) &&
                   !EdgeSeparates(bc, a, b, c, half) &&
                   !EdgeSeparates(ca, a, b, c, half);
        }

        private static bool EdgeSeparates(Vector3 edge, Vector3 a, Vector3 b, Vector3 c, Vector3 half)
        {
            return Separates(Vector3.Cross(edge, Vector3.right), a, b, c, half) ||
                   Separates(Vector3.Cross(edge, Vector3.up), a, b, c, half) ||
                   Separates(Vector3.Cross(edge, Vector3.forward), a, b, c, half);
        }

        private static bool Separates(Vector3 axis, Vector3 a, Vector3 b, Vector3 c, Vector3 half)
        {
            float pa = Vector3.Dot(axis, a);
            float pb = Vector3.Dot(axis, b);
            float pc = Vector3.Dot(axis, c);
            float extent = Mathf.Abs(axis.x) * half.x + Mathf.Abs(axis.y) * half.y + Mathf.Abs(axis.z) * half.z;
            return Mathf.Min(pa, Mathf.Min(pb, pc)) > extent || Mathf.Max(pa, Mathf.Max(pb, pc)) < -extent;
        }
    }
}

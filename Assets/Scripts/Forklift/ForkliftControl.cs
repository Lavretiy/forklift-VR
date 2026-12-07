using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

internal sealed class ForkliftControl
{
    private readonly XRSimpleInteractable grab;
    private readonly Transform part;
    private readonly Quaternion restRotation;
    private readonly Vector3 restPosition;
    private readonly Vector3 axis;
    private readonly Vector3 anchor;
    private readonly Vector3 slideDirection;
    private readonly float minAngle;
    private readonly float maxAngle;
    private IXRSelectInteractor hand;
    private Vector3 previousRadial;

    public float Angle { get; private set; }
    public bool Pressed => hand != null;

    public ForkliftControl(XRSimpleInteractable grab, Transform part, Vector3 localAxis,
        Vector3 anchor, float minAngle, float maxAngle, Vector3 slideDirection = default)
    {
        this.grab = grab;
        this.part = part;
        this.anchor = anchor;
        this.minAngle = minAngle;
        this.maxAngle = maxAngle;
        this.slideDirection = slideDirection;
        restRotation = part.localRotation;
        restPosition = part.localPosition;
        axis = restRotation * localAxis.normalized;

        if (grab.colliders.Count == 0)
        {
            Bounds mesh = grab.GetComponent<MeshFilter>().sharedMesh.bounds;
            var grip = grab.gameObject.AddComponent<BoxCollider>();
            grip.center = mesh.center;
            grip.size = mesh.size;
            grab.colliders.Add(grip);
        }

        grab.selectEntered.AddListener(OnSelect);
        grab.selectExited.AddListener(OnRelease);
    }

    private Vector3 Radial()
    {
        Vector3 pivot = restPosition + restRotation * Vector3.Scale(anchor, part.localScale);
        Vector3 handPosition = part.parent.InverseTransformPoint(hand.GetAttachTransform(grab).position);
        return Vector3.ProjectOnPlane(handPosition - pivot, axis);
    }

    private void OnSelect(SelectEnterEventArgs args)
    {
        hand = args.interactorObject;
        previousRadial = Radial();
    }

    private void OnRelease(SelectExitEventArgs args)
    {
        if (hand == args.interactorObject)
            hand = null;
    }

    public void UpdateAngle(float releasedAngle, float returnSpeed, float seconds)
    {
        if (Pressed)
        {
            Vector3 radial = Radial();
            if (radial.sqrMagnitude > 0.00000001f && previousRadial.sqrMagnitude > 0.00000001f)
                Angle = Mathf.Clamp(Angle + Vector3.SignedAngle(previousRadial, radial, axis), minAngle, maxAngle);

            previousRadial = radial;
        }
        else
        {
            Angle = Mathf.MoveTowards(Angle, releasedAngle, returnSpeed * seconds);
        }

        Quaternion rotation = Quaternion.AngleAxis(Angle, axis) * restRotation;
        Vector3 scaledAnchor = Vector3.Scale(anchor, part.localScale);
        part.SetLocalPositionAndRotation(restPosition + restRotation * scaledAnchor - rotation * scaledAnchor, rotation);
    }

    public void UpdateButton(float seconds)
    {
        part.localPosition = Vector3.MoveTowards(part.localPosition,
            restPosition + (Pressed ? slideDirection : Vector3.zero), slideDirection.magnitude * 14f * seconds);
    }
}

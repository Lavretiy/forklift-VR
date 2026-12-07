using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class TeleportActivator : MonoBehaviour
{
    public XRRayInteractor teleportIntercator;
    public InputActionProperty teleportActivatorAction;

    void Start()
    {
        teleportIntercator.gameObject.SetActive(false);

        teleportActivatorAction.action.performed += Action_performed;
    }

    private void Action_performed(InputAction.CallbackContext obj)
    {
        teleportIntercator.gameObject.SetActive(true);
    }

    void Update()
    {
        if(teleportActivatorAction.action.WasReleasedThisFrame())
        {
            teleportIntercator.gameObject.SetActive(false);
        }
    }
}
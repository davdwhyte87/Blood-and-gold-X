using UnityEngine;
using Unity.Cinemachine;

namespace BloodAndGold.Vehicles
{
    /// <summary>
    /// Chase camera for driving: a CinemachineCamera that sits behind and above the car.
    /// Show() raises its priority over the on-foot PlayerCamera; Hide() hands control back.
    /// </summary>
    [RequireComponent(typeof(CinemachineCamera))]
    public class VehicleCamera : MonoBehaviour
    {
        [SerializeField] private int activePriority = 30;
        [Tooltip("Where the camera looks, relative to the car.")]
        [SerializeField] private Vector3 lookOffset = new Vector3(0f, 1.1f, 1.5f);

        private CinemachineCamera cam;
        private Transform lookTarget;

        private void Awake()
        {
            cam = GetComponent<CinemachineCamera>();
            cam.Priority.Value = 0;
            lookTarget = new GameObject("VehicleCameraLook").transform;
        }

        public void Show(Transform car)
        {
            lookTarget.SetParent(car, false);
            lookTarget.localPosition = lookOffset;
            lookTarget.localRotation = Quaternion.identity;
            cam.Follow = car;
            cam.LookAt = lookTarget;
            cam.Priority.Value = activePriority;
            cam.PreviousStateIsValid = false;
        }

        public void Hide()
        {
            cam.Priority.Value = 0;
            lookTarget.SetParent(null, false);
        }
    }
}

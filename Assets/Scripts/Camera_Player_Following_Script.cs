using UnityEngine;

public class Camera_Player_Following_Script : MonoBehaviour
{
    [Header("Target settings")]
    [SerializeField] private Transform target; // Drag your player here

    [Header("Isometric Angles")]
    [Range(0f, 90f)]
    [SerializeField] private float pitchAngle = 55f; // Look down angle

    [Range(0f, 360f)]
    [SerializeField] private float yawAngle = 0f;    // Orbit around player angle

    [Header("Distance & Lens")]
    [SerializeField] private float distanceFromTarget = 17.2f; // Distance along the angle vector
    [Range(20f, 90f)]
    [SerializeField] private float fieldOfView = 40f;          // Camera FOV

    [Header("Movement Smoothing")]
    [SerializeField] private bool useSmoothing = true;
    [SerializeField] private float smoothSpeed = 5f;

    private Camera cam;

    private void Awake()
    {
        // Cache the camera component to adjust FOV safely
        cam = GetComponent<Camera>();
    }

    private void Start()
    {
        if (target == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) target = player.transform;
        }

        ApplyCameraSettings();
    }

    private void LateUpdate()
    {
        if (target == null) return;

        // 1. Calculate the rotation based on Pitch and Yaw angles
        Quaternion rotation = Quaternion.Euler(pitchAngle, yawAngle, 0f);

        // 2. Calculate the position offset using the rotation and distance
        // We push backward from the target based on the custom rotation
        Vector3 negDistance = new Vector3(0.0f, 0.0f, -distanceFromTarget);
        Vector3 desiredPosition = (rotation * negDistance) + target.position;

        // 3. Apply position with optional smoothing
        if (useSmoothing)
        {
            transform.position = Vector3.Lerp(transform.position, desiredPosition, smoothSpeed * Time.deltaTime);
        }
        else
        {
            transform.position = desiredPosition;
        }

        // 4. Match the calculated rotation perfectly
        transform.rotation = rotation;

        // 5. Update the Field of View
        if (cam != null && cam.fieldOfView != fieldOfView)
        {
            cam.fieldOfView = fieldOfView;
        }
    }

    // Allows real-time tweaks in the inspector while the game isn't running
    private void OnValidate()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (cam != null) cam.fieldOfView = fieldOfView;
        ApplyCameraSettings();
    }

    [ContextMenu("Apply Camera Settings")]
    private void ApplyCameraSettings()
    {
        if (target == null) return;
        Quaternion rotation = Quaternion.Euler(pitchAngle, yawAngle, 0f);
        Vector3 negDistance = new Vector3(0.0f, 0.0f, -distanceFromTarget);
        transform.position = (rotation * negDistance) + target.position;
        transform.rotation = rotation;
    }
}
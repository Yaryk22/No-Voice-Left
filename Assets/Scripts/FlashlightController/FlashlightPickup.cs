using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class FlashlightPickup : MonoBehaviour, IInteractable
{
    [Header("References")]
    public Light flashlightLight;

    [Header("Held Position")]
    public Vector3 heldPosition = new Vector3(0.12f, -0.12f, 0.22f);
    public Vector3 heldRotation = Vector3.zero;

    [Header("Natural Movement")]
    public float walkBobAmount = 0.004f;
    public float runBobAmount = 0.009f;
    public float bobSpeed = 4f;
    public float runBobSpeed = 6f;
    public float mouseSwayAmount = 0.25f;
    public float swaySmoothness = 3f;

    [Header("Drop")]
    public float throwForce = 1.2f;

    [Header("Battery")]
    public bool useBattery = false;
    public float batteryLifeSeconds = 300f;

    private Rigidbody rb;
    private Collider[] colliders;

    private bool isHeld;
    private bool isOn;
    private float battery;
    private float bobTimer;

    private Vector3 sway;
    private Vector3 swayVelocity;

    public bool IsHeld => isHeld;
    public bool IsOn => isOn;

    // ---------- Взаємодія по E ----------
    public string Prompt => "Підібрати ліхтарик";
    public bool CanInteract(PlayerInteractor who) => !isHeld && !who.HeldFlashlight;
    public void Interact(PlayerInteractor who) => who.PickUpFlashlight(this);

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        colliders = GetComponentsInChildren<Collider>(true);
        battery = batteryLifeSeconds;

        if (flashlightLight == null)
            flashlightLight = GetComponentInChildren<Light>(true);

        if (flashlightLight != null)
            flashlightLight.enabled = false;
    }

    private void Update()
    {
        if (!isHeld || !isOn || !useBattery)
            return;

        battery -= Time.deltaTime;

        if (battery <= 0f)
        {
            battery = 0f;
            SetLight(false);
        }
    }

    private void LateUpdate()
    {
        if (!isHeld)
            return;

        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

        float movement = Mathf.Clamp01(
            new Vector2(horizontal, vertical).magnitude
        );

        bool running = Input.GetKey(KeyCode.LeftShift) && movement > 0.1f;

        float bobAmount = running ? runBobAmount : walkBobAmount;
        float speed = running ? runBobSpeed : bobSpeed;

        if (movement > 0.1f)
            bobTimer += Time.deltaTime * speed;
        else
            bobTimer = Mathf.Lerp(bobTimer, 0f, Time.deltaTime * 3f);

        float bobX = Mathf.Sin(bobTimer) * bobAmount * movement;
        float bobY = Mathf.Abs(Mathf.Cos(bobTimer * 2f)) * bobAmount * movement;

        Vector3 targetSway = new Vector3(
            -Input.GetAxis("Mouse Y") * mouseSwayAmount,
            Input.GetAxis("Mouse X") * mouseSwayAmount,
            -Input.GetAxis("Mouse X") * mouseSwayAmount * 0.5f
        );

        sway = Vector3.SmoothDamp(
            sway,
            targetSway,
            ref swayVelocity,
            1f / Mathf.Max(0.01f, swaySmoothness)
        );

        transform.localPosition = heldPosition + new Vector3(bobX, bobY, 0f);

        transform.localRotation =
            Quaternion.Euler(heldRotation) *
            Quaternion.Euler(sway.x, sway.y, sway.z);
    }

    public void PickUp(Transform cameraTransform)
    {
        if (isHeld || cameraTransform == null)
            return;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        rb.useGravity = false;
        rb.isKinematic = true;
        rb.detectCollisions = false;

        foreach (Collider col in colliders)
            col.enabled = false;

        isHeld = true;

        transform.SetParent(cameraTransform, false);
        transform.localPosition = heldPosition;
        transform.localRotation = Quaternion.Euler(heldRotation);

        sway = Vector3.zero;
        swayVelocity = Vector3.zero;
        bobTimer = 0f;

        Debug.Log("Ліхтарик підібрано!");
    }

    public void Drop(Vector3 position, Vector3 direction)
    {
        if (!isHeld)
            return;

        isHeld = false;
        SetLight(false);

        transform.SetParent(null, true);
        transform.position = position;

        foreach (Collider col in colliders)
            col.enabled = true;

        rb.isKinematic = false;
        rb.useGravity = true;
        rb.detectCollisions = true;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        rb.AddForce(direction * throwForce, ForceMode.Impulse);
        rb.AddTorque(Random.insideUnitSphere * 1.5f, ForceMode.Impulse);

        Debug.Log("Ліхтарик кинуто!");
    }

    public void ToggleLight()
    {
        if (!isHeld)
            return;

        if (useBattery && battery <= 0f)
            return;

        SetLight(!isOn);
    }

    private void SetLight(bool state)
    {
        isOn = state;

        if (flashlightLight != null)
            flashlightLight.enabled = state;
    }
}
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CharacterController))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 3.5f;
    public float sprintSpeed = 5.8f;
    public float crouchSpeed = 1.8f;
    public float groundAcceleration = 14f;
    public float groundDeceleration = 18f;
    [Range(0f, 1f)] public float airControl = 0.35f;

    [Header("Stamina")]
    public float maxStamina = 100f;
    public float staminaDrainRate = 22f;
    public float staminaRegenRate = 16f;
    public float staminaRegenDelay = 1.5f;
    [Tooltip("After running out, sprint works again from this amount.")]
    public float staminaRecoverThreshold = 20f;
    public Slider staminaSlider;

    [Header("Jump and Gravity")]
    public float jumpHeight = 1.25f;
    public float gravity = -22f;
    public float coyoteTime = 0.12f;
    public float jumpBufferTime = 0.12f;

    [Header("Mouse Look")]
    public float mouseSensitivity = 2f;
    public float maxLookAngle = 85f;

    [Header("Crouch")]
    public float standingHeight = 1.8f;
    public float crouchingHeight = 1.1f;
    public float crouchTransitionSpeed = 10f;

    [Header("Camera")]
    public Camera playerCamera;
    public float walkBobSpeed = 8f;
    public float sprintBobSpeed = 11f;
    public float walkBobAmount = 0.025f;
    public float sprintBobAmount = 0.055f;
    public float cameraSmoothSpeed = 12f;
    public float sideLeanAmount = 2f;
    public float landingCameraDrop = 0.12f;

    [Header("Camera Collision")]
    public bool enableCameraCollision = true;
    public float cameraCollisionRadius = 0.12f;
    public float cameraCollisionPadding = 0.03f;
    public LayerMask cameraCollisionMask = ~0;

    [Header("Field of View")]
    public float normalFOV = 75f;
    public float sprintFOV = 80f;
    public float fovSmoothSpeed = 5f;

    private CharacterController controller;

    private float verticalVelocity;
    private Vector3 horizontalVelocity;
    private float xRotation;

    private float currentStamina;
    private float staminaRegenTimer;
    private float coyoteTimer;
    private float jumpBufferTimer;

    private float bobTimer;
    private float landingOffset;
    private float landingVelocity;

    private float cameraTargetHeight;
    private float currentLean;

    private bool isSprinting;
    private bool isCrouching;
    private bool isExhausted;

    private Vector3 cameraStartPosition;
    private Vector3 currentCameraPosition;

    public float Stamina01 =>
        maxStamina > 0f ? currentStamina / maxStamina : 1f;

    public bool IsSprinting => isSprinting;
    public bool IsCrouching => isCrouching;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void Start()
    {
        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>();

        if (playerCamera == null)
        {
            Debug.LogError("PlayerMovement: Player Camera not found!");
            enabled = false;
            return;
        }

        controller.height = standingHeight;
        controller.center = new Vector3(0f, standingHeight / 2f, 0f);

        cameraStartPosition = playerCamera.transform.localPosition;
        currentCameraPosition = cameraStartPosition;
        cameraTargetHeight = cameraStartPosition.y;

        playerCamera.fieldOfView = normalFOV;
        playerCamera.nearClipPlane = Mathf.Min(
            playerCamera.nearClipPlane, 0.05f
        );

        currentStamina = maxStamina;

        if (staminaSlider != null)
        {
            staminaSlider.minValue = 0f;
            staminaSlider.maxValue = maxStamina;
            staminaSlider.value = currentStamina;
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (playerCamera == null)
            return;

        HandleMouseLook();
        HandleCrouch();
        HandleJumpInput();
        HandleMovement();
        UpdateStamina();
        HandleCameraEffects();
        HandleCursor();
    }

    private void HandleMouseLook()
    {
        if (Cursor.lockState != CursorLockMode.Locked)
            return;

        float mouseX = Input.GetAxisRaw("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxisRaw("Mouse Y") * mouseSensitivity;

        transform.Rotate(Vector3.up * mouseX);

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(
            xRotation, -maxLookAngle, maxLookAngle
        );

        playerCamera.transform.localRotation =
            Quaternion.Euler(xRotation, 0f, currentLean);
    }

    private void HandleCrouch()
    {
        bool crouchPressed = Input.GetKey(KeyCode.LeftControl);

        float targetHeight = crouchPressed
            ? crouchingHeight
            : standingHeight;

        // Do not stand up if there is an obstacle above the player.
        if (!crouchPressed && !CanStandUp())
            targetHeight = crouchingHeight;

        float newHeight = Mathf.MoveTowards(
            controller.height,
            targetHeight,
            crouchTransitionSpeed * Time.deltaTime
        );

        controller.height = newHeight;
        controller.center = new Vector3(0f, newHeight / 2f, 0f);

        isCrouching = newHeight < standingHeight - 0.05f;

        float crouchProgress = Mathf.InverseLerp(
            crouchingHeight,
            standingHeight,
            newHeight
        );

        cameraTargetHeight = cameraStartPosition.y -
            (standingHeight - crouchingHeight) *
            0.5f * (1f - crouchProgress);
    }

    private bool CanStandUp()
    {
        float radius = Mathf.Max(
            0.05f, controller.radius - controller.skinWidth * 0.5f
        );

        // Check only the space above the crouching body,
        // so the ground and slopes are not counted as obstacles.
        Vector3 bottom = transform.position +
            Vector3.up * Mathf.Max(radius, crouchingHeight - radius);

        Vector3 top = transform.position +
            Vector3.up * (standingHeight - radius);

        Collider[] hits = Physics.OverlapCapsule(
            bottom,
            top,
            radius,
            ~0,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider hit in hits)
        {
            if (hit == null)
                continue;

            if (hit == controller || hit.transform.IsChildOf(transform))
                continue;

            return false;
        }

        return true;
    }

    private void HandleJumpInput()
    {
        if (Input.GetKeyDown(KeyCode.Space))
            jumpBufferTimer = jumpBufferTime;
        else
            jumpBufferTimer = Mathf.Max(
                0f, jumpBufferTimer - Time.deltaTime
            );

        if (controller.isGrounded)
            coyoteTimer = coyoteTime;
        else
            coyoteTimer = Mathf.Max(
                0f, coyoteTimer - Time.deltaTime
            );
    }

    private void HandleMovement()
    {
        bool groundedBeforeMove = controller.isGrounded;

        Vector2 input = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")
        );

        input = Vector2.ClampMagnitude(input, 1f);

        Vector3 moveDirection =
            transform.right * input.x +
            transform.forward * input.y;

        // Sprint is allowed while airborne too.
        isSprinting =
            Input.GetKey(KeyCode.LeftShift) &&
            input.y > 0.1f &&
            !isCrouching &&
            !isExhausted &&
            currentStamina > 0f;

        float targetSpeed = isCrouching
            ? crouchSpeed
            : isSprinting ? sprintSpeed : walkSpeed;

        bool hasInput = input.magnitude > 0.1f;

        Vector3 targetVelocity = hasInput
            ? moveDirection * targetSpeed
            : Vector3.zero;

        // On the ground the player speeds up and slows down smoothly.
        // In the air without input the momentum is kept.
        if (groundedBeforeMove)
        {
            float acceleration = hasInput
                ? groundAcceleration
                : groundDeceleration;

            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                targetVelocity,
                acceleration * Time.deltaTime
            );
        }
        else if (hasInput)
        {
            horizontalVelocity = Vector3.MoveTowards(
                horizontalVelocity,
                targetVelocity,
                groundAcceleration * airControl * Time.deltaTime
            );
        }

        // Buffered jump with coyote time.
        if (jumpBufferTimer > 0f &&
            coyoteTimer > 0f &&
            !isCrouching)
        {
            verticalVelocity = Mathf.Sqrt(
                jumpHeight * -2f * gravity
            );

            jumpBufferTimer = 0f;
            coyoteTimer = 0f;
        }

        if (groundedBeforeMove && verticalVelocity < 0f)
            verticalVelocity = -2f;

        verticalVelocity += gravity * Time.deltaTime;

        Vector3 finalMovement =
            horizontalVelocity +
            Vector3.up * verticalVelocity;

        CollisionFlags collisionFlags =
            controller.Move(finalMovement * Time.deltaTime);

        // Stop upward movement immediately when hitting a ceiling.
        if ((collisionFlags & CollisionFlags.Above) != 0 &&
            verticalVelocity > 0f)
        {
            verticalVelocity = 0f;
        }

        // Lose momentum after hitting a wall in the air.
        if (!groundedBeforeMove &&
            (collisionFlags & CollisionFlags.Sides) != 0)
        {
            horizontalVelocity = new Vector3(
                controller.velocity.x, 0f, controller.velocity.z
            );
        }

        bool groundedAfterMove =
            (collisionFlags & CollisionFlags.Below) != 0 ||
            controller.isGrounded;

        if (!groundedBeforeMove &&
            groundedAfterMove &&
            verticalVelocity < -3f)
        {
            landingOffset = -landingCameraDrop;
        }

        if (groundedAfterMove && verticalVelocity < 0f)
            verticalVelocity = -2f;
    }

    private void UpdateStamina()
    {
        if (isSprinting)
        {
            currentStamina -= staminaDrainRate * Time.deltaTime;
            staminaRegenTimer = staminaRegenDelay;
        }
        else
        {
            if (staminaRegenTimer > 0f)
                staminaRegenTimer -= Time.deltaTime;
            else
                currentStamina += staminaRegenRate * Time.deltaTime;
        }

        currentStamina = Mathf.Clamp(
            currentStamina, 0f, maxStamina
        );

        if (currentStamina <= 0f)
        {
            isSprinting = false;
            isExhausted = true;
        }
        else if (currentStamina >=
            Mathf.Min(staminaRecoverThreshold, maxStamina))
        {
            isExhausted = false;
        }

        if (staminaSlider != null)
            staminaSlider.value = currentStamina;
    }

    private void HandleCameraEffects()
    {
        Vector2 input = new Vector2(
            Input.GetAxisRaw("Horizontal"),
            Input.GetAxisRaw("Vertical")
        );

        bool moving = input.magnitude > 0.1f;

        float bobSpeed = isSprinting
            ? sprintBobSpeed
            : walkBobSpeed;

        float bobAmount = isSprinting
            ? sprintBobAmount
            : walkBobAmount;

        float bobX = 0f;
        float bobY = 0f;

        if (moving && controller.isGrounded)
        {
            bobTimer += Time.deltaTime * bobSpeed;

            bobX = Mathf.Cos(bobTimer * 0.5f) * bobAmount;
            bobY = Mathf.Abs(Mathf.Sin(bobTimer)) * bobAmount;
        }
        else
        {
            bobTimer = 0f;
        }

        landingOffset = Mathf.SmoothDamp(
            landingOffset,
            0f,
            ref landingVelocity,
            0.18f
        );

        float targetLean = -input.x * sideLeanAmount;

        currentLean = Mathf.Lerp(
            currentLean,
            targetLean,
            6f * Time.deltaTime
        );

        Vector3 targetPosition = new Vector3(
            cameraStartPosition.x + bobX,
            cameraTargetHeight + bobY + landingOffset,
            cameraStartPosition.z
        );

        currentCameraPosition = Vector3.Lerp(
            currentCameraPosition,
            targetPosition,
            cameraSmoothSpeed * Time.deltaTime
        );

        if (enableCameraCollision)
            currentCameraPosition = ResolveCameraPosition(
                currentCameraPosition
            );

        playerCamera.transform.localPosition = currentCameraPosition;

        float targetFOV = isSprinting
            ? sprintFOV
            : normalFOV;

        playerCamera.fieldOfView = Mathf.Lerp(
            playerCamera.fieldOfView,
            targetFOV,
            fovSmoothSpeed * Time.deltaTime
        );
    }

    private Vector3 ResolveCameraPosition(Vector3 desiredLocalPosition)
    {
        Vector3 anchor = transform.TransformPoint(
            new Vector3(
                cameraStartPosition.x,
                cameraTargetHeight,
                cameraStartPosition.z
            )
        );

        Vector3 desiredWorld = transform.TransformPoint(
            desiredLocalPosition
        );

        Vector3 direction = desiredWorld - anchor;
        float distance = direction.magnitude;

        if (distance <= 0.001f)
            return desiredLocalPosition;

        RaycastHit[] hits = Physics.SphereCastAll(
            anchor,
            cameraCollisionRadius,
            direction.normalized,
            distance,
            cameraCollisionMask,
            QueryTriggerInteraction.Ignore
        );

        float nearestDistance = distance;

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null)
                continue;

            if (hit.collider == controller ||
                hit.collider.transform.IsChildOf(transform))
                continue;

            nearestDistance = Mathf.Min(
                nearestDistance,
                hit.distance - cameraCollisionPadding
            );
        }

        nearestDistance = Mathf.Clamp(
            nearestDistance, 0f, distance
        );

        Vector3 correctedWorld =
            anchor + direction.normalized * nearestDistance;

        return transform.InverseTransformPoint(correctedWorld);
    }

    private void HandleCursor()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        if (Input.GetMouseButtonDown(0))
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}
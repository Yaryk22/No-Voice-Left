
using UnityEngine;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(PlayerMovement))]
public class PlayerAudio : MonoBehaviour
{
    [Header("Footstep Sounds")]
    public AudioClip[] walkFootsteps;
    public AudioClip[] runFootsteps;
    public AudioClip[] crouchFootsteps;

    [Header("Footstep Timing")]
    public float walkInterval = 0.52f;
    public float runInterval = 0.34f;
    public float crouchInterval = 0.72f;

    [Header("Footstep Volume")]
    [Range(0f, 1f)]
    public float footstepVolume = 0.65f;

    [Range(0f, 0.5f)]
    public float volumeVariation = 0.12f;

    [Header("Pitch Variation")]
    public float minPitch = 0.92f;
    public float maxPitch = 1.08f;

    [Header("Movement Sounds")]
    public AudioClip jumpSound;
    public AudioClip landingSound;

    [Header("Breathing")]
    public AudioClip tiredBreathing;
    [Range(0f, 1f)]
    public float breathingVolume = 0.65f;
    [Range(0f, 1f)]
    public float tiredThreshold = 0.2f;
    public float breathingFadeSpeed = 2f;

    [Header("Detection")]
    public float minimumMovementSpeed = 0.15f;

    private CharacterController controller;
    private PlayerMovement playerMovement;

    private AudioSource footstepSource;
    private AudioSource movementSource;
    private AudioSource breathingSource;

    private float footstepTimer;
    private bool wasGrounded;
    private bool leftFootNext = true;

    private int lastWalkIndex = -1;
    private int lastRunIndex = -1;
    private int lastCrouchIndex = -1;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        playerMovement = GetComponent<PlayerMovement>();

        footstepSource = CreateAudioSource("Footstep Audio");
        movementSource = CreateAudioSource("Movement Audio");
        breathingSource = CreateAudioSource("Breathing Audio");

        breathingSource.loop = true;

        wasGrounded = controller.isGrounded;
    }

    private AudioSource CreateAudioSource(string sourceName)
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();

        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 1f;

        return source;
    }

    private void Update()
    {
        HandleFootsteps();
        HandleJumpAndLanding();
        HandleBreathing();
    }

    private void HandleFootsteps()
    {
        bool grounded = controller.isGrounded;

        Vector3 horizontalVelocity = controller.velocity;
        horizontalVelocity.y = 0f;

        float speed = horizontalVelocity.magnitude;

        if (!grounded || speed < minimumMovementSpeed)
        {
            footstepTimer = 0f;
            return;
        }

        bool crouching = playerMovement.IsCrouching;
        bool sprinting = playerMovement.IsSprinting;

        float currentInterval;

        AudioClip[] currentClips;
        int lastIndex;

        if (crouching)
        {
            currentInterval = crouchInterval;
            currentClips = crouchFootsteps;
            lastIndex = lastCrouchIndex;
        }
        else if (sprinting)
        {
            currentInterval = runInterval;
            currentClips = runFootsteps;
            lastIndex = lastRunIndex;
        }
        else
        {
            currentInterval = walkInterval;
            currentClips = walkFootsteps;
            lastIndex = lastWalkIndex;
        }

        if (currentClips == null || currentClips.Length == 0)
            return;

        footstepTimer += Time.deltaTime;

        if (footstepTimer >= currentInterval)
        {
            footstepTimer = 0f;

            int newIndex = GetRandomClipIndex(currentClips, lastIndex);

            AudioClip clip = currentClips[newIndex];

            if (clip == null)
                return;

            float volume = footstepVolume;

            if (sprinting)
                volume *= 1.1f;

            if (crouching)
                volume *= 0.45f;

            volume *= Random.Range(
                1f - volumeVariation,
                1f + volumeVariation
            );

            footstepSource.pitch = Random.Range(minPitch, maxPitch);
            footstepSource.panStereo = leftFootNext ? -0.25f : 0.25f;

            footstepSource.PlayOneShot(
                clip,
                Mathf.Clamp01(volume)
            );

            leftFootNext = !leftFootNext;

            if (crouching)
                lastCrouchIndex = newIndex;
            else if (sprinting)
                lastRunIndex = newIndex;
            else
                lastWalkIndex = newIndex;
        }
    }

    private int GetRandomClipIndex(AudioClip[] clips, int lastIndex)
    {
        if (clips.Length <= 1)
            return 0;

        int newIndex = Random.Range(0, clips.Length);

        int attempts = 0;

        while (newIndex == lastIndex && attempts < 10)
        {
            newIndex = Random.Range(0, clips.Length);
            attempts++;
        }

        return newIndex;
    }

    private void HandleJumpAndLanding()
    {
        bool grounded = controller.isGrounded;

        if (Input.GetKeyDown(KeyCode.Space) && grounded)
        {
            if (jumpSound != null)
            {
                movementSource.pitch = Random.Range(0.97f, 1.03f);
                movementSource.PlayOneShot(jumpSound);
            }
        }

        if (!wasGrounded && grounded)
        {
            if (landingSound != null)
            {
                movementSource.pitch = Random.Range(0.95f, 1.05f);
                movementSource.PlayOneShot(landingSound);
            }
        }

        wasGrounded = grounded;
    }

    private void HandleBreathing()
    {
        if (tiredBreathing == null)
            return;

        float targetVolume = 0f;

        if (playerMovement.Stamina01 <= tiredThreshold)
        {
            targetVolume = breathingVolume;
        }

        breathingSource.volume = Mathf.MoveTowards(
            breathingSource.volume,
            targetVolume,
            breathingFadeSpeed * Time.deltaTime
        );

        if (targetVolume > 0f && !breathingSource.isPlaying)
        {
            breathingSource.clip = tiredBreathing;
            breathingSource.Play();
        }

        if (targetVolume <= 0f &&
            breathingSource.volume <= 0.01f &&
            breathingSource.isPlaying)
        {
            breathingSource.Stop();
        }
    }
}

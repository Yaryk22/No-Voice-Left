using UnityEngine;

public class DoorController : MonoBehaviour, IInteractable
{
    [Header("Door Settings")]
    [SerializeField] private float openAngle = 100f;
    [SerializeField] private float openSpeed = 120f;

    [Header("References")]
    [SerializeField] private Transform player;

    [Header("Door Sounds")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip openSound;
    [SerializeField] private AudioClip closeSound;

    [Range(0f, 1f)]
    [SerializeField] private float soundVolume = 1f;

    private Quaternion closedRotation;
    private Quaternion targetRotation;
    private bool isOpen;

    public bool IsOpen => isOpen;

    // ---------- Взаємодія по E (клавішу читає тільки PlayerInteractor) ----------
    public string Prompt => isOpen ? "Зачинити двері" : "Відкрити двері";
    public bool CanInteract(PlayerInteractor who) => true;

    public void Interact(PlayerInteractor who)
    {
        player = who.transform;   // щоб двері відчинялися від гравця
        Interact();
    }

    private void Awake()
    {
        closedRotation = transform.rotation;
        targetRotation = closedRotation;

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

    public void Interact()
    {
        isOpen = !isOpen;

        if (isOpen)
        {
            float direction = 1f;

            if (player != null)
            {
                Vector3 toPlayer = player.position - transform.position;
                float side = Vector3.Dot(toPlayer, transform.forward);

                // Напрямок відкривання, який працював раніше
                direction = side >= 0f ? -1f : 1f;
            }

            targetRotation =
                Quaternion.AngleAxis(openAngle * direction, Vector3.up)
                * closedRotation;

            PlayDoorSound(openSound);
            Debug.Log("Двері відкриваються!");
        }
        else
        {
            targetRotation = closedRotation;

            PlayDoorSound(closeSound);
            Debug.Log("Двері зачиняються!");
        }
    }

    private void PlayDoorSound(AudioClip clip)
    {
        if (audioSource == null)
        {
            Debug.LogWarning("DoorController: AudioSource не знайдено!");
            return;
        }

        if (clip == null)
        {
            Debug.LogWarning("DoorController: аудіофайл не призначений!");
            return;
        }

        audioSource.PlayOneShot(clip, soundVolume);
    }

    private void Update()
    {
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRotation,
            openSpeed * Time.deltaTime
        );
    }
}
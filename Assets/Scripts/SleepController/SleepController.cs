using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public class SleepController : MonoBehaviour, IInteractable
{
    [Header("References")]
    public GameTimeManager gameTimeManager;
    public Image sleepFade;

    [Header("Sleep Position")]
    public Transform sleepPoint;

    [Header("Animation")]
    public float animationDuration = 2.5f;

    [Header("Fade")]
    public float fadeDuration = 2f;
    public float wakeUpDelay = 1f;

    private bool isSleeping;
    private Transform cameraTransform;
    private PlayerMovement playerMovement;
    private PlayerInteractor interactor;

    private Vector3 originalLocalPosition;
    private Quaternion originalLocalRotation;

    private void Start()
    {
        if (gameTimeManager == null)
            gameTimeManager = FindAnyObjectByType<GameTimeManager>();

        if (sleepFade != null)
        {
            Color color = sleepFade.color;
            color.a = 0f;
            sleepFade.color = color;
            sleepFade.raycastTarget = false;
        }
    }

    // ---------- Взаємодія по E (клавішу читає тільки PlayerInteractor) ----------
    // Спати дозволено тільки з 20:00 до 20:59.
    private bool IsBedtime =>
        gameTimeManager != null && gameTimeManager.CurrentHour == 20;

    public string Prompt =>
        IsBedtime ? "Лягти спати" : "Спати можна з 20:00 до 21:00";

    public bool CanInteract(PlayerInteractor who) => !isSleeping;

    public void Interact(PlayerInteractor who)
    {
        if (isSleeping)
            return;

        if (gameTimeManager != null && !IsBedtime)
        {
            Debug.Log("Зараз ще не час спати. Лягти можна з 20:00 до 21:00.");
            return;
        }

        // Камеру та рух беремо в гравця, який взаємодіє.
        interactor = who;
        cameraTransform = who.playerCamera.transform;
        playerMovement = who.GetComponentInParent<PlayerMovement>();

        StartCoroutine(SleepRoutine());
    }

    private IEnumerator SleepRoutine()
    {
        if (gameTimeManager == null ||
            sleepFade == null ||
            cameraTransform == null ||
            sleepPoint == null)
        {
            Debug.LogError(
                "SleepController: не всі посилання призначені в Inspector!"
            );
            yield break;
        }

        isSleeping = true;

        // Запам'ятовуємо початкове положення камери.
        originalLocalPosition = cameraTransform.localPosition;
        originalLocalRotation = cameraTransform.localRotation;

        // Зупиняємо рух, ефекти камери та взаємодію.
        if (playerMovement != null)
            playerMovement.enabled = false;
        interactor.enabled = false;

        // Плавно лягаємо на ліжко.
        yield return AnimateCamera(
            cameraTransform.position,
            sleepPoint.position,
            cameraTransform.rotation,
            sleepPoint.rotation,
            animationDuration
        );

        // Затемнюємо екран.
        yield return Fade(0f, 1f);

        yield return new WaitForSeconds(wakeUpDelay);

        // Наступний ранок.
        gameTimeManager.SleepUntilMorning();

        // Поки екран чорний, повертаємо камеру
        // у початкове положення.
        cameraTransform.localPosition = originalLocalPosition;
        cameraTransform.localRotation = originalLocalRotation;

        // Плавно відкриваємо екран.
        yield return Fade(1f, 0f);

        // Повертаємо керування.
        if (playerMovement != null)
            playerMovement.enabled = true;
        interactor.enabled = true;

        isSleeping = false;
    }

    private IEnumerator AnimateCamera(
        Vector3 fromPosition,
        Vector3 toPosition,
        Quaternion fromRotation,
        Quaternion toRotation,
        float duration)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.SmoothStep(
                0f,
                1f,
                Mathf.Clamp01(elapsed / duration)
            );

            cameraTransform.position = Vector3.Lerp(
                fromPosition,
                toPosition,
                t
            );

            cameraTransform.rotation = Quaternion.Slerp(
                fromRotation,
                toRotation,
                t
            );

            yield return null;
        }

        cameraTransform.position = toPosition;
        cameraTransform.rotation = toRotation;
    }

    private IEnumerator Fade(float from, float to)
    {
        float elapsed = 0f;
        Color color = sleepFade.color;

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;

            color.a = Mathf.Lerp(
                from,
                to,
                Mathf.Clamp01(elapsed / fadeDuration)
            );

            sleepFade.color = color;

            yield return null;
        }

        color.a = to;
        sleepFade.color = color;
    }
}
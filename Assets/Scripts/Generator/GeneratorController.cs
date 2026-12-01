using System.Collections;
using UnityEngine;

public class GeneratorController : MonoBehaviour, IInteractable
{
    [Header("Cabin Lights")]
    public Light[] cabinLights;

    [Header("Audio")]
    public AudioSource engineAudio;
    public AudioSource effectsAudio;

    public AudioClip startSound;
    public AudioClip failedStartSound;
    public AudioClip runningSound;
    public AudioClip stopSound;

    [Header("Starting")]
    [Range(0f, 1f)]
    public float firstStartChance = 0.35f;

    [Range(0f, 1f)]
    public float chanceIncreasePerFailure = 0.15f;

    [Range(0f, 1f)]
    public float maximumStartChance = 0.85f;

    public float startAttemptDuration = 1.5f;
    public float engineWarmupTime = 4f;

    [Header("Random Breakdowns")]
    public bool randomBreakdownsEnabled = true;

    public float breakdownCheckInterval = 300f;

    [Range(0f, 1f)]
    public float breakdownChance = 0.03f;

    [Header("State")]
    public bool isRunning;
    public bool isStarting;

    private int failedAttempts;
    private Coroutine startingCoroutine;
    private Coroutine breakdownCoroutine;

    private void Start()
    {
        SetLights(false);

        isRunning = false;
        isStarting = false;

        if (engineAudio != null)
            engineAudio.Stop();
    }

    // ---------- Взаємодія по E (клавішу читає тільки PlayerInteractor) ----------
    public string Prompt => isRunning ? "Вимкнути генератор" : "Завести генератор";
    public bool CanInteract(PlayerInteractor who) => !isStarting;

    public void Interact(PlayerInteractor who)
    {
        if (isStarting)
            return;

        if (isRunning)
            StopGenerator(false);
        else
            TryStartGenerator();
    }

    private void TryStartGenerator()
    {
        if (isRunning || isStarting)
            return;

        isStarting = true;

        if (effectsAudio != null && startSound != null)
            effectsAudio.PlayOneShot(startSound);

        startingCoroutine = StartCoroutine(StartAttempt());
    }

    private IEnumerator StartAttempt()
    {
        yield return new WaitForSeconds(startAttemptDuration);

        float chance = Mathf.Min(
            firstStartChance +
            failedAttempts * chanceIncreasePerFailure,
            maximumStartChance
        );

        bool success = Random.value <= chance;

        if (!success)
        {
            failedAttempts++;

            if (effectsAudio != null && failedStartSound != null)
                effectsAudio.PlayOneShot(failedStartSound);

            Debug.Log("Генератор не завівся. Спробуй ще раз.");

            isStarting = false;
            startingCoroutine = null;
            yield break;
        }

        isRunning = true;
        failedAttempts = 0;

        Debug.Log("Генератор завівся. Двигун прогрівається.");

        if (engineAudio != null && runningSound != null)
        {
            engineAudio.clip = runningSound;
            engineAudio.loop = true;
            engineAudio.Play();
        }

        yield return new WaitForSeconds(engineWarmupTime);

        if (!isRunning)
            yield break;

        SetLights(true);

        Debug.Log("Генератор стабілізувався. Електрика подана!");

        isStarting = false;
        startingCoroutine = null;

        if (randomBreakdownsEnabled)
        {
            if (breakdownCoroutine != null)
                StopCoroutine(breakdownCoroutine);

            breakdownCoroutine = StartCoroutine(RandomBreakdowns());
        }
    }

    private IEnumerator RandomBreakdowns()
    {
        while (isRunning)
        {
            yield return new WaitForSeconds(breakdownCheckInterval);

            if (!isRunning)
                yield break;

            if (Random.value < breakdownChance)
            {
                Debug.LogWarning("Генератор несподівано заглух!");

                StopGenerator(true);
                yield break;
            }
        }
    }

    private void StopGenerator(bool breakdown)
    {
        if (startingCoroutine != null)
        {
            StopCoroutine(startingCoroutine);
            startingCoroutine = null;
        }

        if (breakdownCoroutine != null)
        {
            StopCoroutine(breakdownCoroutine);
            breakdownCoroutine = null;
        }

        isRunning = false;
        isStarting = false;

        SetLights(false);

        if (engineAudio != null)
            engineAudio.Stop();

        if (effectsAudio != null && stopSound != null)
            effectsAudio.PlayOneShot(stopSound);

        if (breakdown)
            Debug.LogWarning("Генератор заглух! Потрібно запустити його знову.");
        else
            Debug.Log("Генератор вимкнено вручну.");
    }

    private void SetLights(bool state)
    {
        foreach (Light cabinLight in cabinLights)
        {
            if (cabinLight != null)
                cabinLight.enabled = state;
        }
    }
}
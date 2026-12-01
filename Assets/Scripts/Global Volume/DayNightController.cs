using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DefaultExecutionOrder(-100)]
public class DayNightController : MonoBehaviour
{
    public enum TimeOfDay
    {
        Day,
        Evening,
        Night
    }

    [Header("References")]
    public Light sun;
    public Volume globalVolume;

    [Header("Transition")]
    [Min(1f)] public float transitionDuration = 60f;

    [Header("Debug")]
    public KeyCode toggleKey = KeyCode.N;

    [Header("Day Settings")]
    [Range(0f, 3f)] public float daySunIntensity = 1.2f;
    public Color daySunColor = new Color(1f, 0.93f, 0.82f);
    public Vector3 daySunRotation = new Vector3(50f, -30f, 0f);

    [Range(-5f, 2f)] public float dayExposure = -0.2f;
    [Range(-100f, 100f)] public float dayContrast = 15f;
    [Range(-100f, 100f)] public float daySaturation = -25f;
    public Color dayColorFilter = Color.white;

    public Color dayFogColor = new Color(0.48f, 0.51f, 0.49f);
    [Range(0f, 0.1f)] public float dayFogDensity = 0.008f;

    [Header("Day Ambient Lighting")]
    public Color dayAmbientColor = new Color(0.48f, 0.50f, 0.52f);
    [Range(0f, 2f)] public float dayAmbientIntensity = 1f;
    [Range(0f, 1f)] public float dayReflectionIntensity = 1f;

    [Header("Evening Settings")]
    [Range(0f, 3f)] public float eveningSunIntensity = 0.05f;
    public Color eveningSunColor = new Color(0.35f, 0.43f, 0.65f);
    public Vector3 eveningSunRotation = new Vector3(5f, -30f, 0f);

    [Range(-5f, 2f)] public float eveningExposure = -1.5f;
    [Range(-100f, 100f)] public float eveningContrast = 25f;
    [Range(-100f, 100f)] public float eveningSaturation = -40f;
    public Color eveningColorFilter = new Color(0.72f, 0.78f, 1f);

    public Color eveningFogColor = new Color(0.055f, 0.075f, 0.11f);
    [Range(0f, 0.1f)] public float eveningFogDensity = 0.025f;

    [Header("Evening Ambient Lighting")]
    public Color eveningAmbientColor = new Color(0.12f, 0.14f, 0.20f);
    [Range(0f, 2f)] public float eveningAmbientIntensity = 0.35f;
    [Range(0f, 1f)] public float eveningReflectionIntensity = 0.35f;

    [Header("Real Night Settings")]
    [Range(0f, 0.2f)] public float nightSunIntensity = 0.005f;
    public Color nightSunColor = new Color(0.12f, 0.16f, 0.28f);
    public Vector3 nightSunRotation = new Vector3(-15f, -30f, 0f);

    [Range(-5f, 2f)] public float nightExposure = -2.5f;
    [Range(-100f, 100f)] public float nightContrast = 30f;
    [Range(-100f, 100f)] public float nightSaturation = -55f;
    public Color nightColorFilter = new Color(0.55f, 0.62f, 0.85f);

    public Color nightFogColor = new Color(0.018f, 0.025f, 0.045f);
    [Range(0f, 0.1f)] public float nightFogDensity = 0.035f;

    [Header("Night Ambient Lighting")]
    public Color nightAmbientColor = new Color(0.025f, 0.035f, 0.06f);
    [Range(0f, 2f)] public float nightAmbientIntensity = 0.12f;
    [Range(0f, 1f)] public float nightReflectionIntensity = 0.08f;

    private ColorAdjustments colorAdjustments;

    private TimeOfDay currentPeriod = TimeOfDay.Day;
    private Coroutine transitionCoroutine;
    private bool initialized;

    public TimeOfDay CurrentPeriod => currentPeriod;
    public bool IsNight => currentPeriod == TimeOfDay.Night;

    private void Start()
    {
        if (globalVolume == null || globalVolume.profile == null)
        {
            Debug.LogError(
                "DayNightController: признач Global Volume та Profile в Inspector."
            );

            enabled = false;
            return;
        }

        if (!globalVolume.profile.TryGet(out colorAdjustments))
        {
            Debug.LogError(
                "DayNightController: у Volume Profile немає Color Adjustments."
            );

            enabled = false;
            return;
        }

        // Вимикаємо Skybox і використовуємо власне розсіяне освітлення.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;

        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.contrast.overrideState = true;
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.colorFilter.overrideState = true;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        currentPeriod = TimeOfDay.Day;

        initialized = true;
        ApplyPeriod(currentPeriod);

        Debug.Log("DayNightController: система освітлення запущена без Skybox.");
    }

    private void Update()
    {
        if (Input.GetKeyDown(toggleKey))
        {
            TimeOfDay nextPeriod;

            switch (currentPeriod)
            {
                case TimeOfDay.Day:
                    nextPeriod = TimeOfDay.Evening;
                    break;

                case TimeOfDay.Evening:
                    nextPeriod = TimeOfDay.Night;
                    break;

                default:
                    nextPeriod = TimeOfDay.Day;
                    break;
            }

            SetPeriod(nextPeriod);
        }
    }

    // Викликається GameTimeManager відповідно до ігрової години.
    public void SetTimeOfDay(int hour, bool instant = false)
    {
        if (hour >= 7 && hour < 17)
        {
            SetPeriod(TimeOfDay.Day, instant);
        }
        else if (hour >= 17 && hour < 20)
        {
            SetPeriod(TimeOfDay.Evening, instant);
        }
        else
        {
            SetPeriod(TimeOfDay.Night, instant);
        }
    }

    // Залишено для сумісності зі старими скриптами.
    public void SetNight(bool night)
    {
        SetPeriod(night ? TimeOfDay.Night : TimeOfDay.Day);
    }

    public void SetDay()
    {
        SetPeriod(TimeOfDay.Day);
    }

    public void SetPeriod(TimeOfDay newPeriod, bool instant = false)
    {
        if (!initialized)
            return;

        // Якщо вже йде перехід до цього періоду,
        // не зупиняємо його повторним викликом.
        if (currentPeriod == newPeriod && !instant)
            return;

        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }

        currentPeriod = newPeriod;

        if (instant || transitionDuration <= 0f)
        {
            ApplyPeriod(newPeriod);
            Debug.Log("Освітлення: " + newPeriod);
            return;
        }

        transitionCoroutine = StartCoroutine(
            TransitionLighting(newPeriod)
        );

        Debug.Log("Починається перехід: " + newPeriod);
    }

    private void GetTargetSettings(
        TimeOfDay period,
        out float sunIntensity,
        out Color sunColor,
        out Vector3 sunRotation,
        out float exposure,
        out float contrast,
        out float saturation,
        out Color colorFilter,
        out Color fogColor,
        out float fogDensity,
        out Color ambientColor,
        out float ambientIntensity,
        out float reflectionIntensity)
    {
        switch (period)
        {
            case TimeOfDay.Day:

                sunIntensity = daySunIntensity;
                sunColor = daySunColor;
                sunRotation = daySunRotation;

                exposure = dayExposure;
                contrast = dayContrast;
                saturation = daySaturation;
                colorFilter = dayColorFilter;

                fogColor = dayFogColor;
                fogDensity = dayFogDensity;

                ambientColor = dayAmbientColor;
                ambientIntensity = dayAmbientIntensity;
                reflectionIntensity = dayReflectionIntensity;

                break;

            case TimeOfDay.Evening:

                sunIntensity = eveningSunIntensity;
                sunColor = eveningSunColor;
                sunRotation = eveningSunRotation;

                exposure = eveningExposure;
                contrast = eveningContrast;
                saturation = eveningSaturation;
                colorFilter = eveningColorFilter;

                fogColor = eveningFogColor;
                fogDensity = eveningFogDensity;

                ambientColor = eveningAmbientColor;
                ambientIntensity = eveningAmbientIntensity;
                reflectionIntensity = eveningReflectionIntensity;

                break;

            default:

                sunIntensity = nightSunIntensity;
                sunColor = nightSunColor;
                sunRotation = nightSunRotation;

                exposure = nightExposure;
                contrast = nightContrast;
                saturation = nightSaturation;
                colorFilter = nightColorFilter;

                fogColor = nightFogColor;
                fogDensity = nightFogDensity;

                ambientColor = nightAmbientColor;
                ambientIntensity = nightAmbientIntensity;
                reflectionIntensity = nightReflectionIntensity;

                break;
        }
    }

    private IEnumerator TransitionLighting(TimeOfDay targetPeriod)
    {
        GetTargetSettings(
            targetPeriod,
            out float targetSunIntensity,
            out Color targetSunColor,
            out Vector3 targetSunRotation,
            out float targetExposure,
            out float targetContrast,
            out float targetSaturation,
            out Color targetFilter,
            out Color targetFogColor,
            out float targetFogDensity,
            out Color targetAmbientColor,
            out float targetAmbientIntensity,
            out float targetReflectionIntensity
        );

        float startSunIntensity = sun != null ? sun.intensity : 0f;
        Color startSunColor = sun != null ? sun.color : Color.white;

        Quaternion startSunRotation = sun != null
            ? sun.transform.rotation
            : Quaternion.identity;

        Quaternion endSunRotation = Quaternion.Euler(targetSunRotation);

        float startExposure = colorAdjustments.postExposure.value;
        float startContrast = colorAdjustments.contrast.value;
        float startSaturation = colorAdjustments.saturation.value;
        Color startFilter = colorAdjustments.colorFilter.value;

        Color startFogColor = RenderSettings.fogColor;
        float startFogDensity = RenderSettings.fogDensity;

        Color startAmbientColor = RenderSettings.ambientLight;
        float startAmbientIntensity = RenderSettings.ambientIntensity;
        float startReflectionIntensity = RenderSettings.reflectionIntensity;

        float elapsed = 0f;

        while (elapsed < transitionDuration)
        {
            elapsed += Time.deltaTime;

            float t = Mathf.Clamp01(elapsed / transitionDuration);
            t = Mathf.SmoothStep(0f, 1f, t);

            if (sun != null)
            {
                sun.intensity = Mathf.Lerp(
                    startSunIntensity,
                    targetSunIntensity,
                    t
                );

                sun.color = Color.Lerp(
                    startSunColor,
                    targetSunColor,
                    t
                );

                sun.transform.rotation = Quaternion.Slerp(
                    startSunRotation,
                    endSunRotation,
                    t
                );
            }

            colorAdjustments.postExposure.value = Mathf.Lerp(
                startExposure,
                targetExposure,
                t
            );

            colorAdjustments.contrast.value = Mathf.Lerp(
                startContrast,
                targetContrast,
                t
            );

            colorAdjustments.saturation.value = Mathf.Lerp(
                startSaturation,
                targetSaturation,
                t
            );

            colorAdjustments.colorFilter.value = Color.Lerp(
                startFilter,
                targetFilter,
                t
            );

            RenderSettings.fogColor = Color.Lerp(
                startFogColor,
                targetFogColor,
                t
            );

            RenderSettings.fogDensity = Mathf.Lerp(
                startFogDensity,
                targetFogDensity,
                t
            );

            RenderSettings.ambientLight = Color.Lerp(
                startAmbientColor,
                targetAmbientColor,
                t
            );

            RenderSettings.ambientIntensity = Mathf.Lerp(
                startAmbientIntensity,
                targetAmbientIntensity,
                t
            );

            RenderSettings.reflectionIntensity = Mathf.Lerp(
                startReflectionIntensity,
                targetReflectionIntensity,
                t
            );

            yield return null;
        }

        ApplyPeriod(targetPeriod);
        transitionCoroutine = null;

        Debug.Log("Перехід завершено: " + targetPeriod);
    }

    private void ApplyPeriod(TimeOfDay period)
    {
        GetTargetSettings(
            period,
            out float sunIntensity,
            out Color sunColor,
            out Vector3 sunRotation,
            out float exposure,
            out float contrast,
            out float saturation,
            out Color colorFilter,
            out Color fogColor,
            out float fogDensity,
            out Color ambientColor,
            out float ambientIntensity,
            out float reflectionIntensity
        );

        if (sun != null)
        {
            sun.intensity = sunIntensity;
            sun.color = sunColor;
            sun.transform.rotation = Quaternion.Euler(sunRotation);
        }

        colorAdjustments.postExposure.value = exposure;
        colorAdjustments.contrast.value = contrast;
        colorAdjustments.saturation.value = saturation;
        colorAdjustments.colorFilter.value = colorFilter;

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;

        RenderSettings.ambientLight = ambientColor;
        RenderSettings.ambientIntensity = ambientIntensity;
        RenderSettings.reflectionIntensity = reflectionIntensity;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogDensity = fogDensity;
    }
}
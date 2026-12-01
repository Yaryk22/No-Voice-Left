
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

    [System.Serializable]
    private struct LightingSettings
    {
        public float sunIntensity;
        public Color sunColor;
        public float exposure;
        public float contrast;
        public float saturation;
        public Color colorFilter;
        public Color fogColor;
        public float fogDensity;
        public Color ambientColor;
        public float ambientIntensity;
        public float reflectionIntensity;
    }

    [Header("References")]
    public Light sun;
    public Volume globalVolume;

    [Header("Sun Movement")]
    [Range(0f, 12f)] public float sunriseHour = 6f;
    [Range(12f, 24f)] public float sunsetHour = 19f;
    public float sunAzimuth = -30f;

    [Header("Day Settings")]
    [Range(0f, 3f)] public float daySunIntensity = 1.2f;
    public Color daySunColor = new Color(1f, 0.93f, 0.82f);
    [Range(-5f, 2f)] public float dayExposure = -0.2f;
    [Range(-100f, 100f)] public float dayContrast = 15f;
    [Range(-100f, 100f)] public float daySaturation = -25f;
    public Color dayColorFilter = Color.white;
    public Color dayFogColor = new Color(0.48f, 0.51f, 0.49f);
    [Range(0f, 0.1f)] public float dayFogDensity = 0.008f;
    public Color dayAmbientColor = new Color(0.48f, 0.50f, 0.52f);
    [Range(0f, 2f)] public float dayAmbientIntensity = 1f;
    [Range(0f, 1f)] public float dayReflectionIntensity = 1f;

    [Header("Evening Settings")]
    [Range(0f, 3f)] public float eveningSunIntensity = 0.05f;
    public Color eveningSunColor = new Color(0.35f, 0.43f, 0.65f);
    [Range(-5f, 2f)] public float eveningExposure = -1.5f;
    [Range(-100f, 100f)] public float eveningContrast = 25f;
    [Range(-100f, 100f)] public float eveningSaturation = -40f;
    public Color eveningColorFilter = new Color(0.72f, 0.78f, 1f);
    public Color eveningFogColor = new Color(0.055f, 0.075f, 0.11f);
    [Range(0f, 0.1f)] public float eveningFogDensity = 0.025f;
    public Color eveningAmbientColor = new Color(0.12f, 0.14f, 0.20f);
    [Range(0f, 2f)] public float eveningAmbientIntensity = 0.35f;
    [Range(0f, 1f)] public float eveningReflectionIntensity = 0.35f;

    [Header("Night Settings")]
    [Range(0f, 0.2f)] public float nightSunIntensity = 0.005f;
    public Color nightSunColor = new Color(0.12f, 0.16f, 0.28f);
    [Range(-5f, 2f)] public float nightExposure = -2.5f;
    [Range(-100f, 100f)] public float nightContrast = 30f;
    [Range(-100f, 100f)] public float nightSaturation = -55f;
    public Color nightColorFilter = new Color(0.55f, 0.62f, 0.85f);
    public Color nightFogColor = new Color(0.018f, 0.025f, 0.045f);
    [Range(0f, 0.1f)] public float nightFogDensity = 0.035f;
    public Color nightAmbientColor = new Color(0.025f, 0.035f, 0.06f);
    [Range(0f, 2f)] public float nightAmbientIntensity = 0.12f;
    [Range(0f, 1f)] public float nightReflectionIntensity = 0.08f;

    [Header("Transition")]
    [Tooltip("Плавність зміни світла. Більше значення — швидше реагує на час.")]
    [Min(0.1f)]
    public float lightingSmoothness = 3f;

    private ColorAdjustments colorAdjustments;
    private bool initialized;
    private bool hasTime;
    private float currentHour;
    private TimeOfDay currentPeriod;

    private LightingSettings currentLighting;
    private LightingSettings targetLighting;

    public TimeOfDay CurrentPeriod => currentPeriod;
    public bool IsNight => currentPeriod == TimeOfDay.Night;

    private void Start()
    {
        if (globalVolume == null || globalVolume.profile == null)
        {
            Debug.LogError(
                "DayNightController: признач Global Volume та Profile."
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

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;

        colorAdjustments.postExposure.overrideState = true;
        colorAdjustments.contrast.overrideState = true;
        colorAdjustments.saturation.overrideState = true;
        colorAdjustments.colorFilter.overrideState = true;

        initialized = true;

        if (hasTime)
            UpdateTime(currentHour, true);
    }

    private void Update()
    {
        if (!initialized || !hasTime)
            return;

        float smooth = 1f - Mathf.Exp(
            -lightingSmoothness * Time.deltaTime
        );

        currentLighting = LerpLighting(
            currentLighting,
            targetLighting,
            smooth
        );

        ApplyLighting(currentLighting);
        UpdateSunPosition(currentHour);
    }

    public void UpdateTime(float hour, bool instant = false)
    {
        currentHour = Mathf.Repeat(hour, 24f);
        hasTime = true;

        currentPeriod = GetPeriod(currentHour);
        targetLighting = EvaluateLighting(currentHour);

        if (instant && initialized)
        {
            currentLighting = targetLighting;
            ApplyLighting(currentLighting);
            UpdateSunPosition(currentHour);
        }
    }

    // Сумісність зі старими викликами.
    public void SetTimeOfDay(int hour, bool instant = false)
    {
        UpdateTime(hour, instant);
    }

    public void SetNight(bool night)
    {
        UpdateTime(night ? 23f : 12f, true);
    }

    public void SetDay()
    {
        UpdateTime(12f, true);
    }

    public void SetPeriod(TimeOfDay period, bool instant = false)
    {
        switch (period)
        {
            case TimeOfDay.Day:
                UpdateTime(12f, instant);
                break;

            case TimeOfDay.Evening:
                UpdateTime(18f, instant);
                break;

            default:
                UpdateTime(23f, instant);
                break;
        }
    }

    private TimeOfDay GetPeriod(float hour)
    {
        if (hour >= 19f || hour < 7f)
            return TimeOfDay.Night;

        if (hour >= 17f)
            return TimeOfDay.Evening;

        return TimeOfDay.Day;
    }

    private LightingSettings EvaluateLighting(float hour)
    {
        LightingSettings night = MakeSettings(
            nightSunIntensity, nightSunColor,
            nightExposure, nightContrast, nightSaturation,
            nightColorFilter, nightFogColor, nightFogDensity,
            nightAmbientColor, nightAmbientIntensity,
            nightReflectionIntensity
        );

        LightingSettings day = MakeSettings(
            daySunIntensity, daySunColor,
            dayExposure, dayContrast, daySaturation,
            dayColorFilter, dayFogColor, dayFogDensity,
            dayAmbientColor, dayAmbientIntensity,
            dayReflectionIntensity
        );

        LightingSettings evening = MakeSettings(
            eveningSunIntensity, eveningSunColor,
            eveningExposure, eveningContrast, eveningSaturation,
            eveningColorFilter, eveningFogColor, eveningFogDensity,
            eveningAmbientColor, eveningAmbientIntensity,
            eveningReflectionIntensity
        );

        // Світанок: 05:00 — 07:00.
        if (hour >= 5f && hour < 7f)
        {
            return LerpLighting(
                night, day, SmoothRange(hour, 5f, 7f)
            );
        }

        // Денне світло: 07:00 — 16:00.
        if (hour >= 7f && hour < 16f)
            return day;

        // Західне світло: 16:00 — 18:00.
        if (hour >= 16f && hour < 18f)
        {
            return LerpLighting(
                day, evening, SmoothRange(hour, 16f, 18f)
            );
        }

        // Початок ночі: 18:00 — 21:00.
        if (hour >= 18f && hour < 21f)
        {
            return LerpLighting(
                evening, night, SmoothRange(hour, 18f, 21f)
            );
        }

        // Глибока ніч.
        return night;
    }

    private float SmoothRange(float value, float start, float end)
    {
        float t = Mathf.InverseLerp(start, end, value);
        return Mathf.SmoothStep(0f, 1f, t);
    }

    private LightingSettings MakeSettings(
        float sunIntensity,
        Color sunColor,
        float exposure,
        float contrast,
        float saturation,
        Color colorFilter,
        Color fogColor,
        float fogDensity,
        Color ambientColor,
        float ambientIntensity,
        float reflectionIntensity)
    {
        LightingSettings settings = new LightingSettings();

        settings.sunIntensity = sunIntensity;
        settings.sunColor = sunColor;
        settings.exposure = exposure;
        settings.contrast = contrast;
        settings.saturation = saturation;
        settings.colorFilter = colorFilter;
        settings.fogColor = fogColor;
        settings.fogDensity = fogDensity;
        settings.ambientColor = ambientColor;
        settings.ambientIntensity = ambientIntensity;
        settings.reflectionIntensity = reflectionIntensity;

        return settings;
    }

    private LightingSettings LerpLighting(
        LightingSettings a,
        LightingSettings b,
        float t)
    {
        LightingSettings result = new LightingSettings();

        result.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
        result.sunColor = Color.Lerp(a.sunColor, b.sunColor, t);

        result.exposure = Mathf.Lerp(a.exposure, b.exposure, t);
        result.contrast = Mathf.Lerp(a.contrast, b.contrast, t);
        result.saturation = Mathf.Lerp(a.saturation, b.saturation, t);
        result.colorFilter = Color.Lerp(a.colorFilter, b.colorFilter, t);

        result.fogColor = Color.Lerp(a.fogColor, b.fogColor, t);
        result.fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t);

        result.ambientColor = Color.Lerp(a.ambientColor, b.ambientColor, t);
        result.ambientIntensity = Mathf.Lerp(
            a.ambientIntensity, b.ambientIntensity, t
        );

        result.reflectionIntensity = Mathf.Lerp(
            a.reflectionIntensity, b.reflectionIntensity, t
        );

        return result;
    }

    private void ApplyLighting(LightingSettings settings)
    {
        if (sun != null)
        {
            sun.intensity = settings.sunIntensity;
            sun.color = settings.sunColor;
        }

        colorAdjustments.postExposure.value = settings.exposure;
        colorAdjustments.contrast.value = settings.contrast;
        colorAdjustments.saturation.value = settings.saturation;
        colorAdjustments.colorFilter.value = settings.colorFilter;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = settings.fogColor;
        RenderSettings.fogDensity = settings.fogDensity;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = settings.ambientColor;
        RenderSettings.ambientIntensity = settings.ambientIntensity;
        RenderSettings.reflectionIntensity = settings.reflectionIntensity;
    }

    private void UpdateSunPosition(float hour)
    {
        if (sun == null)
            return;

        float angle;

        if (hour >= sunriseHour && hour < sunsetHour)
        {
            float dayProgress = Mathf.InverseLerp(
                sunriseHour, sunsetHour, hour
            );

            angle = Mathf.Lerp(0f, 180f, dayProgress);
        }
        else
        {
            float nightDuration = 24f - sunsetHour + sunriseHour;
            float nightElapsed = hour >= sunsetHour
                ? hour - sunsetHour
                : 24f - sunsetHour + hour;

            float nightProgress = nightElapsed / nightDuration;
            angle = Mathf.Lerp(180f, 360f, nightProgress);
        }

        sun.transform.rotation = Quaternion.Euler(
            angle,
            sunAzimuth,
            0f
        );
    }
}

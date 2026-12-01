
using UnityEngine;

public class GameTimeManager : MonoBehaviour
{
    [Header("References")]
    public DayNightController dayNightController;

    [Header("Starting Time")]
    [Range(1, 7)] public int currentDay = 1;
    [Range(0, 23)] public int startHour = 7;
    [Range(0, 59)] public int startMinute = 0;

    [Header("Time Speed")]
    [Min(0.1f)]
    [Tooltip("Скільки реальних секунд триває одна ігрова хвилина.")]
    public float realSecondsPerGameMinute = 1.5f;

    [Header("Sleep")]
    [Range(0, 23)] public int morningHour = 7;

    [Header("Testing")]
    public KeyCode advanceHourKey = KeyCode.F6;
    public KeyCode sleepKey = KeyCode.F7;

    private int currentHour;
    private int currentMinute;
    private float minuteTimer;

    public int CurrentDay => currentDay;
    public int CurrentHour => currentHour;
    public int CurrentMinute => currentMinute;

    public float CurrentHourExact =>
        currentHour + currentMinute / 60f +
        minuteTimer / Mathf.Max(0.1f, realSecondsPerGameMinute) / 60f;

    public string CurrentTime =>
        $"{currentHour:00}:{currentMinute:00}";

    private void Start()
    {
        currentDay = Mathf.Max(1, currentDay);
        currentHour = startHour;
        currentMinute = startMinute;
        minuteTimer = 0f;

        UpdateDayNight(true);

        Debug.Log($"Ігровий час запущено: День {currentDay}, {CurrentTime}");
    }

    private void Update()
    {
        if (Input.GetKeyDown(advanceHourKey))
        {
            AddMinutes(60);
        }

        if (Input.GetKeyDown(sleepKey))
        {
            SleepUntilMorning();
        }

        if (realSecondsPerGameMinute <= 0f)
            return;

        minuteTimer += Time.deltaTime;

        while (minuteTimer >= realSecondsPerGameMinute)
        {
            minuteTimer -= realSecondsPerGameMinute;
            AdvanceOneMinute();
        }

        UpdateDayNight(false);
    }

    private void AdvanceOneMinute()
    {
        currentMinute++;

        if (currentMinute >= 60)
        {
            currentMinute = 0;
            currentHour++;
        }

        if (currentHour >= 24)
        {
            currentHour = 0;
            currentDay++;
            Debug.Log($"Настав новий день: {currentDay}");
        }
    }

    public void AddMinutes(int minutes)
    {
        if (minutes <= 0)
            return;

        int totalMinutes =
            currentHour * 60 + currentMinute + minutes;

        currentDay += totalMinutes / 1440;

        totalMinutes %= 1440;

        currentHour = totalMinutes / 60;
        currentMinute = totalMinutes % 60;
        minuteTimer = 0f;

        UpdateDayNight(true);

        Debug.Log($"День {currentDay}, час {CurrentTime}");
    }

    public void SleepUntilMorning()
    {
        currentDay++;

        currentHour = morningHour;
        currentMinute = 0;
        minuteTimer = 0f;

        UpdateDayNight(true);

        Debug.Log(
            $"Остап прокинувся. День {currentDay}, {CurrentTime}"
        );
    }

    private void UpdateDayNight(bool instant)
    {
        if (dayNightController == null)
            return;

        dayNightController.UpdateTime(CurrentHourExact, instant);
    }
}

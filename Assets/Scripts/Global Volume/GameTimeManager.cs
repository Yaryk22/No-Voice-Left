
using UnityEngine;

public class GameTimeManager : MonoBehaviour
{
    [Header("References")]
    public DayNightController dayNightController;

    [Header("Starting Time")]
    [Range(1, 7)]
    public int currentDay = 1;

    [Range(0, 23)]
    public int startHour = 7;

    [Range(0, 59)]
    public int startMinute = 0;

    [Header("Day / Evening / Night")]
    [Range(0, 23)]
    public int dayStartsAt = 7;

    [Range(0, 23)]
    public int eveningStartsAt = 17;

    [Range(0, 23)]
    public int nightStartsAt = 20;

    [Header("Testing")]
    public KeyCode advanceHourKey = KeyCode.F6;
    public KeyCode sleepKey = KeyCode.F7;

    private int currentHour;
    private int currentMinute;

    public int CurrentDay => currentDay;
    public int CurrentHour => currentHour;
    public int CurrentMinute => currentMinute;

    public string CurrentTime =>
        $"{currentHour:00}:{currentMinute:00}";

    private void Start()
    {
        currentHour = startHour;
        currentMinute = startMinute;

        UpdateDayNight(true);

        Debug.Log($"День {currentDay}, час {CurrentTime}");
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
    }

    public void AddMinutes(int minutes)
    {
        if (minutes <= 0)
            return;

        int totalMinutes =
            currentHour * 60 + currentMinute + minutes;

        int passedDays = totalMinutes / 1440;

        currentDay += passedDays;

        totalMinutes %= 1440;

        currentHour = totalMinutes / 60;
        currentMinute = totalMinutes % 60;

        UpdateDayNight();

        Debug.Log($"День {currentDay}, час {CurrentTime}");
    }

    public void SleepUntilMorning()
    {
        currentDay++;

        currentHour = dayStartsAt;
        currentMinute = 0;

        UpdateDayNight(true);

        Debug.Log(
            $"Остап прокинувся. День {currentDay}, {CurrentTime}"
        );
    }

    private void UpdateDayNight(bool forceUpdate = false)
    {
        if (dayNightController == null)
        {
            Debug.LogWarning(
                "GameTimeManager: не призначено DayNightController!"
            );
            return;
        }

        if (forceUpdate)
        {
            dayNightController.SetTimeOfDay(currentHour, true);
        }
        else
        {
            dayNightController.SetTimeOfDay(currentHour);
        }
    }
}

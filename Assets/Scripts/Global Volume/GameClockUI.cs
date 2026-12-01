
using TMPro;
using UnityEngine;

public class GameClockUI : MonoBehaviour
{
    [Header("References")]
    public GameTimeManager gameTimeManager;
    public TMP_Text clockText;

    private void Update()
    {
        if (gameTimeManager == null || clockText == null)
            return;

        int hour = gameTimeManager.CurrentHour;

        string period;

        if (hour >= 5 && hour < 12)
            period = "РАНОК";
        else if (hour >= 12 && hour < 17)
            period = "ДЕНЬ";
        else if (hour >= 17 && hour < 19)
            period = "ВЕЧІР";
        else
            period = "НІЧ";

        clockText.text =
            $"ДЕНЬ {gameTimeManager.CurrentDay:00} / 07\n" +
            $"{gameTimeManager.CurrentTime}\n" +
            $"{period}";
    }
}

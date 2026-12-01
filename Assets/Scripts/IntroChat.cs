using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class IntroChat : MonoBehaviour
{
    [System.Serializable]
    public class Message
    {
        public string sender;
        [TextArea] public string text;
        public bool fromPlayer;

        public Message(string sender, string text, bool fromPlayer)
        {
            this.sender = sender;
            this.text = text;
            this.fromPlayer = fromPlayer;
        }
    }

    [Header("UI")]
    public TMP_Text chatText;
    public TMP_Text hintText;

    [Header("Settings")]
    public string nextSceneName = "MainScene 1";
    public float typingDelay = 1.3f;
    public float charsPerSecond = 35f;
    public float pauseAfterMessage = 0.7f;
    public int maxVisibleMessages = 5;

    [Header("Choice")]
    [Tooltip("Number of the player's message that needs a Yes/No choice (starts from 1).")]
    public int choiceMessageNumber = 5;
    public string refuseText = "Ні, дякую. Щось мені це не подобається.";
    public string refuseAnswer = "Ну й сиди без грошей.";
    public float quitDelay = 2f;

    [Header("Sound (optional)")]
    public AudioSource audioSource;
    public AudioClip messageSound;

    public Message[] messages =
    {
        new Message("Лісгосп", "Остапе, робота ще актуальна. 7 днів.", false),
        new Message("Остап", "Скільки платите?", true),
        new Message("Лісгосп", "60 тисяч. Після зміни.", false),
        new Message("Лісгосп", "Напишеш, коли будеш готовий.", false),
        new Message("Остап", "Та добре, я згоден. Мені потрібні гроші.", true),
        new Message("Лісгосп", "Домовилися. Завтра о 7 ранку біля церкви. Ми тебе заберемо й відвеземо.", false),
        new Message("Лісгосп", "Назад заберемо на восьмий ранок. Інструкція буде на столі.", false),
        new Message("Остап", "Добре. До зв'язку.", true),
    };

    private const string IntroSeenKey = "IntroSeen";

    private readonly List<string> history = new List<string>();

    // Call this from the "New Game" button before loading the intro scene.
    public static void ResetIntro()
    {
        PlayerPrefs.DeleteKey(IntroSeenKey);
        PlayerPrefs.Save();
    }

    // For testing: component menu in the Inspector.
    [ContextMenu("Reset Intro")]
    private void ResetIntroFromInspector()
    {
        ResetIntro();
        Debug.Log("Intro reset. It will play on next start.");
    }

    private IEnumerator Start()
    {
        chatText.text = "";
        hintText.text = "";

        if (PlayerPrefs.GetInt(IntroSeenKey, 0) == 1)
        {
            LoadGame();
            yield break;
        }

        for (int i = 0; i < messages.Length; i++)
        {
            Message message = messages[i];

            if (message.fromPlayer && i == choiceMessageNumber - 1)
            {
                bool agreed = false;
                yield return WaitForChoice(result => agreed = result);

                if (!agreed)
                {
                    yield return Refuse(message.sender);
                    yield break;
                }
            }
            else if (message.fromPlayer)
            {
                hintText.text = "Пробіл / Enter: відповісти";
                yield return WaitForPress();
                hintText.text = "";
            }
            else
            {
                yield return ShowSenderTyping(message.sender);

                if (audioSource != null && messageSound != null)
                    audioSource.PlayOneShot(messageSound);
            }

            yield return TypeMessage(message);
            yield return Wait(pauseAfterMessage);
        }

        hintText.text = "Пробіл / Enter: почати";
        yield return WaitForPress();

        // Remember that the intro was watched to the end.
        PlayerPrefs.SetInt(IntroSeenKey, 1);
        PlayerPrefs.Save();

        LoadGame();
    }

    private void LoadGame()
    {
        hintText.text = "";
        SceneLoader.Load(nextSceneName);
    }

    // Yes: key "т" (or T). No: key "н" (or N). Or click with the mouse.
    private IEnumerator WaitForChoice(System.Action<bool> onChosen)
    {
        Canvas canvas = hintText.canvas;
        Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay
            ? null
            : canvas.worldCamera;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        string shownText = "";

        // Skip one frame so an old key press is not counted.
        yield return null;

        while (true)
        {
            int link = TMP_TextUtilities.FindIntersectingLink(
                hintText, Input.mousePosition, uiCamera
            );

            string hovered = link >= 0
                ? hintText.textInfo.linkInfo[link].GetLinkID()
                : "";

            string yesColor = hovered == "yes" ? "#7CFC8A" : "#FFFFFF";
            string noColor = hovered == "no" ? "#FF6B6B" : "#FFFFFF";

            string text =
                "<link=\"yes\"><color=" + yesColor + ">[Т] Погодитися</color></link>" +
                "        " +
                "<link=\"no\"><color=" + noColor + ">[Н] Відмовитися</color></link>";

            if (text != shownText)
            {
                hintText.text = text;
                shownText = text;
            }

            string typed = Input.inputString.ToLower();
            bool clicked = Input.GetMouseButtonDown(0);

            bool yes = typed.Contains("т") || typed.Contains("t") ||
                       (clicked && hovered == "yes");

            bool no = typed.Contains("н") || typed.Contains("n") ||
                      (clicked && hovered == "no");

            if (yes || no)
            {
                hintText.text = "";
                onChosen(yes);
                yield break;
            }

            yield return null;
        }
    }

    // The player says no, gets an answer and the game closes.
    private IEnumerator Refuse(string playerName)
    {
        yield return TypeMessage(new Message(playerName, refuseText, true));
        yield return Wait(pauseAfterMessage);
        yield return ShowSenderTyping("Лісгосп");
        yield return TypeMessage(new Message("Лісгосп", refuseAnswer, false));
        yield return new WaitForSeconds(quitDelay);

        QuitGame();
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        // In the editor Application.Quit does nothing, so stop Play mode.
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Animated dots while the other side is "typing".
    private IEnumerator ShowSenderTyping(string sender)
    {
        string previous = string.Join("\n\n", history);
        chatText.maxVisibleCharacters = int.MaxValue;

        yield return null;

        for (float t = 0f; t < typingDelay; t += Time.deltaTime)
        {
            string dots = new string('.', 1 + (int)(t * 3f) % 3);

            chatText.text = previous +
                "\n\n<i><color=#808890>" + sender + " друкує" + dots +
                "</color></i>";

            if (SkipPressed())
                break;

            yield return null;
        }
    }

    // Adds a message and reveals it letter by letter.
    private IEnumerator TypeMessage(Message message)
    {
        string side = message.fromPlayer ? "right" : "left";

        history.Add(
            "<align=" + side + "><b>" + message.sender + "</b>\n" +
            message.text + "</align>"
        );

        if (history.Count > maxVisibleMessages)
            history.RemoveAt(0);

        // Count the characters that are already on screen.
        chatText.text = string.Join("\n\n", history.GetRange(0, history.Count - 1));
        chatText.ForceMeshUpdate();
        int start = history.Count > 1 ? chatText.textInfo.characterCount : 0;

        chatText.maxVisibleCharacters = start;
        chatText.text = string.Join("\n\n", history);
        chatText.ForceMeshUpdate();
        int total = chatText.textInfo.characterCount;

        // Skip one frame so the previous key press is not reused.
        yield return null;

        for (float shown = start; shown < total; shown += charsPerSecond * Time.deltaTime)
        {
            if (SkipPressed())
                break;

            chatText.maxVisibleCharacters = (int)shown;
            yield return null;
        }

        chatText.maxVisibleCharacters = int.MaxValue;
    }

    // A pause that can be skipped.
    private IEnumerator Wait(float seconds)
    {
        yield return null;

        for (float t = 0f; t < seconds && !SkipPressed(); t += Time.deltaTime)
            yield return null;
    }

    private IEnumerator WaitForPress()
    {
        // Skip one frame so a single press is not counted twice.
        yield return null;

        while (!SkipPressed())
            yield return null;
    }

    // Only Space and Enter. Mouse clicks are ignored.
    private bool SkipPressed()
    {
        return Input.GetKeyDown(KeyCode.Space) ||
               Input.GetKeyDown(KeyCode.Return) ||
               Input.GetKeyDown(KeyCode.KeypadEnter);
    }
}
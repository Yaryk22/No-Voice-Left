using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

[RequireComponent(typeof(VideoPlayer))]
public class MainMenu : MonoBehaviour
{
    [Header("Intro Video")]
    public VideoClip introVideo;

    [Header("Menu Background Video")]
    public VideoClip menuVideo;

    [Header("Menu")]
    public GameObject menuPanel;
    public Button newGameButton;
    public Button continueButton;
    public Button quitButton;

    [Header("Scenes")]
    public string introSceneName = "Intro";
    public string gameSceneName = "MainScene";

    // Static: the video plays only once per game launch.
    private static bool videoShown;

    private VideoPlayer videoPlayer;
    private bool videoFinished;

    private void Awake()
    {
        videoPlayer = GetComponent<VideoPlayer>();
        videoPlayer.playOnAwake = false;

        newGameButton.onClick.AddListener(NewGame);
        continueButton.onClick.AddListener(ContinueGame);
        quitButton.onClick.AddListener(QuitGame);

        // Place and style the buttons, so nothing has to be set by hand.
        SetupButton(newGameButton, "Нова гра", -40f);
        SetupButton(continueButton, "Продовжити", -140f);
        SetupButton(quitButton, "Вийти", -240f);
    }

    private void SetupButton(Button button, string label, float y)
    {
        RectTransform rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(460f, 80f);
        rect.anchoredPosition = new Vector2(-610f, y);

        // Invisible background that can still be clicked.
        button.image.color = Color.clear;

        TMP_Text text = button.GetComponentInChildren<TMP_Text>(true);
        text.text = label;
        text.fontSize = 46f;
        text.alignment = TextAlignmentOptions.Left;
        text.color = Color.white;

        ColorBlock colors = button.colors;
        colors.normalColor = new Color32(200, 206, 203, 255);
        colors.highlightedColor = new Color32(255, 190, 92, 255);
        colors.pressedColor = new Color32(200, 140, 60, 255);
        colors.selectedColor = colors.normalColor;
        colors.disabledColor = new Color32(102, 102, 102, 255);

        button.targetGraphic = text;
        button.colors = colors;
    }

    private IEnumerator Start()
    {
        Time.timeScale = 1f;

        Camera cam = Camera.main;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;

        menuPanel.SetActive(false);

        if (!videoShown && introVideo != null)
        {
            Cursor.visible = false;

            yield return PlayVideo(cam);

            videoShown = true;
        }

        yield return PlayMenuVideo(cam);

        ShowMenu();
    }

    // Puts a video behind the UI, on the camera.
    private void SetupVideo(Camera cam, VideoClip clip, bool loop)
    {
        videoPlayer.source = VideoSource.VideoClip;
        videoPlayer.clip = clip;
        videoPlayer.isLooping = loop;
        videoPlayer.renderMode = VideoRenderMode.CameraNearPlane;
        videoPlayer.targetCamera = cam;
        videoPlayer.aspectRatio = VideoAspectRatio.FitOutside;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
    }

    private IEnumerator PlayMenuVideo(Camera cam)
    {
        if (menuVideo == null)
            yield break;

        SetupVideo(cam, menuVideo, true);
        videoPlayer.Prepare();

        // Do not wait forever if the video cannot be prepared.
        for (float t = 0f; !videoPlayer.isPrepared && t < 3f; t += Time.deltaTime)
            yield return null;

        videoPlayer.Play();
    }

    private IEnumerator PlayVideo(Camera cam)
    {
        SetupVideo(cam, introVideo, false);

        videoPlayer.loopPointReached += source => videoFinished = true;

        // If the video cannot be played, go straight to the menu.
        videoPlayer.errorReceived += (source, message) =>
        {
            Debug.LogWarning("Intro video error: " + message);
            videoFinished = true;
        };

        videoPlayer.Prepare();

        while (!videoPlayer.isPrepared && !videoFinished)
            yield return null;

        if (!videoFinished)
            videoPlayer.Play();

        // The intro cannot be skipped.
        while (!videoFinished)
            yield return null;

        videoPlayer.Stop();

        yield return null;
    }

    private void ShowMenu()
    {
        menuPanel.SetActive(true);

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        StartCoroutine(FadeInMenu());

        // "Continue" works only after the intro chat was finished.
        continueButton.interactable =
            PlayerPrefs.GetInt("IntroSeen", 0) == 1;
    }

    // The menu appears slowly.
    private IEnumerator FadeInMenu()
    {
        CanvasGroup group = menuPanel.GetComponent<CanvasGroup>();

        if (group == null)
            group = menuPanel.AddComponent<CanvasGroup>();

        const float duration = 1.5f;

        for (float t = 0f; t < duration; t += Mathf.Min(Time.unscaledDeltaTime, 0.05f))
        {
            group.alpha = t / duration;
            yield return null;
        }

        group.alpha = 1f;
    }

    private void NewGame()
    {
        ForestGenerator.NewMap();
        IntroChat.ResetIntro();
        SceneLoader.Load(introSceneName);
    }

    private void ContinueGame()
    {
        SceneLoader.Load(gameSceneName);
    }

    private void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
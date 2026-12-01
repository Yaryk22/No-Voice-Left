using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Smooth scene change with a loading screen.
// Nothing to set up in Unity. Just call: SceneLoader.Load("SceneName");
public class SceneLoader : MonoBehaviour
{
    private const float FadeInTime = 1f;
    private const float MinLoadingTime = 2.5f;
    private const float FadeOutTime = 1.5f;

    private static bool busy;

    private CanvasGroup group;
    private TMP_Text loadingText;

    public static void Load(string sceneName)
    {
        // Ignore a second click while a scene is already loading.
        if (busy)
            return;

        busy = true;

        GameObject root = new GameObject("SceneLoader");
        DontDestroyOnLoad(root);

        SceneLoader loader = root.AddComponent<SceneLoader>();
        loader.CreateScreen();
        loader.StartCoroutine(loader.LoadRoutine(sceneName));
    }

    private void CreateScreen()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        gameObject.AddComponent<GraphicRaycaster>();
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        // Black background on the whole screen.
        Image background = new GameObject("Background").AddComponent<Image>();
        background.transform.SetParent(transform, false);
        background.color = Color.black;

        RectTransform full = background.rectTransform;
        full.anchorMin = Vector2.zero;
        full.anchorMax = Vector2.one;
        full.offsetMin = Vector2.zero;
        full.offsetMax = Vector2.zero;

        // Text in the bottom right corner.
        loadingText = new GameObject("LoadingText").AddComponent<TextMeshProUGUI>();
        loadingText.transform.SetParent(transform, false);
        loadingText.fontSize = 40f;
        loadingText.color = new Color32(255, 190, 92, 255);
        loadingText.alignment = TextAlignmentOptions.Left;

        RectTransform corner = loadingText.rectTransform;
        corner.anchorMin = corner.anchorMax = corner.pivot = new Vector2(1f, 0f);
        corner.sizeDelta = new Vector2(360f, 60f);
        corner.anchoredPosition = new Vector2(-60f, 60f);
    }

    private IEnumerator LoadRoutine(string sceneName)
    {
        yield return Fade(0f, 1f, FadeInTime);

        AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);

        if (operation == null)
        {
            Debug.LogError("Scene '" + sceneName + "' is not in the Scene List.");
            Finish();
            yield break;
        }

        operation.allowSceneActivation = false;

        // Unity stops at 0.9 until the scene is allowed to open.
        for (float t = 0f; t < MinLoadingTime || operation.progress < 0.9f; t += Step())
        {
            loadingText.text = "Завантаження" + new string('.', 1 + (int)(t * 3f) % 3);
            yield return null;
        }

        operation.allowSceneActivation = true;

        while (!operation.isDone)
            yield return null;

        yield return null;
        yield return Fade(1f, 0f, FadeOutTime);

        Finish();
    }

    private IEnumerator Fade(float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Step())
        {
            group.alpha = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }

        group.alpha = to;
    }

    // Limited step, so one slow frame does not skip the whole fade.
    private static float Step()
    {
        return Mathf.Min(Time.unscaledDeltaTime, 0.05f);
    }

    private void Finish()
    {
        busy = false;
        Destroy(gameObject);
    }
}
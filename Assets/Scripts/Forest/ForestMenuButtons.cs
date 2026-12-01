using UnityEngine;
using UnityEngine.SceneManagement;

/// Повісь на будь-який об'єкт головного меню. У OnClick кнопок:
///   «Нова гра»   -> ForestMenuButtons.NewGame()   (скидає збережений seed: ліс буде новий)
///   «Продовжити» -> ForestMenuButtons.Continue()  (той самий seed, та сама карта)
public class ForestMenuButtons : MonoBehaviour
{
    public string gameScene = "ForestTest";     // назва сцени з лісом (має бути в Build Settings)
    public GameObject continueButton;           // необов'язково: ховається, якщо збереженої карти ще нема

    void OnEnable()
    {
        if (continueButton) continueButton.SetActive(ForestGenerator.HasSavedMap);
    }

    public void NewGame()
    {
        ForestGenerator.NewMap();
        SceneManager.LoadScene(gameScene);
    }

    public void Continue() => SceneManager.LoadScene(gameScene);
}
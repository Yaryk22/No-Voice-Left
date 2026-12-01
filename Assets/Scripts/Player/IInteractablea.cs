/// Усе, з чим гравець взаємодіє по E: ліхтарик, двері, ліжко, предмети.
public interface IInteractable
{
    string Prompt { get; }                          // текст підказки («Відкрити двері»)
    bool CanInteract(PlayerInteractor who);
    void Interact(PlayerInteractor who);
}
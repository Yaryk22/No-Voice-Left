using TMPro;
using UnityEngine;

/// Єдиний обробник взаємодії: тільки він читає клавішу E.
/// Замінює PlayerFlashlightInteraction. Також керує ліхтариком у руках (F — вмк/вимк, G — кинути).
public class PlayerInteractor : MonoBehaviour
{
    [Header("References")]
    public Camera playerCamera;

    [Header("Interaction")]
    public float distance = 3.5f;
    public float radius = 0.2f;              // допуск прицілу для дрібних предметів
    public LayerMask mask = ~0;

    [Header("Keys")]
    public KeyCode interactKey = KeyCode.E;
    public KeyCode flashlightKey = KeyCode.F;
    public KeyCode dropKey = KeyCode.G;

    [Header("Prompt")]
    public TMP_Text interactionText;         // якщо порожньо — шукається об'єкт InteractionText
    public bool showPrompt = true;
    public bool logMisses = true;            // писати в Console, у що вперся промінь, коли E нічого не зробила

    public IInteractable Current { get; private set; }
    public FlashlightPickup HeldFlashlight { get; private set; }

    readonly RaycastHit[] hits = new RaycastHit[32];
    readonly RaycastHit[] sight = new RaycastHit[32];
    static readonly ByDistance byDistance = new ByDistance();
    Transform self;
    Collider blocker;                        // перша перешкода під прицілом (для діагностики)
    GUIStyle style;

    sealed class ByDistance : System.Collections.Generic.IComparer<RaycastHit>
    {
        public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
    }

    void Start()
    {
        if (!playerCamera) playerCamera = GetComponentInChildren<Camera>();
        if (!playerCamera) playerCamera = Camera.main;
        if (!playerCamera)
        {
            Debug.LogError("PlayerInteractor: не знайдено камеру гравця.");
            enabled = false;
            return;
        }
        var cc = GetComponentInParent<CharacterController>();
        self = cc ? cc.transform : transform;

        if (!interactionText) interactionText = FindPromptText();
        RefreshPrompt();
    }

    TMP_Text FindPromptText()
    {
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (TMP_Text t in root.GetComponentsInChildren<TMP_Text>(true))
                if (t.gameObject.name == "InteractionText") return t;
        return null;
    }

    void OnDisable()
    {
        Current = null;
        RefreshPrompt();
    }

    void RefreshPrompt()
    {
        if (!interactionText) return;
        bool visible = showPrompt && Current != null;
        if (interactionText.gameObject.activeSelf != visible) interactionText.gameObject.SetActive(visible);
        if (visible) interactionText.text = $"{interactKey} - {Current.Prompt}";
    }

    void Update()
    {
        IInteractable found = Find();
        Current = found != null && found.CanInteract(this) ? found : null;

        if (Input.GetKeyDown(interactKey))
        {
            if (Current != null) Current.Interact(this);
            else if (logMisses && found == null)
                Debug.Log(blocker ? Diagnose(blocker)
                    : "E: перед прицілом немає колайдера в межах Distance.");

            if (!enabled) return;                // взаємодія вимкнула обробник (наприклад, сон)
            if (Current != null && !Current.CanInteract(this)) Current = null;
        }
        RefreshPrompt();

        if (!HeldFlashlight) return;
        if (Input.GetKeyDown(flashlightKey)) HeldFlashlight.ToggleLight();
        if (Input.GetKeyDown(dropKey)) DropFlashlight();
    }

    /// Пояснює, чому E нічого не зробила. Для дверей перевіряє, де насправді висить їхній скрипт.
    string Diagnose(Collider hit)
    {
        string path = PathOf(hit.transform), low = path.ToLowerInvariant();
        if (!low.Contains("door") && !low.Contains("двер"))
            return $"E: промінь уперся в '{hit.name}' — на ньому та його батьках немає взаємодії.";

        var details = new System.Text.StringBuilder("\nКолайдер і його батьки:");
        string missingOn = null;
        for (Transform t = hit.transform; t; t = t.parent)
        {
            details.Append($"\n  {t.name}:");
            foreach (Component c in t.GetComponents<Component>())
            {
                if (!c) { details.Append(" [MISSING SCRIPT]"); if (missingOn == null) missingOn = t.name; }
                else details.Append(" " + c.GetType().Name);
            }
        }

        details.Append("\nСкрипти дверей у сцені:");
        int total = 0;
        string readyOn = null;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (MonoBehaviour m in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (!m) continue;
                string type = m.GetType().Name;
                if (!type.Contains("Door") || type.StartsWith("Player")) continue;
                total++;
                bool ready = m is IInteractable;
                if (ready && readyOn == null) readyOn = PathOf(m.transform);
                details.Append($"\n  {PathOf(m.transform)} -> {type}, IInteractable: {(ready ? "так" : "НІ")}");
            }
        if (total == 0) details.Append(" жодного");

        string verdict =
            missingOn != null ? $"на '{missingOn}' є Missing Script: зніміть його та додайте Door Controller заново." :
            total == 0 ? $"скрипта дверей немає на жодному об'єкті. Виділіть '{hit.name}' -> Add Component -> Door Controller." :
            readyOn == null ? "скрипт дверей є, але без IInteractable: файл не оновлено або не збережено." :
            $"скрипт висить на '{readyOn}', а '{hit.name}' не є його дочірнім. Перетягніть '{hit.name}' на цей об'єкт.";
        return $"ДВЕРІ: {verdict}\nКолайдер: {path}{details}";
    }

    static string PathOf(Transform t)
    {
        string p = t.name;
        while (t.parent) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }

    IInteractable Find()
    {
        blocker = null;
        Transform eye = playerCamera.transform;
        var ray = new Ray(eye.position, eye.forward);

        // 1. Точно під прицілом: перший суцільний об'єкт або тригер із взаємодією.
        int n = Physics.RaycastNonAlloc(ray, hits, distance, mask, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, 0, n, byDistance);
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (c.transform.IsChildOf(self)) continue;
            IInteractable it = c.GetComponentInParent<IInteractable>();
            if (it != null) return it;
            if (!c.isTrigger) { blocker = c; break; }
        }

        // 2. Трохи повз (дрібний предмет на столі чи підлозі): ширший промінь, але не крізь стіни.
        n = Physics.SphereCastNonAlloc(ray, radius, hits, distance, mask, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, 0, n, byDistance);
        for (int i = 0; i < n; i++)
        {
            Collider c = hits[i].collider;
            if (c.transform.IsChildOf(self)) continue;
            IInteractable it = c.GetComponentInParent<IInteractable>();
            if (it != null && Visible(eye.position, c, it)) return it;
        }
        return null;
    }

    /// Чи немає між камерою та центром предмета чогось суцільного й стороннього.
    bool Visible(Vector3 eye, Collider target, IInteractable owner)
    {
        Vector3 to = target.bounds.center - eye;
        float length = to.magnitude;
        if (length < 0.01f) return true;
        int n = Physics.RaycastNonAlloc(new Ray(eye, to / length), sight, length, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider c = sight[i].collider;
            if (c == target || c.transform.IsChildOf(self)) continue;
            if (c.GetComponentInParent<IInteractable>() != owner) return false;
        }
        return true;
    }

    public void PickUpFlashlight(FlashlightPickup f)
    {
        if (HeldFlashlight || !f) return;
        HeldFlashlight = f;
        f.PickUp(playerCamera.transform);
    }

    void DropFlashlight()
    {
        Vector3 dir = playerCamera.transform.forward;
        HeldFlashlight.Drop(playerCamera.transform.position + dir * 0.8f, dir);
        HeldFlashlight = null;
    }

    void OnGUI()
    {
        if (interactionText || !showPrompt || Current == null) return;   // запасний напис без UI
        if (style == null)
            style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 22 };
        GUI.Label(new Rect(0f, Screen.height * 0.62f, Screen.width, 40f), $"[{interactKey}] {Current.Prompt}", style);
    }
}
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

internal static class ForkliftResultPanel
{
    public static void Show(Camera camera, Font font, string message, bool success)
    {
        int layer = LayerMask.NameToLayer("UI");
        var panel = Element("Результат манёвра", camera.transform, layer);
        panel.tag = "FireLever";
        panel.transform.SetLocalPositionAndRotation(new Vector3(0f, 0f, 1.25f), Quaternion.identity);
        panel.transform.localScale = Vector3.one * 0.0013f;
        panel.GetComponent<RectTransform>().sizeDelta = new Vector2(640f, 290f);
        var canvas = panel.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        panel.AddComponent<TrackedDeviceGraphicRaycaster>();
        panel.AddComponent<Image>().color = success
            ? new Color(0.025f, 0.20f, 0.10f, 0.92f)
            : new Color(0.26f, 0.037f, 0.045f, 0.92f);

        var title = Label("Сообщение", panel.transform, layer, new Vector2(570f, 132f),
            new Vector2(0f, 48f), message, 38, font);
        title.fontStyle = FontStyle.Bold;

        var restart = Element("Начать сначала", panel.transform, layer);
        restart.tag = panel.tag;
        var rect = restart.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(400f, 70f);
        rect.anchoredPosition = new Vector2(0f, -83f);
        var image = restart.AddComponent<Image>();
        image.color = new Color(0.88f, 0.91f, 0.90f, 1f);
        var button = restart.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(() => SceneManager.LoadScene(SceneManager.GetActiveScene().name));
        Label("Текст кнопки", restart.transform, layer, rect.sizeDelta, Vector2.zero,
            restart.name, 31, font).color = new Color(0.07f, 0.12f, 0.11f);

        var system = EventSystem.current;
        if (system == null)
            system = new GameObject("XR Event System", typeof(EventSystem)).GetComponent<EventSystem>();

        if (!system.TryGetComponent<XRUIInputModule>(out _))
        {
            foreach (var module in system.GetComponents<BaseInputModule>())
                module.enabled = false;

            system.gameObject.AddComponent<XRUIInputModule>();
        }
    }

    private static GameObject Element(string name, Transform parent, int layer)
    {
        var element = new GameObject(name, typeof(RectTransform)) { layer = layer };
        element.transform.SetParent(parent, false);
        return element;
    }

    private static Text Label(string name, Transform parent, int layer, Vector2 size,
        Vector2 position, string text, int fontSize, Font font)
    {
        var label = Element(name, parent, layer).AddComponent<Text>();
        label.rectTransform.sizeDelta = size;
        label.rectTransform.anchoredPosition = position;
        label.text = text;
        label.font = font;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        return label;
    }
}


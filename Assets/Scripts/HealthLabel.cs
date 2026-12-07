using UnityEngine;
using UnityEngine.UI;

/// <summary>기물 머리 위에 항상 떠 있는 체력 표시.</summary>
public class HealthLabel : MonoBehaviour
{
    public ChessPiece target;
    public Camera cam;
    public Text text;
    public RectTransform fill;
    public Image fillImage;

    RectTransform rect;
    CanvasGroup group;

    void Awake()
    {
        rect = (RectTransform)transform;
        group = gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;
    }

    void LateUpdate()
    {
        if (target == null) { Destroy(gameObject); return; }
        if (cam == null) cam = Camera.main;

        group.alpha = target.isDead ? 0f : 1f;
        rect.position = cam.WorldToScreenPoint(target.transform.position + Vector3.up * target.labelHeight);

        float ratio = target.maxHealth > 0 ? Mathf.Clamp01(target.health / (float)target.maxHealth) : 0f;
        text.text = $"{target.health}/{target.maxHealth}";
        fill.anchorMax = new Vector2(ratio, 1f);
        fillImage.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.85f, 0.35f), ratio);
    }
}

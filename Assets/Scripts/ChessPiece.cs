using System.Collections;
using UnityEngine;

/// <summary>
/// 기물 하나. 기물별 프리팹(Assets/Prefabs)의 루트에 붙어 있다.
/// 체력·공격력은 public이라 인스펙터와 코드 양쪽에서 바꿀 수 있다.
/// </summary>
public class ChessPiece : MonoBehaviour
{
    [Header("기물 정보")]
    public PieceType type = PieceType.Pawn;
    public bool isWhite = true;

    [Header("능력치 (인스펙터에서 조정 가능)")]
    [Tooltip("최대 체력. 생성·프로모션 시 이 값으로 가득 찬다.")]
    public int maxHealth = 2;
    [Tooltip("현재 체력.")]
    public int health = 2;
    [Tooltip("공격력. 상대 체력 이상이면 처치 후 이동, 미만이면 원거리 공격.")]
    public int attack = 1;

    [Header("표시")]
    [Tooltip("체력 표시가 뜨는 높이 (기물 머리 위).")]
    public float labelHeight = 1f;

    [HideInInspector] public Vector2Int square;
    [HideInInspector] public bool isDead;

    Renderer[] renderers;
    MaterialPropertyBlock block;

    /// <summary>보드에 놓을 때 호출. 체력을 가득 채운다.</summary>
    public void Init(bool white, Material sideMaterial, Vector2Int sq, Vector3 worldPos)
    {
        isWhite = white;
        health = maxHealth;
        isDead = false;
        square = sq;
        transform.position = worldPos;
        transform.rotation = Quaternion.Euler(0f, white ? 0f : 180f, 0f);
        name = $"{PieceInfo.Side(white)} {PieceInfo.Name(type)}";

        renderers = GetComponentsInChildren<Renderer>();
        foreach (var r in renderers) r.sharedMaterial = sideMaterial;
    }

    /// <summary>데미지를 받는다. 체력이 0이 되면 true.</summary>
    public bool TakeDamage(int amount)
    {
        health = Mathf.Max(0, health - amount);
        return health <= 0;
    }

    // ---------- 연출 ----------

    public IEnumerator MoveTo(Vector3 target, float duration)
    {
        Vector3 start = transform.position;
        float hop = Mathf.Clamp(Vector3.Distance(start, target) * 0.15f, 0.2f, 0.8f);
        for (float t = 0; t < 1f; t += Time.deltaTime / duration)
        {
            float e = Mathf.SmoothStep(0f, 1f, t);
            transform.position = Vector3.Lerp(start, target, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * hop;
            yield return null;
        }
        transform.position = target;
    }

    /// <summary>원거리 공격: 제자리에서 상대 쪽으로 살짝 튀었다가 돌아온다.</summary>
    public IEnumerator Lunge(Vector3 toward, float duration)
    {
        Vector3 start = transform.position;
        Vector3 dir = toward - start; dir.y = 0f;
        Vector3 peak = start + dir.normalized * 0.35f + Vector3.up * 0.15f;
        for (float t = 0; t < 1f; t += Time.deltaTime / duration)
        {
            transform.position = Vector3.Lerp(start, peak, Mathf.Sin(t * Mathf.PI));
            yield return null;
        }
        transform.position = start;
    }

    /// <summary>피격: 붉게 번쩍이며 흔들린다.</summary>
    public IEnumerator HitFlash(float duration)
    {
        Vector3 start = transform.position;
        SetTint(new Color(1f, 0.25f, 0.2f));
        for (float t = 0; t < 1f; t += Time.deltaTime / duration)
        {
            float shake = Mathf.Sin(t * 50f) * 0.06f * (1f - t);
            transform.position = start + new Vector3(shake, 0f, 0f);
            yield return null;
        }
        transform.position = start;
        ClearTint();
    }

    /// <summary>처치당함: 붉게 변하며 작아진 뒤 사라진다.</summary>
    public IEnumerator Die(float duration)
    {
        isDead = true;
        SetTint(new Color(1f, 0.2f, 0.15f));
        Vector3 s = transform.localScale;
        for (float t = 0; t < 1f; t += Time.deltaTime / duration)
        {
            transform.localScale = s * (1f - t);
            yield return null;
        }
        Destroy(gameObject);
    }

    void SetTint(Color c)
    {
        if (renderers == null) renderers = GetComponentsInChildren<Renderer>();
        if (block == null) block = new MaterialPropertyBlock();
        block.SetColor("_Color", c);
        block.SetColor("_BaseColor", c);
        foreach (var r in renderers) if (r) r.SetPropertyBlock(block);
    }

    void ClearTint()
    {
        if (renderers == null) return;
        foreach (var r in renderers) if (r) r.SetPropertyBlock(null);
    }
}

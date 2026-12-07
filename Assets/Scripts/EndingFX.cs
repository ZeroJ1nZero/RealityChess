using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 승부가 갈릴 때의 연출.
/// - 킹 처치: 공격 기물 클로즈업 → 눈빛 번쩍 → 킹을 반으로 가름
/// - 공통: 진 쪽 기물이 파티클과 함께 사라짐
/// 그림 파일 없이 코드와 Resources/RealityChess의 셰이더 두 개로 만든다.
/// 코루틴은 GameManager가 돌린다 (메뉴로 나가면 함께 멈추도록).
/// </summary>
public class EndingFX : MonoBehaviour
{
    [Header("킹 처치 연출 시간(초)")]
    public float closeupDuration = 0.8f;
    public float glintDuration = 0.7f;
    public float sliceViewDuration = 0.45f;
    public float splitDuration = 1.1f;
    public float cameraReturnDuration = 0.9f;

    [Header("기물 사라짐")]
    public float vanishStagger = 0.07f;
    public float vanishDuration = 0.45f;
    public Color whiteParticleColor = new Color(1f, 0.85f, 0.45f);
    public Color blackParticleColor = new Color(0.72f, 0.45f, 1f);

    [Header("색")]
    public Color glintColor = new Color(1f, 0.97f, 0.8f);
    public Color slashColor = new Color(1f, 0.92f, 0.7f);
    public Color cutEdgeColor = new Color(1f, 0.45f, 0.1f);

    Camera cam;
    Vector3 homePos;
    Quaternion homeRot;
    float homeFov;
    Vector3 homeLook;

    Shader glowShader, sliceShader;
    readonly List<GameObject> temp = new List<GameObject>();

    public void Init(Camera camera)
    {
        cam = camera;
        homePos = cam.transform.position;
        homeRot = cam.transform.rotation;
        homeFov = cam.fieldOfView;
        homeLook = LookPoint();
        glowShader = Resources.Load<Shader>("RealityChess/FXGlow");
        sliceShader = Resources.Load<Shader>("RealityChess/SliceClip");
        if (glowShader == null || sliceShader == null)
            Debug.LogWarning("[RealityChess] 연출용 셰이더를 찾지 못했습니다 (Assets/Resources/RealityChess).");
    }

    /// <summary>카메라 기본 자리를 바꾼다 (온라인에서 흑은 자기 쪽에서 보도록).</summary>
    public void SetHome(Vector3 pos, Quaternion rot)
    {
        homePos = pos;
        homeRot = rot;
        if (cam == null) return;
        cam.transform.SetPositionAndRotation(pos, rot);
        homeLook = LookPoint();
    }

    /// <summary>연출 도중 메뉴로 나가거나 새 게임을 시작할 때 원래대로 되돌린다.</summary>
    public void ResetAll()
    {
        foreach (var g in temp) if (g) Destroy(g);
        temp.Clear();
        if (cam == null) return;
        cam.transform.SetPositionAndRotation(homePos, homeRot);
        cam.fieldOfView = homeFov;
    }

    // ================= 킹 처치 =================

    /// <summary>클로즈업 → 눈빛 → 킹 반갈. 끝나면 킹은 파괴되어 있다.</summary>
    public IEnumerator KingSlice(ChessPiece attacker, ChessPiece king, SoundManager sound)
    {
        king.isDead = true; // 체력 표시 숨김

        // 1) 공격 기물이 킹 쪽을 보게 하고 카메라를 앞쪽 위에서 클로즈업
        Vector3 toKing = king.transform.position - attacker.transform.position; toKing.y = 0f;
        Vector3 fwd = toKing.sqrMagnitude > 0.001f ? toKing.normalized : attacker.transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float eyeH = (attacker.labelHeight - 0.12f) * 0.8f;
        Vector3 eye = attacker.transform.position + Vector3.up * eyeH + fwd * 0.24f;
        Vector3 camPos = BestView(eye, (fwd + right * 0.35f).normalized, 1.6f, 1.2f,
            new[] { 0f, 30f, -30f, 55f, -55f }, attacker.transform, null);

        StartCoroutineSafe(TurnTo(attacker.transform, Quaternion.LookRotation(fwd), 0.3f));
        yield return CamTo(camPos, eye, 32f, closeupDuration, 1.5f);

        // 2) 눈 쪽에서 빛이 "핑" 하고 번쩍
        sound.PlaySelect();
        yield return Glint(eye);

        // 3) 킹 옆에서 보는 시점으로 이동
        Vector3 kingH = Vector3.up * (king.labelHeight - 0.12f);
        Vector3 center = king.transform.position + kingH * 0.5f;
        Vector3 side = Vector3.Cross(Vector3.up, fwd);
        Vector3 slicePos = BestView(center, (side - fwd * 0.4f).normalized, 2.2f, 2.0f,
            new[] { 0f, 180f, 45f, -45f, 135f, -135f, 90f, -90f }, king.transform, null);
        yield return CamTo(slicePos, center, 40f, sliceViewDuration);

        // 4) 베기: 화면 기준 대각선으로 빛줄기가 지나가고 킹이 반으로 갈라짐
        Vector3 viewDir = (center - cam.transform.position).normalized;
        Vector3 lineDir = (cam.transform.up + cam.transform.right * 0.75f).normalized;
        Vector3 normal = Vector3.Cross(lineDir, viewDir).normalized;

        sound.PlayKill();
        yield return Slash(center, lineDir, viewDir, kingH.magnitude * 1.9f);
        yield return Split(king, center, normal, lineDir);
    }

    /// <summary>카메라를 원래 자리로 되돌린다.</summary>
    public IEnumerator ReturnCamera()
    {
        yield return CamTo(homePos, homeLook, homeFov, cameraReturnDuration, 0.8f);
        cam.transform.SetPositionAndRotation(homePos, homeRot);
    }

    public IEnumerator TurnTo(Transform t, Quaternion target, float duration)
    {
        Quaternion start = t.rotation;
        for (float k = 0; k < 1f; k += Time.deltaTime / duration)
        {
            if (t == null) yield break;
            t.rotation = Quaternion.Slerp(start, target, Mathf.SmoothStep(0f, 1f, k));
            yield return null;
        }
        if (t != null) t.rotation = target;
    }

    IEnumerator Glint(Vector3 eye)
    {
        var star = Quad("Glint", Mat(glintColor, 2f));
        var lightGo = Track(new GameObject("GlintLight"));
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = glintColor;
        light.range = 2.5f;
        lightGo.transform.position = eye;

        Vector3 towardCam = (cam.transform.position - eye).normalized;
        star.transform.position = eye + towardCam * 0.08f;

        for (float t = 0; t < 1f; t += Time.deltaTime / glintDuration)
        {
            // 0~0.15 빠르게 커짐, 0.15~0.6 반짝이며 유지, 이후 줄어듦
            float s = t < 0.15f ? Mathf.SmoothStep(0f, 1f, t / 0.15f)
                    : t < 0.6f ? 1f + Mathf.Sin((t - 0.15f) * 40f) * 0.08f
                    : Mathf.SmoothStep(1f, 0f, (t - 0.6f) / 0.4f);
            star.transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, t * 90f);
            star.transform.localScale = Vector3.one * 1.4f * s;
            light.intensity = 6f * s;
            yield return null;
        }
        Destroy(star);
        Destroy(lightGo);
    }

    IEnumerator Slash(Vector3 center, Vector3 lineDir, Vector3 viewDir, float length)
    {
        var streak = Quad("Slash", Mat(slashColor, 1f));
        Vector3 across = Vector3.Cross(viewDir, lineDir).normalized;
        streak.transform.rotation = Quaternion.LookRotation(viewDir, across);
        Vector3 start = center - lineDir * length * 0.5f;

        const float grow = 0.12f, fade = 0.3f;
        for (float t = 0; t < 1f; t += Time.deltaTime / grow)
        {
            float len = length * Mathf.SmoothStep(0f, 1f, t);
            streak.transform.position = start + lineDir * len * 0.5f;
            streak.transform.localScale = new Vector3(Mathf.Max(0.01f, len), 0.14f, 1f);
            yield return null;
        }
        streak.transform.position = center;
        var mat = streak.GetComponent<Renderer>().material;
        Burst(center, slashColor, 40, 0.5f, 3f);
        for (float t = 0; t < 1f; t += Time.deltaTime / fade)
        {
            mat.SetColor("_Color", new Color(slashColor.r, slashColor.g, slashColor.b, 1f - t));
            streak.transform.localScale = new Vector3(length * (1f + t * 0.2f), 0.14f * (1f - t), 1f);
            yield return null;
        }
        Destroy(streak);
    }

    IEnumerator Split(ChessPiece king, Vector3 center, Vector3 normal, Vector3 lineDir)
    {
        Color body = Color.gray;
        float gloss = 0.5f;
        var srcRenderer = king.GetComponentInChildren<Renderer>();
        if (srcRenderer && srcRenderer.sharedMaterial)
        {
            var m = srcRenderer.sharedMaterial;
            if (m.HasProperty("_Color")) body = m.color;
            if (m.HasProperty("_Glossiness")) gloss = m.GetFloat("_Glossiness");
        }

        var halves = new[] { MakeHalf(king, body, gloss), MakeHalf(king, body, gloss) };
        Vector3[] normals = { normal, -normal };
        Vector3 pivotLocal = halves[0].transform.InverseTransformPoint(center);
        Vector3[] normalLocal =
        {
            halves[0].transform.InverseTransformDirection(normal),
            halves[1].transform.InverseTransformDirection(-normal)
        };
        Vector3[] startPos = { halves[0].transform.position, halves[1].transform.position };
        Quaternion[] startRot = { halves[0].transform.rotation, halves[1].transform.rotation };
        Vector3 startScale = halves[0].transform.localScale;
        king.gameObject.SetActive(false);

        for (float t = 0; t < 1f; t += Time.deltaTime / splitDuration)
        {
            float sep = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.45f));
            float fall = Mathf.Clamp01((t - 0.2f) / 0.6f);
            float shrink = Mathf.Clamp01((t - 0.7f) / 0.3f);
            for (int i = 0; i < 2; i++)
            {
                var h = halves[i].transform;
                float dir = i == 0 ? 1f : -1f;
                // 위쪽 반은 베인 선을 따라 미끄러지고, 둘 다 바깥으로 벌어지며 기운다
                h.position = startPos[i] + normals[i] * 0.35f * sep
                           + lineDir * (i == 0 ? 0.3f : -0.05f) * sep
                           - Vector3.up * 0.25f * fall * fall;
                h.rotation = Quaternion.AngleAxis(dir * 35f * fall, lineDir) * startRot[i];
                h.localScale = startScale * (1f - shrink);

                Vector3 planePoint = h.TransformPoint(pivotLocal);
                Vector3 planeNormal = h.TransformDirection(normalLocal[i]);
                foreach (var r in halves[i].GetComponentsInChildren<Renderer>())
                {
                    r.material.SetVector("_PlanePoint", planePoint);
                    r.material.SetVector("_PlaneNormal", planeNormal);
                }
            }
            yield return null;
        }

        Burst(center, cutEdgeColor, 50, 0.6f, 2.2f);
        foreach (var h in halves) Destroy(h);
        Destroy(king.gameObject);
    }

    GameObject MakeHalf(ChessPiece king, Color body, float gloss)
    {
        var go = Track(Instantiate(king.gameObject, king.transform.parent));
        go.name = "King Half";
        Destroy(go.GetComponent<ChessPiece>());
        foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
        if (sliceShader == null) return go;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var m = new Material(sliceShader);
            m.SetColor("_Color", body);
            m.SetFloat("_Glossiness", gloss);
            m.SetColor("_EdgeColor", cutEdgeColor);
            r.sharedMaterial = m;
            r.SetPropertyBlock(null);
        }
        return go;
    }

    // ================= 기물 사라짐 =================

    /// <summary>한 기물을 파티클과 함께 사라지게 한다. 호출 전에 보드에서 빼 둘 것.</summary>
    public IEnumerator Vanish(ChessPiece p)
    {
        if (p == null) yield break;
        p.isDead = true;
        Color c = p.isWhite ? whiteParticleColor : blackParticleColor;
        float h = p.labelHeight - 0.12f;
        Burst(p.transform.position + Vector3.up * h * 0.5f, c, 28, h * 0.35f, 1.6f);

        Transform t = p.transform;
        Vector3 s = t.localScale;
        Vector3 start = t.position;
        for (float k = 0; k < 1f; k += Time.deltaTime / vanishDuration)
        {
            if (t == null) yield break;
            float e = k * k;
            t.localScale = new Vector3(s.x * (1f - e), s.y * (1f + e * 0.6f), s.z * (1f - e));
            t.position = start + Vector3.up * 0.4f * e;
            yield return null;
        }
        if (p != null) Destroy(p.gameObject);
    }

    // ================= 공용 =================

    /// <summary>
    /// 카메라 이동. 보는 지점도 함께 옮겨 가며 항상 보드 쪽을 바라보게 하고,
    /// arc만큼 위로 둥글게 넘어가서 중간에 엉뚱한 곳(하늘·보드 밑)을 비추지 않는다.
    /// </summary>
    IEnumerator CamTo(Vector3 pos, Vector3 lookAt, float fov, float duration, float arc = 0f)
    {
        Vector3 p0 = cam.transform.position;
        Vector3 l0 = LookPoint();
        float f0 = cam.fieldOfView;
        for (float t = 0; t < 1f; t += Time.deltaTime / duration)
        {
            float e = Mathf.SmoothStep(0f, 1f, t);
            Vector3 p = Vector3.Lerp(p0, pos, e) + Vector3.up * Mathf.Sin(e * Mathf.PI) * arc;
            Vector3 l = Vector3.Lerp(l0, lookAt, e);
            cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(l - p));
            cam.fieldOfView = Mathf.Lerp(f0, fov, e);
            yield return null;
        }
        cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
        cam.fieldOfView = fov;
    }

    /// <summary>
    /// target을 비출 카메라 자리를 고른다. preferred 방향을 angles만큼 돌려 가며 시험해서
    /// 다른 기물에 가장 덜 가리는 자리를 쓴다 (앞쪽 후보일수록 조금 유리).
    /// </summary>
    Vector3 BestView(Vector3 target, Vector3 preferred, float dist, float height, float[] angles, Transform ignoreA, Transform ignoreB)
    {
        Vector3 best = target + preferred * dist + Vector3.up * height;
        float bestScore = float.MaxValue;
        for (int i = 0; i < angles.Length; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, angles[i], 0f) * preferred;
            Vector3 pos = target + dir * dist + Vector3.up * height;
            float score = i * 0.25f;
            foreach (var aim in new[] { target, target + Vector3.up * 0.35f, target - Vector3.up * 0.35f })
            {
                Vector3 d = aim - pos;
                foreach (var hit in Physics.RaycastAll(pos, d.normalized, d.magnitude - 0.05f))
                {
                    var t = hit.collider.transform;
                    if ((ignoreA && t.IsChildOf(ignoreA)) || (ignoreB && t.IsChildOf(ignoreB))) continue;
                    if (hit.collider.GetComponentInParent<ChessPiece>() == null) continue; // 보드 칸은 무시
                    score += 1f;
                }
            }
            if (score < bestScore) { bestScore = score; best = pos; }
        }
        return best;
    }

    /// <summary>지금 카메라가 보고 있는 보드 위 지점.</summary>
    Vector3 LookPoint()
    {
        var ray = new Ray(cam.transform.position, cam.transform.forward);
        var plane = new Plane(Vector3.up, Vector3.zero);
        if (plane.Raycast(ray, out float d) && d < 100f) return ray.GetPoint(d);
        return cam.transform.position + cam.transform.forward * 5f;
    }

    /// <summary>파티클을 한 번 터뜨린다. 셰이더 덕분에 텍스처가 필요 없다.</summary>
    public void Burst(Vector3 pos, Color color, int count, float radius, float speed)
    {
        var go = Track(new GameObject("Burst"));
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
        main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.6f));
        main.gravityModifier = -0.15f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;

        var emission = ps.emission;
        emission.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = Mathf.Max(0.05f, radius);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = Mat(Color.white, 0f);
        renderer.renderMode = ParticleSystemRenderMode.Billboard;

        ps.Emit(count);
        Destroy(go, 2f);
    }

    GameObject Quad(string name, Material m)
    {
        var q = Track(GameObject.CreatePrimitive(PrimitiveType.Quad));
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        var r = q.GetComponent<Renderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return q;
    }

    Material Mat(Color c, float shape)
    {
        var m = new Material(glowShader != null ? glowShader : Shader.Find("Sprites/Default"));
        m.SetColor("_Color", c);
        m.SetFloat("_Shape", shape);
        return m;
    }

    GameObject Track(GameObject g)
    {
        temp.RemoveAll(x => x == null);
        temp.Add(g);
        return g;
    }

    void StartCoroutineSafe(IEnumerator routine)
    {
        // GameManager에서 돌려야 메뉴로 나갈 때 StopAllCoroutines로 함께 멈춘다.
        var gm = GetComponent<GameManager>();
        if (gm != null) gm.StartCoroutine(routine); else StartCoroutine(routine);
    }
}

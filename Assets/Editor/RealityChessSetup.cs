using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 메뉴 RealityChess > 1. 프로젝트 자동 구성 : 머티리얼, 기물 프리팹 6종, Main 씬을 만든다.
/// 메뉴 RealityChess > 2. WebGL 빌드       : Builds/WebGL 에 웹 빌드를 만들고, 온라인 서버가 내려줄 Server/public 에도 복사한다.
/// 이미 있는 프리팹은 덮어쓰지 않으므로 인스펙터에서 조정한 수치가 유지된다.
/// </summary>
public static class RealityChessSetup
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string FontPath = "Assets/Fonts/NotoSansKR-VF.ttf";
    const string BuildPath = "Builds/WebGL";
    const string ServerPublicPath = "Server/public";

    [MenuItem("RealityChess/1. 프로젝트 자동 구성 (머티리얼·프리팹·씬)")]
    public static void SetupAll()
    {
        foreach (var f in new[] { "Assets/Materials", "Assets/Prefabs", "Assets/Scenes" })
            if (!AssetDatabase.IsValidFolder(f)) AssetDatabase.CreateFolder("Assets", Path.GetFileName(f));

        var whiteMat = Mat("WhitePiece", new Color(0.93f, 0.9f, 0.82f), 0.55f);
        var blackMat = Mat("BlackPiece", new Color(0.16f, 0.16f, 0.2f), 0.6f);
        var tileMat = Mat("Tile", Color.white, 0.25f);
        var frameMat = Mat("Frame", new Color(0.3f, 0.19f, 0.11f), 0.35f);

        var pawn = Piece(PieceType.Pawn, 2, 1, 0.78f, whiteMat, BuildPawn);
        var knight = Piece(PieceType.Knight, 3, 2, 1.12f, whiteMat, BuildKnight);
        var bishop = Piece(PieceType.Bishop, 3, 2, 1.32f, whiteMat, BuildBishop);
        var rook = Piece(PieceType.Rook, 4, 3, 1.1f, whiteMat, BuildRook);
        var queen = Piece(PieceType.Queen, 5, 3, 1.5f, whiteMat, BuildQueen);
        var king = Piece(PieceType.King, 6, 1, 1.72f, whiteMat, BuildKing);

        BuildScene(pawn, knight, bishop, rook, queen, king, whiteMat, blackMat, tileMat, frameMat);
        ConfigurePlayer();

        AssetDatabase.SaveAssets();
        Debug.Log("[RealityChess] 구성 완료: Assets/Scenes/Main.unity 를 열고 Play 하세요.");
    }

    [MenuItem("RealityChess/2. WebGL 빌드")]
    public static void BuildWebGL()
    {
        if (!File.Exists(ScenePath)) SetupAll();
        ConfigurePlayer();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = BuildPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        });
        Debug.Log($"[RealityChess] WebGL 빌드 결과: {report.summary.result}, 경로: {Path.GetFullPath(BuildPath)}");
        if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) CopyToServer();
        if (Application.isBatchMode && report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }

    /// <summary>온라인 대전 서버(Server 폴더)가 같은 주소에서 게임을 내려주도록 빌드를 Server/public 으로 복사한다.</summary>
    static void CopyToServer()
    {
        if (!Directory.Exists("Server")) return;
        if (Directory.Exists(ServerPublicPath)) Directory.Delete(ServerPublicPath, true);
        foreach (var src in Directory.GetFiles(BuildPath, "*", SearchOption.AllDirectories))
        {
            var dst = Path.Combine(ServerPublicPath, Path.GetRelativePath(BuildPath, src));
            Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true);
        }
        Debug.Log($"[RealityChess] 온라인 서버용으로 복사: {Path.GetFullPath(ServerPublicPath)}");
    }

    /// <summary>명령줄용: -executeMethod RealityChessSetup.BatchSetup</summary>
    public static void BatchSetup() => SetupAll();

    /// <summary>명령줄용: -executeMethod RealityChessSetup.BatchSetupAndBuild</summary>
    public static void BatchSetupAndBuild()
    {
        SetupAll();
        BuildWebGL();
    }

    // ================= 머티리얼 =================

    static Material Mat(string name, Color color, float smoothness)
    {
        string path = $"Assets/Materials/{name}.mat";
        Shader shader = null;
        if (GraphicsSettings.defaultRenderPipeline != null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else m.shader = shader;

        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================= 기물 프리팹 =================

    static ChessPiece Piece(PieceType type, int hp, int atk, float height, Material previewMat, Action<Transform> build)
    {
        string path = $"Assets/Prefabs/{type}.prefab";
        var existing = AssetDatabase.LoadAssetAtPath<ChessPiece>(path);
        if (existing != null) return existing; // 사용자가 조정한 수치 보존

        var root = new GameObject(type.ToString());
        build(root.transform);

        // 충돌체는 각 부품에 붙어 있다 (보이는 모양 그대로 클릭되도록).
        var cp = root.AddComponent<ChessPiece>();
        cp.type = type;
        cp.maxHealth = hp;
        cp.health = hp;
        cp.attack = atk;
        cp.labelHeight = height + 0.12f;

        foreach (var r in root.GetComponentsInChildren<Renderer>()) r.sharedMaterial = previewMat;

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        UnityEngine.Object.DestroyImmediate(root);
        return prefab.GetComponent<ChessPiece>();
    }

    static void Part(Transform parent, PrimitiveType t, Vector3 pos, Vector3 scale, Vector3 euler = default)
    {
        var g = GameObject.CreatePrimitive(t);
        g.name = t.ToString();
        if (t == PrimitiveType.Cylinder || t == PrimitiveType.Capsule)
        {
            // 납작한 실린더의 기본 캡슐 충돌체는 실제보다 커지므로 메시 모양으로 바꾼다
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.AddComponent<MeshCollider>();
        }
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localEulerAngles = euler;
    }

    // 유니티 실린더는 높이 2(스케일 1 기준), 큐브/구는 1.
    static void Base(Transform p, float w = 0.68f)
    {
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.06f, 0), new Vector3(w, 0.06f, w));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.15f, 0), new Vector3(w * 0.82f, 0.04f, w * 0.82f));
    }

    static void BuildPawn(Transform p)
    {
        Base(p, 0.58f);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.33f, 0), new Vector3(0.3f, 0.16f, 0.3f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.5f, 0), new Vector3(0.38f, 0.03f, 0.38f));
        Part(p, PrimitiveType.Sphere, new Vector3(0, 0.63f, 0), Vector3.one * 0.3f);
    }

    static void BuildRook(Transform p)
    {
        Base(p);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.48f, 0), new Vector3(0.46f, 0.3f, 0.46f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.86f, 0), new Vector3(0.58f, 0.1f, 0.58f));
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI / 2f + Mathf.PI / 4f;
            Part(p, PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 0.2f, 1.02f, Mathf.Sin(a) * 0.2f),
                new Vector3(0.14f, 0.14f, 0.14f), new Vector3(0, -a * Mathf.Rad2Deg, 0));
        }
    }

    static void BuildKnight(Transform p)
    {
        Base(p);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.38f, 0), new Vector3(0.44f, 0.2f, 0.44f));
        Part(p, PrimitiveType.Cube, new Vector3(0, 0.75f, -0.02f), new Vector3(0.26f, 0.55f, 0.36f), new Vector3(-15, 0, 0));
        Part(p, PrimitiveType.Cube, new Vector3(0, 0.88f, 0.2f), new Vector3(0.24f, 0.22f, 0.38f), new Vector3(20, 0, 0));
        Part(p, PrimitiveType.Cube, new Vector3(0, 0.98f, -0.12f), new Vector3(0.08f, 0.38f, 0.14f), new Vector3(-20, 0, 0)); // 갈기
        Part(p, PrimitiveType.Cube, new Vector3(0.07f, 1.06f, 0.02f), new Vector3(0.05f, 0.12f, 0.06f)); // 귀
        Part(p, PrimitiveType.Cube, new Vector3(-0.07f, 1.06f, 0.02f), new Vector3(0.05f, 0.12f, 0.06f));
    }

    static void BuildBishop(Transform p)
    {
        Base(p);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.45f, 0), new Vector3(0.34f, 0.28f, 0.34f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.76f, 0), new Vector3(0.44f, 0.03f, 0.44f));
        Part(p, PrimitiveType.Capsule, new Vector3(0, 0.98f, 0), new Vector3(0.34f, 0.22f, 0.34f));
        Part(p, PrimitiveType.Sphere, new Vector3(0, 1.24f, 0), Vector3.one * 0.12f);
    }

    static void BuildQueen(Transform p)
    {
        Base(p, 0.72f);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.55f, 0), new Vector3(0.4f, 0.38f, 0.4f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.96f, 0), new Vector3(0.54f, 0.04f, 0.54f));
        Part(p, PrimitiveType.Sphere, new Vector3(0, 1.14f, 0), new Vector3(0.4f, 0.34f, 0.4f));
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI / 3f;
            Part(p, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * 0.2f, 1.28f, Mathf.Sin(a) * 0.2f), Vector3.one * 0.09f);
        }
        Part(p, PrimitiveType.Sphere, new Vector3(0, 1.4f, 0), Vector3.one * 0.13f);
    }

    static void BuildKing(Transform p)
    {
        Base(p, 0.72f);
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 0.6f, 0), new Vector3(0.42f, 0.42f, 0.42f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 1.05f, 0), new Vector3(0.56f, 0.04f, 0.56f));
        Part(p, PrimitiveType.Cylinder, new Vector3(0, 1.2f, 0), new Vector3(0.42f, 0.12f, 0.42f));
        Part(p, PrimitiveType.Cube, new Vector3(0, 1.5f, 0), new Vector3(0.1f, 0.36f, 0.1f));
        Part(p, PrimitiveType.Cube, new Vector3(0, 1.54f, 0), new Vector3(0.3f, 0.1f, 0.1f));
    }

    // ================= 씬 =================

    static void BuildScene(ChessPiece pawn, ChessPiece knight, ChessPiece bishop, ChessPiece rook, ChessPiece queen, ChessPiece king,
        Material whiteMat, Material blackMat, Material tileMat, Material frameMat)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 비스듬히 내려다보는 고정 카메라 (회전 없음)
        var camGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
        camGo.tag = "MainCamera";
        var cam = camGo.GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.11f, 0.13f, 0.18f);
        cam.fieldOfView = 40f;
        camGo.transform.position = new Vector3(3.5f, 13.5f, -3f);
        camGo.transform.LookAt(new Vector3(3.5f, 0f, 3.3f));

        var lightGo = new GameObject("Directional Light", typeof(Light));
        var light = lightGo.GetComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.15f;
        light.color = new Color(1f, 0.96f, 0.9f);
        light.shadows = LightShadows.Soft;
        light.shadowStrength = 0.6f;
        lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.48f, 0.5f, 0.55f);

        var gmGo = new GameObject("GameManager");
        var sound = gmGo.AddComponent<SoundManager>();
        var ui = gmGo.AddComponent<UIManager>();
        var gm = gmGo.AddComponent<GameManager>();
        var fx = gmGo.AddComponent<EndingFX>();
        ui.font = AssetDatabase.LoadAssetAtPath<Font>(FontPath);
        if (ui.font == null) Debug.LogWarning("[RealityChess] 한글 폰트를 찾지 못했습니다: " + FontPath);

        gm.pawnPrefab = pawn; gm.knightPrefab = knight; gm.bishopPrefab = bishop;
        gm.rookPrefab = rook; gm.queenPrefab = queen; gm.kingPrefab = king;
        gm.whitePieceMaterial = whiteMat; gm.blackPieceMaterial = blackMat;
        gm.tileMaterial = tileMat; gm.frameMaterial = frameMat;
        gm.mainCamera = cam; gm.ui = ui; gm.sound = sound; gm.endingFx = fx;

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    static void ConfigurePlayer()
    {
        PlayerSettings.companyName = "RealityChess";
        PlayerSettings.productName = "Reality Chess";
        PlayerSettings.defaultWebScreenWidth = 1280;
        PlayerSettings.defaultWebScreenHeight = 720;
        // 어떤 웹 호스팅(itch.io, GitHub Pages 등)에서도 열리도록 압축 + 풀기 대비책
        PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
        PlayerSettings.WebGL.decompressionFallback = true;
        // 온라인 대전: 다른 창을 보고 있어도 상대 수·시계·연결이 계속 처리되도록
        PlayerSettings.runInBackground = true;
    }
}

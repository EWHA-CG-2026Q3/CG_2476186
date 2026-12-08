using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// 메뉴 CG > S26 장면 만들기: 빈 씬 S26_ProBuilder에 ProBuilder 메시 4개를 슬라이드 순서대로 만듦
//  1) PB_Pyramid : Cube → 윗면 정점 4개 Collapse Vertices
//  2) PB_Diamond : Cube → 윗면을 0.8 내려 두께 0.2 판 → 윗면 Extrude 0.5 + Collapse → 아랫면 Extrude 0.8 + Collapse
//  3) PB_House   : Cube → 윗면 Extrude 0.6 → X 폭을 0 가까이 → Weld Vertices(0.05) → 지붕/벽 면별 재질
//  4) PB_Cup     : Cylinder → 윗면 inset + 아래로 밀기(안쪽) → 아랫면 inset + 내리기(굽)
//                  → Bevel(바깥/안쪽 테두리, 굽) → 바닥 Delete Faces → Fill Hole → 스무딩 그룹(바깥 1, 안쪽 2)
// 다시 실행하면 씬을 새로 만듦.
public static class S26SceneBuilder
{
    const string Folder = "Assets/S26";
    const string ScenePath = Folder + "/S26_ProBuilder.unity";
    const string GameShotPath = Folder + "/S26_ProBuilder_GameView.png";
    const string SceneShotPath = Folder + "/S26_ProBuilder_SceneView.png";

    [MenuItem("CG/S26 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S26] Play 모드를 끄고 실행하세요.");
            return;
        }

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        Material ground = LitMaterial("Mat_S26_Ground", new Color(0.42f, 0.45f, 0.40f), 0.15f);
        Material stone = LitMaterial("Mat_S26_Stone", new Color(0.86f, 0.70f, 0.42f), 0.2f);
        Material gem = LitMaterial("Mat_S26_Gem", new Color(0.35f, 0.75f, 0.95f), 0.85f);
        Material roof = LitMaterial("Mat_S26_Roof", new Color(0.70f, 0.22f, 0.18f), 0.3f);
        Material wall = LitMaterial("Mat_S26_Wall", new Color(0.93f, 0.88f, 0.76f), 0.2f);
        Material cup = LitMaterial("Mat_S26_Cup", new Color(0.95f, 0.95f, 0.97f), 0.7f);

        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "Ground";
        plane.transform.localScale = new Vector3(1.4f, 1f, 0.8f);
        plane.GetComponent<MeshRenderer>().sharedMaterial = ground;

        BuildPyramid(new Vector3(-3f, 0f, 0f), stone);
        BuildDiamond(new Vector3(-1f, 0f, 0f), gem);
        BuildHouse(new Vector3(1f, 0f, 0f), roof, wall);
        BuildCup(new Vector3(3f, 0f, 0f), cup);

        Camera cam = Camera.main;
        cam.transform.position = new Vector3(0f, 2.9f, -5.4f);
        cam.transform.rotation = Quaternion.Euler(24f, 0f, 0f);
        cam.fieldOfView = 50f;

        Light sun = Object.FindFirstObjectByType<Light>();
        sun.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
        sun.shadows = LightShadows.Soft;

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[S26] 장면 구성 완료.");
    }

    // ───────────── 1. 피라미드: Cube + Collapse ─────────────
    static void BuildPyramid(Vector3 pos, Material mat)
    {
        ProBuilderMesh pb = NewCube("PB_Pyramid", pos, mat);
        float top = Bounds(pb).max.y;
        Collapse(pb, p => p.y > top - 0.01f);
        Finish(pb);
        Report(pb);
    }

    // ───────────── 2. 다이아몬드: Cube + Extrude + Collapse ─────────────
    static void BuildDiamond(Vector3 pos, Material mat)
    {
        ProBuilderMesh pb = NewCube("PB_Diamond", pos, mat);

        // 윗면을 아래로 0.8: 두께 0.2 판
        float top = Bounds(pb).max.y;
        Move(pb, SharedOf(pb, Faces(pb, f => Normal(pb, f).y > 0.9f).SelectMany(f => f.distinctIndexes)), Vector3.down * 0.8f);

        // 윗면 Extrude 0.5 위로 → 새 윗면 정점 Collapse
        Face[] up = Faces(pb, f => Normal(pb, f).y > 0.9f);
        pb.Extrude(up, ExtrudeMethod.FaceNormal, 0.5f);
        top = Bounds(pb).max.y;
        Collapse(pb, p => p.y > top - 0.01f);

        // 아랫면 Extrude 0.8 아래로 → 새 아랫면 정점 Collapse
        Face[] down = Faces(pb, f => Normal(pb, f).y < -0.9f);
        pb.Extrude(down, ExtrudeMethod.FaceNormal, 0.8f);
        float bottom = Bounds(pb).min.y;
        Collapse(pb, p => p.y < bottom + 0.01f);

        // 아래 꼭짓점이 바닥 살짝 위에 뜨도록
        pb.transform.position = pos + Vector3.up * (0.15f - Bounds(pb).min.y);
        Finish(pb);
        Report(pb);
    }

    // ───────────── 3. 집: Cube + Extrude + Weld + 면별 재질 ─────────────
    static void BuildHouse(Vector3 pos, Material roof, Material wall)
    {
        ProBuilderMesh pb = NewCube("PB_House", pos, wall);

        // 윗면 Extrude 0.6: 지붕 높이
        Face[] up = Faces(pb, f => Normal(pb, f).y > 0.9f);
        pb.Extrude(up, ExtrudeMethod.FaceNormal, 0.6f);

        // 새 윗면 X 폭을 0 가까이 (스케일 기즈모 X축)
        float top = Bounds(pb).max.y;
        IEnumerable<int> topIdx = SharedOf(pb, Indexes(pb, p => p.y > top - 0.01f));
        Vector3[] p0 = pb.positions.ToArray();
        foreach (int i in topIdx)
            p0[i].x *= 0.02f;
        pb.positions = p0;

        // Weld Vertices (Weld Distance 0.05): 4개 → 2개 (용마루)
        int before = DistinctPoints(pb, Indexes(pb, p => p.y > top - 0.01f));
        pb.WeldVertices(Indexes(pb, p => p.y > top - 0.01f), 0.05f);
        MeshValidation.RemoveDegenerateTriangles(pb);
        int after = DistinctPoints(pb, Indexes(pb, p => p.y > top - 0.01f));
        Debug.Log($"[S26] PB_House 윗면 정점 Weld: {before} → {after}");

        // 면별 재질: 경사진 지붕 면 2개는 Roof, 나머지 벽은 Wall
        Face[] roofFaces = Faces(pb, f => { Vector3 n = Normal(pb, f); return n.y > 0.2f && Mathf.Abs(n.x) > 0.2f; });
        Face[] wallFaces = pb.faces.Except(roofFaces).ToArray();
        pb.SetMaterial(wallFaces, wall);
        pb.SetMaterial(roofFaces, roof);
        Finish(pb);
        Debug.Log($"[S26] PB_House 지붕 면 {roofFaces.Length}개, Materials 칸 {pb.GetComponent<MeshRenderer>().sharedMaterials.Length}개");
        Report(pb);
    }

    // ───────────── 4. 컵: Cylinder + Extrude + Bevel + Fill Hole + 스무딩 ─────────────
    const float CupRadius = 0.5f, CupHeight = 1f;

    static void BuildCup(Vector3 pos, Material mat)
    {
        ProBuilderMesh pb = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 24, CupRadius, CupHeight, 0);
        Setup(pb, "PB_Cup", pos, mat);
        foreach (Face f in pb.faces)
            f.smoothingGroup = 0;   // 처음엔 각진 상태
        pb.ToMesh();
        float yTop = Bounds(pb).max.y, yBot = Bounds(pb).min.y;

        // 윗면 inset(Shift+스케일): 테두리 두께 0.075
        Face[] up = Faces(pb, f => Normal(pb, f).y > 0.9f);
        Inset(pb, up, 0.85f);
        // 작은 면을 Shift+이동으로 아래로: 컵 안쪽 (바닥 두께 0.12 남김)
        pb.Extrude(up, ExtrudeMethod.FaceNormal, 0f);
        Move(pb, SharedOf(pb, up.SelectMany(f => f.distinctIndexes)), Vector3.down * (CupHeight - 0.12f));

        // 아랫면 inset 0.8 → 살짝 내리기: 굽
        Face[] down = Faces(pb, f => Normal(pb, f).y < -0.9f);
        Inset(pb, down, 0.8f);
        pb.Extrude(down, ExtrudeMethod.FaceNormal, 0f);
        Move(pb, SharedOf(pb, down.SelectMany(f => f.distinctIndexes)), Vector3.down * 0.08f);
        float yFoot = yBot - 0.08f;
        pb.ToMesh();

        // Bevel Edges: 테두리 바깥 → 테두리 안쪽 → 굽 모서리 (Select Loop로 한 바퀴씩)
        const float bevel = 0.02f;
        BevelLoop(pb, yTop, CupRadius, bevel);
        BevelLoop(pb, yTop, CupRadius * 0.85f, bevel);
        BevelLoop(pb, yFoot, CupRadius * 0.8f, bevel);

        // 굽 바닥 면 Delete Faces → Fill Hole
        Face[] floor = Faces(pb, f => Normal(pb, f).y < -0.9f && Center(pb, f).y < yFoot + 0.001f);
        pb.DeleteFaces(floor);
        pb.ToMesh();
        Face filled = FillHole(pb);
        Debug.Log($"[S26] PB_Cup 바닥 면 {floor.Length}개 삭제 → Fill Hole {(filled != null ? "완료" : "실패")}");

        // 스무딩 그룹: 바깥 몸체 1, 안쪽 벽 2, 나머지(테두리 윗면, Bevel 면, 바닥, 굽)는 그룹 없음
        int outer = 0, inner = 0;
        foreach (Face f in pb.faces)
        {
            Vector3 n = Normal(pb, f), c = Center(pb, f);
            float r = new Vector2(c.x, c.z).magnitude;
            bool vertical = Mathf.Abs(n.y) < 0.2f;
            if (vertical && r > CupRadius * 0.9f && c.y > yBot) { f.smoothingGroup = 1; outer++; }
            else if (vertical && r < CupRadius * 0.86f && c.y > yBot + 0.12f) { f.smoothingGroup = 2; inner++; }
        }
        Debug.Log($"[S26] PB_Cup 스무딩: 바깥 {outer}면 → 1, 안쪽 {inner}면 → 2");

        pb.transform.position = pos + Vector3.up * (-Bounds(pb).min.y);
        Finish(pb);
        Report(pb);
    }

    static void Inset(ProBuilderMesh pb, Face[] faces, float scale)
    {
        pb.Extrude(faces, ExtrudeMethod.FaceNormal, 0f);
        int[] idx = SharedOf(pb, faces.SelectMany(f => f.distinctIndexes)).ToArray();
        Vector3 center = Vector3.zero;
        foreach (int i in idx) center += pb.positions[i];
        center /= idx.Length;
        Vector3[] p = pb.positions.ToArray();
        foreach (int i in idx)
        {
            Vector3 d = p[i] - center;
            p[i] = center + new Vector3(d.x * scale, d.y, d.z * scale);
        }
        pb.positions = p;
    }

    // 높이 y, 반지름 r 인 원 위의 모서리 한 바퀴를 골라 Bevel
    static void BevelLoop(ProBuilderMesh pb, float y, float r, float amount)
    {
        IList<Vector3> p = pb.positions;
        bool OnLoop(int i) => Mathf.Abs(p[i].y - y) < 0.002f && Mathf.Abs(new Vector2(p[i].x, p[i].z).magnitude - r) < 0.002f;
        var seen = new HashSet<(int, int)>();
        var edges = new List<Edge>();
        Dictionary<int, int> lookup = SharedLookup(pb);
        foreach (Face f in pb.faces)
            foreach (Edge e in f.edges)
            {
                if (!OnLoop(e.a) || !OnLoop(e.b)) continue;
                int a = lookup[e.a], b = lookup[e.b];
                if (seen.Add((Mathf.Min(a, b), Mathf.Max(a, b))))
                    edges.Add(e);
            }
        List<Face> made = Bevel.BevelEdges(pb, edges, amount);
        pb.ToMesh();
        Debug.Log($"[S26] PB_Cup Bevel y={y:0.00} r={r:0.000}: 모서리 {edges.Count}개 → 새 면 {made?.Count ?? 0}개");
    }

    // 짝이 없는 모서리(구멍 둘레)를 이어 새 면으로 막음
    static Face FillHole(ProBuilderMesh pb)
    {
        List<WingedEdge> wings = WingedEdge.GetWingedEdges(pb);
        List<WingedEdge> border = wings.Where(w => w.opposite == null).ToList();
        if (border.Count < 3) return null;

        // 둘레를 순서대로 따라감
        Dictionary<int, int> lookup = SharedLookup(pb);
        var next = new Dictionary<int, WingedEdge>();
        foreach (WingedEdge w in border)
            next[lookup[w.edge.local.b]] = w;   // 다음 모서리는 이 모서리의 b에서 시작하는 것
        var byStart = border.ToDictionary(w => lookup[w.edge.local.a]);
        var ring = new List<int>();
        WingedEdge cur = border[0];
        for (int k = 0; k < border.Count; k++)
        {
            ring.Add(cur.edge.local.a);
            if (!byStart.TryGetValue(lookup[cur.edge.local.b], out cur)) break;
        }
        ring.Reverse();   // 둘레 반대 방향으로 감아야 바깥(아래)을 봄
        Face face = pb.CreatePolygon(ring, false);
        if (face == null) return null;
        pb.ToMesh();
        if (Normal(pb, face).y > 0f)
        {
            face.Reverse();
            pb.ToMesh();
        }
        return face;
    }

    // ───────────── 캡처 ─────────────
    // 배치 모드용: 장면 만들기 + Game 뷰 스크린샷
    public static void BuildAndCaptureGame()
    {
        Build();
        CaptureGameView();
    }

    [MenuItem("CG/S26 Game 뷰 스크린샷")]
    public static void CaptureGameView()
    {
        Camera cam = Camera.main;
        const int width = 1920, height = 1080;
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        Texture2D image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        image.Apply();
        RenderTexture.active = null;
        cam.targetTexture = null;
        File.WriteAllBytes(GameShotPath, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(rt);
        AssetDatabase.ImportAsset(GameShotPath);
        Debug.Log($"[S26] Game 뷰 저장: {GameShotPath}");
    }

    // GUI 모드 실행용: 씬 열고 Scene 뷰(Shaded Wireframe) 한 장 찍고 에디터 종료
    static double shotTime;
    static bool quitAfterShot;

    public static void CaptureSceneViewAndQuit()
    {
        EditorSceneManager.OpenScene(ScenePath);
        quitAfterShot = true;
        EditorApplication.delayCall += CaptureSceneView;
    }

    // GUI 모드 실행용: 장면 만들기 + Game 뷰 + Scene 뷰, 끝나면 종료
    public static void BuildCaptureAllAndQuit()
    {
        Build();
        CaptureGameView();
        quitAfterShot = true;
        EditorApplication.delayCall += CaptureSceneView;
    }

    [MenuItem("CG/S26 Scene 뷰 스크린샷")]
    public static void CaptureSceneView()
    {
        SceneView sv = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView : EditorWindow.GetWindow<SceneView>();
        sv.maximized = true;
        sv.Focus();
        sv.cameraMode = SceneView.GetBuiltinCameraMode(DrawCameraMode.TexturedWire);
        sv.sceneLighting = true;
        sv.drawGizmos = false;
        sv.LookAt(new Vector3(0f, 0.6f, 0f), Quaternion.Euler(22f, -10f, 0f), 2.3f, false, true);
        Selection.activeGameObject = null;
        shotTime = EditorApplication.timeSinceStartup;
        EditorApplication.update -= SceneShotUpdate;
        EditorApplication.update += SceneShotUpdate;
    }

    static void SceneShotUpdate()
    {
        SceneView.RepaintAll();
        if (EditorApplication.timeSinceStartup - shotTime < 3.0)
            return;
        EditorApplication.update -= SceneShotUpdate;

        SceneView sv = SceneView.lastActiveSceneView;
        Rect r = sv.position;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        Color[] pixels = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x, r.y), w, h);
        Texture2D image = new Texture2D(w, h, TextureFormat.RGB24, false);
        image.SetPixels(pixels);
        image.Apply();
        File.WriteAllBytes(SceneShotPath, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        AssetDatabase.ImportAsset(SceneShotPath);
        sv.maximized = false;
        Debug.Log($"[S26] Scene 뷰 저장: {SceneShotPath} ({w}x{h})");
        if (quitAfterShot)
            EditorApplication.Exit(0);
    }

    // ───────────── 도우미 ─────────────
    static ProBuilderMesh NewCube(string name, Vector3 pos, Material mat)
    {
        ProBuilderMesh pb = ShapeGenerator.GenerateCube(PivotLocation.Center, Vector3.one);
        Setup(pb, name, pos, mat);
        pb.transform.position = pos + Vector3.up * 0.5f;
        return pb;
    }

    static void Setup(ProBuilderMesh pb, string name, Vector3 pos, Material mat)
    {
        pb.gameObject.name = name;
        pb.transform.position = pos;
        foreach (Face f in pb.faces)
            f.submeshIndex = 0;
        pb.GetComponent<MeshRenderer>().sharedMaterial = mat;
        pb.ToMesh();
        pb.Refresh();
    }

    static void Finish(ProBuilderMesh pb)
    {
        pb.ToMesh();
        pb.Refresh();
        EditorUtility.SetDirty(pb);
    }

    static void Report(ProBuilderMesh pb)
    {
        Mesh m = pb.GetComponent<MeshFilter>().sharedMesh;
        Debug.Log($"[S26] {pb.name}: 면 {pb.faceCount}, 정점 {m.vertexCount}, 삼각형 {m.triangles.Length / 3}");
    }

    static Bounds Bounds(ProBuilderMesh pb)
    {
        Bounds b = new Bounds(pb.positions[0], Vector3.zero);
        foreach (Vector3 p in pb.positions) b.Encapsulate(p);
        return b;
    }

    static Face[] Faces(ProBuilderMesh pb, Func<Face, bool> pred) => pb.faces.Where(pred).ToArray();

    static List<int> Indexes(ProBuilderMesh pb, Func<Vector3, bool> pred)
    {
        var list = new List<int>();
        for (int i = 0; i < pb.vertexCount; i++)
            if (pred(pb.positions[i])) list.Add(i);
        return list;
    }

    static int DistinctPoints(ProBuilderMesh pb, IEnumerable<int> idx)
    {
        Dictionary<int, int> lookup = SharedLookup(pb);
        return idx.Select(i => lookup[i]).Distinct().Count();
    }

    static Dictionary<int, int> SharedLookup(ProBuilderMesh pb)
    {
        var map = new Dictionary<int, int>();
        IList<SharedVertex> shared = pb.sharedVertices;
        for (int s = 0; s < shared.Count; s++)
            foreach (int i in shared[s])
                map[i] = s;
        return map;
    }

    // 같은 자리에 있는(공유) 정점까지 모두
    static IEnumerable<int> SharedOf(ProBuilderMesh pb, IEnumerable<int> idx)
    {
        IList<SharedVertex> shared = pb.sharedVertices;
        Dictionary<int, int> lookup = SharedLookup(pb);
        return idx.Select(i => lookup[i]).Distinct().SelectMany(s => shared[s]).Distinct().ToList();
    }

    static void Move(ProBuilderMesh pb, IEnumerable<int> idx, Vector3 delta)
    {
        Vector3[] p = pb.positions.ToArray();
        foreach (int i in idx) p[i] += delta;
        pb.positions = p;
    }

    static void Collapse(ProBuilderMesh pb, Func<Vector3, bool> pred)
    {
        List<int> idx = Indexes(pb, pred);
        pb.MergeVertices(idx.ToArray(), false);   // Collapse Vertices: 고른 정점을 평균 자리 한 점으로
        pb.ToMesh();
    }

    static Vector3 Normal(ProBuilderMesh pb, Face f)
    {
        int[] t = f.indexes.ToArray();
        IList<Vector3> p = pb.positions;
        for (int k = 0; k + 2 < t.Length; k += 3)
        {
            Vector3 n = Vector3.Cross(p[t[k + 1]] - p[t[k]], p[t[k + 2]] - p[t[k]]);
            if (n.sqrMagnitude > 1e-10f) return n.normalized;
        }
        return Vector3.zero;
    }

    static Vector3 Center(ProBuilderMesh pb, Face f)
    {
        Vector3 c = Vector3.zero;
        foreach (int i in f.distinctIndexes) c += pb.positions[i];
        return c / f.distinctIndexes.Count;
    }

    static Material LitMaterial(string name, Color color, float smoothness)
    {
        string path = $"{Folder}/{name}.mat";
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }
}

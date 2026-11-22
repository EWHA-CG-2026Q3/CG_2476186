using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// S23 출석인정과제
// 메뉴 CG > S23_Abs 장면 만들기: S17_Landscape를 S23_Abs_Landscape로 복사하고
//  - 고사리 새순(끝이 동그랗게 말린 줄기) 모양 Spline + Spline Extrude 두 개(얇은 줄기 / 두꺼운 줄기)
//  - S23_BilinearPatch_Finish로 네 점(강의 예제 좌표를 0.15배로 줄인 것)이 둘러싼 휘어진 판
// 메뉴 CG > S23_Abs Game 뷰 스크린샷: 얇은/두꺼운 줄기 Game 뷰 두 장
// 메뉴 CG > S23_Abs Scene 뷰 스크린샷: 패치 분할 1과 10일 때 Scene 뷰 두 장 (에디터 창이 화면에 보이는 상태에서)
public static class S23AbsSceneBuilder
{
    const string Folder = "Assets/S23_Abs";
    const string SourceScenePath = "Assets/S17/S17_Landscape.unity";
    const string ScenePath = Folder + "/S23_Abs_Landscape.unity";
    const string GroupName = "S23_Abs";

    // 파빌리온 안 뒤쪽 빈 바닥 (바닥 높이 0.86)
    static readonly Vector3 StemBase = new Vector3(-0.9f, 0.86f, 2.3f);
    static readonly Vector3 PatchOrigin = new Vector3(0.15f, 0.92f, 1.75f);
    const float PatchScale = 0.15f;

    [MenuItem("CG/S23_Abs 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S23_Abs] Play 모드를 끄고 실행하세요.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty)
            {
                Debug.LogError("[S23_Abs] 지금 씬을 Ctrl+S로 저장한 뒤 다시 실행하세요.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                AssetDatabase.CopyAsset(SourceScenePath, ScenePath);
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        GameObject s17 = GameObject.Find("S14_Props/S17_Texture");
        if (s17 != null)
            s17.SetActive(false);

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
            Object.DestroyImmediate(old);
        Transform group = new GameObject(GroupName).transform;

        BuildStems(group);
        BuildPatch(group);
        BuildCamera(group);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S23_Abs] 장면 구성 완료.");
    }

    // 배치 모드용: 장면 만들기 + Generate Lighting + Game 뷰 스크린샷
    public static void BuildBakeAndCapture()
    {
        EditorSceneManager.OpenScene(SourceScenePath);
        Build();
        Lightmapping.Bake();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        CaptureGameViews();
    }

    // ───────────── 2. Spline Extrude 줄기 (얇은 / 두꺼운) ─────────────
    static void BuildStems(Transform group)
    {
        GameObject splineGo = new GameObject("Stem_Spline_Fiddlehead");
        splineGo.transform.SetParent(group, false);
        splineGo.transform.position = StemBase;
        splineGo.transform.rotation = Quaternion.Euler(0f, -20f, 0f);
        SplineContainer container = splineGo.AddComponent<SplineContainer>();
        Spline spline = container.Spline;
        spline.Clear();

        // 줄기: 살짝 흔들리며 위로
        float3[] stem =
        {
            new float3(0f, 0f, 0f),
            new float3(0.04f, 0.2f, 0.01f),
            new float3(-0.02f, 0.42f, 0.03f),
            new float3(0.01f, 0.62f, 0.02f),
            new float3(0.06f, 0.76f, 0f),
        };
        foreach (float3 p in stem)
            spline.Add(new BezierKnot(p), TangentMode.AutoSmooth);

        // 끝: 고사리 새순처럼 안쪽으로 점점 작게 말려 들어가는 나선
        Vector2 center = new Vector2(0.17f, 0.8f);
        const int steps = 14;
        for (int k = 0; k <= steps; k++)
        {
            float t = (float)k / steps;
            float angle = Mathf.PI * 0.95f - t * Mathf.PI * 2f * 1.55f;  // 왼쪽에서 시작해 위→오른쪽→아래로 1.55바퀴
            float r = Mathf.Lerp(0.11f, 0.022f, t);
            spline.Add(new BezierKnot(new float3(center.x + Mathf.Cos(angle) * r, center.y + Mathf.Sin(angle) * r, 0.03f * Mathf.Sin(t * 3f))), TangentMode.AutoSmooth);
        }

        Material mat = LitMaterial("Mat_S23_Abs_Stem", new Color(0.5f, 0.68f, 0.24f), 0.3f, CullMode.Back);
        Extrude(group, "Stem_Thin", container, 0.01f, mat, false);
        Extrude(group, "Stem_Thick", container, 0.04f, mat, true);
    }

    static void Extrude(Transform group, string name, SplineContainer container, float radius, Material mat, bool active)
    {
        // Spline Extrude 메시는 Spline Container 좌표 기준으로 만들어지므로 컨테이너의 자식으로 둠
        GameObject go = new GameObject(name);
        go.transform.SetParent(container.transform, false);
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        SplineExtrude extrude = go.AddComponent<SplineExtrude>();
        extrude.Container = container;
        extrude.Radius = radius;
        extrude.Sides = 12;
        extrude.SegmentsPerUnit = 40;
        extrude.Capped = true;
        extrude.Rebuild();
        go.SetActive(active);
    }

    // ───────────── 3. 네 점으로 둘러싸인 면 ─────────────
    static void BuildPatch(Transform group)
    {
        GameObject go = new GameObject("Patch_Bilinear");
        go.transform.SetParent(group, false);
        go.transform.position = PatchOrigin;

        // 강의 예제 P00=(0,0,0), P10=(4,0,0), P01=(0,0,4), P11=(4,2,4)를 0.15배.
        // P11만 들어 올려서 평평한 사각형이 아니라 한쪽 모서리가 솟은 휘어진 판이 됨
        Transform c00 = Corner(go.transform, "Corner00", new Vector3(0f, 0f, 0f) * PatchScale);
        Transform c10 = Corner(go.transform, "Corner10", new Vector3(4f, 0f, 0f) * PatchScale);
        Transform c01 = Corner(go.transform, "Corner01", new Vector3(0f, 0f, 4f) * PatchScale);
        Transform c11 = Corner(go.transform, "Corner11", new Vector3(4f, 2f, 4f) * PatchScale);

        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = LitMaterial("Mat_S23_Abs_Patch", new Color(0.95f, 0.5f, 0.42f), 0.4f, CullMode.Off);
        S23_BilinearPatch_Finish patch = go.AddComponent<S23_BilinearPatch_Finish>();
        patch.corner00 = c00;
        patch.corner10 = c10;
        patch.corner01 = c01;
        patch.corner11 = c11;
        patch.uSegments = 10;
        patch.vSegments = 10;
        patch.BuildMesh();
    }

    static void BuildCamera(Transform group)
    {
        GameObject go = new GameObject("S23_Abs_ShotCamera");
        go.transform.SetParent(group, false);
        Camera cam = go.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
        cam.allowHDR = true;
        cam.fieldOfView = 40f;
        cam.nearClipPlane = 0.05f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        go.transform.position = StemBase + new Vector3(0.75f, 0.75f, -1.55f);
        go.transform.LookAt(StemBase + new Vector3(0.05f, 0.55f, 0f));
        go.SetActive(false);

        // 줄기를 비출 작은 조명
        GameObject lightGo = new GameObject("Light_Stem");
        lightGo.transform.SetParent(group, false);
        lightGo.transform.position = StemBase + new Vector3(0.5f, 1.1f, -0.7f);
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.92f, 0.8f);
        light.intensity = 3f;
        light.range = 3f;
    }

    // ───────────── Game 뷰 스크린샷 (2) ─────────────
    [MenuItem("CG/S23_Abs Game 뷰 스크린샷")]
    public static void CaptureGameViews()
    {
        Transform group = GameObject.Find(GroupName)?.transform;
        if (group == null)
        {
            Debug.LogError("[S23_Abs] 먼저 장면을 만드세요.");
            return;
        }
        GameObject thin = group.Find("Stem_Spline_Fiddlehead/Stem_Thin").gameObject;
        GameObject thick = group.Find("Stem_Spline_Fiddlehead/Stem_Thick").gameObject;
        bool thinWas = thin.activeSelf, thickWas = thick.activeSelf;

        thin.SetActive(true); thick.SetActive(false);
        thin.GetComponent<SplineExtrude>().Rebuild();
        Capture(group, Folder + "/S23_Abs_Stem_Thin_GameView.png");

        thin.SetActive(false); thick.SetActive(true);
        thick.GetComponent<SplineExtrude>().Rebuild();
        Capture(group, Folder + "/S23_Abs_Stem_Thick_GameView.png");

        thin.SetActive(thinWas); thick.SetActive(thickWas);
    }

    static void Capture(Transform group, string path)
    {
        GameObject go = group.Find("S23_Abs_ShotCamera").gameObject;
        go.SetActive(true);
        Camera cam = go.GetComponent<Camera>();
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
        go.SetActive(false);
        File.WriteAllBytes(path, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        Object.DestroyImmediate(rt);
        AssetDatabase.ImportAsset(path);
        Debug.Log($"[S23_Abs] 스크린샷 저장: {path}");
    }

    // ───────────── Scene 뷰 스크린샷 (3) ─────────────
    // 실제 Scene 뷰 창(Shaded Wireframe)을 화면에서 그대로 읽어 저장. 분할 1 → 10 순서로 두 장
    static int sceneShotStep;
    static double sceneShotTime;
    static bool quitAfterSceneShots;

    [MenuItem("CG/S23_Abs Scene 뷰 스크린샷")]
    public static void CaptureSceneViews()
    {
        Transform patch = GameObject.Find(GroupName)?.transform.Find("Patch_Bilinear");
        if (patch == null)
        {
            Debug.LogError("[S23_Abs] 먼저 장면을 만드세요.");
            return;
        }
        SceneView sv = SceneView.lastActiveSceneView != null ? SceneView.lastActiveSceneView : EditorWindow.GetWindow<SceneView>();
        sv.maximized = true;   // 크게 찍으려고 Scene 뷰를 창 가득 펼침
        sv.Focus();
        sv.cameraMode = SceneView.GetBuiltinCameraMode(DrawCameraMode.TexturedWire);
        sv.sceneLighting = true;
        Bounds b = patch.GetComponent<MeshRenderer>().bounds;
        sv.LookAt(b.center, Quaternion.Euler(32f, -30f, 0f), 0.75f, false, true);
        Selection.activeGameObject = null;

        sceneShotStep = 0;
        sceneShotTime = EditorApplication.timeSinceStartup;
        SetSegments(1);
        EditorApplication.update -= SceneShotUpdate;
        EditorApplication.update += SceneShotUpdate;
    }

    // GUI 모드 실행용: 장면 열고 Scene 뷰 두 장 찍고 에디터 종료
    public static void CaptureSceneViewsAndQuit()
    {
        EditorSceneManager.OpenScene(ScenePath);
        quitAfterSceneShots = true;
        EditorApplication.delayCall += CaptureSceneViews;
    }

    static void SetSegments(int n)
    {
        S23_BilinearPatch_Finish patch = GameObject.Find(GroupName).transform.Find("Patch_Bilinear").GetComponent<S23_BilinearPatch_Finish>();
        patch.uSegments = n;
        patch.vSegments = n;
        patch.BuildMesh();
        EditorUtility.SetDirty(patch);
        SceneView.RepaintAll();
    }

    static void SceneShotUpdate()
    {
        SceneView.RepaintAll();
        if (EditorApplication.timeSinceStartup - sceneShotTime < 3.0)
            return;
        sceneShotTime = EditorApplication.timeSinceStartup;

        if (sceneShotStep == 0)
        {
            GrabSceneView(Folder + "/S23_Abs_Patch_Seg1_SceneView.png");
            SetSegments(10);
            sceneShotStep = 1;
        }
        else
        {
            GrabSceneView(Folder + "/S23_Abs_Patch_Seg10_SceneView.png");
            EditorApplication.update -= SceneShotUpdate;
            SceneView.lastActiveSceneView.maximized = false;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            Debug.Log("[S23_Abs] Scene 뷰 스크린샷 완료");
            if (quitAfterSceneShots)
                EditorApplication.Exit(0);
        }
    }

    static void GrabSceneView(string path)
    {
        SceneView sv = SceneView.lastActiveSceneView;
        // ReadScreenPixel은 창 위치와 같은 point 단위(화면 왼쪽 위 기준)로 읽음
        Rect r = sv.position;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        Color[] pixels = InternalEditorUtility.ReadScreenPixel(new Vector2(r.x, r.y), w, h);
        Texture2D image = new Texture2D(w, h, TextureFormat.RGB24, false);
        image.SetPixels(pixels);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        AssetDatabase.ImportAsset(path);
        Debug.Log($"[S23_Abs] Scene 뷰 저장: {path} ({w}x{h})");
    }

    // ───────────── 도우미 ─────────────
    static Transform Corner(Transform parent, string name, Vector3 localPos)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static Material LitMaterial(string name, Color color, float smoothness, CullMode cull)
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
        mat.SetFloat("_Cull", (float)cull);   // Off = Render Face: Both
        mat.doubleSidedGI = cull == CullMode.Off;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}

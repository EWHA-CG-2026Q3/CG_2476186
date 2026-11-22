using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;

// 메뉴 CG > S23 장면 만들기: S17_Landscape를 S23_Landscape로 복사하고
//  1) Spline Extrude 덩굴 줄기 (파빌리온 앞 오른쪽 기둥을 감고 올라감)
//  2) S23_BilinearPatch_Finish 나뭇잎 + 잎 텍스처(Base Color, Normal, Occlusion)
//  3) 평평한 Pavilion_Roof를 끄고 bilinear patch 캐노피(S23_CanopyPatch)로 교체
//  4) 캐노피 재질: Toon + Outline + VertexColor를 합친 S23_ToonOutline (Pass 2개, 재질 칸 1개)
// 다시 실행해도 됨: S23_Curves 묶음은 새로 만듦.
public static class S23SceneBuilder
{
    const string Folder = "Assets/S23";
    const string SourceScenePath = "Assets/S17/S17_Landscape.unity";
    const string ScenePath = Folder + "/S23_Landscape.unity";
    const string GroupName = "S23_Curves";

    // 기둥(앞 오른쪽 모서리)과 바닥 높이
    static readonly Vector3 PillarBase = new Vector3(2.42f, 0.86f, -1.12f);
    const float PillarTop = 4.05f;

    [MenuItem("CG/S23 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[S23] Play 모드를 끄고 실행하세요.");
            return;
        }

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty)
            {
                Debug.LogError("[S23] 지금 씬을 Ctrl+S로 저장한 뒤 다시 실행하세요.");
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
                AssetDatabase.CopyAsset(SourceScenePath, ScenePath);
            scene = EditorSceneManager.OpenScene(ScenePath);
        }

        // S17 실습 물체는 이 씬에서 꺼 둠
        GameObject s17 = GameObject.Find("S14_Props/S17_Texture");
        if (s17 != null)
            s17.SetActive(false);

        // 원래 평평한 지붕은 끄고 캐노피로 바꿈
        Transform roof = GameObject.Find("Pavilion")?.transform.Find("Pavilion_Roof");
        if (roof != null)
            roof.gameObject.SetActive(false);

        if (AssetDatabase.LoadAssetAtPath<Texture2D>(S23LeafTextures.BaseColorPath) == null)
            S23LeafTextures.Generate();

        GameObject old = GameObject.Find(GroupName);
        if (old != null)
            Object.DestroyImmediate(old);
        Transform group = new GameObject(GroupName).transform;

        SplineContainer vine = BuildVine(group);
        BuildLeaves(group, vine);
        BuildCanopy(group);
        BuildLight(group);
        SetMoonlight();
        BuildCameras(group);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[S23] 장면 구성 완료.");
    }

    // 배치 모드용: 장면 만들기 + Generate Lighting + 스크린샷 전부
    public static void BuildBakeAndCapture()
    {
        EditorSceneManager.OpenScene(SourceScenePath);
        Build();
        Lightmapping.Bake();
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        CaptureAll();
    }

    // 배치 모드용(빠른 확인): 굽기 없이 장면 만들기 + 스크린샷
    public static void BuildAndCapture()
    {
        EditorSceneManager.OpenScene(SourceScenePath);
        Build();
        CaptureAll();
    }

    // ───────────── 실습 1: Spline Extrude 덩굴 줄기 ─────────────
    static SplineContainer BuildVine(Transform group)
    {
        GameObject go = new GameObject("Vine_SplineExtrude");
        go.transform.SetParent(group, false);
        SplineContainer container = go.AddComponent<SplineContainer>();
        Spline spline = container.Spline;
        spline.Clear();

        // 기둥을 2바퀴 반 감고 올라간 뒤, 캐노피 모서리 쪽으로 고개를 내밂
        const float radius = 0.13f;
        const float turns = 2.6f;
        const int knotsPerTurn = 6;
        int count = Mathf.RoundToInt(turns * knotsPerTurn);
        for (int k = 0; k <= count; k++)
        {
            float t = (float)k / count;
            float angle = t * turns * Mathf.PI * 2f + 0.6f;
            float r = radius * (0.9f + 0.1f * Mathf.Sin(k * 1.7f));
            float y = Mathf.Lerp(PillarBase.y + 0.02f, PillarTop - 0.15f, t);
            spline.Add(new BezierKnot(new float3(PillarBase.x + Mathf.Cos(angle) * r, y, PillarBase.z + Mathf.Sin(angle) * r)), TangentMode.AutoSmooth);
        }
        spline.Add(new BezierKnot(new float3(PillarBase.x + 0.32f, PillarTop + 0.05f, PillarBase.z - 0.25f)), TangentMode.AutoSmooth);
        spline.Add(new BezierKnot(new float3(PillarBase.x + 0.48f, PillarTop - 0.12f, PillarBase.z - 0.42f)), TangentMode.AutoSmooth);
        spline.Add(new BezierKnot(new float3(PillarBase.x + 0.5f, PillarTop - 0.32f, PillarBase.z - 0.5f)), TangentMode.AutoSmooth);

        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = LitMaterial("Mat_S23_Vine", new Color(0.42f, 0.55f, 0.22f), 0.25f);
        SplineExtrude extrude = go.AddComponent<SplineExtrude>();
        extrude.Container = container;
        extrude.Radius = 0.025f;   // 줄기 굵기
        extrude.Sides = 10;        // 단면 다각형의 변 수
        extrude.SegmentsPerUnit = 12;
        extrude.Capped = true;     // 양 끝 막기
        extrude.Rebuild();
        return container;
    }

    // ───────────── 실습 2: bilinear patch 나뭇잎 ─────────────
    static void BuildLeaves(Transform group, SplineContainer vine)
    {
        Material leafMat = LeafMaterial();
        Transform leaves = new GameObject("Leaves_BilinearPatch").transform;
        leaves.SetParent(group, false);

        float[] ts = { 0.1f, 0.17f, 0.25f, 0.31f, 0.39f, 0.46f, 0.53f, 0.6f, 0.67f, 0.73f, 0.8f, 0.86f, 0.92f, 0.985f };
        for (int k = 0; k < ts.Length; k++)
        {
            Vector3 p = (Vector3)vine.EvaluatePosition(ts[k]);
            Vector3 tangent = ((Vector3)vine.EvaluateTangent(ts[k])).normalized;
            Vector3 outward = new Vector3(p.x - PillarBase.x, 0f, p.z - PillarBase.z);
            if (outward.sqrMagnitude < 1e-4f || k == ts.Length - 1)
                outward = Vector3.Cross(Vector3.up, tangent);
            outward.Normalize();

            // 잎은 바깥쪽으로 뻗고 위로 살짝 들림. 번갈아 좌우로 비틀어 자연스럽게
            float side = (k % 2 == 0) ? 1f : -1f;
            Vector3 dir = Quaternion.AngleAxis(side * 28f, Vector3.up) * outward;
            dir = (dir + Vector3.up * (0.45f + 0.1f * Mathf.Sin(k))).normalized;
            float size = Mathf.Lerp(0.85f, 1.15f, Mathf.PerlinNoise(k * 0.7f, 0.3f));
            BuildLeaf(leaves, $"Leaf_{k:00}", p + outward * 0.02f, dir, size, side, leafMat);
        }
    }

    // 실습 2의 순서 그대로: 빈 GameObject 4개(Corner00~11)를 잎 모양으로 배치 → 패치 스크립트에 연결
    static void BuildLeaf(Transform parent, string name, Vector3 basePos, Vector3 dir, float size, float side, Material mat)
    {
        GameObject leaf = new GameObject(name);
        leaf.transform.SetParent(parent, false);
        leaf.transform.position = basePos;
        leaf.transform.rotation = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, side * 50f);
        leaf.transform.localScale = Vector3.one * size;

        // 좌우(u)는 좁게, 위아래(v)는 길게. 끝쪽 두 모서리 높이를 다르게 해서 잎이 살짝 비틀리며 처짐
        const float w = 0.1f, len = 0.36f;
        Transform c00 = Corner(leaf.transform, "Corner00", new Vector3(-w, 0f, 0f));
        Transform c10 = Corner(leaf.transform, "Corner10", new Vector3(w, 0.01f, 0f));
        Transform c01 = Corner(leaf.transform, "Corner01", new Vector3(-w, -0.08f, len));
        Transform c11 = Corner(leaf.transform, "Corner11", new Vector3(w, -0.02f, len));

        leaf.AddComponent<MeshFilter>();
        MeshRenderer renderer = leaf.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = mat;
        S23_BilinearPatch_Finish patch = leaf.AddComponent<S23_BilinearPatch_Finish>();
        patch.corner00 = c00;
        patch.corner10 = c10;
        patch.corner01 = c01;
        patch.corner11 = c11;
        patch.uSegments = 4;
        patch.vSegments = 8;
        patch.BuildMesh();
    }

    // ───────────── 과제 4·5: 지붕을 캐노피로 + 합친 셰이더 ─────────────
    static void BuildCanopy(Transform group)
    {
        GameObject go = new GameObject("Canopy_BilinearPatch");
        go.transform.SetParent(group, false);

        // 원래 지붕 자리(x -2.67~2.59, z -1.42~4.79)보다 사방으로 넓게 처마를 내서 아래에서도 보이게 함.
        // (파빌리온 안쪽에는 나무 천장이 따로 있어서, 안에서는 처마 밑면이 보임)
        // 마주 보는 두 모서리는 높이고 나머지 둘은 낮춰서 말안장처럼 휜 천막 지붕이 됨
        Transform c00 = Corner(go.transform, "Corner00", new Vector3(-3.4f, 4.15f, -2.7f));
        Transform c10 = Corner(go.transform, "Corner10", new Vector3(3.4f, 5.6f, -2.7f));
        Transform c01 = Corner(go.transform, "Corner01", new Vector3(-3.4f, 5.6f, 5.6f));
        Transform c11 = Corner(go.transform, "Corner11", new Vector3(3.4f, 4.15f, 5.6f));

        go.AddComponent<MeshFilter>();
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        Material toonOutline = ShaderMaterial("Mat_S23_ToonOutline", "CG/S23_ToonOutline");
        toonOutline.SetFloat("_OutlineWidth", 0.06f);
        renderer.sharedMaterial = toonOutline;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        S23_CanopyPatch patch = go.AddComponent<S23_CanopyPatch>();
        patch.corner00 = c00;
        patch.corner10 = c10;
        patch.corner01 = c01;
        patch.corner11 = c11;
        patch.BuildMesh();

        // 비교용 세 재질 (과제 5-1: Mesh Renderer에 겹쳐 올려 볼 것)
        ShaderMaterial("Mat_S23_Toon", "CG/S23_Toon");
        ShaderMaterial("Mat_S23_Outline", "CG/S23_Outline").SetFloat("_OutlineWidth", 0.06f);
        ShaderMaterial("Mat_S23_VertexColor", "CG/S23_VertexColor");
    }

    static void BuildLight(Transform group)
    {
        // 밤 장면이라 덩굴 쪽이 어두워서 잎을 비출 작은 조명 하나
        GameObject go = new GameObject("Light_Vine");
        go.transform.SetParent(group, false);
        go.transform.position = PillarBase + new Vector3(0.8f, 1.7f, -1.0f);
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.9f, 0.75f);
        light.intensity = 10f;
        light.range = 5f;
        light.shadows = LightShadows.Soft;
    }

    // 원래 Directional Light는 위쪽(-90°)을 향해 꺼진 것처럼 쓰고 있어서 Toon 단계가 안 생김.
    // 이 씬에서는 위에서 비스듬히 내려오는 약한 푸른 달빛으로 돌려 둠
    static void SetMoonlight()
    {
        Light sun = GameObject.Find("Directional Light")?.GetComponent<Light>();
        if (sun == null)
            return;
        sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        sun.color = new Color(0.55f, 0.63f, 0.9f);
        sun.intensity = 0.35f;

        Camera main = GameObject.Find("Player")?.GetComponentInChildren<Camera>();
        if (main != null)
        {
            main.clearFlags = CameraClearFlags.SolidColor;
            main.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
        }
    }

    // ───────────── 스크린샷 ─────────────
    static void BuildCameras(Transform group)
    {
        ShotCamera(group, "S23_ShotCamera_Vine", PillarBase + new Vector3(1.6f, 1.3f, -2.6f), PillarBase + new Vector3(0f, 1.55f, 0f), 45f);
        ShotCamera(group, "S23_ShotCamera_Above", new Vector3(8.5f, 8.5f, -8.5f), new Vector3(0f, 3.6f, 1.4f), 42f);
        ShotCamera(group, "S23_ShotCamera_Below", new Vector3(-0.8f, 1.5f, -4.4f), new Vector3(0.9f, 4.7f, -1.6f), 62f);
    }

    [MenuItem("CG/S23 스크린샷 찍기")]
    public static void CaptureAll()
    {
        Transform group = GameObject.Find(GroupName)?.transform;
        if (group == null)
        {
            Debug.LogError("[S23] S23_Curves가 없습니다. 먼저 장면을 만드세요.");
            return;
        }
        RebuildMeshes(group);

        Capture(group, "S23_ShotCamera_Vine", Folder + "/S23_Vine_Leaves.png");
        Capture(group, "S23_ShotCamera_Above", Folder + "/S23_Canopy_Above.png");
        Capture(group, "S23_ShotCamera_Below", Folder + "/S23_Canopy_Below.png");

        // 과제 5-1: 세 재질을 Mesh Renderer에 겹쳐 올린 결과
        MeshRenderer canopy = group.Find("Canopy_BilinearPatch").GetComponent<MeshRenderer>();
        Material combined = canopy.sharedMaterial;
        canopy.sharedMaterials = new[]
        {
            AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Mat_S23_Toon.mat"),
            AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Mat_S23_Outline.mat"),
            AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Mat_S23_VertexColor.mat"),
        };
        Capture(group, "S23_ShotCamera_Above", Folder + "/S23_ThreeMaterials_Above.png");
        canopy.sharedMaterials = new[] { combined };
    }

    static void RebuildMeshes(Transform group)
    {
        foreach (SplineExtrude e in group.GetComponentsInChildren<SplineExtrude>())
            e.Rebuild();
        foreach (S23_BilinearPatch_Finish p in group.GetComponentsInChildren<S23_BilinearPatch_Finish>())
            p.BuildMesh();
        foreach (S23_CanopyPatch p in group.GetComponentsInChildren<S23_CanopyPatch>())
            p.BuildMesh();
    }

    static void ShotCamera(Transform group, string name, Vector3 position, Vector3 target, float fov)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(group, false);
        Camera cam = go.AddComponent<Camera>();
        // 달빛 방향을 바꾸면 하늘(Procedural Skybox)이 낮처럼 밝아져서, 스크린샷은 S17처럼 밤하늘 단색 배경
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.03f, 0.04f, 0.09f);
        cam.allowHDR = true;
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        go.transform.position = position;
        go.transform.LookAt(target);
        go.SetActive(false);
    }

    static void Capture(Transform group, string cameraName, string path)
    {
        GameObject go = group.Find(cameraName).gameObject;
        go.SetActive(true);
        Camera cam = go.GetComponent<Camera>();

        const int width = 1920, height = 1080;
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        rt.antiAliasing = 4;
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
        Debug.Log($"[S23] 스크린샷 저장: {path}");
    }

    // ───────────── 도우미 ─────────────
    static Transform Corner(Transform parent, string name, Vector3 localPos)
    {
        Transform t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = localPos;
        return t;
    }

    static Material LoadOrCreate(string name, Shader shader)
    {
        string path = $"{Folder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        return mat;
    }

    static Material ShaderMaterial(string name, string shaderName)
    {
        Material mat = LoadOrCreate(name, Shader.Find(shaderName));
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material LitMaterial(string name, Color color, float smoothness)
    {
        Material mat = LoadOrCreate(name, Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", color);
        mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 나뭇잎 재질: Base Map / Normal Map / Occlusion Map 연결, 잎 밖 투명 부분은 잘라냄, Render Face = Both
    static Material LeafMaterial()
    {
        Material mat = LoadOrCreate("Mat_S23_Leaf", Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", Color.white);
        mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(S23LeafTextures.BaseColorPath));
        mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(S23LeafTextures.NormalPath));
        mat.SetFloat("_BumpScale", 1f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(S23LeafTextures.OcclusionPath));
        mat.SetFloat("_OcclusionStrength", 1f);
        mat.EnableKeyword("_OCCLUSIONMAP");
        mat.SetFloat("_Smoothness", 0.35f);

        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.renderQueue = (int)RenderQueue.AlphaTest;

        mat.SetFloat("_Cull", (float)CullMode.Off); // Render Face: Both
        mat.doubleSidedGI = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }
}

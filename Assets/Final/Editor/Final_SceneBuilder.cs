using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Splines;
using UnityEngine.VFX;
using Object = UnityEngine.Object;

// 메뉴 CG > 기말 장면 만들기
// 중간 장면(Assets/Mid/Midterm_Pavilion.unity)을 Assets/Final/Final_StarWitchPavilion.unity로 새로 복사한 뒤
// 기말 요구 항목과 중간 갤러리 워크 코멘트 반영을 더함. 다시 실행하면 중간 장면에서 새로 복사해 처음부터 만듦.
//
//  [기말] 코드 메시        : 점술 도구 함 (Final_StarChestMesh) — 입구 안쪽 (C-197: 입구 주변 보조 소품)
//  [기말] ProBuilder 메시  : 청사초롱 (Cylinder → 정점 옮겨 배 불룩 → 위·아래 면 Extrude) — 처마 네 귀퉁이 (C-959)
//  [기말] ⑤ 조명 1         : 달빛 림 놋쇠 (Final_BrassRim) — 혼천의 고리
//  [기말] ⑤ 조명 2         : 비단 초롱 툰 (Final_LanternToon) — 청사초롱의 비단 면
//  [기말] ⑥ 카메라 경로    : 정자 관측 경로 (SplineContainer + Final_CameraTour)
//  [기말] ⑥ 곡면 메시      : 별자리 두루마리 (Final_ScrollSurface) — 깔개 위 (C-791, C-197: 천문도)
//  [기말] 심화: 데칼       : 입구 기둥의 부적 2장 + 입구 바닥의 별자리 원
//  [기말] 심화: 포스트프로세싱: Final_Profile (S28_Profile 복제 후 달밤에 맞게 조정)
//  [기말] 심화: VFX        : 별똥별 (Final_Meteor.vfx) — 점괘 때 거울이 밝아진 뒤 하늘을 가로지름 (C-666)
//  코멘트 반영: 푸른 달빛(C-791), 현대적으로 보이던 흰빛 길 조명 끔(C-405), 자수정 불빛도 점괘에 반응(C-807)
public static class Final_SceneBuilder
{
    const string Folder = "Assets/Final";
    const string MidScenePath = "Assets/Mid/Midterm_Pavilion.unity";
    public const string ScenePath = Folder + "/Final_StarWitchPavilion.unity";
    const string MatFolder = Folder + "/Materials";
    const string TexFolder = Folder + "/Textures";
    const string ShotFolder = Folder + "/Screenshots";
    const string S28ProfilePath = "Assets/S28/S28_Profile.asset";
    const string ProfilePath = Folder + "/Final_Profile.asset";
    const string MeteorPath = Folder + "/Final_Meteor.vfx";
    const string WoodTexPath = "Assets/ThirdParty/Textures/wood.png";

    // 중간 장면에서 잰 값: 입구(계단 쪽 트인 칸) 양쪽 기둥의 x (Mid_Props 기준)
    const float EntranceLeftX = -2.5f;
    const float EntranceRightX = 0.34f;

    public const string RootName = "Final_Props";
    public const string TourCameraName = "Final_TourCamera";

    // 이름표에 쓸 항목 이름 (보고서 2. 요구사항 점검표와 같게)
    public static readonly Dictionary<string, string> Labels = new Dictionary<string, string>();

    [MenuItem("CG/기말 장면 만들기")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[Final] Play 모드를 끄고 실행하세요.");
            return;
        }
        Labels.Clear();
        EnsureFolder(MatFolder);
        EnsureFolder(TexFolder);
        EnsureFolder(ShotFolder);

        // 장면: 중간 장면을 새로 복사
        if (SceneManager.GetActiveScene().path == ScenePath)
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(MidScenePath, ScenePath);
        Scene scene = EditorSceneManager.OpenScene(ScenePath);

        Transform props = GameObject.Find("Mid_Props").transform;
        Transform root = new GameObject(RootName).transform;
        root.SetPositionAndRotation(props.position, props.rotation);
        Physics.SyncTransforms();

        Bounds pav = PavilionBounds();
        float entrance = FindEntrance(props);
        Debug.Log($"[Final] 정자 bounds={pav}, 바닥 y={props.position.y:F3}, 입구 거리={entrance:F2}");

        // 중간 코멘트 반영 (장면 분위기)
        Moonlight(pav);
        GameObject glowPath = GameObject.Find("Mid_GlowPath");
        if (glowPath != null) glowPath.SetActive(false);   // C-405: 현대적으로 보이던 흰빛 길 조명

        // 요구 항목
        GameObject chest = BuildChest(root, props, entrance);
        GameObject scroll = BuildScroll(root, props);
        List<GameObject> lanterns = BuildLanterns(root, RoofBounds(pav), props.position.y);
        Material brass = ApplyBrass();
        (GameObject talisman, GameObject seal) = BuildDecals(root, props, entrance);
        BuildPostProcessing();
        VisualEffect meteors = BuildMeteors(root, props);
        Final_Divination divination = BuildDivination(root, meteors);
        Camera tour = BuildCameraTour(root, props, entrance, chest, scroll, lanterns[0], talisman, seal, meteors, pav);
        Final_CameraTour t = tour.GetComponent<Final_CameraTour>();
        t.divination = divination;
        // 거울에서 점괘를 친 뒤, 카메라가 하늘 자리에 닿고 0.8초 뒤에 별똥별이 오도록 (거울 빛은 그때까지 천천히 사그라듦)
        int mirrorStop = System.Array.FindIndex(t.stops, s => s.castDivination);
        float toSky = 0f;
        for (int i = mirrorStop; i < t.stops.Length - 2; i++) toSky += t.stops[i].hold + t.stops[i].travel;
        divination.meteorDelay = toSky + 0.8f - divination.gatherTime;
        divination.fadeTime = divination.meteorDelay + 1f;
        divination.interval = 30f;
        divination.autoCast = false;   // 점괘는 카메라 경로가 거울에 닿을 때(또는 Space 키)만
        Debug.Log($"[Final] 점괘 → 별똥별 {divination.gatherTime + divination.meteorDelay:F1}초 (하늘 자리 도착 {toSky:F1}초)");

        // 중간 요구 항목도 이름표 목록에 (보고서와 같은 이름)
        Labels["Mid_Armillary/Armillary_Root/Ring_Horizon"] = "[중간] ① 반복문 메시: 혼천의 고리 (토러스)";
        Labels["Mid_Armillary/Armillary_Root/Gimbal_Sky"] = "[중간] ④ 변환: 혼천의 3단 회전 (행렬)";
        Labels["Mid_Mirror/Mirror_Surface"] = "[중간] 추가 요소: ② 래스터화 블랙홀 거울";
        Labels["Mid_Constellation"] = "[중간] 추가 요소: ③ GL 별자리";
        AttachLabels();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Final] 장면 구성 완료:\n" + string.Join("\n", Labels.Select(kv => $"  {kv.Value}  ←  {kv.Key}")));
    }

    // ───────────────────────── 장면 측정 ─────────────────────────

    static Bounds PavilionBounds()
    {
        GameObject pavilion = SceneManager.GetActiveScene().GetRootGameObjects()
            .Where(g => g.name == "Pavilion" && g.GetComponentsInChildren<Renderer>().Length > 0)
            .OrderByDescending(g => g.GetComponentsInChildren<Renderer>().Length).FirstOrDefault();
        if (pavilion == null)
        {
            Debug.LogWarning("[Final] Pavilion을 찾지 못해 기본 크기를 씀");
            return new Bounds(new Vector3(0f, 2.5f, 0f), new Vector3(7f, 5f, 9f));
        }
        Renderer[] rs = pavilion.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // 지붕만의 bounds: 처마 귀퉁이를 찾는 데 씀 (정자 전체 bounds는 앞 마당과 계단까지 들어 있음)
    static Bounds RoofBounds(Bounds fallback)
    {
        GameObject roof = GameObject.Find("Pavilion_Roof");
        Renderer r = roof != null ? roof.GetComponentInChildren<Renderer>() : null;
        if (r == null) return fallback;
        Debug.Log($"[Final] 지붕 bounds={r.bounds}");
        return r.bounds;
    }

    // Mid_SceneBuilder와 같은 방법: 소품 중심에서 -z로 걸어가며 바닥이 꺼지는 거리
    static float FindEntrance(Transform props)
    {
        float floorY = props.position.y;
        for (float d = 0.5f; d < 8f; d += 0.05f)
        {
            float? y = GroundY(props.TransformPoint(new Vector3(-1f, 0f, -d)), floorY + 0.3f);
            if (y.HasValue && y.Value < floorY - 0.12f) return d;
        }
        return 2.5f;
    }

    static float? GroundY(Vector3 point, float maxY)
    {
        float? best = null;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(point.x, maxY + 20f, point.z), Vector3.down, 60f))
            if (!(h.collider is CharacterController) && h.point.y <= maxY && (!best.HasValue || h.point.y > best.Value))
                best = h.point.y;
        return best;
    }

    // ───────────────────────── 달빛 (C-791) ─────────────────────────
    static void Moonlight(Bounds pav)
    {
        Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        GameObject moon = GameObject.Find("Mid_Moon");
        if (sun == null) return;
        Debug.Log($"[Final] Directional Light 이전: rot={sun.transform.eulerAngles} color={sun.color} intensity={sun.intensity}");
        if (moon != null)
        {
            // 달은 정자 뒤 하늘에 있지만, 그 방향 그대로 비추면 정자 그림자가 앞 마당을 덮음
            // → 빛은 앞 왼쪽 높은 곳에서 들어오게 (입구 쪽 소품이 푸르게 보이도록)
            Vector3 dir = new Vector3(0.35f, -0.85f, 0.4f);
            sun.transform.rotation = Quaternion.LookRotation(dir.normalized);
        }
        sun.color = new Color(0.62f, 0.74f, 1f);
        sun.intensity = 0.9f;
        sun.shadows = LightShadows.Soft;
        Debug.Log($"[Final] Directional Light 이후(푸른 달빛): rot={sun.transform.eulerAngles} intensity={sun.intensity}");

        // 빛에 색이 생기면 Procedural 하늘이 낮처럼 밝아짐 → 노출을 낮추고 해 원반을 없앤 밤하늘 재질
        Material sky = ShaderMaterial("Mat_Final_NightSky", "Skybox/Procedural");
        sky.SetFloat("_SunDisk", 0f);
        sky.SetFloat("_AtmosphereThickness", 0.45f);
        sky.SetColor("_SkyTint", new Color(0.12f, 0.16f, 0.32f));
        sky.SetColor("_GroundColor", new Color(0.03f, 0.035f, 0.06f));
        sky.SetFloat("_Exposure", 0.09f);
        EditorUtility.SetDirty(sky);
        RenderSettings.skybox = sky;
        RenderSettings.ambientMode = AmbientMode.Trilight;              // 하늘·지평·땅 세 색으로 은은한 밤 주변광
        RenderSettings.ambientSkyColor = new Color(0.1f, 0.13f, 0.24f);
        RenderSettings.ambientEquatorColor = new Color(0.06f, 0.07f, 0.12f);
        RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.05f);
    }

    // ───────────────────────── [기말] 코드 메시: 점술 도구 함 ─────────────────────────
    static GameObject BuildChest(Transform root, Transform props, float entrance)
    {
        Material mat = ChestMaterial();
        Vector3 local = new Vector3(-1.55f, 0f, -2.1f);   // 앞 마당(데크) 왼쪽, 지붕 칸 입구 바로 앞
        Vector3 world = props.TransformPoint(local);
        float? y = GroundY(world, props.position.y + 0.05f);
        if (y.HasValue) world.y = y.Value;

        GameObject go = new GameObject("Final_StarChest");
        go.transform.SetParent(root, false);
        go.transform.position = world;
        go.transform.rotation = props.rotation * Quaternion.Euler(0f, 20f, 0f);
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        Final_StarChestMesh chest = go.AddComponent<Final_StarChestMesh>();
        chest.Build();
        Debug.Log($"[Final] 점술 도구 함: {world}, 삼각형 {chest.TriangleCount}개 (sides={chest.sides})");

        // 함 위에 자수정 원석 하나 (중간의 자수정 메시를 다시 씀: 장식)
        GameObject gem = new GameObject("Chest_Amethyst");
        gem.transform.SetParent(go.transform, false);
        gem.transform.localPosition = new Vector3(0f, chest.bodyHeight + chest.bandHeight + chest.lidHeight, 0f);
        gem.transform.localRotation = Quaternion.Euler(8f, 0f, -12f);
        gem.AddComponent<MeshFilter>();
        gem.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Mid/Mat_Mid_Amethyst.mat");
        Mid_CrystalMesh crystal = gem.AddComponent<Mid_CrystalMesh>();
        crystal.radius = 0.028f; crystal.bodyHeight = 0.06f; crystal.tipHeight = 0.035f;
        crystal.Build();

        // 자수정이 은은하게 함을 비춤 (C-807 자수정 반응과 같은 보랏빛)
        Light glow = new GameObject("Light_ChestGem").AddComponent<Light>();
        glow.transform.SetParent(go.transform, false);
        glow.transform.localPosition = new Vector3(0f, 0.35f, -0.25f);
        glow.type = LightType.Point;
        glow.color = new Color(0.85f, 0.6f, 1f);
        glow.intensity = 0.6f;
        glow.range = 1.2f;
        glow.shadows = LightShadows.None;

        Labels[Path(go)] = "[기말] 코드 메시: 점술 도구 함";
        return go;
    }

    static Material ChestMaterial()
    {
        (Texture2D baseMap, Texture2D normalMap, Texture2D occlusion) = ChestTextures();
        Material mat = Lit("Mat_Final_Chest", Color.white, 0f, 0.45f);
        mat.SetTexture("_BaseMap", baseMap);
        mat.SetTexture("_BumpMap", normalMap);
        mat.SetFloat("_BumpScale", 1.2f);
        mat.EnableKeyword("_NORMALMAP");
        mat.SetTexture("_OcclusionMap", occlusion);
        mat.SetFloat("_OcclusionStrength", 1f);
        mat.EnableKeyword("_OCCLUSIONMAP");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 함의 텍스처 3장: ThirdParty wood.png 결 위에 옻칠한 붉은 밤색 + 금선 격자(사방연속 무늬)를 새겨 넣음
    //   Base   : 나무 결 × 옻칠 색, 새긴 금선은 금색
    //   Height : 금선 자리가 움푹 팬 높이 → Normal(이웃 픽셀 높이 차)과 Occlusion(팬 곳일수록 어둡게)을 계산
    static (Texture2D, Texture2D, Texture2D) ChestTextures()
    {
        const int size = 512;
        Texture2D wood = new Texture2D(2, 2);
        wood.LoadImage(File.ReadAllBytes(WoodTexPath));
        float[] height = new float[size * size];
        Color[] baseCol = new Color[size * size];
        Color lacquer = new Color(0.62f, 0.2f, 0.12f);
        Color gold = new Color(0.86f, 0.66f, 0.3f);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (float)x / size, v = (float)y / size;
                Color w = wood.GetPixelBilinear(u * 2f, v * 2f);
                float grain = w.grayscale;
                // 사방연속 마름모 격자: |frac(u*4+v*4)-.5| 와 |frac(u*4-v*4)-.5| 가 0에 가까운 곳이 선
                float a = Mathf.Abs(Mathf.Repeat(u * 4f + v * 4f, 1f) - 0.5f);
                float b = Mathf.Abs(Mathf.Repeat(u * 4f - v * 4f, 1f) - 0.5f);
                float line = Mathf.Min(Mathf.Abs(a - 0.5f), Mathf.Abs(b - 0.5f));
                // 선 + 마름모 가운데의 작은 마름모(Max(a,b)가 0.06인 곳)
                float groove = Mathf.Clamp01(1f - line / 0.018f) + Mathf.Clamp01(1f - Mathf.Abs(Mathf.Max(a, b) - 0.08f) / 0.015f) * 0.8f;
                groove = Mathf.Clamp01(groove);
                height[y * size + x] = grain * 0.25f - groove * 0.9f;
                Color c = lacquer * (0.55f + grain * 0.9f);
                baseCol[y * size + x] = Color.Lerp(c, gold, groove);
            }
        }
        Object.DestroyImmediate(wood);

        Color[] normal = new Color[size * size];
        Color[] occ = new Color[size * size];
        float H(int x, int y) => height[((y + size) % size) * size + ((x + size) % size)];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                const float strength = 6f;
                float dx = (H(x + 1, y) - H(x - 1, y)) * strength;
                float dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                normal[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                // 주변보다 낮을수록(움푹 팬 곳) 어둡게
                float around = (H(x + 2, y) + H(x - 2, y) + H(x, y + 2) + H(x, y - 2)) * 0.25f;
                float cavity = Mathf.Clamp01((around - H(x, y)) * 2.2f);
                float o = Mathf.Clamp01(1f - cavity * 0.8f - Mathf.Clamp01(-H(x, y)) * 0.35f);
                occ[y * size + x] = new Color(o, o, o, 1f);
            }
        }
        return (SaveTexture("Tex_Final_Chest_Base", size, size, baseCol, TextureImporterType.Default, true),
                SaveTexture("Tex_Final_Chest_Normal", size, size, normal, TextureImporterType.NormalMap, false),
                SaveTexture("Tex_Final_Chest_Occlusion", size, size, occ, TextureImporterType.Default, false));
    }

    // ───────────────────────── [기말] ⑥ 곡면 메시: 별자리 두루마리 ─────────────────────────
    static GameObject BuildScroll(Transform root, Transform props)
    {
        Texture2D chart = StarChartTexture();
        Material front = Lit("Mat_Final_StarChart", Color.white, 0f, 0.15f);
        front.SetTexture("_BaseMap", chart);
        SetEmission(front, new Color(1f, 0.92f, 0.78f) * 0.18f);   // 달밤에도 그림이 읽히게 아주 약하게
        front.SetTexture("_EmissionMap", chart);
        Material back = Lit("Mat_Final_ScrollBack", new Color(0.78f, 0.7f, 0.55f), 0f, 0.1f);

        GameObject go = new GameObject("Final_StarScroll");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(-0.85f, 0.002f, -1.0f);   // 지붕 칸 입구 안쪽 바닥, 깔개 앞
        go.transform.localRotation = Quaternion.Euler(0f, -8f, 0f);
        go.AddComponent<MeshFilter>();
        go.AddComponent<MeshRenderer>().sharedMaterials = new[] { front, back };
        Final_ScrollSurface s = go.AddComponent<Final_ScrollSurface>();
        s.Build();
        Labels[Path(go)] = "[기말] ⑥ 곡면 메시: 별자리 두루마리";
        return go;
    }

    // 천문도: 한지 바탕 + 가운데 큰 원형 성도(동심원 3겹, 28수 경계선, 별과 붉은 별자리 선)
    //        + 왼쪽에 북두칠성, 오른쪽에 카시오페이아 (하늘에 GL로 그린 별자리와 같은 모양) + 세로 글줄
    static Texture2D StarChartTexture()
    {
        const int w = 1200, h = 400;
        Color paper = new Color(0.86f, 0.79f, 0.64f);
        Color ink = new Color(0.13f, 0.1f, 0.09f);
        Color red = new Color(0.66f, 0.13f, 0.08f);
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float fiber = Mathf.PerlinNoise(x * 0.05f, y * 0.4f) * 0.08f + Mathf.PerlinNoise(x * 0.01f, y * 0.01f) * 0.1f;
                float edge = Mathf.Min(Mathf.Min(x, w - 1 - x), Mathf.Min(y, h - 1 - y));
                float age = Mathf.Clamp01(1f - edge / 40f) * 0.25f;   // 가장자리가 누렇게 바램
                px[y * w + x] = paper * (0.9f + fiber) - new Color(0.05f, 0.08f, 0.12f) * age;
            }

        void Dot(float cx, float cy, float r, Color c)
        {
            for (int y = Mathf.Max(0, (int)(cy - r - 1)); y <= Mathf.Min(h - 1, (int)(cy + r + 1)); y++)
                for (int x = Mathf.Max(0, (int)(cx - r - 1)); x <= Mathf.Min(w - 1, (int)(cx + r + 1)); x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float a = Mathf.Clamp01(r + 0.5f - d);
                    px[y * w + x] = Color.Lerp(px[y * w + x], c, a);
                }
        }
        void Line(Vector2 a, Vector2 b, float r, Color c)
        {
            int n = Mathf.CeilToInt(Vector2.Distance(a, b));
            for (int i = 0; i <= n; i++)
            {
                Vector2 p = Vector2.Lerp(a, b, n == 0 ? 0f : (float)i / n);
                Dot(p.x, p.y, r, c);
            }
        }
        void Circle(Vector2 c0, float r, float t, Color c)
        {
            int n = Mathf.CeilToInt(2f * Mathf.PI * r);
            for (int i = 0; i < n; i++)
            {
                float a = 2f * Mathf.PI * i / n;
                Dot(c0.x + Mathf.Cos(a) * r, c0.y + Mathf.Sin(a) * r, t, c);
            }
        }

        // 테두리 두 줄
        for (int k = 0; k < 2; k++)
        {
            float m = 14 + k * 8;
            Line(new Vector2(m, m), new Vector2(w - m, m), 1.2f, ink);
            Line(new Vector2(m, h - m), new Vector2(w - m, h - m), 1.2f, ink);
            Line(new Vector2(m, m), new Vector2(m, h - m), 1.2f, ink);
            Line(new Vector2(w - m, m), new Vector2(w - m, h - m), 1.2f, ink);
        }

        // 가운데 원형 성도
        Vector2 center = new Vector2(w * 0.5f, h * 0.5f);
        float R = h * 0.42f;
        Circle(center, R, 1.6f, ink);
        Circle(center, R * 0.62f, 1.2f, red);     // 적도
        Circle(center, R * 0.28f, 1.2f, ink);     // 북극 가까운 원
        for (int i = 0; i < 28; i++)              // 28수 경계선
        {
            float a = 2f * Mathf.PI * i / 28f;
            Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Line(center + d * R * 0.28f, center + d * R, 0.7f, ink * 0.8f + paper * 0.2f);
        }
        System.Random rng = new System.Random(7);
        var stars = new List<Vector2>();
        for (int i = 0; i < 260; i++)
        {
            float a = (float)rng.NextDouble() * 2f * Mathf.PI;
            float r = Mathf.Sqrt((float)rng.NextDouble()) * R * 0.96f;
            Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            stars.Add(p);
            Dot(p.x, p.y, 1.2f + (float)rng.NextDouble() * 1.8f, ink);
        }
        for (int i = 0; i < 70; i++)   // 가까운 별끼리 붉은 선으로 이어 별자리
        {
            Vector2 a = stars[rng.Next(stars.Count)];
            Vector2 b = stars.Where(s => s != a).OrderBy(s => (s - a).sqrMagnitude).Skip(rng.Next(2)).First();
            Line(a, b, 0.7f, red);
        }

        // 왼쪽 북두칠성, 오른쪽 카시오페이아 (Mid_GLConstellation과 같은 모양)
        Vector2[] dipper = { new Vector2(-1.6f, 0.9f), new Vector2(-0.9f, 0.6f), new Vector2(-0.2f, 0.5f), new Vector2(0.4f, 0.1f), new Vector2(0.5f, -0.6f), new Vector2(1.5f, -0.6f), new Vector2(1.6f, 0.1f) };
        DrawFigure(dipper, new Vector2(w * 0.15f, h * 0.5f), 46f, new[] { (0, 1), (1, 2), (2, 3), (3, 4), (4, 5), (5, 6), (6, 3) });
        Vector2[] cass = { new Vector2(-2.4f, 0.6f), new Vector2(-1.2f, -0.5f), new Vector2(0f, 0.3f), new Vector2(1.1f, -0.7f), new Vector2(2.3f, 0.4f) };
        DrawFigure(cass, new Vector2(w * 0.85f, h * 0.5f), 34f, new[] { (0, 1), (1, 2), (2, 3), (3, 4) });
        void DrawFigure(Vector2[] pts, Vector2 at, float scale, (int, int)[] links)
        {
            foreach ((int a, int b) in links) Line(at + pts[a] * scale, at + pts[b] * scale, 1.1f, red);
            foreach (Vector2 p in pts) Dot(at.x + p.x * scale, at.y + p.y * scale, 4f, ink);
        }

        // 세로 글줄 (붓글씨 흉내): 양 끝에 짧은 획을 세로로 늘어놓음
        foreach (float colX in new[] { 50f, 70f, 90f, w - 90f, w - 70f, w - 50f })
            for (float y = h - 50; y > 60; y -= 16f)
                if (rng.NextDouble() < 0.8)
                {
                    float len = 4f + (float)rng.NextDouble() * 6f;
                    Line(new Vector2(colX - len * 0.5f, y), new Vector2(colX + len * 0.5f, y - (float)rng.NextDouble() * 4f), 1.1f, ink);
                }

        return SaveTexture("Tex_Final_StarChart", w, h, px, TextureImporterType.Default, true);
    }

    // ───────────────────────── [기말] ProBuilder 메시: 청사초롱 ─────────────────────────
    static List<GameObject> BuildLanterns(Transform root, Bounds roof, float floorY)
    {
        Material blue = Toon("Mat_Final_SilkBlue", new Color(0.16f, 0.32f, 0.85f));
        Material red = Toon("Mat_Final_SilkRed", new Color(0.85f, 0.14f, 0.12f));
        Material frame = Lit("Mat_Final_LanternFrame", new Color(0.12f, 0.07f, 0.05f), 0f, 0.5f);
        Material cord = Lit("Mat_Final_LanternCord", new Color(0.55f, 0.12f, 0.1f), 0f, 0.3f);

        Transform group = new GameObject("Final_Lanterns").transform;
        group.SetParent(root, false);
        var made = new List<GameObject>();
        int k = 0;
        // 처마 네 곳: 앞 처마의 두 칸 가운데, 왼쪽·오른쪽 처마의 가운데 (모서리는 기둥에 붙어 버려서 처마 선을 따라 옮김)
        Vector2[] spots =
        {
            new Vector2(-1.15f, roof.min.z + 0.12f), new Vector2(1.45f, roof.min.z + 0.12f),
            new Vector2(roof.min.x + 0.12f, roof.center.z + 0.6f), new Vector2(roof.max.x - 0.12f, roof.center.z + 0.6f),
        };
        foreach (Vector2 spot in spots)
        {
            // 위로 쏜 광선 중 바닥보다 2.4 m 넘게 높은 첫 면 = 처마 밑 (난간·벽 위 가로대는 건너뜀)
            Vector3 from = new Vector3(spot.x, floorY + 0.5f, spot.y);
            RaycastHit[] hits = Physics.RaycastAll(from, Vector3.up, 8f).Where(h => h.point.y > floorY + 2.4f).OrderBy(h => h.point.y).ToArray();
            bool found = hits.Length > 0;
            Vector3 hang = found ? hits[0].point : new Vector3(spot.x, roof.min.y, spot.y);
            string name = $"PB_Cheongsachorong_{k++}";
            ProBuilderMesh pb = BuildLantern(name, blue, red, frame);
            float top = 0.24f;   // 초롱 중심에서 손잡이 꼭대기까지
            const float drop = 0.35f;   // 처마 밑에서 늘어뜨린 길이
            pb.transform.SetParent(group, true);
            pb.transform.position = hang + Vector3.down * (drop + top);
            made.Add(pb.gameObject);

            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            c.name = "Cord";
            Object.DestroyImmediate(c.GetComponent<Collider>());
            c.transform.SetParent(pb.transform, false);
            c.transform.localPosition = new Vector3(0f, top + drop * 0.5f, 0f);
            c.transform.localScale = new Vector3(0.008f, drop * 0.5f, 0.008f);
            c.GetComponent<MeshRenderer>().sharedMaterial = cord;

            Light light = new GameObject("Light_Candle").AddComponent<Light>();
            light.transform.SetParent(pb.transform, false);
            light.type = LightType.Point;
            light.color = new Color(1f, 0.72f, 0.42f);
            light.intensity = 1.6f;
            light.range = 3.2f;
            light.shadows = LightShadows.None;
            Mid_GlowPulse pulse = light.gameObject.AddComponent<Mid_GlowPulse>();
            pulse.flicker = true; pulse.speed = 3f; pulse.amount = 0.15f; pulse.phase = k * 1.7f;
            Debug.Log($"[Final] {name}: 처마 밑 {hang} (찾음={found})");
        }
        Labels[Path(made[0])] = "[기말] ProBuilder 메시: 청사초롱";
        Labels[Path(made[1])] = "[기말] ⑤ 조명 2: 비단 초롱 툰 (Half Lambert, 단계 수 계산, 투과광)";
        return made;
    }

    // Cylinder(10각, 높이 0.3, 가운데 한 번 자름)
    //  1) 가운데 둘레 정점을 바깥으로 1.22배 옮김 → 배가 불룩한 초롱 몸통 (정점 옮기기)
    //  2) 윗면 Extrude 0.03 (위 테) → 안쪽으로 좁혀(inset) Extrude 0.06 위로 → 꼭대기를 더 좁힘 (손잡이 목)
    //  3) 아랫면 Extrude 0.03 (아래 테) → inset 후 Extrude 0.07 아래로 → 끝을 모음 (술 꼭지)
    //  4) 면마다 재질: 위쪽 비단 청색, 아래쪽 비단 홍색, 위·아래 테와 꼭지는 검은 옻칠 나무
    static ProBuilderMesh BuildLantern(string name, Material blue, Material red, Material frame)
    {
        const float radius = 0.13f, height = 0.3f;
        ProBuilderMesh pb = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 10, radius, height, 1, -1);
        pb.gameObject.name = name;
        foreach (Face f in pb.faces) { f.smoothingGroup = 0; f.submeshIndex = 0; }
        pb.ToMesh();

        // 1) 몸통 가운데 둘레를 바깥으로
        Vector3[] p = pb.positions.ToArray();
        for (int i = 0; i < p.Length; i++)
            if (Mathf.Abs(p[i].y) < 0.01f) { p[i].x *= 1.22f; p[i].z *= 1.22f; }
        pb.positions = p;

        float yTop = height * 0.5f, yBot = -height * 0.5f;
        // 2) 위
        Face[] up = pb.faces.Where(f => FaceNormal(pb, f).y > 0.9f).ToArray();
        pb.Extrude(up, ExtrudeMethod.FaceNormal, 0.03f);
        ScaleFaces(pb, up, 0.62f);
        pb.Extrude(up, ExtrudeMethod.FaceNormal, 0.06f);
        ScaleFaces(pb, up, 0.45f);
        // 3) 아래
        Face[] down = pb.faces.Where(f => FaceNormal(pb, f).y < -0.9f).ToArray();
        pb.Extrude(down, ExtrudeMethod.FaceNormal, 0.03f);
        ScaleFaces(pb, down, 0.6f);
        pb.Extrude(down, ExtrudeMethod.FaceNormal, 0.07f);
        ScaleFaces(pb, down, 0.25f);
        pb.ToMesh();

        // 4) 면마다 재질 (비단 옆면은 부드럽게)
        var silkBlue = new List<Face>(); var silkRed = new List<Face>(); var wood = new List<Face>();
        foreach (Face f in pb.faces)
        {
            Vector3 c = FaceCenter(pb, f);
            if (c.y > yTop - 0.001f || c.y < yBot + 0.001f) wood.Add(f);
            else if (c.y > 0f) { silkBlue.Add(f); f.smoothingGroup = 1; }
            else { silkRed.Add(f); f.smoothingGroup = 1; }
        }
        pb.GetComponent<MeshRenderer>().sharedMaterials = new[] { blue };
        pb.SetMaterial(silkBlue, blue);
        pb.SetMaterial(silkRed, red);
        pb.SetMaterial(wood, frame);
        pb.ToMesh();
        pb.Refresh();
        EditorUtility.SetDirty(pb);
        Mesh m = pb.GetComponent<MeshFilter>().sharedMesh;
        Debug.Log($"[Final] {name}: 면 {pb.faceCount}, 정점 {m.vertexCount}, 삼각형 {m.triangles.Length / 3}, 재질 칸 {pb.GetComponent<MeshRenderer>().sharedMaterials.Length}");
        return pb;
    }

    static void ScaleFaces(ProBuilderMesh pb, IEnumerable<Face> faces, float scale)
    {
        var shared = pb.sharedVertices;
        var lookup = new Dictionary<int, int>();
        for (int s = 0; s < shared.Count; s++) foreach (int i in shared[s]) lookup[i] = s;
        int[] idx = faces.SelectMany(f => f.distinctIndexes).Select(i => lookup[i]).Distinct().SelectMany(s => shared[s]).Distinct().ToArray();
        Vector3 center = Vector3.zero;
        foreach (int i in idx) center += pb.positions[i];
        center /= idx.Length;
        Vector3[] p = pb.positions.ToArray();
        foreach (int i in idx) { Vector3 d = p[i] - center; p[i] = center + new Vector3(d.x * scale, d.y, d.z * scale); }
        pb.positions = p;
    }

    static Vector3 FaceNormal(ProBuilderMesh pb, Face f)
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

    static Vector3 FaceCenter(ProBuilderMesh pb, Face f)
    {
        Vector3 c = Vector3.zero;
        foreach (int i in f.distinctIndexes) c += pb.positions[i];
        return c / f.distinctIndexes.Count;
    }

    // ───────────────────────── [기말] ⑤ 조명 1: 놋쇠 혼천의 ─────────────────────────
    static Material ApplyBrass()
    {
        Material old = AssetDatabase.LoadAssetAtPath<Material>("Assets/Mid/Mat_Mid_Brass.mat");
        Material mat = ShaderMaterial("Mat_Final_Brass", "CG/Final_BrassRim");
        mat.SetColor("_BaseColor", new Color(0.78f, 0.58f, 0.26f));
        mat.SetFloat("_Shininess", 96f);
        mat.SetFloat("_Ambient", 0.12f);
        mat.SetColor("_RimColor", new Color(0.55f, 0.7f, 1f));
        mat.SetFloat("_RimPower", 3f);
        mat.SetFloat("_RimStrength", 1.2f);
        EditorUtility.SetDirty(mat);
        int n = 0;
        foreach (Renderer r in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            Material[] ms = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < ms.Length; i++)
                if (ms[i] == old) { ms[i] = mat; changed = true; }
            if (changed) { r.sharedMaterials = ms; n++; }
        }
        Debug.Log($"[Final] 놋쇠 재질을 바꾼 렌더러 {n}개");
        Labels["Mid_Armillary/Armillary_Root/Gimbal_Sky/Ring_Equator"] = "[기말] ⑤ 조명 1: 달빛 림 놋쇠 (Blinn-Phong + 림 + 보조광)";
        return mat;
    }

    // ───────────────────────── [기말] 심화: 데칼 ─────────────────────────
    static (GameObject, GameObject) BuildDecals(Transform root, Transform props, float entrance)
    {
        Material talismanMat = DecalMaterial("Mat_Final_Decal_Talisman", TalismanTexture());
        Material sealMat = DecalMaterial("Mat_Final_Decal_StarSeal", SealTexture());
        Transform group = new GameObject("Final_Decals").transform;
        group.SetParent(root, false);

        // 입구 양쪽 기둥 앞면에 부적: 앞(-z)에서 기둥 쪽(+z)으로 광선을 쏴 기둥 면을 찾음
        GameObject first = null;
        int k = 0;
        foreach (float x in new[] { EntranceLeftX, EntranceRightX })
        {
            Vector3 from = props.TransformPoint(new Vector3(x, 1.5f, -6f));
            RaycastHit best = default;
            bool hitAny = false;
            for (float dx = -0.25f; dx <= 0.25f && !hitAny; dx += 0.05f)
            {
                if (Physics.Raycast(from + props.right * dx, props.forward, out RaycastHit hit, 6f) && hit.point.y > props.position.y + 0.5f)
                {
                    best = hit; hitAny = true;
                }
            }
            if (!hitAny)
            {
                Debug.LogWarning($"[Final] x={x} 기둥을 찾지 못해 부적을 두지 않음");
                continue;
            }
            GameObject d = new GameObject($"Decal_Talisman_{k++}");
            d.transform.SetParent(group, true);
            d.transform.rotation = Quaternion.LookRotation(-best.normal, Vector3.up);
            d.transform.position = best.point - d.transform.forward * 0.1f;
            DecalProjector proj = d.AddComponent<DecalProjector>();
            proj.material = talismanMat;
            proj.size = new Vector3(0.2f, 0.42f, 0.3f);
            proj.pivot = new Vector3(0f, 0f, 0.15f);
            Debug.Log($"[Final] 부적 데칼: {best.collider.name} {best.point}");
            if (first == null) first = d;
        }

        // 계단 위 앞 마당 바닥의 별자리 원: 위에서 아래로 비춤
        Vector3 sealPos = props.TransformPoint(new Vector3(-1.35f, 0f, -4.2f));   // 계단을 올라선 앞 마당 바닥
        float? y = GroundY(sealPos, props.position.y + 0.05f);
        if (y.HasValue) sealPos.y = y.Value;
        GameObject seal = new GameObject("Decal_StarSeal");
        seal.transform.SetParent(group, true);
        seal.transform.SetPositionAndRotation(sealPos + Vector3.up * 0.2f, Quaternion.LookRotation(Vector3.down, props.forward));
        DecalProjector sp = seal.AddComponent<DecalProjector>();
        sp.material = sealMat;
        sp.size = new Vector3(1.1f, 1.1f, 0.5f);
        sp.pivot = new Vector3(0f, 0f, 0.25f);

        GameObject label = first != null ? first : seal;
        Labels[Path(label)] = "[기말] 심화: 데칼: 기둥의 부적과 입구 바닥의 별자리 원";
        return (first, seal);
    }

    static Material DecalMaterial(string name, Texture2D tex)
    {
        string path = $"{MatFolder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Shader Graphs/Decal"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetTexture("Base_Map", tex);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 부적: 누런 괴황지 + 붉은 테두리 + 가운데 원과 북두칠성, 획 몇 개. 바깥은 투명
    static Texture2D TalismanTexture()
    {
        const int w = 256, h = 512;
        Color paper = new Color(0.93f, 0.76f, 0.22f, 1f);
        Color red = new Color(0.72f, 0.06f, 0.04f, 1f);
        Color[] px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float jag = Mathf.PerlinNoise(x * 0.15f, y * 0.15f) * 6f;
                bool inside = x > 10 + jag && x < w - 10 - jag && y > 10 + jag && y < h - 10 - jag;
                float fiber = Mathf.PerlinNoise(x * 0.08f, y * 0.5f) * 0.12f;
                px[y * w + x] = inside ? paper * (0.92f + fiber) : new Color(0, 0, 0, 0);
                px[y * w + x].a = inside ? 1f : 0f;
            }
        void Dot(float cx, float cy, float r)
        {
            for (int y = Mathf.Max(0, (int)(cy - r - 1)); y <= Mathf.Min(h - 1, (int)(cy + r + 1)); y++)
                for (int x = Mathf.Max(0, (int)(cx - r - 1)); x <= Mathf.Min(w - 1, (int)(cx + r + 1)); x++)
                {
                    float a = Mathf.Clamp01(r + 0.5f - Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)));
                    if (a > 0f && px[y * w + x].a > 0f) { float al = px[y * w + x].a; px[y * w + x] = Color.Lerp(px[y * w + x], red, a); px[y * w + x].a = al; }
                }
        }
        void Line(float x0, float y0, float x1, float y1, float r)
        {
            int n = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)));
            for (int i = 0; i <= n; i++) Dot(Mathf.Lerp(x0, x1, (float)i / n), Mathf.Lerp(y0, y1, (float)i / n), r * (0.8f + 0.4f * Mathf.Sin(i * 0.2f)));
        }
        // 테두리
        Line(26, 26, w - 26, 26, 3); Line(26, h - 26, w - 26, h - 26, 3); Line(26, 26, 26, h - 26, 3); Line(w - 26, 26, w - 26, h - 26, 3);
        // 머리: 원 + 가운데 점
        for (int i = 0; i < 90; i++) { float a = i / 90f * Mathf.PI * 2f; Dot(w * 0.5f + Mathf.Cos(a) * 46, h - 95 + Mathf.Sin(a) * 46, 4); }
        Dot(w * 0.5f, h - 95, 10);
        // 몸통: 세로 획과 가로 획 셋, 아래로 갈수록 휘어짐
        Line(w * 0.5f, h - 150, w * 0.5f, 70, 6);
        for (int i = 0; i < 3; i++) { float yy = h - 190 - i * 55; Line(w * 0.25f, yy, w * 0.75f, yy - 10, 5); }
        Line(w * 0.3f, 120, w * 0.5f, 70, 5); Line(w * 0.7f, 120, w * 0.5f, 70, 5);
        // 북두칠성 일곱 점
        Vector2[] dipper = { new Vector2(-1.6f, 0.9f), new Vector2(-0.9f, 0.6f), new Vector2(-0.2f, 0.5f), new Vector2(0.4f, 0.1f), new Vector2(0.5f, -0.6f), new Vector2(1.5f, -0.6f), new Vector2(1.6f, 0.1f) };
        foreach (Vector2 d in dipper) Dot(w * 0.5f + d.x * 34f, 175 + d.y * 34f, 6);
        return SaveTexture("Tex_Final_Talisman", w, h, px, TextureImporterType.Default, true, true);
    }

    // 바닥 별자리 원: 금빛 선(원 두 겹, 팔방 별, 28수 눈금), 나머지는 투명
    static Texture2D SealTexture()
    {
        const int s = 512;
        Color gold = new Color(0.9f, 0.72f, 0.36f, 1f);
        Color[] px = new Color[s * s];
        float half = s * 0.5f;
        var star = new List<(Vector2, Vector2)>();
        for (int t = 0; t < 2; t++)
            for (int i = 0; i < 4; i++)
            {
                float a0 = Mathf.PI / 4f * t + i * Mathf.PI / 2f, a1 = a0 + Mathf.PI / 2f;
                star.Add((new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * 0.78f, new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * 0.78f));
            }
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                Vector2 p = new Vector2((x - half) / half, (y - half) / half);
                float r = p.magnitude, px1 = 1f / half;
                float a = 0f;
                if (Mathf.Abs(r - 0.95f) < 2.5f * px1 || Mathf.Abs(r - 0.82f) < 1.6f * px1 || Mathf.Abs(r - 0.3f) < 1.6f * px1) a = 1f;
                float ang = Mathf.Atan2(p.y, p.x);
                float sector = Mathf.Repeat(ang / (2f * Mathf.PI) * 28f, 1f);
                if (r > 0.83f && r < 0.94f && (sector < 0.05f || sector > 0.95f)) a = 1f;
                foreach ((Vector2 a0, Vector2 a1) in star)
                {
                    Vector2 ab = a1 - a0;
                    float tt = Mathf.Clamp01(Vector2.Dot(p - a0, ab) / ab.sqrMagnitude);
                    if (Vector2.Distance(p, a0 + ab * tt) < 1.4f * px1) a = 1f;
                }
                if (r > 1f) a = 0f;
                Color c = gold; c.a = a * 0.85f;
                px[y * s + x] = c;
            }
        return SaveTexture("Tex_Final_StarSeal", s, s, px, TextureImporterType.Default, true, true);
    }

    // ───────────────────────── [기말] 심화: 포스트프로세싱 ─────────────────────────
    // S28_Profile을 복제해 Final_Profile로 만들고, 달밤 정자에 맞게 값을 바꿈
    static void BuildPostProcessing()
    {
        AssetDatabase.DeleteAsset(ProfilePath);
        AssetDatabase.CopyAsset(S28ProfilePath, ProfilePath);
        VolumeProfile p = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);

        if (p.TryGet(out Bloom bloom)) { bloom.threshold.Override(0.9f); bloom.intensity.Override(1.3f); bloom.tint.Override(new Color(0.85f, 0.9f, 1f)); }
        if (p.TryGet(out ColorAdjustments color))
        {
            color.postExposure.Override(0.7f);
            color.contrast.Override(22f);
            color.colorFilter.Override(new Color(0.84f, 0.88f, 1f));   // 푸른 달밤
            color.saturation.Override(5f);                              // 청사초롱의 청·홍이 살도록 채도를 되살림
        }
        if (p.TryGet(out Vignette vignette))
        {
            vignette.intensity.Override(0.42f);
            vignette.smoothness.Override(0.5f);
            vignette.color.Override(new Color(0.03f, 0.03f, 0.1f));   // 검정 대신 남색으로 가장자리를 가라앉힘
        }
        if (p.TryGet(out SplitToning split))
        {
            split.shadows.Override(new Color(0.25f, 0.33f, 0.62f));    // 그늘은 쪽빛
            split.highlights.Override(new Color(1f, 0.75f, 0.45f));    // 초롱·촛불 빛은 금빛
            split.balance.Override(-20f);
        }
        if (p.TryGet(out WhiteBalance wb)) { wb.temperature.Override(-12f); wb.tint.Override(6f); }
        if (p.TryGet(out DepthOfField dof))
        {
            dof.mode.Override(DepthOfFieldMode.Gaussian);
            dof.gaussianStart.Override(14f);     // 정자 안은 또렷하게, 먼 산과 하늘만 흐리게
            dof.gaussianEnd.Override(40f);
            dof.gaussianMaxRadius.Override(0.8f);
        }
        if (p.TryGet(out FilmGrain grain)) grain.intensity.Override(0.18f);
        if (p.TryGet(out ChromaticAberration ca)) ca.active = false;    // 별이 번져 보여서 끔
        if (p.TryGet(out MotionBlur blur)) blur.active = false;         // 카메라 경로가 흐려져서 끔
        p.isDirty = true;
        EditorUtility.SetDirty(p);
        foreach (VolumeComponent c in p.components) EditorUtility.SetDirty(c);
        AssetDatabase.SaveAssets();

        Volume global = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(v => v.isGlobal);
        if (global == null)
        {
            global = new GameObject("Global Volume").AddComponent<Volume>();
            global.isGlobal = true;
        }
        global.enabled = true;
        global.weight = 1f;
        global.sharedProfile = p;
        Labels[Path(global.gameObject)] = "[기말] 심화: 포스트프로세싱: Final_Profile (달밤 색보정, 남색 비네트, 쪽빛·금빛 Split Toning)";
    }

    // ───────────────────────── [기말] 심화: VFX 별똥별 ─────────────────────────
    static VisualEffect BuildMeteors(Transform root, Transform props)
    {
        VisualEffectAsset asset = Final_MeteorBuilder.Build(MeteorPath);
        GameObject go = new GameObject("Final_Meteors");
        go.transform.SetParent(root, false);
        go.transform.localPosition = new Vector3(4f, 13f, 14f);   // 북두칠성과 카시오페이아 사이 하늘
        VisualEffect vfx = go.AddComponent<VisualEffect>();
        vfx.visualEffectAsset = asset;
        vfx.initialEventName = "";   // 처음엔 터지지 않음: 점괘 때만
        Labels[Path(go)] = "[기말] 심화: VFX: 점괘 때 하늘을 가로지르는 별똥별";
        return vfx;
    }

    // C-666: 점괘 → 거울이 밝아진 뒤 별똥별 / C-807: 자수정 불빛도 함께
    static Final_Divination BuildDivination(Transform root, VisualEffect meteors)
    {
        GameObject go = new GameObject("Final_Divination");
        go.transform.SetParent(root, false);
        Final_Divination d = go.AddComponent<Final_Divination>();
        d.mirror = GameObject.Find("Mid_Mirror")?.transform.Find("Mirror_Surface")?.GetComponent<Renderer>();
        d.crystalLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "Light_Amethyst").ToArray();
        d.meteors = meteors;
        Debug.Log($"[Final] 점괘: 거울={(d.mirror != null)}, 자수정 불빛 {d.crystalLights.Length}개");
        return d;
    }

    // ───────────────────────── [기말] ⑥ 카메라 경로 ─────────────────────────
    static Camera BuildCameraTour(Transform root, Transform props, float entrance, GameObject chest, GameObject scroll, GameObject lantern,
                                  GameObject talisman, GameObject seal, VisualEffect meteors, Bounds pav)
    {
        Transform armillary = GameObject.Find("Mid_Armillary").transform;
        Transform mirror = GameObject.Find("Mid_Mirror").transform;
        Transform sky = GameObject.Find("Mid_Constellation_Cygnus")?.transform ?? meteors.transform;
        Vector3 P(float x, float y, float z) => props.TransformPoint(new Vector3(x, y, z));
        float e = entrance;

        // 경로의 제어점 (정자 앞 먼 곳 → 입구 → 안 → 입구 → 오른쪽 바깥에서 하늘 → 높은 곳에서 전경)
        Vector3[] knots =
        {
            P(-5.5f, 1.7f, -12.5f),   // 0 정자 앞 왼쪽 먼 곳: 전경
            P(-2.6f, 1.6f, -7.2f),    // 1 계단 앞: 계단 위 별자리 원 데칼
            P(-0.6f, 1.45f, -3.6f),   // 2 앞 마당: 점술 도구 함, 기둥의 부적
            P(-1.9f, 1.75f, -2.3f),   // 3 처마 아래: 청사초롱
            P(-0.4f, 1.35f, -1.75f),  // 4 지붕 칸 입구: 두루마리
            P(-0.3f, 1.5f, -0.55f),   // 5 테이블 앞: 혼천의
            P(0.15f, 1.45f, -0.35f),  // 6 거울 쪽으로 돌아봄 (점괘)
            P(-0.5f, 1.6f, -3.4f),    // 7 앞 마당으로 나옴
            P(2.8f, 1.3f, -9.8f),     // 8 정자 앞 오른쪽 낮은 곳: 하늘의 별자리와 별똥별
            P(7.5f, 5.8f, -15f),      // 9 높은 곳에서 전경: 포스트프로세싱
        };

        GameObject pathGo = new GameObject("Final_CameraPath");
        pathGo.transform.SetParent(root, false);
        pathGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        pathGo.transform.SetParent(root, true);
        SplineContainer container = pathGo.AddComponent<SplineContainer>();
        Spline spline = container.Spline;
        spline.Clear();
        foreach (Vector3 k in knots)
            spline.Add(new BezierKnot((float3)pathGo.transform.InverseTransformPoint(k)), TangentMode.AutoSmooth);
        float KnotT(int i) => SplineUtility.ConvertIndexUnit(spline, i, PathIndexUnit.Knot, PathIndexUnit.Normalized);

        Transform center = new GameObject("Look_PavilionCenter").transform;
        center.SetParent(pathGo.transform, false);
        center.position = new Vector3(pav.center.x, props.position.y + 1.2f, pav.center.z);

        Final_CameraTour.Stop S(string label, int knot, Transform target, Vector3 offset, float hold, float travel, bool cast = false)
            => new Final_CameraTour.Stop { label = label, t = KnotT(knot), target = target, targetOffset = offset, hold = hold, travel = travel, castDivination = cast };

        GameObject camGo = new GameObject(TourCameraName);
        camGo.transform.SetParent(root, true);
        Camera cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 55f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 500f;
        cam.depth = 10f;   // Player 카메라 위에 그림
        cam.allowHDR = true;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        Final_CameraTour tour = camGo.AddComponent<Final_CameraTour>();
        tour.path = container;
        tour.stops = new[]
        {
            S("전경", 0, center, Vector3.zero, 2.5f, 4.5f),
            S("데칼: 별자리 원", 1, seal.transform, Vector3.zero, 2f, 3.5f),
            S("코드 메시: 점술 도구 함, 데칼: 부적", 2, chest.transform, new Vector3(0f, 0.12f, 0f), 2.5f, 2.5f),
            S("ProBuilder 메시·조명 2: 청사초롱", 3, lantern.transform, Vector3.zero, 2.5f, 3f),
            S("곡면 메시: 두루마리", 4, scroll.transform, Vector3.zero, 2.5f, 2.5f),
            S("혼천의: 반복문 메시·변환·조명 1", 5, armillary, new Vector3(0f, 1.25f, 0f), 3f, 2.5f),
            S("거울: 래스터화, 점괘", 6, mirror, new Vector3(0f, 1.25f, 0f), 3.5f, 3f, true),
            S("앞 마당으로", 7, chest.transform, new Vector3(0f, 0.5f, 0f), 0f, 3f),
            S("하늘: GL 별자리·별똥별 VFX", 8, sky, new Vector3(0f, -1.5f, 0f), 5f, 6f),
            S("전경: 포스트프로세싱", 9, center, Vector3.zero, 4f, 1f),
        };
        tour.Apply(0f, true);
        Labels[Path(pathGo)] = $"[기말] ⑥ 카메라 경로: 정자 관측 경로 (Spline 제어점 {knots.Length}개)";
        Debug.Log($"[Final] 카메라 경로: 제어점 {spline.Count}개, 길이 {spline.GetLength():F1} m, 한 바퀴 {tour.TotalDuration:F1}초");
        return cam;
    }

    // ───────────────────────── 도우미 ─────────────────────────

    // ───────────────────────── S30 이름표 (FinalLabel) ─────────────────────────
    // Labels 목록의 오브젝트마다 FinalLabel을 붙이고, 오브젝트 바로 위에 뜨도록 offset을 정함
    // 같은 자리에 여러 개면(혼천의) 0.22 m씩 위로 쌓음
    static void AttachLabels()
    {
        var used = new List<Vector3>();
        foreach (var kv in Labels)
        {
            GameObject go = FindPath(kv.Key);
            if (go == null) { Debug.LogWarning($"[Final] 이름표 대상 없음: {kv.Key}"); continue; }
            Vector3 anchor = LabelAnchor(go);
            // 가까이 있는 이름표(가로 0.5 m 안, 세로 0.22 m 안)와 겹치면 그 위로 올림
            bool moved = true;
            while (moved)
            {
                moved = false;
                foreach (Vector3 u in used)
                {
                    Vector2 d = new Vector2(u.x - anchor.x, u.z - anchor.z);
                    if (d.magnitude < 0.5f && Mathf.Abs(u.y - anchor.y) < 0.22f) { anchor.y = u.y + 0.22f; moved = true; }
                }
            }
            used.Add(anchor);

            foreach (FinalLabel old in go.GetComponents<FinalLabel>()) Object.DestroyImmediate(old);
            FinalLabel tag = go.AddComponent<FinalLabel>();
            var so = new SerializedObject(tag);
            so.FindProperty("label").stringValue = kv.Value;
            so.FindProperty("offset").vector3Value = anchor - go.transform.position;
            so.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log($"[Final] 이름표 {kv.Value} @ {anchor}");
        }
    }

    // 이름표를 띄울 자리: 메시 위 12 cm, 경로는 입구 쪽 구간 위, 별자리는 첫 별자리 아래, 볼륨은 정자 처마 밑
    static Vector3 LabelAnchor(GameObject go)
    {
        if (go.TryGetComponent(out SplineContainer path))
            return (Vector3)path.EvaluatePosition(0.12f) + Vector3.up * 0.35f;
        if (go.TryGetComponent(out Volume _))   // 화면 전체에 걸리는 효과라 앞 처마 가운데 밑에 띄움
        {
            Transform props = GameObject.Find("Mid_Props").transform;
            return props.TransformPoint(new Vector3(0.15f, 2.5f, -1.3f));
        }
        Mid_GLConstellation sky = go.GetComponentInChildren<Mid_GLConstellation>();
        if (sky != null && sky.stars.Length > 0)
        {
            Vector3 c = Vector3.zero; float low = float.MaxValue;
            foreach (Vector3 st in sky.stars) { Vector3 w = sky.transform.TransformPoint(st); c += w; low = Mathf.Min(low, w.y); }
            c /= sky.stars.Length;
            return new Vector3(c.x, low - 0.8f, c.z);
        }
        if (go.TryGetComponent(out DecalProjector decal))
            return go.transform.position + Vector3.up * (decal.size.y * 0.5f + 0.12f);
        Renderer[] rs = go.GetComponentsInChildren<Renderer>().Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return go.transform.position + Vector3.up * 0.3f;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return new Vector3(b.center.x, b.max.y + 0.12f, b.center.z);
    }

    static GameObject FindPath(string path)
    {
        string[] parts = path.Split('/');
        // 맨 위 오브젝트가 아니어도 됨 (중간 소품은 Mid_Props 아래에 있음): 이름이 맞는 오브젝트에서 경로를 따라 내려감
        foreach (Transform start in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(x => x.name == parts[0]))
        {
            Transform t = start;
            for (int i = 1; i < parts.Length && t != null; i++) t = t.Find(parts[i]);
            if (t != null) return t.gameObject;
        }
        return null;
    }

    public static string Path(GameObject go)
    {
        var names = new List<string>();
        for (Transform t = go.transform; t != null; t = t.parent) names.Insert(0, t.name);
        return string.Join("/", names);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    static Texture2D SaveTexture(string name, int w, int h, Color[] px, TextureImporterType type, bool sRGB, bool alpha = false)
    {
        string path = $"{TexFolder}/{name}.png";
        Texture2D tex = new Texture2D(w, h, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = type;
        imp.sRGBTexture = type == TextureImporterType.NormalMap ? false : sRGB;
        imp.alphaIsTransparency = alpha;
        imp.wrapMode = alpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material Lit(string name, Color baseColor, float metallic, float smoothness)
    {
        Material mat = ShaderMaterial(name, "Universal Render Pipeline/Lit");
        mat.SetColor("_BaseColor", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Toon(string name, Color silk)
    {
        Material mat = ShaderMaterial(name, "CG/Final_LanternToon");
        mat.SetColor("_BaseColor", silk);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material ShaderMaterial(string name, string shaderName)
    {
        string path = $"{MatFolder}/{name}.mat";
        Shader shader = Shader.Find(shaderName);
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader) mat.shader = shader;
        return mat;
    }

    static void SetEmission(Material mat, Color color)
    {
        mat.EnableKeyword("_EMISSION");
        mat.SetColor("_EmissionColor", color);
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(mat);
    }
}

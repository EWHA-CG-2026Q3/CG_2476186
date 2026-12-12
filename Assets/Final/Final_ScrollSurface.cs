// Final_ScrollSurface.cs
// 기말 프로젝트 / [기말] ⑥ 곡면 메시: 별자리 두루마리
// 바닥에 펼쳐 둔 천문도 두루마리. 가운데는 평평하고, 양 끝은 안쪽으로 말려 들어가는 나선이 됨.
//   단면 곡선 C(s): 가운데 평평한 길이 flatLength + 양 끝의 아르키메데스 나선 r(φ) = curlRadius - k·φ
//   곡면 S(s, w) = C(s) + w·(폭 방향), 단 말린 반지름은 폭 방향 위치 w에 따라 조금씩 달라짐(가운데가 더 볼록)
//   → 한 방향(s)으로는 나선, 다른 방향(w)으로는 반지름이 바뀌는, 두 방향 모두 휜 곡면
// 수업 곡면(S23 bilinear patch: 네 모서리 점 사이를 선형 보간)과 달리, 곡선 자체를 삼각함수와 나선 식으로 계산함.
// unroll을 바꾸면 두루마리가 펼쳐지거나 말리고, Play 중에는 breathe만큼 숨 쉬듯 조금씩 펼쳐졌다 말림(제어 값이 시간에 따라 움직임).
// 앞면(서브메시 0)은 천문도, 뒷면(서브메시 1)은 한지 뒷면.
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Final_ScrollSurface : MonoBehaviour
{
    [Header("종이 크기")]
    [Min(0.05f)] public float paperLength = 1.3f;    // 다 펼쳤을 때의 길이 (말린 부분 포함)
    [Min(0.05f)] public float paperWidth = 0.42f;

    [Header("말린 끝 (나선)")]
    [Min(0.005f)] public float curlRadius = 0.045f;  // 바깥 첫 바퀴의 반지름
    [Range(0.2f, 4f)] public float curlTurns = 1.6f;  // 한쪽 끝이 감긴 바퀴 수
    [Range(0f, 0.9f)] public float curlTighten = 0.55f; // 한 바퀴 돌 때마다 반지름이 줄어드는 비율
    [Range(0f, 0.5f)] public float bulge = 0.15f;      // 폭 가운데에서 말린 반지름이 커지는 비율
    [Range(0.2f, 1f)] public float unroll = 0.62f;     // 펼친 비율: 나머지 길이가 양 끝에 반씩 감김

    [Header("Play 중 숨 쉬듯 펼쳐짐")]
    [Range(0f, 0.2f)] public float breathe = 0.03f;
    public float breatheSpeed = 0.6f;

    [Header("나눈 수")]
    [Range(4, 200)] public int lengthSegments = 120;
    [Range(1, 40)] public int widthSegments = 10;
    [Min(0.0001f)] public float thickness = 0.0015f;

    Mesh mesh;
    float lastUnroll = -1f;

    void OnEnable() => Build();
    void OnValidate() { if (mesh != null) Build(); }

    void Update()
    {
        if (!Application.isPlaying || breathe <= 0f) return;
        float u = Mathf.Clamp(unroll + Mathf.Sin(Time.time * breatheSpeed) * breathe, 0.2f, 1f);
        if (Mathf.Abs(u - lastUnroll) > 0.0005f) Build(u);
    }

    public void Build() => Build(unroll);

    // 길이 방향 위치 s (0 ~ paperLength, 가운데가 paperLength/2)와 폭 방향 비율 w (0~1)에서 종이 위의 점
    Vector3 Point(float s, float w, float flat, out Vector3 up)
    {
        float half = flat * 0.5f;
        float x = s - paperLength * 0.5f;              // 가운데를 0으로
        float z = (w - 0.5f) * paperWidth;
        float side = Mathf.Sign(x);
        float over = Mathf.Abs(x) - half;              // 평평한 부분 끝에서 얼마나 더 갔나 (말린 길이)
        if (over <= 0f)
        {
            up = Vector3.up;
            return new Vector3(x, 0f, z);
        }

        // 말린 부분: 길이 over를 나선 각도 φ로 바꿈. 반지름이 바퀴마다 줄어듦 r(φ) = R0·(1 - k·φ/2π)
        float r0 = curlRadius * (1f + bulge * Mathf.Sin(Mathf.PI * w));   // 폭 가운데가 더 볼록
        float k = curlTighten / (2f * Mathf.PI);
        // 호의 길이 ds = r dφ 를 r의 평균으로 근사해 φ를 구함: over = ∫ r dφ ≈ R0(φ - kφ²/2)
        float a = r0 * k * 0.5f, b = -r0, c = over;    // aφ² + bφ + c = 0 의 작은 근
        float phi = a > 1e-6f ? (-b - Mathf.Sqrt(Mathf.Max(0f, b * b - 4f * a * c))) / (2f * a) : over / r0;
        float maxPhi = curlTurns * 2f * Mathf.PI;
        phi = Mathf.Min(phi, maxPhi);
        float r = r0 * (1f - k * phi);

        // 나선의 중심은 평평한 끝 바로 위 r0 높이. φ=0에서 바닥(끝점)에 닿고, 바깥쪽으로 감아 올라감
        Vector3 center = new Vector3(side * half, r0, z);
        Vector3 dir = new Vector3(side * Mathf.Sin(phi), -Mathf.Cos(phi), 0f);   // 중심에서 종이까지
        up = -dir;   // 종이 앞면(천문도)은 말린 안쪽을 봄
        return center + dir * r;
    }

    public void Build(float unrollAmount)
    {
        lastUnroll = unrollAmount;
        if (mesh == null)
        {
            mesh = new Mesh { name = "Final_Scroll" };
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }

        float flat = paperLength * Mathf.Clamp01(unrollAmount);
        int rows = lengthSegments + 1, cols = widthSegments + 1;
        var vertices = new List<Vector3>(rows * cols * 2);
        var uv = new List<Vector2>(rows * cols * 2);
        var front = new List<int>();
        var back = new List<int>();

        // 앞면과 뒷면: 같은 곡면을 두께의 절반만큼 normal 쪽/반대쪽으로 띄워 두 장 만듦
        for (int face = 0; face < 2; face++)
        {
            float offset = face == 0 ? thickness * 0.5f : -thickness * 0.5f;
            for (int i = 0; i < rows; i++)
            {
                float s = paperLength * i / lengthSegments;
                for (int j = 0; j < cols; j++)
                {
                    float w = (float)j / widthSegments;
                    Vector3 p = Point(s, w, flat, out Vector3 up);
                    vertices.Add(p + up * offset);
                    uv.Add(new Vector2(face == 0 ? (float)i / lengthSegments : 1f - (float)i / lengthSegments, w));
                }
            }
        }

        // 격자의 이웃한 네 점 → 삼각형 2개. 뒷면은 감는 순서를 뒤집어 반대쪽을 보게 함
        for (int face = 0; face < 2; face++)
        {
            int baseIndex = face * rows * cols;
            List<int> list = face == 0 ? front : back;
            for (int i = 0; i < lengthSegments; i++)
            {
                for (int j = 0; j < widthSegments; j++)
                {
                    int a = baseIndex + i * cols + j, b = a + cols, c = a + 1, d = b + 1;
                    if (face == 0) { list.Add(a); list.Add(c); list.Add(b); list.Add(b); list.Add(c); list.Add(d); }
                    else { list.Add(a); list.Add(b); list.Add(c); list.Add(b); list.Add(d); list.Add(c); }
                }
            }
        }

        mesh.Clear();
        mesh.subMeshCount = 2;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(front, 0);
        mesh.SetTriangles(back, 1);
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
    }
}

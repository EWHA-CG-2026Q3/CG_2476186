// Final_StarChestMesh.cs
// 기말 프로젝트 / [기말] 코드 메시: 점술 도구 함
// 자수정과 점술 도구를 넣어 두는 n각 함. 몸통(n각 기둥) 위에 한 단 넓은 띠(뚜껑 테)를 두르고,
// 그 위를 n각뿔대 뚜껑으로 덮음.
//   - 면마다 정점을 따로 만들어(정점 분할) 모서리가 각지게 보임
//   - 정점, 삼각형 목록, UV를 모두 코드로 만듦. 옆면 UV는 둘레를 따라 u, 높이를 따라 v
//   - sides(각 수)를 Inspector에서 바꾸면 3각 함부터 16각 함까지 형태가 바뀜
//   - Normal Map이 보이도록 RecalculateNormals()와 RecalculateTangents()를 호출함
// 기본값(8각)의 삼각형 수: 바닥 8 + 몸통 16 + 띠 밑면 16 + 띠 옆면 16 + 뚜껑 16 + 윗면 8 = 80개
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class Final_StarChestMesh : MonoBehaviour
{
    [Header("개수: 함의 각 수 (바꾸면 형태가 바뀜)")]
    [Range(3, 16)] public int sides = 8;

    [Header("몸통")]
    [Min(0.01f)] public float radius = 0.2f;
    [Min(0.01f)] public float bodyHeight = 0.2f;

    [Header("뚜껑 테 (몸통보다 넓게 튀어나온 띠)")]
    [Min(1f)] public float bandScale = 1.08f;
    [Min(0.001f)] public float bandHeight = 0.03f;

    [Header("뚜껑 (n각뿔대)")]
    [Min(0.001f)] public float lidHeight = 0.07f;
    [Range(0.05f, 1f)] public float lidTopScale = 0.55f;

    [Header("텍스처 반복 (옆면 둘레 방향)")]
    [Min(0.1f)] public float uTiling = 2f;

    Mesh mesh;
    readonly List<Vector3> vertices = new List<Vector3>();
    readonly List<Vector2> uvs = new List<Vector2>();
    readonly List<int> triangles = new List<int>();

    public int TriangleCount => mesh != null ? mesh.triangles.Length / 3 : 0;

    void OnEnable() => Build();
    void OnValidate() { if (mesh != null) Build(); }

    // 둘레의 i번째 꼭짓점 방향 (i = sides이면 처음과 같은 자리)
    Vector3 Corner(int i, float r, float y)
    {
        float a = 2f * Mathf.PI * i / sides + Mathf.PI / sides;   // 한 변이 정면(-z)을 보게 반 칸 돌림
        return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
    }

    public void Build()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "Final_StarChest" };
            GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        vertices.Clear(); uvs.Clear(); triangles.Clear();

        float rBand = radius * bandScale;
        float y0 = 0f, y1 = bodyHeight, y2 = bodyHeight + bandHeight, y3 = y2 + lidHeight;
        float rTop = rBand * lidTopScale;

        // v는 바닥에서 꼭대기까지 실제 길이에 비례하게 이어 붙임 (텍스처가 늘어나지 않게)
        float slant = Mathf.Sqrt(lidHeight * lidHeight + (rBand - rTop) * (rBand - rTop));
        float total = bodyHeight + (rBand - radius) + bandHeight + slant;
        float v0 = 0f, v1 = bodyHeight / total, v2 = v1 + (rBand - radius) / total, v3 = v2 + bandHeight / total, v4 = 1f;

        for (int i = 0; i < sides; i++)
        {
            float u0 = (float)i / sides * uTiling, u1 = (float)(i + 1) / sides * uTiling;

            // 몸통 옆면
            Quad(Corner(i, radius, y0), Corner(i + 1, radius, y0), Corner(i + 1, radius, y1), Corner(i, radius, y1),
                 new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1));
            // 띠 밑면: 몸통 위 가장자리에서 바깥으로 튀어나온 아래쪽 고리 (아래를 봄)
            Quad(Corner(i, radius, y1), Corner(i + 1, radius, y1), Corner(i + 1, rBand, y1), Corner(i, rBand, y1),
                 new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v2), new Vector2(u0, v2), Vector3.down);
            // 띠 옆면
            Quad(Corner(i, rBand, y1), Corner(i + 1, rBand, y1), Corner(i + 1, rBand, y2), Corner(i, rBand, y2),
                 new Vector2(u0, v2), new Vector2(u1, v2), new Vector2(u1, v3), new Vector2(u0, v3));
            // 뚜껑 비탈면 (n각뿔대)
            Quad(Corner(i, rBand, y2), Corner(i + 1, rBand, y2), Corner(i + 1, rTop, y3), Corner(i, rTop, y3),
                 new Vector2(u0, v3), new Vector2(u1, v3), new Vector2(u1, v4), new Vector2(u0, v4));
        }

        Cap(y3, rTop, true);    // 뚜껑 윗면
        Cap(y0, radius, false); // 바닥

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();    // 면마다 정점이 따로라 면의 방향이 그대로 normal이 됨
        mesh.RecalculateTangents();   // Normal Map이 쓰는 접선
        mesh.RecalculateBounds();
    }

    // 사각형 한 면 = 정점 4개(이 면만 씀) + 삼각형 2개
    // facing: 이 면이 바라봐야 하는 쪽. Unity의 앞면 normal = Cross(p1-p0, p2-p0)가 이쪽을 향하도록 감는 순서를 고름
    void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3? facing = null)
    {
        int k = vertices.Count;
        vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
        uvs.Add(ua); uvs.Add(ub); uvs.Add(uc); uvs.Add(ud);

        Vector3 center = (a + b + c + d) * 0.25f;
        Vector3 want = facing ?? new Vector3(center.x, 0f, center.z);   // 기본: 함의 중심에서 바깥
        if (Vector3.Dot(Vector3.Cross(d - a, c - a), want) >= 0f)
        {
            triangles.Add(k); triangles.Add(k + 3); triangles.Add(k + 2);
            triangles.Add(k); triangles.Add(k + 2); triangles.Add(k + 1);
        }
        else
        {
            triangles.Add(k); triangles.Add(k + 2); triangles.Add(k + 3);
            triangles.Add(k); triangles.Add(k + 1); triangles.Add(k + 2);
        }
    }

    // n각형 뚜껑/바닥: 가운데 점 + 둘레 점 n개, UV는 위에서 본 모양 그대로(평면 투영)
    void Cap(float y, float r, bool up)
    {
        int center = vertices.Count;
        vertices.Add(new Vector3(0f, y, 0f));
        uvs.Add(new Vector2(0.5f, 0.5f));
        for (int i = 0; i < sides; i++)
        {
            Vector3 p = Corner(i, r, y);
            vertices.Add(p);
            uvs.Add(new Vector2(p.x / r * 0.5f + 0.5f, p.z / r * 0.5f + 0.5f));
        }
        for (int i = 0; i < sides; i++)
        {
            int a = center + 1 + i, b = center + 1 + (i + 1) % sides;
            // 위를 보는 면: 위에서 볼 때 시계 방향 (각도가 커지는 방향의 반대)
            if (up) { triangles.Add(center); triangles.Add(b); triangles.Add(a); }
            else { triangles.Add(center); triangles.Add(a); triangles.Add(b); }
        }
    }
}

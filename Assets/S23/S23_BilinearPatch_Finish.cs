using UnityEngine;

// S23 수업 슬라이드의 bilinear patch 스크립트.
// 네 모서리(corner00~corner11) 사이를 u, v 두 방향 선형 보간으로 채워 격자 메시를 만듦.
// P(u,v) = (1-u)(1-v)·P00 + u(1-v)·P10 + (1-u)v·P01 + uv·P11
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class S23_BilinearPatch_Finish : MonoBehaviour
{
    public Transform corner00;
    public Transform corner10;
    public Transform corner01;
    public Transform corner11;

    [Range(1, 20)] public int uSegments = 10;
    [Range(1, 20)] public int vSegments = 10;

    Mesh mesh;

    void OnEnable()
    {
        BuildMesh();
    }

    void OnValidate()
    {
        BuildMesh();
    }

    void Update()
    {
        // 모서리를 움직이면 곡면이 따라오도록 매 프레임 다시 만듦
        if (HasCorners() && AnyCornerMoved())
            BuildMesh();
    }

    bool HasCorners()
    {
        return corner00 != null && corner10 != null && corner01 != null && corner11 != null;
    }

    bool AnyCornerMoved()
    {
        bool moved = transform.hasChanged || corner00.hasChanged || corner10.hasChanged || corner01.hasChanged || corner11.hasChanged;
        transform.hasChanged = corner00.hasChanged = corner10.hasChanged = corner01.hasChanged = corner11.hasChanged = false;
        return moved;
    }

    public void BuildMesh()
    {
        if (!HasCorners())
            return;

        if (mesh == null)
        {
            mesh = new Mesh { name = "S23_BilinearPatch" };
            mesh.hideFlags = HideFlags.DontSave;
        }
        GetComponent<MeshFilter>().sharedMesh = mesh;

        int uCount = uSegments + 1; // 칸 수보다 점 수가 하나 더 많음 (칸 2개 = 점 3개)
        int vCount = vSegments + 1;

        Vector3[] vertices = new Vector3[uCount * vCount]; // 격자 전체 점의 위치를 담을 배열
        Vector2[] uv = new Vector2[vertices.Length];       // 각 점의 (u, v) 값을 담을 배열

        for (int j = 0; j < vCount; j++)          // 세로(v) 방향으로 한 줄씩
        {
            float v = (float)j / vSegments;       // 줄 번호를 0~1 사이 비율로 변환
            for (int i = 0; i < uCount; i++)      // 가로(u) 방향으로 한 칸씩
            {
                float u = (float)i / uSegments;   // 칸 번호를 0~1 사이 비율로 변환
                int index = j * uCount + i;       // 2차원 위치(i,j)를 1차원 배열 index로 변환

                Vector3 worldPos =
                    (1 - u) * (1 - v) * corner00.position +
                    u * (1 - v) * corner10.position +
                    (1 - u) * v * corner01.position +
                    u * v * corner11.position;

                vertices[index] = transform.InverseTransformPoint(worldPos); // 월드 → 로컬 좌표
                uv[index] = new Vector2(u, v);                               // 같은 (u,v)를 텍스처 좌표로도 저장
            }
        }

        int[] triangles = new int[uSegments * vSegments * 6]; // 칸 수 × 삼각형 2개 × 꼭짓점 3개
        int t = 0;
        for (int j = 0; j < vSegments; j++)
        {
            for (int i = 0; i < uSegments; i++)
            {
                int a = j * uCount + i, b = a + 1, c = a + uCount, d = c + 1; // 칸 하나의 네 꼭짓점
                triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;   // 삼각형 1
                triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;   // 삼각형 2
            }
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }
}

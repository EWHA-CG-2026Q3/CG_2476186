using System.Collections.Generic;
using UnityEngine;

// 파빌리온 지붕을 바꿀 캐노피.
// 윗면은 S23_BilinearPatch_Finish와 같은 bilinear patch 공식으로 만들고,
// 같은 격자를 thickness만큼 아래로 내린 아랫면과 둘레 옆면을 붙여 얇은 판(닫힌 메시)으로 만듦.
// → 위에서 봐도 아래에서 봐도 면이 보이고, 외곽선 Pass도 끊기지 않음.
// 네 모서리 색(color00~color11)도 같은 공식으로 섞어 정점 색(vertex color)에 넣음.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class S23_CanopyPatch : MonoBehaviour
{
    public Transform corner00;
    public Transform corner10;
    public Transform corner01;
    public Transform corner11;

    [Range(1, 40)] public int uSegments = 16;
    [Range(1, 40)] public int vSegments = 16;
    [Range(0.01f, 0.3f)] public float thickness = 0.06f;

    public Color color00 = new Color(0.95f, 0.62f, 0.25f);
    public Color color10 = new Color(0.86f, 0.33f, 0.36f);
    public Color color01 = new Color(0.25f, 0.62f, 0.58f);
    public Color color11 = new Color(0.47f, 0.33f, 0.66f);

    Mesh mesh;

    void OnEnable() { BuildMesh(); }
    void OnValidate() { BuildMesh(); }

    void Update()
    {
        if (!HasCorners())
            return;
        bool moved = transform.hasChanged || corner00.hasChanged || corner10.hasChanged || corner01.hasChanged || corner11.hasChanged;
        transform.hasChanged = corner00.hasChanged = corner10.hasChanged = corner01.hasChanged = corner11.hasChanged = false;
        if (moved)
            BuildMesh();
    }

    bool HasCorners()
    {
        return corner00 != null && corner10 != null && corner01 != null && corner11 != null;
    }

    public void BuildMesh()
    {
        if (!HasCorners())
            return;

        if (mesh == null)
        {
            mesh = new Mesh { name = "S23_Canopy" };
            mesh.hideFlags = HideFlags.DontSave;
        }
        GetComponent<MeshFilter>().sharedMesh = mesh;

        int uCount = uSegments + 1;
        int vCount = vSegments + 1;
        int layer = uCount * vCount; // 윗면 점 수 (아랫면은 그 뒤에 같은 수만큼)

        var vertices = new Vector3[layer * 2];
        var uv = new Vector2[layer * 2];
        var colors = new Color[layer * 2];
        Vector3 down = transform.InverseTransformVector(Vector3.down * thickness);

        for (int j = 0; j < vCount; j++)
        {
            float v = (float)j / vSegments;
            for (int i = 0; i < uCount; i++)
            {
                float u = (float)i / uSegments;
                int index = j * uCount + i;

                Vector3 worldPos =
                    (1 - u) * (1 - v) * corner00.position +
                    u * (1 - v) * corner10.position +
                    (1 - u) * v * corner01.position +
                    u * v * corner11.position;
                Color c =
                    (1 - u) * (1 - v) * color00 +
                    u * (1 - v) * color10 +
                    (1 - u) * v * color01 +
                    u * v * color11;

                vertices[index] = transform.InverseTransformPoint(worldPos);
                vertices[index + layer] = vertices[index] + down;
                uv[index] = uv[index + layer] = new Vector2(u, v);
                colors[index] = colors[index + layer] = c;
            }
        }

        var triangles = new List<int>(uSegments * vSegments * 12 + (uSegments + vSegments) * 12);
        for (int j = 0; j < vSegments; j++)
        {
            for (int i = 0; i < uSegments; i++)
            {
                int a = j * uCount + i, b = a + 1, c = a + uCount, d = c + 1;
                // 윗면 (슬라이드와 같은 감김 순서 → 위를 향함)
                triangles.AddRange(new[] { a, c, b, b, c, d });
                // 아랫면 (감김을 뒤집어 아래를 향함)
                triangles.AddRange(new[] { a + layer, b + layer, c + layer, b + layer, d + layer, c + layer });
            }
        }

        // 둘레를 한 바퀴 도는 윗면 점 순서
        var ring = new List<int>();
        for (int i = 0; i < uSegments; i++) ring.Add(i);
        for (int j = 0; j < vSegments; j++) ring.Add(j * uCount + uSegments);
        for (int i = uSegments; i > 0; i--) ring.Add(vSegments * uCount + i);
        for (int j = vSegments; j > 0; j--) ring.Add(j * uCount);

        Vector3 center = Vector3.zero;
        foreach (Vector3 p in vertices) center += p;
        center /= vertices.Length;

        // 옆면: 윗면 둘레 점과 아랫면 둘레 점을 그대로 이어서(점을 공유) 바깥을 향하게
        for (int k = 0; k < ring.Count; k++)
        {
            int p = ring[k], q = ring[(k + 1) % ring.Count];
            int pb = p + layer, qb = q + layer;
            Vector3 n = Vector3.Cross(vertices[q] - vertices[p], vertices[pb] - vertices[p]);
            Vector3 outward = (vertices[p] + vertices[q]) * 0.5f - center;
            if (Vector3.Dot(n, outward) >= 0)
                triangles.AddRange(new[] { p, q, pb, q, qb, pb });
            else
                triangles.AddRange(new[] { p, pb, q, q, pb, qb });
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.uv = uv;
        mesh.colors = colors;
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// 받은 지점에 데칼 프리팹(Decal Projector)을 바닥을 향하게 찍음.
// Align To Path를 켜면 끌고 가는 방향으로 데칼을 돌려 물길처럼 이어짐.
public class Actor_SpawnDecal : MonoBehaviour
{
    public GameObject decalPrefab;

    [Tooltip("끌기 방향으로 데칼을 돌림")]
    public bool alignToPath = true;

    [Tooltip("크기를 이 범위에서 조금씩 다르게 (1 = 프리팹 크기 그대로)")]
    public Vector2 sizeJitter = new Vector2(0.85f, 1.15f);

    [Tooltip("데칼이 많아지면 비용이 늘어서, 이 개수를 넘으면 오래된 것부터 지움")]
    public int maxDecals = 200;

    readonly Queue<GameObject> spawned = new Queue<GameObject>();
    bool hasLast;
    Vector3 lastPoint;

    // 클릭·드래그 지점에 하나 찍기
    public void SpawnAt(Vector3 point)
    {
        if (decalPrefab == null) return;

        float yaw = Random.Range(0f, 360f);
        if (alignToPath && hasLast)
        {
            Vector3 dir = point - lastPoint;
            dir.y = 0f;
            if (dir.sqrMagnitude > 1e-6f)
                yaw = Quaternion.LookRotation(dir).eulerAngles.y;
        }
        hasLast = true;
        lastPoint = point;

        // Decal Projector는 자기 +Z 방향으로 투사함 → X축으로 90도 돌려 아래(바닥)를 향하게
        Quaternion rot = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(90f, 0f, 0f);
        GameObject go = Instantiate(decalPrefab, point, rot, transform);
        go.name = decalPrefab.name;

        // 크기는 Transform Scale이 아니라 Width·Height로 조절
        if (go.TryGetComponent(out DecalProjector projector))
        {
            float s = Random.Range(sizeJitter.x, sizeJitter.y);
            Vector3 size = projector.size;
            projector.size = new Vector3(size.x * s, size.y * s, size.z);
        }

        spawned.Enqueue(go);
        while (spawned.Count > maxDecals)
        {
            GameObject old = spawned.Dequeue();
            if (old != null) Destroy(old);
        }
    }

    // 드래그가 끝나면 다음 물길은 새로 시작
    public void EndPath()
    {
        hasLast = false;
    }
}

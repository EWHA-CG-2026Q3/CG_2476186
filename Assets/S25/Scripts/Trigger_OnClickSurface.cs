using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

// 바닥 같은 표면이 클릭되면 클릭한 지점을 이벤트로 알림 (웅덩이 데칼 찍기용).
[RequireComponent(typeof(Collider))]
public class Trigger_OnClickSurface : MonoBehaviour
{
    public UnityEvent<Vector3> OnClick = new UnityEvent<Vector3>();

    Collider myCollider;

    void Awake()
    {
        myCollider = GetComponent<Collider>();
    }

    void Update()
    {
        if (Pointer.current == null || !Pointer.current.press.wasPressedThisFrame) return;
        ClickAt(Pointer.current.position.ReadValue());
    }

    public bool ClickAt(Vector2 screenPosition)
    {
        if (myCollider == null) myCollider = GetComponent<Collider>();
        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f)) return false;
        if (hit.collider != myCollider) return false;
        OnClick?.Invoke(hit.point);
        return true;
    }
}

using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

// 표면을 누른 채로 끌면 spacing만큼 움직일 때마다 그 지점을 알림 (물길 그리기용).
// 누르는 순간의 첫 지점도 알리므로 클릭만 해도 하나가 찍힘. 손을 떼면 On Drag End.
[RequireComponent(typeof(Collider))]
public class Trigger_OnDragSurface : MonoBehaviour
{
    public UnityEvent<Vector3> OnDrag = new UnityEvent<Vector3>();
    public UnityEvent OnDragEnd = new UnityEvent();

    [Tooltip("이만큼 움직일 때마다 하나씩 찍음")]
    public float spacing = 0.15f;

    Collider myCollider;
    bool dragging;
    Vector3 lastPoint;

    void Awake()
    {
        myCollider = GetComponent<Collider>();
    }

    void Update()
    {
        if (Pointer.current == null) return;

        if (Pointer.current.press.wasPressedThisFrame)
            DragBegin(Pointer.current.position.ReadValue());
        else if (dragging && Pointer.current.press.isPressed)
            DragMove(Pointer.current.position.ReadValue());

        if (dragging && Pointer.current.press.wasReleasedThisFrame)
            DragEnd();
    }

    // 아래 세 함수는 화면 좌표로 끌기를 흉내 낼 때도 씀 (스크린샷용 자동 드래그)
    public void DragBegin(Vector2 screenPosition)
    {
        dragging = false;
        if (!TryHit(screenPosition, out Vector3 point)) return;
        dragging = true;
        lastPoint = point;
        OnDrag?.Invoke(point);
    }

    public void DragMove(Vector2 screenPosition)
    {
        if (!dragging || !TryHit(screenPosition, out Vector3 point)) return;

        // 많이 움직였으면 그 사이를 spacing 간격으로 채움
        while (Vector3.Distance(lastPoint, point) >= spacing)
        {
            lastPoint = Vector3.MoveTowards(lastPoint, point, spacing);
            OnDrag?.Invoke(lastPoint);
        }
    }

    public void DragEnd()
    {
        dragging = false;
        OnDragEnd?.Invoke();
    }

    bool TryHit(Vector2 screenPosition, out Vector3 point)
    {
        point = default;
        if (myCollider == null) myCollider = GetComponent<Collider>();
        Ray ray = Camera.main.ScreenPointToRay(screenPosition);
        if (!Physics.Raycast(ray, out RaycastHit hit, 1000f) || hit.collider != myCollider) return false;
        point = hit.point;
        return true;
    }
}

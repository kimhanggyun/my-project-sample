using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Game.Unity.UI
{
    /// <summary>
    /// 꾹 눌러 끌기 (편성 판 · 출진 편성 · 수비진형 공통, 2027-01-02 사용자 "누른 레이아웃이 복사되면서 손에 따라다녀야"):
    /// <see cref="Hold"/>초 누르고 있으면 짧게 떨리고 카드의 복사본이 들려 손가락을 따라온다. 원래 자리는 흐리게, 손가락 아래 칸은 초록 테두리.
    /// 손을 떼면 Dropped(값, 화면 위치). 들리기 전에 밀면 평소처럼 목록 · 화면이 스크롤되고 (부모 ScrollRect로 넘김), 짧게 누르면 카드의 누름 그대로.
    /// 화면 픽셀 좌표 (Screen Space Overlay 캔버스).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class DragItem : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public const float Hold = 0.3f;

        public string Payload;
        /// <summary>복사본을 올릴 곳 (화면 루트).</summary>
        public Transform GhostParent;
        /// <summary>화면 위치 → 놓일 칸 (초록 테두리를 두를 곳). null = 놓을 수 없는 곳.</summary>
        public Func<Vector2, RectTransform> TargetAt;
        public event Action<string, Vector2> Dropped;

        private PointerEventData _press;
        private float _pressedAt;
        private RectTransform _ghost, _target, _ring;
        private Vector2 _grab;
        private CanvasGroup _fade;
        private float _alpha = 1f;
        private ScrollRect _scroll;
        private bool Lifted => _ghost != null;

        public void OnPointerDown(PointerEventData e) { _press = e; _pressedAt = Time.unscaledTime; }

        private void Update()
        {
            if (_press == null) return;
            if (!Lifted)
            {
                if (Time.unscaledTime - _pressedAt < Hold) return;
                Lift();
            }
            Follow();
        }

        private void Lift()
        {
            _press.eligibleForClick = false; // 들었으면 누름이 아니다
            var src = (RectTransform)transform;
            var parent = GhostParent != null ? GhostParent : transform.root;
            var copy = Instantiate(gameObject, parent, false);
            copy.name = "DragGhost";
            Destroy(copy.GetComponent<DragItem>());
            _ghost = (RectTransform)copy.transform;
            _ghost.anchorMin = _ghost.anchorMax = _ghost.pivot = new Vector2(0.5f, 0.5f);
            _ghost.sizeDelta = src.rect.size;
            _ghost.localScale = Vector3.one * 1.07f;
            var le = copy.GetComponent<LayoutElement>(); if (le == null) le = copy.AddComponent<LayoutElement>();
            le.ignoreLayout = true; // 화면 루트의 세로 묶음에 끼면 높이가 0이 되어 보이지 않는다 (끌어도 아무것도 안 따라오던 까닭)
            var cg = copy.GetComponent<CanvasGroup>(); if (cg == null) cg = copy.AddComponent<CanvasGroup>();
            cg.alpha = 0.95f; cg.blocksRaycasts = false;
            _ghost.SetAsLastSibling();
            _grab = (Vector2)src.TransformPoint(src.rect.center) - _press.position;
            _fade = GetComponent<CanvasGroup>(); if (_fade == null) _fade = gameObject.AddComponent<CanvasGroup>();
            _alpha = _fade.alpha;
            _fade.alpha = 0.3f;
            Sfx.Play("click", 0.5f);
            Haptic.Tick();
        }

        private void Follow()
        {
            _ghost.position = _press.position + _grab;
            var t = TargetAt?.Invoke(_press.position);
            if (t == _target) return;
            if (_ring != null) Destroy(_ring.gameObject);
            _ring = null;
            _target = t;
            if (t == null) return;
            _ring = Ui.Fill(Ui.Rect(t, "DropRing"));
            var img = _ring.gameObject.AddComponent<Image>();
            img.sprite = UiKit.Ring(14, 7); img.type = Image.Type.Sliced; img.fillCenter = false; img.raycastTarget = false;
            img.color = new Color(0.25f, 0.62f, 0.30f);
            _ring.SetAsLastSibling();
        }

        private void Release()
        {
            _press = null;
            if (_ghost != null) Destroy(_ghost.gameObject);
            if (_ring != null) Destroy(_ring.gameObject);
            if (_fade != null) _fade.alpha = _alpha;
            _ghost = null; _ring = null; _target = null; _fade = null;
        }

        public void OnPointerUp(PointerEventData e)
        {
            bool drop = Lifted;
            var at = e.position;
            Release();
            if (drop) Dropped?.Invoke(Payload, at);
        }

        private void OnDisable() => Release();

        // ---- 들리기 전에 민 것 = 스크롤 (부모 목록으로 넘김) ----
        public void OnInitializePotentialDrag(PointerEventData e)
        {
            _scroll = transform.parent != null ? transform.parent.GetComponentInParent<ScrollRect>() : null;
            if (_scroll != null) _scroll.OnInitializePotentialDrag(e);
        }

        public void OnBeginDrag(PointerEventData e)
        {
            e.eligibleForClick = false;
            if (Lifted) { _scroll = null; return; }
            _press = null;
            if (_scroll != null) _scroll.OnBeginDrag(e);
        }

        public void OnDrag(PointerEventData e) { if (!Lifted && _scroll != null) _scroll.OnDrag(e); }

        public void OnEndDrag(PointerEventData e) { if (_scroll != null) _scroll.OnEndDrag(e); _scroll = null; }
    }

    /// <summary>짧은 떨림 (꾹 눌러 들었을 때). 권한이 필요 없는 화면 떨림 반응을 쓴다 (휴대폰의 떨림 설정을 따름). 안드로이드 밖에서는 없음.</summary>
    public static class Haptic
    {
        public static void Tick()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                    {
                        using (activity)
                        using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                        using (var view = window.Call<AndroidJavaObject>("getDecorView"))
                            view.Call<bool>("performHapticFeedback", 0); // HapticFeedbackConstants.LONG_PRESS
                    }));
                }
            }
            catch (Exception ex) { Debug.LogWarning("떨림 실패: " + ex.Message); }
#endif
        }
    }

    /// <summary>놓을 곳 목록: 화면 위치가 어느 영역 안인지 (나중에 넣은 것 먼저).</summary>
    public sealed class DropTargets<T>
    {
        private readonly System.Collections.Generic.List<(RectTransform rect, T value)> _list = new System.Collections.Generic.List<(RectTransform, T)>();

        public void Add(RectTransform rect, T value) => _list.Add((rect, value));

        /// <summary>그 위치의 칸 (없으면 null).</summary>
        public RectTransform RectAt(Vector2 screen)
        {
            for (int i = _list.Count - 1; i >= 0; i--)
                if (_list[i].rect != null && RectTransformUtility.RectangleContainsScreenPoint(_list[i].rect, screen, null)) return _list[i].rect;
            return null;
        }

        public bool Find(Vector2 screen, out T value)
        {
            var at = RectAt(screen);
            foreach (var x in _list) if (at != null && x.rect == at) { value = x.value; return true; }
            value = default;
            return false;
        }
    }
}

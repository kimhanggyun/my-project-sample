using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Game.Unity.UI
{
    /// <summary>
    /// 손가락(포인터)을 뗄 때 알림 (인원 슬라이더가 끌기를 마친 값을 넘길 때, 2026-12-01).
    /// 같은 물체의 Slider가 누름을 받으므로 뗌도 이 물체로 온다.
    /// </summary>
    public sealed class PointerUp : MonoBehaviour, IPointerUpHandler
    {
        public event Action Released;

        public void OnPointerUp(PointerEventData eventData) => Released?.Invoke();
    }
}

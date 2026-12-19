using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TiffinRush.UI
{
    /// <summary>Turns clicks on a map image into local points with (0,0) at its centre.</summary>
    public class MapClickHandler : MonoBehaviour, IPointerClickHandler
    {
        public Action<Vector2, PointerEventData.InputButton> Clicked;

        public void OnPointerClick(PointerEventData eventData)
        {
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, eventData.position, eventData.pressEventCamera, out Vector2 local))
                return;
            Clicked?.Invoke(local - rt.rect.center, eventData.button);
        }
    }
}

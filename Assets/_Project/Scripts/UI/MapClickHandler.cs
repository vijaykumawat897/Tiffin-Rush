using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TiffinRush.UI
{
    /// <summary>
    /// Touch-map style input on a map image, in local points with (0,0) at its centre:
    /// drag to pan, scroll to zoom, hold still to long-press, right-click for the secondary action.
    /// Runs on unscaled time, because the game is paused while the map is open.
    /// </summary>
    public class MapClickHandler : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        /// <summary>Hold this long without moving to long-press.</summary>
        public float longPressSeconds = 0.5f;
        /// <summary>Moving further than this (screen pixels) turns a press into a drag.</summary>
        public float moveTolerance = 12f;

        /// <summary>Dragged by this much (local units).</summary>
        public Action<Vector2> Dragged;
        /// <summary>Scrolled: steps (+ = zoom in) around this local point.</summary>
        public Action<float, Vector2> Scrolled;
        /// <summary>Held still for longPressSeconds at this local point.</summary>
        public Action<Vector2> LongPressed;
        /// <summary>Right-click at this local point.</summary>
        public Action<Vector2> RightClicked;
        /// <summary>0..1 while a long press is building up (0 when none), and where.</summary>
        public float PressProgress { get; private set; }
        public Vector2 PressPoint { get; private set; }

        bool pressing, dragging;
        float pressStart;
        Vector2 pressScreen;
        Camera pressCamera;

        RectTransform Rt => (RectTransform)transform;

        bool ToLocal(Vector2 screen, Camera cam, out Vector2 local)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(Rt, screen, cam, out local)) return false;
            local -= Rt.rect.center;
            return true;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right)
            {
                if (ToLocal(e.position, e.pressEventCamera, out var l)) RightClicked?.Invoke(l);
                return;
            }
            if (e.button != PointerEventData.InputButton.Left) return;
            pressing = true;
            dragging = false;
            pressStart = Time.unscaledTime;
            pressScreen = e.position;
            pressCamera = e.pressEventCamera;
            if (ToLocal(e.position, pressCamera, out var local)) PressPoint = local;
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            pressing = false;
            PressProgress = 0f;
        }

        public void OnBeginDrag(PointerEventData e) { }

        public void OnDrag(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (!dragging && (e.position - pressScreen).magnitude > moveTolerance)
            {
                dragging = true;
                PressProgress = 0f;
            }
            if (!dragging) return;
            // Convert the screen delta into local units of the map rect.
            if (ToLocal(e.position, e.pressEventCamera, out var now) &&
                ToLocal(e.position - e.delta, e.pressEventCamera, out var before))
                Dragged?.Invoke(now - before);
        }

        public void OnEndDrag(PointerEventData e)
        {
            dragging = false;
        }

        public void OnScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            if (ToLocal(e.position, e.enterEventCamera, out var local))
                Scrolled?.Invoke(Mathf.Sign(e.scrollDelta.y), local);
        }

        void Update()
        {
            if (!pressing || dragging) { PressProgress = 0f; return; }
            PressProgress = Mathf.Clamp01((Time.unscaledTime - pressStart) / longPressSeconds);
            if (PressProgress < 1f) return;
            pressing = false;
            PressProgress = 0f;
            LongPressed?.Invoke(PressPoint);
        }

        void OnDisable()
        {
            pressing = dragging = false;
            PressProgress = 0f;
        }
    }
}

using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TiffinRush.UI
{
    /// <summary>
    /// A settings row. Click or press Submit to step forward; Left / Right (keys, d-pad, stick)
    /// step back and forward while the row is selected.
    /// </summary>
    public class UIOptionButton : Button
    {
        public Action<int> Step;

        protected override void Awake()
        {
            base.Awake();
            onClick.AddListener(() => Step?.Invoke(1));
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (eventData.moveDir == MoveDirection.Left) { Step?.Invoke(-1); eventData.Use(); return; }
            if (eventData.moveDir == MoveDirection.Right) { Step?.Invoke(1); eventData.Use(); return; }
            base.OnMove(eventData);
        }
    }
}

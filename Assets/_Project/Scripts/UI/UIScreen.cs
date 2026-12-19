using UnityEngine;

namespace TiffinRush.UI
{
    /// <summary>Shows and hides a group of UI with a quick fade. Runs on unscaled time, so it works while paused.</summary>
    [RequireComponent(typeof(CanvasGroup))]
    public class UIScreen : MonoBehaviour
    {
        public float fadeSpeed = 9f;

        CanvasGroup group;
        bool visible = true;

        public bool Visible => visible;

        CanvasGroup Group => group ? group : group = GetComponent<CanvasGroup>();

        public void Show(bool show)
        {
            visible = show;
            Group.interactable = show;
            Group.blocksRaycasts = show;
            if (show) gameObject.SetActive(true);
        }

        public void SetImmediate(bool show)
        {
            Show(show);
            Group.alpha = show ? 1f : 0f;
            gameObject.SetActive(show);
        }

        void Update()
        {
            Group.alpha = Mathf.MoveTowards(Group.alpha, visible ? 1f : 0f, Time.unscaledDeltaTime * fadeSpeed);
            if (!visible && Group.alpha <= 0f) gameObject.SetActive(false);
        }
    }
}

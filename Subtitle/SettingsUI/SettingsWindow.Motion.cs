using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Subtitle.SettingsUI
{
    public partial class SettingsWindow
    {
        private const float TabDuration = .14f;
        private const float PageDuration = .13f;
        internal const float SwitchDuration = .13f;
        internal const float FoldDuration = .17f;

        private sealed class Motion
        {
            internal Component Owner;
            internal float Started, Duration;
            internal Action<float> Draw;
            internal Action Finish;
        }

        private readonly List<Motion> _motions = new List<Motion>();
        private readonly List<Motion> _finishedMotions = new List<Motion>();
        private float _categoryRebuildAt;

        internal static void Animate(Component owner, float duration, Action<float> draw, Action finish = null)
        {
            var window = s_instance;
            if (window == null || !window.IsVisible || !owner.gameObject.activeInHierarchy)
            {
                draw(1f);
                finish?.Invoke();
                return;
            }

            int id = owner.GetInstanceID();
            window._motions.RemoveAll(motion => motion.Owner == null || motion.Owner.GetInstanceID() == id);
            if (duration <= 0f)
            {
                draw(1f);
                finish?.Invoke();
                return;
            }
            window._motions.Add(new Motion
            {
                Owner = owner, Duration = duration, Started = Time.unscaledTime, Draw = draw, Finish = finish
            });
            draw(0f);
        }

        internal static void DeferCategoryRebuild()
        {
            var window = s_instance;
            if (window == null) return;
            window._categoryRebuildAt = Time.unscaledTime + SwitchDuration;
        }

        private void UpdateMotions()
        {
            float now = Time.unscaledTime;
            for (int i = _motions.Count - 1; i >= 0; i--)
            {
                var motion = _motions[i];
                if (motion.Owner == null || !motion.Owner.gameObject.activeInHierarchy)
                {
                    _motions.RemoveAt(i);
                    if (motion.Owner != null) motion.Draw(1f);
                    continue;
                }
                float progress = Mathf.Clamp01((now - motion.Started) / motion.Duration);
                motion.Draw(progress * progress * (3f - 2f * progress));
                if (progress < 1f) continue;
                _motions.RemoveAt(i);
                if (motion.Finish != null) _finishedMotions.Add(motion);
            }
            foreach (var motion in _finishedMotions)
                if (motion.Owner != null && motion.Owner.gameObject.activeInHierarchy)
                    motion.Finish();
            _finishedMotions.Clear();
        }

        private void FinishMotions()
        {
            _finishedMotions.Clear();
            _categoryRebuildAt = 0;
            while (_motions.Count > 0)
            {
                int index = _motions.Count - 1;
                var motion = _motions[index];
                _motions.RemoveAt(index);
                if (motion.Owner == null) continue;
                try { motion.Draw(1f); }
                catch (Exception error) { Utils.OverlaySafety.Failure("animation completion", error); }
            }
        }

        internal static void FadePage(RectTransform page)
        {
            var group = page.GetComponent<CanvasGroup>();
            if (group == null) group = page.gameObject.AddComponent<CanvasGroup>();
            Animate(group, PageDuration, progress => group.alpha = Mathf.Lerp(.42f, 1f, progress));
        }

        internal static void SlideTabUnderline(RectTransform row, Button selected)
        {
            var child = row.Find("ActiveTabUnderline");
            if (selected == null)
            {
                if (child != null) child.gameObject.SetActive(false);
                return;
            }

            var tab = (RectTransform)selected.transform;
            var toMin = new Vector2(tab.anchorMin.x, 0);
            var toMax = new Vector2(tab.anchorMax.x, 0);
            var toLeft = new Vector2(tab.offsetMin.x, 0);
            var toRight = new Vector2(tab.offsetMax.x, 4);
            if (child == null)
            {
                Panel(row, "ActiveTabUnderline", toMin, toMax, toLeft, toRight, Gold);
                return;
            }

            var marker = (RectTransform)child;
            bool wasVisible = marker.gameObject.activeSelf;
            marker.gameObject.SetActive(true);
            var fromMin = marker.anchorMin;
            var fromMax = marker.anchorMax;
            var fromLeft = marker.offsetMin;
            var fromRight = marker.offsetMax;

            void Place(float progress)
            {
                marker.anchorMin = Vector2.Lerp(fromMin, toMin, progress);
                marker.anchorMax = Vector2.Lerp(fromMax, toMax, progress);
                marker.offsetMin = Vector2.Lerp(fromLeft, toLeft, progress);
                marker.offsetMax = Vector2.Lerp(fromRight, toRight, progress);
            }

            if (!wasVisible) Place(1f);
            else if (fromMin != toMin || fromMax != toMax || fromLeft != toLeft || fromRight != toRight)
                Animate(marker, TabDuration, Place);
        }
    }
}

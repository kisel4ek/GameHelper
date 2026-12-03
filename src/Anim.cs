using System;

namespace GameHelper
{
    /// <summary>
    /// Единая точка управления плавностью интерфейса.
    /// Когда Smooth = false, все анимации завершаются мгновенно (0 мс),
    /// чтобы не тратить кадры на слабых машинах.
    /// </summary>
    internal static class Anim
    {
        /// <summary>Целевой шаг UI-кадра: 16 мс (≈60 FPS); WinForms Timer — best effort.</summary>
        public const int FrameMs = 16;

        public static bool Smooth = true;

        public static float Lerp(float from, float to, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return from + (to - from) * amount;
        }

        /// <summary>
        /// Экспоненциальное приближение к цели. При выключенных анимациях
        /// сразу возвращает цель.
        /// </summary>
        public static float Approach(float current, float target, float factor)
        {
            if (!Smooth) return target;
            float next = current + (target - current) * factor;
            if (Math.Abs(target - next) < 0.006f) return target;
            return next;
        }

        public static int Approach(int current, int target, int maxStep)
        {
            if (!Smooth) return target;
            int delta = target - current;
            if (delta == 0) return target;
            if (Math.Abs(delta) <= maxStep) return target;
            return current + Math.Sign(delta) * maxStep;
        }

        /// <summary>Множитель шага с поправкой на реальную длительность кадра:
        /// если тик таймера запаздывает, шаг компенсируется — движение остаётся
        /// равномерным по времени, а не по тикам.</summary>
        public static float Factor(float dtMs, float perFrameFactor)
        {
            float steps = Math.Max(0.25f, dtMs / FrameMs);
            return 1f - (float)Math.Pow(1.0 - perFrameFactor, steps);
        }

        public static float ApproachFactor(float current, float target, float factor)
        {
            if (!Smooth) return target;
            float next = current + (target - current) * factor;
            if (Math.Abs(target - next) < 0.006f) return target;
            return next;
        }

        /// <summary>Мягкий старт и мягкий финиш — для волн и крупных эффектов.</summary>
        public static float EaseSmooth(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return t * t * (3f - 2f * t);
        }

        public static float EaseOutCubic(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            float inv = 1f - t;
            return 1f - inv * inv * inv;
        }

        /// <summary>Пружина: чуть проскакивает цель и возвращается — для кнопок и тумблеров.</summary>
        public static float EaseOutBack(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float inv = t - 1f;
            return 1f + c3 * inv * inv * inv + c1 * inv * inv;
        }

        public static float EaseOutQuad(float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return 1f - (1f - t) * (1f - t);
        }

        /// <summary>Доля времени 0..1 от старта длительностью durationMs.</summary>
        public static float Progress(int startTick, int durationMs)
        {
            if (durationMs <= 0 || !Smooth) return 1f;
            float t = (Environment.TickCount - startTick) / (float)durationMs;
            return t < 0f ? 0f : (t > 1f ? 1f : t);
        }
    }
}

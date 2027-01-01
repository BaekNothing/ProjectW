using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public enum BoilingLineMode
    {
        Frame,
        Horizontal,
        Vertical,
        Pen,
        Burst
    }

    public static class BoilingLineGeometry
    {
        public const int FrameCount = 3;
        public const float StrokeScale = 1.5f;

        public static int NextFrame(int frame)
        {
            return frame < 0 || frame >= FrameCount - 1 ? 0 : frame + 1;
        }

        public static float Offset(int seed, int frame, int point, float amplitude)
        {
            uint value = (uint)(seed * 73856093 ^ frame * 19349663 ^ point * 83492791);
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            float normalized = (value & 1023u) / 1023f * 2f - 1f;
            return normalized * Math.Max(0f, amplitude);
        }

        public static float ScaledStrokeWidth(float strokeWidth) =>
            Math.Max(0f, strokeWidth) * StrokeScale;
    }

    public sealed class BoilingLineElement : VisualElement
    {
        private const long FrameIntervalMilliseconds = 120;
        private static bool reducedMotion;
        private static int nextSeed = 17;

        private readonly BoilingLineMode mode;
        private readonly int seed;
        private readonly float amplitude;
        private readonly float strokeWidth;
        private int frame;
        private float progress;

        public BoilingLineElement(BoilingLineMode mode, float amplitude, float strokeWidth)
        {
            this.mode = mode;
            this.amplitude = amplitude;
            this.strokeWidth = BoilingLineGeometry.ScaledStrokeWidth(strokeWidth);
            seed = nextSeed++;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            if (mode != BoilingLineMode.Pen && mode != BoilingLineMode.Burst)
                schedule.Execute(AdvanceFrame).Every(FrameIntervalMilliseconds);
        }

        public static void SetReducedMotion(bool reduced)
        {
            reducedMotion = reduced;
        }

        public void SetProgress(float value)
        {
            progress = Math.Min(1f, Math.Max(0f, value));
            MarkDirtyRepaint();
        }

        private void AdvanceFrame()
        {
            int next = reducedMotion ? 0 : BoilingLineGeometry.NextFrame(frame);
            if (next == frame) return;
            frame = next;
            MarkDirtyRepaint();
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            if (width <= 1f || height <= 1f) return;

            Painter2D painter = context.painter2D;
            painter.lineWidth = strokeWidth;
            painter.strokeColor = resolvedStyle.color;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            if (mode == BoilingLineMode.Pen || mode == BoilingLineMode.Burst)
            {
                if (mode == BoilingLineMode.Pen) DrawDeadline(painter, width, height);
                else DrawRays(painter, width, height);
                return;
            }
            painter.BeginPath();

            switch (mode)
            {
                case BoilingLineMode.Horizontal:
                    DrawHorizontal(painter, width, height);
                    break;
                case BoilingLineMode.Vertical:
                    DrawVertical(painter, width, height);
                    break;
                default:
                    DrawFrame(painter, width, height);
                    break;
            }

            painter.Stroke();
        }

        // Four quadratic strokes, with a short overlapping finish like a pen mark.
        private void DrawDeadline(Painter2D painter, float width, float height)
        {
            if (progress <= 0f) return;
            painter.BeginPath();
            float startX = width * .62f;
            float startY = 3f;
            painter.MoveTo(new Vector2(startX, startY));
            void Arc(float index, float cx, float cy, float x, float y)
            {
                float t = Math.Min(1f, progress * 4f - index);
                if (t <= 0f) return;
                float ax = startX + (cx - startX) * t;
                float ay = startY + (cy - startY) * t;
                painter.QuadraticCurveTo(new Vector2(ax, ay),
                    new Vector2(ax + (cx + (x - cx) * t - ax) * t, ay + (cy + (y - cy) * t - ay) * t));
                startX = x;
                startY = y;
            }
            Arc(0, 2, 0, 2, height * .54f);
            Arc(1, 1, height, width * .49f, height - 2);
            Arc(2, width, height - 3, width - 2, height * .42f);
            Arc(3, width - 3, 1, width * .39f, 4);
            painter.Stroke();
        }

        private void DrawRays(Painter2D painter, float width, float height)
        {
            if (progress <= 0f || progress >= 1f) return;
            painter.BeginPath();
            void Ray(float x, float y)
            {
                float reach = .68f + .31f * progress;
                float inner = reach - .32f * (1f - progress);
                painter.MoveTo(new Vector2(width * .5f + x * inner, height * .5f + y * inner));
                painter.LineTo(new Vector2(width * .5f + x * reach, height * .5f + y * reach));
            }
            Ray(-width * .48f, 0); Ray(width * .48f, 0);
            Ray(-width * .45f, -height * .46f); Ray(width * .45f, -height * .46f);
            Ray(-width * .4f, height * .46f); Ray(width * .4f, height * .46f);
            painter.Stroke();
        }

        private void DrawHorizontal(Painter2D painter, float width, float height)
        {
            int segments = Math.Max(3, (int)(width / 34f));
            float center = height * 0.5f;
            painter.MoveTo(new Vector2(0f,
                center + BoilingLineGeometry.Offset(seed, frame, 0, amplitude)));
            for (int index = 1; index <= segments; index++)
            {
                float x = width * index / segments;
                float y = center + BoilingLineGeometry.Offset(seed, frame, index, amplitude);
                painter.LineTo(new Vector2(x, y));
            }
        }

        private void DrawVertical(Painter2D painter, float width, float height)
        {
            int segments = Math.Max(3, (int)(height / 34f));
            float center = width * 0.5f;
            painter.MoveTo(new Vector2(
                center + BoilingLineGeometry.Offset(seed, frame, 0, amplitude), 0f));
            for (int index = 1; index <= segments; index++)
            {
                float x = center + BoilingLineGeometry.Offset(seed, frame, index, amplitude);
                float y = height * index / segments;
                painter.LineTo(new Vector2(x, y));
            }
        }

        private void DrawFrame(Painter2D painter, float width, float height)
        {
            float inset = 2.5f + amplitude;
            float right = width - inset;
            float bottom = height - inset;
            float radius = Math.Min(12f, Math.Max(2f, Math.Min(width, height) * 0.18f));
            float horizontalLength = Math.Max(1f, right - inset - radius * 2f);
            float verticalLength = Math.Max(1f, bottom - inset - radius * 2f);
            int horizontalSegments = Math.Max(3, (int)(horizontalLength / 34f));
            int verticalSegments = Math.Max(2, (int)(verticalLength / 34f));
            int point = 0;

            painter.MoveTo(new Vector2(inset + radius,
                inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)));
            for (int index = 1; index <= horizontalSegments; index++)
            {
                float x = inset + radius + horizontalLength * index / horizontalSegments;
                painter.LineTo(new Vector2(x,
                    inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)));
            }

            painter.QuadraticCurveTo(
                new Vector2(right + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)),
                new Vector2(right + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    inset + radius));
            for (int index = 1; index <= verticalSegments; index++)
            {
                float y = inset + radius + verticalLength * index / verticalSegments;
                painter.LineTo(new Vector2(
                    right + BoilingLineGeometry.Offset(seed, frame, point++, amplitude), y));
            }

            painter.QuadraticCurveTo(
                new Vector2(right + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    bottom + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)),
                new Vector2(right - radius,
                    bottom + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)));
            for (int index = 1; index <= horizontalSegments; index++)
            {
                float x = right - radius - horizontalLength * index / horizontalSegments;
                painter.LineTo(new Vector2(x,
                    bottom + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)));
            }

            painter.QuadraticCurveTo(
                new Vector2(inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    bottom + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)),
                new Vector2(inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    bottom - radius));
            for (int index = 1; index <= verticalSegments; index++)
            {
                float y = bottom - radius - verticalLength * index / verticalSegments;
                painter.LineTo(new Vector2(
                    inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude), y));
            }

            painter.QuadraticCurveTo(
                new Vector2(inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude),
                    inset + BoilingLineGeometry.Offset(seed, frame, point++, amplitude)),
                new Vector2(inset + radius,
                    inset + BoilingLineGeometry.Offset(seed, frame, point, amplitude)));
            painter.ClosePath();
        }
    }

    public sealed class FinancialLineChartElement : VisualElement
    {
        private readonly int[] values;
        private readonly int maximum;
        private readonly int minimum;
        private readonly int today;

        public FinancialLineChartElement(int[] values, int today)
        {
            this.values = values ?? new int[0];
            this.today = today;
            foreach (int value in this.values)
            {
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            if (values.Length < 2 || width <= 1f || height <= 1f) return;

            Painter2D painter = context.painter2D;
            painter.lineWidth = BoilingLineGeometry.ScaledStrokeWidth(1.8f);
            painter.strokeColor = resolvedStyle.color;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();

            if (minimum < 0 && maximum > 0)
            {
                float zero = ValueY(0, height);
                painter.lineWidth = 1f;
                painter.MoveTo(new Vector2(0f, zero));
                painter.LineTo(new Vector2(width, zero));
                painter.Stroke();
                painter.lineWidth = BoilingLineGeometry.ScaledStrokeWidth(1.8f);
                painter.BeginPath();
            }

            float step = width / (values.Length - 1);
            float phase = 0f;
            float y = ValueY(values[0], height);
            painter.MoveTo(new Vector2(0f, y));
            for (int i = 1; i < values.Length; i++)
            {
                float nextY = ValueY(values[i], height);
                if (i <= today)
                    painter.LineTo(new Vector2(i * step, nextY));
                else
                    Dash(painter, (i - 1) * step, y, step, nextY - y, ref phase);
                y = nextY;
            }
            painter.Stroke();

            float x = today * step;
            y = ValueY(values[today], height);
            painter.lineWidth = 8f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x - .5f, y));
            painter.LineTo(new Vector2(x + .5f, y));
            painter.Stroke();
        }

        private static void Dash(Painter2D painter, float x, float y, float dx, float dy, ref float phase)
        {
            // Keep gaps visible across days narrower than a single dash.
            float length = Math.Max(dx, Math.Abs(dy));
            float offset = 0f;
            while (offset < length)
            {
                bool ink = phase < 7f;
                float boundary = ink ? 7f : 12f;
                float advance = Math.Min(length - offset, boundary - phase);
                offset += advance;
                float t = offset / length;
                var point = new Vector2(x + dx * t, y + dy * t);
                if (ink) painter.LineTo(point);
                else painter.MoveTo(point);
                phase += advance;
                if (phase >= 12f) phase = 0f;
            }
        }

        private float ValueY(int value, float height)
        {
            return ((float)maximum - value) / Math.Max(1f, (float)maximum - minimum) * height;
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public enum BoilingLineMode
    {
        Frame,
        Horizontal,
        Vertical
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

        public BoilingLineElement(BoilingLineMode mode, float amplitude, float strokeWidth)
        {
            this.mode = mode;
            this.amplitude = amplitude;
            this.strokeWidth = BoilingLineGeometry.ScaledStrokeWidth(strokeWidth);
            seed = nextSeed++;
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
            schedule.Execute(AdvanceFrame).Every(FrameIntervalMilliseconds);
        }

        public static void SetReducedMotion(bool reduced)
        {
            reducedMotion = reduced;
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

        public FinancialLineChartElement(int[] values, int maximum)
        {
            this.values = values ?? new int[0];
            this.maximum = Math.Max(1, maximum);
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            float width = resolvedStyle.width;
            float height = resolvedStyle.height;
            if (values.Length == 0 || width <= 1f || height <= 1f) return;

            Painter2D painter = context.painter2D;
            painter.lineWidth = BoilingLineGeometry.ScaledStrokeWidth(1.8f);
            painter.strokeColor = resolvedStyle.color;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();

            if (values.Length == 1)
            {
                float y = ValueY(values[0], height);
                painter.MoveTo(new Vector2(0f, y));
                painter.LineTo(new Vector2(width, y));
            }
            else
            {
                for (int index = 0; index < values.Length; index++)
                {
                    float x = width * index / (values.Length - 1);
                    float y = ValueY(values[index], height);
                    if (index == 0) painter.MoveTo(new Vector2(x, y));
                    else painter.LineTo(new Vector2(x, y));
                }
            }

            painter.Stroke();
        }

        private float ValueY(int value, float height)
        {
            float normalized = Math.Max(0f, Math.Min(1f, value / (float)maximum));
            return height - normalized * height;
        }
    }
}

using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace ProjectW.Bootstrap
{
    [Preserve]
    public static class StudioUiPointerAotPreservation
    {
        [Preserve]
        public static void Preserve(VisualElement element)
        {
            if (element == null) return;
            element.RegisterCallback<PointerDownEvent>(OnPointerDown);
            element.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            element.RegisterCallback<PointerUpEvent>(OnPointerUp);
            element.CapturePointer(0);
            element.ReleasePointer(0);
            element.pickingMode = PickingMode.Position;
            _ = element.resolvedStyle.width;
            _ = element.resolvedStyle.height;
            _ = element.resolvedStyle.color;
            _ = element.WorldToLocal(Vector2.zero);
            element.generateVisualContent += OnGenerateVisualContent;
            element.MarkDirtyRepaint();
            IVisualElementScheduledItem scheduled = element.schedule.Execute(OnScheduled);
            scheduled.Every(120);
            element.style.backgroundImage = new StyleBackground(Texture2D.whiteTexture);
            element.style.unityBackgroundImageTintColor = new StyleColor(
                new Color(1f, 1f, 1f, 1f));
            var scrollView = new ScrollView(ScrollViewMode.Horizontal);
            _ = scrollView.scrollOffset;
            scrollView.scrollOffset = Vector2.zero;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            _ = keyboard.escapeKey.isPressed;
            _ = keyboard.anyKey.isPressed;
        }

        private static void OnPointerDown(PointerDownEvent pointerEvent)
        {
            _ = pointerEvent.position;
            _ = pointerEvent.target;
        }

        private static void OnPointerUp(PointerUpEvent pointerEvent)
        {
        }

        private static void OnPointerMove(PointerMoveEvent pointerEvent)
        {
            _ = pointerEvent.position;
            _ = pointerEvent.pointerId;
        }

        private static void OnGenerateVisualContent(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.lineWidth = 1f;
            painter.strokeColor = Color.white;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(Vector2.zero);
            painter.LineTo(Vector2.one);
            painter.QuadraticCurveTo(Vector2.one, Vector2.zero);
            painter.ClosePath();
            painter.Stroke();
        }

        private static void OnScheduled()
        {
        }
    }
}

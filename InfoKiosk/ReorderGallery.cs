using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace InfoKiosk;

// Numbered pages and social networks share the same insertion and drag feedback.
internal sealed class ReorderGallery : WrapPanel
{
    public event Action<int, int>? Moved;

    public void AddItem(Button tile, Button remove)
    {
        var item = new Grid();
        item.Children.Add(tile);
        remove.Width = remove.Height = 22;
        remove.MinWidth = remove.MinHeight = 0;
        remove.Margin = remove.Padding = new Thickness(0);
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        item.Children.Add(remove);
        Children.Add(item);

        Point start = default;
        DragPreview? preview = null;
        AdornerLayer? layer = null;
        tile.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(tile);
        tile.PreviewMouseMove += (_, e) =>
        {
            if (!tile.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed)
                return;
            if (preview == null)
            {
                var delta = e.GetPosition(tile) - start;
                if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                layer = AdornerLayer.GetAdornerLayer(this);
                if (layer == null)
                    return;
                preview = new DragPreview(this, tile, start);
                layer.Add(preview);
            }
            var point = e.GetPosition(this);
            InsertionSlot(point, out var marker);
            preview.Update(point, marker);
            e.Handled = true;
        };
        tile.PreviewMouseLeftButtonUp += (sender, e) =>
        {
            if (preview == null)
                return;
            int source = Children.IndexOf(item);
            int slot = InsertionSlot(e.GetPosition(this), out _);
            e.Handled = true;
            tile.ReleaseMouseCapture();
            if (slot < 0)
                return;
            int destination = slot > source ? slot - 1 : slot;
            if (source != destination)
                Moved?.Invoke(source, destination);
        };
        tile.PreviewKeyDown += (_, e) =>
        {
            if (preview != null && e.Key == Key.Escape)
            {
                tile.ReleaseMouseCapture();
                e.Handled = true;
            }
        };
        tile.LostMouseCapture += (_, _) =>
        {
            if (preview != null)
                layer!.Remove(preview);
            preview = null;
        };
    }

    // The final child is the add button. Its leading edge is the last insertion slot.
    private int InsertionSlot(Point point, out Rect marker)
    {
        marker = Rect.Empty;
        if (!new Rect(RenderSize).Contains(point))
            return -1;
        for (int i = 0; i < Children.Count; i++)
        {
            var child = Children[i];
            var bounds = new Rect(child.TranslatePoint(new Point(), this), child.RenderSize);
            if (point.Y < bounds.Top || point.Y > bounds.Bottom)
                continue;
            bool last = i == Children.Count - 1;
            bool rowEnd = last || Children[i + 1].TranslatePoint(new Point(), this).Y >= bounds.Bottom;
            if (!last && !rowEnd && point.X > bounds.Right)
                continue;
            bool after = !last && point.X > bounds.Left + bounds.Width / 2;
            double x = after ? bounds.Right : bounds.Left;
            marker = new Rect(Math.Max(0, Math.Min(ActualWidth - 2, x - 1)), bounds.Top + 5, 2, bounds.Height - 10);
            return after ? i + 1 : i;
        }
        return -1;
    }

    private sealed class DragPreview : Adorner
    {
        private readonly VisualBrush glyph;
        private readonly Brush ink;
        private readonly Size size;
        private readonly Point grab;
        private Point pointer;
        private Rect marker = Rect.Empty;

        public DragPreview(ReorderGallery gallery, Button tile, Point grab) : base(gallery)
        {
            this.grab = grab;
            size = tile.RenderSize;
            glyph = new VisualBrush(tile) { Opacity = 0.8 };
            ink = (Brush)gallery.FindResource("Ink");
            IsHitTestVisible = false;
        }

        public void Update(Point point, Rect insertionMarker)
        {
            pointer = point;
            marker = insertionMarker;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            drawing.DrawRectangle(glyph, null, new Rect(new Point(pointer.X - grab.X, pointer.Y - grab.Y), size));
            if (!marker.IsEmpty)
                drawing.DrawRectangle(ink, null, marker);
        }
    }
}

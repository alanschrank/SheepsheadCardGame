using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Sheepshead.Core;

namespace Sheepshead.App;

/// <summary>A playing card drawn in code; clickable when given a handler. A null card shows its back.</summary>
public sealed class CardView : Button
{
    public const double CardWidth = 84, CardHeight = 120;
    public Card? Card { get; }

    public CardView(Card? card, bool enabled = false, bool dimmed = false, bool marked = false, double scale = 1)
    {
        Card = card;
        Width = CardWidth * scale;
        Height = CardHeight * scale;
        Focusable = IsHitTestVisible = enabled;
        Cursor = enabled ? System.Windows.Input.Cursors.Hand : null;
        AutomationProperties.SetName(this, card?.Name ?? "Face-down card");
        FocusVisualStyle = null;
        Template = Bare;
        Content = new Face(card, dimmed, marked, this);
    }

    private static readonly ControlTemplate Bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    private sealed class Face : FrameworkElement
    {
        private static readonly Brush Paper = Frozen("#FBF7EC"), Red = Frozen("#B3261E"), Black = Frozen("#1E2423"),
            Court = Frozen("#F1E3BF"), Brass = Frozen("#E3B04B"), Back = Frozen("#7A2E2A"), BackLine = Frozen("#C98B6B"), Shade = Frozen("#80102825");
        private static readonly Typeface Serif = new(new FontFamily("Cambria"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface Symbols = new("Segoe UI Symbol");

        private readonly Card? card;
        private readonly bool dimmed, marked;
        private readonly Button owner;

        public Face(Card? card, bool dimmed, bool marked, Button owner)
        {
            (this.card, this.dimmed, this.marked, this.owner) = (card, dimmed, marked, owner);
            owner.MouseEnter += (_, _) => InvalidateVisual();
            owner.MouseLeave += (_, _) => InvalidateVisual();
            owner.IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
        }

        private static Brush Frozen(string color)
        {
            var b = (Brush)new BrushConverter().ConvertFromString(color)!;
            b.Freeze();
            return b;
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(new ScaleTransform(ActualWidth / CardWidth, ActualHeight / CardHeight));
            var bounds = new Rect(1, 1, CardWidth - 2, CardHeight - 2);
            if (card is { } c) DrawFront(dc, bounds, c); else DrawBack(dc, bounds);
            if (dimmed) dc.DrawRoundedRectangle(Shade, null, bounds, 7, 7);
            if (marked || owner.IsMouseOver || owner.IsKeyboardFocused)
                dc.DrawRoundedRectangle(null, new Pen(marked ? Brass : Brushes.White, 4), Rect.Inflate(bounds, -1, -1), 6, 6);
            dc.Pop();
        }

        private void DrawBack(DrawingContext dc, Rect bounds)
        {
            dc.DrawRoundedRectangle(Paper, new Pen(Black, 0.7), bounds, 7, 7);
            var inner = Rect.Inflate(bounds, -5, -5);
            dc.DrawRoundedRectangle(Back, null, inner, 4, 4);
            dc.PushClip(new RectangleGeometry(inner, 4, 4));
            var pen = new Pen(BackLine, 1);
            for (var x = -CardHeight; x < CardWidth + CardHeight; x += 11)
            {
                dc.DrawLine(pen, new Point(x, 0), new Point(x + CardHeight, CardHeight));
                dc.DrawLine(pen, new Point(x, 0), new Point(x - CardHeight, CardHeight));
            }
            dc.Pop();
        }

        private void DrawFront(DrawingContext dc, Rect bounds, Card c)
        {
            var ink = c.Suit is Suit.Hearts or Suit.Diamonds ? Red : Black;
            dc.DrawRoundedRectangle(Paper, new Pen(Black, 0.7), bounds, 7, 7);
            const double cx = CardWidth / 2, cy = CardHeight / 2;
            if (c.Rank is Rank.Queen or Rank.Jack or Rank.King)
            {
                var frame = new Rect(23, 14, CardWidth - 46, CardHeight - 28);
                dc.DrawRectangle(Court, new Pen(ink, 1), frame);
                dc.DrawRectangle(null, new Pen(Brass, 1), Rect.Inflate(frame, -3, -3));
                Text(dc, c.RankText, Serif, 36, ink, cx, cy);
                Text(dc, c.SuitText, Symbols, 17, ink, cx, 31);
                Text(dc, c.SuitText, Symbols, 17, ink, cx, CardHeight - 31, true);
            }
            else if (c.Rank == Rank.Ace) Text(dc, c.SuitText, Symbols, 50, ink, cx, cy);
            else
            {
                foreach (var (x, y) in Pips(c.Rank)) Text(dc, c.SuitText, Symbols, 18, ink, cx + x * 14, cy + y * 36, y > 0);
            }
            for (var i = 0; i < 2; i++)
            {
                if (i == 1) dc.PushTransform(new RotateTransform(180, cx, cy));
                Text(dc, c.RankText, Serif, c.Rank == Rank.Ten ? 15 : 18, ink, 12.5, 15);
                Text(dc, c.SuitText, Symbols, 14, ink, 12.5, 31);
                if (i == 1) dc.Pop();
            }
        }

        private static IEnumerable<(double X, double Y)> Pips(Rank rank)
        {
            foreach (var x in new[] { -1.0, 1.0 })
            {
                double[] rows = rank is Rank.Nine or Rank.Ten ? [-1, -1 / 3.0, 1 / 3.0, 1] : [-1, 0, 1];
                foreach (var y in rows) yield return (x, y);
            }
            switch (rank)
            {
                case Rank.Seven: yield return (0, -0.5); break;
                case Rank.Eight: yield return (0, -0.5); yield return (0, 0.5); break;
                case Rank.Nine: yield return (0, 0); break;
                default: yield return (0, -2 / 3.0); yield return (0, 2 / 3.0); break;
            }
        }

        private void Text(DrawingContext dc, string text, Typeface face, double size, Brush brush, double x, double y, bool flip = false)
        {
            var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            // Center on the ink, not the line box, so glyphs sit evenly whatever the font's spacing.
            var ink = t.BuildGeometry(default).Bounds;
            if (flip) dc.PushTransform(new RotateTransform(180, x, y));
            dc.DrawText(t, new Point(x - ink.X - ink.Width / 2, y - ink.Y - ink.Height / 2));
            if (flip) dc.Pop();
        }
    }
}

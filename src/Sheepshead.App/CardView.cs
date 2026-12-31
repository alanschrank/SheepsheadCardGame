using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Sheepshead.Core;

namespace Sheepshead.App;

public enum DeckStyle { Traditional, LargePrint, FourColors, Night }

public enum DeckBack { Red, Blue, Black }

public sealed record DeckLook(DeckStyle Style, DeckBack Back);

/// <summary>A playing card drawn in code; clickable when given a handler. A null card shows its back.</summary>
public sealed class CardView : Button
{
    public const double CardWidth = 84, CardHeight = 120;
    public Card? Card { get; }

    /// <summary>The deck chosen in the settings, used unless a card is given its own look.</summary>
    public static DeckLook Look { get; set; } = new(DeckStyle.Traditional, DeckBack.Red);

    public CardView(Card? card, bool enabled = false, bool dimmed = false, bool marked = false, double scale = 1, DeckLook? look = null, bool outlined = false)
    {
        Card = card;
        Width = CardWidth * scale;
        Height = CardHeight * scale;
        Focusable = IsHitTestVisible = enabled;
        Cursor = enabled ? System.Windows.Input.Cursors.Hand : null;
        AutomationProperties.SetName(this, card?.Name ?? "Face-down card");
        FocusVisualStyle = null;
        Template = Bare;
        Content = new Face(card, dimmed, marked, outlined, look ?? Look, this);
    }

    /// <summary>The paper and suit colors a card has in the chosen deck.</summary>
    public static (Brush Paper, Brush Ink) Colors(Card c)
    {
        var colors = Face.PaletteFor(Look.Style);
        return (colors.Paper, colors.Inks[(int)c.Suit]);
    }

    private static readonly ControlTemplate Bare = new(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    private sealed class Face : FrameworkElement
    {
        private static readonly Brush Brass = Frozen("#E3B04B"), Edge = Frozen("#1E2423"), Shade = Frozen("#80102825"), Outline = Frozen("#4DB8FF");
        private static readonly Typeface Serif = new(new FontFamily("Cambria"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface Sans = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        private static readonly Typeface Symbols = new("Segoe UI Symbol");

        private static readonly Palette Light = new("#FBF7EC", "#F1E3BF", ["#1E2423", "#1E2423", "#B3261E", "#B3261E"]);
        private static readonly Palette Four = new("#FBF7EC", "#F1E3BF", ["#1B7A3D", "#1E2423", "#B3261E", "#1F5FBF"]);
        private static readonly Palette Dark = new("#262C30", "#363E43", ["#F3EDDF", "#F3EDDF", "#FF8578", "#FF8578"]);

        private readonly Card? card;
        private readonly bool dimmed, marked, outlined;
        private readonly DeckLook look;
        private readonly Button owner;

        public Face(Card? card, bool dimmed, bool marked, bool outlined, DeckLook look, Button owner)
        {
            (this.card, this.dimmed, this.marked, this.outlined, this.look, this.owner) = (card, dimmed, marked, outlined, look, owner);
            owner.MouseEnter += (_, _) => InvalidateVisual();
            owner.MouseLeave += (_, _) => InvalidateVisual();
            owner.IsKeyboardFocusedChanged += (_, _) => InvalidateVisual();
        }

        /// <summary>Card colors; the inks are for clubs, spades, hearts and diamonds.</summary>
        public sealed class Palette(string paper, string court, string[] inks)
        {
            public Brush Paper { get; } = Frozen(paper);
            public Brush Court { get; } = Frozen(court);
            public Brush[] Inks { get; } = [.. inks.Select(Frozen)];
        }

        public static Palette PaletteFor(DeckStyle style) => style switch { DeckStyle.FourColors => Four, DeckStyle.Night => Dark, _ => Light };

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
            // Around the card, in the gap to its neighbors, so that it shows together with the border of a chosen card.
            if (outlined) dc.DrawRoundedRectangle(null, new Pen(Outline, 3), Rect.Inflate(bounds, 1.8, 1.8), 8.5, 8.5);
            dc.Pop();
        }

        private void DrawBack(DrawingContext dc, Rect bounds)
        {
            var (fill, line) = look.Back switch { DeckBack.Blue => ("#24476F", "#8FB3DC"), DeckBack.Black => ("#25282B", "#8C8F92"), _ => ("#7A2E2A", "#C98B6B") };
            dc.DrawRoundedRectangle(Light.Paper, new Pen(Edge, 0.7), bounds, 7, 7);
            var inner = Rect.Inflate(bounds, -5, -5);
            dc.DrawRoundedRectangle(Frozen(fill), null, inner, 4, 4);
            dc.PushClip(new RectangleGeometry(inner, 4, 4));
            var pen = new Pen(Frozen(line), 1);
            for (var x = -CardHeight; x < CardWidth + CardHeight; x += 11)
            {
                dc.DrawLine(pen, new Point(x, 0), new Point(x + CardHeight, CardHeight));
                dc.DrawLine(pen, new Point(x, 0), new Point(x - CardHeight, CardHeight));
            }
            dc.Pop();
        }

        private void DrawFront(DrawingContext dc, Rect bounds, Card c)
        {
            var colors = PaletteFor(look.Style);
            var ink = colors.Inks[(int)c.Suit];
            dc.DrawRoundedRectangle(colors.Paper, new Pen(look.Style == DeckStyle.Night ? colors.Inks[0] : Edge, 0.7), bounds, 7, 7);
            const double cx = CardWidth / 2, cy = CardHeight / 2;
            if (look.Style == DeckStyle.LargePrint)
            {
                Text(dc, c.RankText, Sans, 58, ink, cx, 35, maxWidth: 70);
                Text(dc, c.SuitText, Symbols, 58, ink, cx, 85);
                return;
            }
            if (c.Rank is Rank.Queen or Rank.Jack or Rank.King)
            {
                var frame = new Rect(30, 17, CardWidth - 60, CardHeight - 34);
                dc.DrawRectangle(colors.Court, new Pen(ink, 1), frame);
                dc.DrawRectangle(null, new Pen(Brass, 1), Rect.Inflate(frame, -2.5, -2.5));
                Text(dc, c.RankText, Serif, 25, ink, cx, cy);
                Text(dc, c.SuitText, Symbols, 15, ink, cx, 32);
                Text(dc, c.SuitText, Symbols, 15, ink, cx, CardHeight - 32, true);
            }
            else if (c.Rank == Rank.Ace) Text(dc, c.SuitText, Symbols, 38, ink, cx, cy);
            else
            {
                foreach (var (x, y) in Pips(c.Rank)) Text(dc, c.SuitText, Symbols, 12, ink, cx + x * 8.5, cy + y * 34, y > 0);
            }
            for (var i = 0; i < 2; i++)
            {
                if (i == 1) dc.PushTransform(new RotateTransform(180, cx, cy));
                Text(dc, c.RankText, Serif, 31, ink, 15, 17, maxWidth: 23);
                Text(dc, c.SuitText, Symbols, 25, ink, 15, 41);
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

        /// <summary>Draws text centered on its ink, not its line box, squeezed sideways if wider than allowed (the ten).</summary>
        private void Text(DrawingContext dc, string text, Typeface face, double size, Brush brush, double x, double y, bool flip = false, double maxWidth = double.PositiveInfinity)
        {
            var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var ink = t.BuildGeometry(default).Bounds;
            dc.PushTransform(new ScaleTransform(Math.Min(1, maxWidth / ink.Width), 1, x, y));
            if (flip) dc.PushTransform(new RotateTransform(180, x, y));
            dc.DrawText(t, new Point(x - ink.X - ink.Width / 2, y - ink.Y - ink.Height / 2));
            if (flip) dc.Pop();
            dc.Pop();
        }
    }
}
